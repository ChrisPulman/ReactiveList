// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Tests;
#else
namespace ReactiveList.Tests;
#endif

/// <summary>Tests the stateless internal deduplication helpers and state records.</summary>
public class InternalDeduplicationHelpersTests
{
    /// <summary>Sample string alpha.</summary>
    private const string Alpha = "alpha";

    /// <summary>Sample string beta.</summary>
    private const string Beta = "beta";

    /// <summary>Sample string gamma.</summary>
    private const string Gamma = "gamma";

    /// <summary>Sample string apricot.</summary>
    private const string Apricot = "apricot";

    /// <summary>Sample view tag.</summary>
    private const string ViewTag = "view";

    /// <summary>Secondary index name.</summary>
    private const string CategoryIndex = "Category";

    /// <summary>Test integer two.</summary>
    private const int ValueTwo = 2;

    /// <summary>Test integer three.</summary>
    private const int ValueThree = 3;

    /// <summary>Test integer four.</summary>
    private const int ValueFour = 4;

    /// <summary>Test integer five.</summary>
    private const int ValueFive = 5;

    /// <summary>Test integer six.</summary>
    private const int ValueSix = 6;

    /// <summary>Test integer eight.</summary>
    private const int ValueEight = 8;

    /// <summary>Test integer ten.</summary>
    private const int ValueTen = 10;

    /// <summary>Test integer eleven.</summary>
    private const int ValueEleven = 11;

    /// <summary>Test integer twelve.</summary>
    private const int ValueTwelve = 12;

    /// <summary>Test throttle milliseconds.</summary>
    private const int ThrottleMs = 25;

    /// <summary>Number of pooled items appended in test.</summary>
    private const int PooledItemCount = 20;

    /// <summary>Final pooled item index.</summary>
    private const int LastPooledIndex = 19;

    /// <summary>Bitmask for four shards.</summary>
    private const int ShardMaskModulo = 3;

    /// <summary>Expected active shard mask for span test.</summary>
    private const int ExpectedSpanMask = 5;

    /// <summary>Expected active shard mask for list test.</summary>
    private const int ExpectedListMask = 10;

    /// <summary>Verifies that <see cref="FacadeRelayState"/> and <see cref="FacadeNotificationHelper"/> lazily attach, relay facade senders, and detach.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FacadeNotificationHelper_AddAndRemoveHandlers_ManagesSubscriptionsAndSender()
    {
        var items = new ObservableCollection<string>();
        var facade = new object();
        var state = new FacadeRelayState();
        var collectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(items);
        var propertyChanges = FacadeNotificationHelper.ObserveCollectionPropertyChanges(items);

        await Assert.That(state.HasCollectionSubscription).IsFalse();
        await Assert.That(state.HasPropertySubscription).IsFalse();

        FacadeNotificationHelper.AddCollectionChanged(state, facade, collectionChanges, null);
        FacadeNotificationHelper.AddPropertyChanged(state, facade, propertyChanges, null);
        await Assert.That(state.HasCollectionSubscription).IsFalse();
        await Assert.That(state.HasPropertySubscription).IsFalse();

        object? observedSender = null;
        var propertyNames = new List<string>();
        NotifyCollectionChangedEventHandler collectionHandler = (sender, _) => observedSender = sender;
        PropertyChangedEventHandler propertyHandler = (_, args) => propertyNames.Add(args.PropertyName ?? string.Empty);

        FacadeNotificationHelper.AddCollectionChanged(state, facade, collectionChanges, collectionHandler);
        FacadeNotificationHelper.AddPropertyChanged(state, facade, propertyChanges, propertyHandler);
        await Assert.That(state.HasCollectionSubscription).IsTrue();
        await Assert.That(state.HasPropertySubscription).IsTrue();

        items.Add(Alpha);
        await Assert.That(observedSender).IsSameReferenceAs(facade);
        await Assert.That(propertyNames).IsEquivalentTo(["Count", "Item[]"]);

        FacadeNotificationHelper.RemoveCollectionChanged(state, null);
        FacadeNotificationHelper.RemovePropertyChanged(state, null);
        FacadeNotificationHelper.RemoveCollectionChanged(state, collectionHandler);
        FacadeNotificationHelper.RemovePropertyChanged(state, propertyHandler);
        await Assert.That(state.HasCollectionSubscription).IsFalse();
        await Assert.That(state.HasPropertySubscription).IsFalse();
    }

    /// <summary>Verifies <see cref="FilteredViewBufferState{T}"/> flag transitions and record value semantics.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilteredViewBufferState_FlagTransitionsAndEquality_WorkAsExpected()
    {
        using var source = new ReactiveList<int>([1, ValueTwo]);
        var filtered = new ObservableCollection<int>();
        var changes = new ViewChangeBuffer<int>(source);
        var stateA = new FilteredViewBufferState<int>(source, filtered, changes);
        var stateB = new FilteredViewBufferState<int>(source, filtered, changes);

        await Assert.That(stateA).IsEqualTo(stateB);
        await Assert.That(stateA.RebuildRequested).IsFalse();
        await Assert.That(stateA.RefreshFromSource).IsFalse();
        await Assert.That(stateA.IsRebuilding).IsFalse();

        stateA.MarkRefreshFromSource();
        await Assert.That(stateA.RefreshFromSource).IsTrue();
        await Assert.That(stateA.RebuildRequested).IsTrue();
        await Assert.That(stateA.ConsumeRefreshFromSource()).IsTrue();
        await Assert.That(stateA.ConsumeRefreshFromSource()).IsFalse();
        await Assert.That(stateA.ConsumeRebuildRequested()).IsTrue();
        await Assert.That(stateA.ConsumeRebuildRequested()).IsFalse();

        await Assert.That(stateA.TryBeginRebuild()).IsTrue();
        await Assert.That(stateA.IsRebuilding).IsTrue();
        await Assert.That(stateA.TryBeginRebuild()).IsFalse();
        stateA.EndRebuild();
        await Assert.That(stateA.IsRebuilding).IsFalse();
    }

    /// <summary>Verifies <see cref="FilteredViewReconciler"/> incremental deltas, snapshot reconciliation, and reentrancy protection.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilteredViewReconciler_ProcessChangesAndReconcileSnapshot_PreservesFilteredOrder()
    {
        using var source = new ReactiveList<int>([1, ValueTwo, ValueThree, ValueFour]);
        var filtered = new ObservableCollection<int>();
        var state = new FilteredViewBufferState<int>(source, filtered, new(source));
        static bool IsEven(int value) => value % ValueTwo == 0;

        FilteredViewReconciler.RequestRebuild(state, IsEven);
        await Assert.That(filtered).IsEquivalentTo([ValueTwo, ValueFour]);

        FilteredViewReconciler.ProcessChange(state, Change<int>.CreateAdd(ValueSix, ValueFour), IsEven);
        FilteredViewReconciler.ProcessChange(state, new(ChangeReason.Update, ValueFive, ValueTwo, 1, 1), IsEven);
        FilteredViewReconciler.ProcessChange(state, new(ChangeReason.Update, ValueEight, ValueFour, ValueThree, ValueThree), IsEven);
        FilteredViewReconciler.ProcessChange(state, Change<int>.CreateRemove(ValueSix, ValueFour), IsEven);
        await Assert.That(filtered).IsEquivalentTo([ValueEight]);

        _ = state.TryBeginRebuild();
        state.MarkRebuildRequested();
        FilteredViewReconciler.ApplyUpdates(state, IsEven);
        await Assert.That(state.RebuildRequested).IsTrue();
        state.EndRebuild();

        source.ReplaceAll([ValueTen, ValueEleven, ValueTwelve]);
        FilteredViewReconciler.RefreshFromSource(state, IsEven);
        await Assert.That(filtered).IsEquivalentTo([ValueTen, ValueTwelve]);

        FilteredViewReconciler.ProcessChange(state, new(ChangeReason.Clear, 0), IsEven);
        await Assert.That(filtered).IsEmpty();
    }

    /// <summary>Verifies <see cref="InitialEmission{T}"/>, <see cref="ViewDispatchOptions"/>, and <see cref="ReactiveViewHelpers"/> operations.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReactiveViewHelpers_ProbeOptionsAndBatchMutations_WorkAsExpected()
    {
        using var list = new ReactiveList<string>([Alpha]);
        var options = ReactiveViewHelpers.ResolveListViewOptions(list, static (string _) => true, null, ThrottleMs);
        var expectedOptions = new ViewDispatchOptions(ReactiveListScheduler.CurrentThread, TimeSpan.FromMilliseconds(ThrottleMs));
        await Assert.That(options).IsEqualTo(expectedOptions);

        using var signal = new Signal<int>();
        var emptyProbe = ReactiveViewHelpers.ProbeInitialValue(signal);
        await Assert.That(emptyProbe).IsEqualTo(new(false, 0));

        var immediate = new ImmediateSequence<string>([Alpha, Beta]);
        var valueProbe = ReactiveViewHelpers.ProbeInitialValue(immediate);
        await Assert.That(valueProbe).IsEqualTo(new(true, Alpha));

        var target = new ObservableCollection<string>();
        var readOnly = new ReadOnlyObservableCollection<string>(target);
        ReadOnlyObservableCollection<string>? bound = null;
        var returned = ReactiveViewHelpers.BindToProperty(ViewTag, readOnly, value => bound = value);
        await Assert.That(returned).IsEqualTo(ViewTag);
        await Assert.That(bound).IsSameReferenceAs(readOnly);

        using var addBatch = new PooledBatch<string>([Alpha, Beta, Gamma], ValueThree, ReturnToPool: false);
        ReactiveViewHelpers.AddMatchingBatch(target, addBatch, static s => s.Length == ValueFive);
        await Assert.That(target).IsEquivalentTo([Alpha, Gamma]);

        using var removeBatch = new PooledBatch<string>([Alpha], 1, ReturnToPool: false);
        ReactiveViewHelpers.RemoveBatch(target, removeBatch);
        ReactiveViewHelpers.AddMatchingBatch(target, null, static _ => true);
        ReactiveViewHelpers.RemoveBatch(target, null);
        await Assert.That(target).IsEquivalentTo([Gamma]);
    }

    /// <summary>Verifies <see cref="SecondaryIndexFilterRequest{TSource, TIndexKey}"/> and <see cref="BatchFilterHelper"/> filtering.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BatchFilterHelper_FilterBatchAndStream_NarrowsMatchingNotifications()
    {
        using var list = new QuaternaryList<string>();
        list.AddIndex(CategoryIndex, static s => s[0]);
        var reqA = new SecondaryIndexFilterRequest<QuaternaryList<string>, char>(list, CategoryIndex, 'a', null);
        var reqB = new SecondaryIndexFilterRequest<QuaternaryList<string>, char>(list, CategoryIndex, 'a', null);
        await Assert.That(reqA).IsEqualTo(reqB);

        var nullBatchResult = BatchFilterHelper.FilterBatch(
            new CacheNotify<string>(CacheAction.BatchAdded, null),
            'a',
            static (item, prefix) => item[0] == prefix);
        await Assert.That(nullBatchResult).IsNull();

        using var sourceBatch = new PooledBatch<string>([Alpha, Beta, Apricot], ValueThree, ReturnToPool: false);
        var batchNotification = new CacheNotify<string>(CacheAction.BatchAdded, null, sourceBatch);

        var unmatched = BatchFilterHelper.FilterBatch(batchNotification, 'z', static (item, prefix) => item[0] == prefix);
        await Assert.That(unmatched).IsNull();

        var matched = BatchFilterHelper.FilterBatch(batchNotification, 'a', static (item, prefix) => item[0] == prefix);
        await Assert.That(matched).IsNotNull();
        await Assert.That(matched!.Batch!.Count).IsEqualTo(ValueTwo);
        matched.Batch.Dispose();

        using var stream = new Signal<CacheNotify<string>>();
        var received = new List<CacheAction>();
        using var sub = BatchFilterHelper
            .FilterNotificationStream(stream, 'a', static (item, prefix) => item[0] == prefix)
            .Subscribe(n =>
            {
                received.Add(n.Action);
                n.Batch?.Dispose();
            });

        stream.OnNext(new(CacheAction.Added, Alpha));
        stream.OnNext(new(CacheAction.Added, Beta));
        stream.OnNext(new(CacheAction.Cleared, null));
        stream.OnNext(new(CacheAction.Updated, Alpha));
        await Assert.That(received).IsEquivalentTo([CacheAction.Added, CacheAction.Cleared]);
    }

    /// <summary>Verifies <see cref="ShardPartitionSummary"/> and <see cref="QuaternaryShardHelpers"/> locking, pooling, and partitioning.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryShardHelpers_LocksPoolingAndPartitioning_MaintainInvariants()
    {
        var locks = new[]
        {
            new ReaderWriterLockSlim(),
            new ReaderWriterLockSlim(),
        };

        try
        {
            QuaternaryShardHelpers.EnterAllWriteLocks(locks);
            await Assert.That(locks[0].IsWriteLockHeld).IsTrue();
            await Assert.That(locks[1].IsWriteLockHeld).IsTrue();
            QuaternaryShardHelpers.ExitAllWriteLocks(locks);
            await Assert.That(locks[0].IsWriteLockHeld).IsFalse();
            await Assert.That(locks[1].IsWriteLockHeld).IsFalse();

            int[][] shards = [[1, ValueTwo], [ValueThree]];
            var lockedCopy = QuaternaryShardHelpers.CollectFromShardsReadLocked<int[], int>(
                locks,
                shards,
                ValueThree,
                static (shard, dest) => dest.AddRange(shard));
            var unsafeCopy = QuaternaryShardHelpers.CollectFromShardsUnsafe<int[], int>(
                shards,
                ValueThree,
                static (shard, dest) => dest.AddRange(shard));
            await Assert.That(lockedCopy).IsEquivalentTo([1, ValueTwo, ValueThree]);
            await Assert.That(unsafeCopy).IsEquivalentTo([1, ValueTwo, ValueThree]);
        }
        finally
        {
            locks[0].Dispose();
            locks[1].Dispose();
        }

        var (pooledCount, lastPooledValue) = ExerciseAppendPooled();
        await Assert.That(pooledCount).IsEqualTo(PooledItemCount);
        await Assert.That(lastPooledValue).IsEqualTo($"item-{LastPooledIndex}");

        var (spanSummary, spanCounts, listSummary) = ExercisePartitioning();
        await Assert.That(spanSummary).IsEqualTo(new(ValueThree, ExpectedSpanMask));
        await Assert.That(spanSummary.HasItemsForShard(0)).IsTrue();
        await Assert.That(spanSummary.HasItemsForShard(1)).IsFalse();
        await Assert.That(spanCounts).IsEquivalentTo([1, 0, ValueTwo, 0]);
        await Assert.That(listSummary).IsEqualTo(new(ValueTwo, ExpectedListMask));
    }

    /// <summary>Appends items across multiple pooled buffer growth steps and returns the resulting count and tail element.</summary>
    /// <returns>The item count and final element.</returns>
    private static (int Count, string LastValue) ExerciseAppendPooled()
    {
        string[]? pooled = null;
        var count = 0;
        for (var i = 0; i < PooledItemCount; i++)
        {
            QuaternaryShardHelpers.AppendPooled(ref pooled, ref count, $"item-{i}", ValueTwo, ValueTwo);
        }

        var last = pooled![LastPooledIndex];
        ArrayPool<string>.Shared.Return(pooled, clearArray: true);
        return (count, last);
    }

    /// <summary>Exercises span and list shard partitioning synchronously without crossing await boundaries.</summary>
    /// <returns>The span summary, span counts, and list summary.</returns>
    private static (ShardPartitionSummary SpanSummary, int[] SpanCounts, ShardPartitionSummary ListSummary) ExercisePartitioning()
    {
        Span<int> shardIndexes = stackalloc int[ValueThree];
        Span<int> shardCounts = stackalloc int[ValueFour];
        var spanSummary = QuaternaryShardHelpers.PartitionSpan([0, ValueTwo, ValueSix], shardIndexes, shardCounts, static x => x & ShardMaskModulo);
        var spanCounts = shardCounts.ToArray();
        var listSummary = QuaternaryShardHelpers.PartitionList([1, ValueThree], ValueTwo, shardIndexes, shardCounts, static x => x & ShardMaskModulo);
        return (spanSummary, spanCounts, listSummary);
    }

    /// <summary>Emits a fixed sequence synchronously to each observer upon subscription.</summary>
    /// <typeparam name="T">The emitted value type.</typeparam>
    /// <param name="items">The items emitted synchronously on subscribe.</param>
    private sealed class ImmediateSequence<T>(T[] items) : IObservable<T>
    {
        /// <inheritdoc/>
        public IDisposable Subscribe(IObserver<T> observer)
        {
            for (var i = 0; i < items.Length; i++)
            {
                observer.OnNext(items[i]);
            }

            return Scope.Empty;
        }
    }
}
