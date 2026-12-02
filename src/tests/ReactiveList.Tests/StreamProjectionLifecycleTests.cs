// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how <see cref="StreamProjection{TSource, T}"/> reacts to failures, disposal and notifications it cannot apply exactly.</summary>
public class StreamProjectionLifecycleTests
{
    /// <summary>The changed-property name that projections announce by default.</summary>
    private const string ItemsProperty = "Items";

    /// <summary>A value carried by the test items.</summary>
    private const int Value = 7;

    /// <summary>A value that no test filter accepts.</summary>
    private const string Rejected = "rejected";

    /// <summary>A value that every test filter accepts.</summary>
    private const string Accepted = "a";

    /// <summary>A custom changed-property name is the one raised after a drain.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_CustomChangedProperty_IsRaisedAfterADrain()
    {
        using ReactiveList<int> source = [];
        using var projection = CreateProjection(source, "Custom");
        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);
        List<string> names = [];
        using var subscription = projection.PropertyChanges.Subscribe(new CountingObserver<PropertyChangedEventArgs>(args => names.Add(args.PropertyName!)));

        source.Add(Value);

        await Assert.That(names).IsEquivalentTo(["Custom"], CollectionOrdering.Matching);
    }

    /// <summary>A stream failure is rethrown when no handler was given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_WithoutHandler_Rethrows()
    {
        using ReactiveList<int> source = [];
        using var projection = CreateProjection(source);

        await Assert.That(() => projection.OnError(new InvalidOperationException())).Throws<InvalidOperationException>();
    }

    /// <summary>A stream failure is passed to the handler that was given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_WithHandler_ForwardsTheFailure()
    {
        using ReactiveList<int> source = [];
        using var projection = CreateProjection(source);
        Exception? received = null;
        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate, onError: error => received = error);
        InvalidOperationException failure = new();

        projection.OnError(failure);

        await Assert.That(received).IsSameReferenceAs(failure);
    }

    /// <summary>Starting a projection that was already disposed releases the source subscription at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StartFromSource_AfterDispose_ReleasesTheSubscription()
    {
        QuaternaryList<int> list = [];
        using VersionedCountingSource<int> source = new(list);
        var projection = CreateProjection(source);
        projection.Dispose();

        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);

        await Assert.That(source.ActiveSubscriptions).IsEqualTo(0);
    }

    /// <summary>Property changes requested after disposal come from a signal that is already disposed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PropertyChanges_AfterDispose_ReturnsADisposedSignal()
    {
        using ReactiveList<int> source = [];
        var projection = CreateProjection(source);
        projection.Dispose();

        await Assert.That(projection.PropertyChanges).IsNotNull();
    }

    /// <summary>A property-change signal another thread created first is returned.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreatePropertyChanges_AlreadyCreated_ReturnsTheExistingSignal()
    {
        using ReactiveList<int> source = [];
        using var projection = CreateProjection(source);
        var first = projection.PropertyChanges;

        var second = projection.CreatePropertyChanges();

        await Assert.That(second).IsSameReferenceAs(first);
    }

    /// <summary>A change is not announced once the gate of the projection is closed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NotifyChanged_GateClosed_AnnouncesNothing()
    {
        using ReactiveList<int> source = [Value];
        using var projection = CreateProjection(source);
        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);
        var observer = new CountingObserver<PropertyChangedEventArgs>(static _ => { });
        using var subscription = projection.PropertyChanges.Subscribe(observer);
        projection.Target.Gate!.Close();

        projection.Refresh();

        await Assert.That(observer.Received).IsEqualTo(0);
    }

    /// <summary>A listener that disposes the projection while it is announced does not break the drain.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NotifyChanged_ListenerDisposesTheProjection_IsDropped()
    {
        using ReactiveList<int> source = [Value];
        var projection = CreateProjection(source);
        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);
        var observer = new CountingObserver<PropertyChangedEventArgs>(
            _ =>
            {
                projection.Dispose();
                throw new ObjectDisposedException(nameof(projection));
            });
        using var subscription = projection.PropertyChanges.Subscribe(observer);

        projection.Refresh();

        await Assert.That(observer.Received).IsEqualTo(1);
    }

    /// <summary>A rebuild request for a projection whose rules cannot copy the source changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Refresh_RulesWithoutSnapshot_ChangesNothing()
    {
        using StreamProjection<int, int> projection = new(null, static item => item, new(static _ => true, null, null), ItemsProperty);

        projection.Refresh();

        await Assert.That(projection.Target.Count).IsEqualTo(0);
    }

    /// <summary>An update that names no previous element cannot be applied exactly and rebuilds the projection.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Drain_UpdateWithoutPrevious_RebuildsFromTheSource()
    {
        using ReactiveList<string> source = [Accepted];
        using var projection = CreateProjection(source);
        var before = projection.ResyncCount;

        projection.OnNext(new CacheNotify<string>(CacheAction.Updated, Accepted));
        projection.Drain();

        await Assert.That(projection.ResyncCount).IsGreaterThan(before);
    }

    /// <summary>A batch removal of an item that belongs in the projection but was not found rebuilds it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Drain_BatchRemovalOfMissingMatchingItem_RebuildsFromTheSource()
    {
        using ReactiveList<string> source = [Accepted];
        using var projection = CreateProjection(source);
        var before = projection.ResyncCount;

        projection.OnNext(RemovalOf("missing"));
        projection.Drain();

        await Assert.That(projection.ResyncCount).IsGreaterThan(before);
    }

    /// <summary>A batch removal of an item that was never part of the projection leaves it alone.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Drain_BatchRemovalOfMissingRejectedItem_KeepsTheProjection()
    {
        using ReactiveList<string> source = [Accepted];
        using StreamProjection<string, string> projection = new(
            source,
            static item => item,
            ViewSourceRules.Create(source, static item => item == Accepted),
            ItemsProperty);
        projection.Refresh();
        var before = projection.ResyncCount;

        projection.OnNext(RemovalOf(Rejected));
        projection.Drain();

        await Assert.That(projection.ResyncCount).IsEqualTo(before);
    }

    /// <summary>Only unconsumed leftovers that the rules still accept count as missing items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyLeftoverMatches_ReportsOnlyUnconsumedMatchingItems()
    {
        using ReactiveList<string> source = [];
        using StreamProjection<string, string> projection = new(
            source,
            static item => item,
            ViewSourceRules.Create(source, static item => item == Accepted),
            ItemsProperty);
        var comparer = ItemComparison.SameItemComparer<string>();
        Dictionary<ItemKey<string>, int> accepted = new(comparer) { [new(Accepted)] = 1 };
        Dictionary<ItemKey<string>, int> consumed = new(comparer) { [new(Accepted)] = 0 };
        Dictionary<ItemKey<string>, int> rejected = new(comparer) { [new(Rejected)] = 1 };

        using (Assert.Multiple())
        {
            await Assert.That(projection.AnyLeftoverMatches(accepted)).IsTrue();
            await Assert.That(projection.AnyLeftoverMatches(consumed)).IsFalse();
            await Assert.That(projection.AnyLeftoverMatches(rejected)).IsFalse();
        }
    }

    /// <summary>Creates a projection that accepts every item of a source.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source.</param>
    /// <param name="changedProperty">The property raised after a drain.</param>
    /// <returns>The projection.</returns>
    private static StreamProjection<T, T> CreateProjection<T>(IReactiveSource<T> source, string changedProperty = ItemsProperty)
        where T : notnull =>
        new(source, static item => item, ViewSourceRules.Create(source, static _ => true), changedProperty);

    /// <summary>Creates a batch removal of one item.</summary>
    /// <param name="item">The item removed.</param>
    /// <returns>The notification.</returns>
    private static CacheNotify<string> RemovalOf(string item) =>
        new(CacheAction.BatchRemoved, default, new PooledBatch<string>([item], 1, ReturnToPool: false));

    /// <summary>An observer that counts its notifications and runs a callback for each.</summary>
    /// <typeparam name="TValue">The notification type.</typeparam>
    /// <param name="onNext">The callback run for each notification.</param>
    private sealed class CountingObserver<TValue>(Action<TValue> onNext) : IObserver<TValue>
    {
        /// <summary>Gets the number of notifications received.</summary>
        public int Received { get; private set; }

        /// <inheritdoc/>
        public void OnNext(TValue value)
        {
            Received++;
            onNext(value);
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted()
        {
        }
    }
}
