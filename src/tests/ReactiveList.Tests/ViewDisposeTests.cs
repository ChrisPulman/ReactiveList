// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>
/// Proves a view hands back the pooled batches it still holds when it is disposed, and that a view stops changing once
/// disposal has returned even when a drain is running on another thread.
/// </summary>
public sealed class ViewDisposeTests
{
    /// <summary>The item whose filtering blocks until it is released.</summary>
    private const string BlockingItem = "blocking";

    /// <summary>The number of items in each pooled batch.</summary>
    private const int BatchLength = 8;

    /// <summary>The length of an array the shared pool accepts and clears when it is returned.</summary>
    private const int PooledLength = 16;

    /// <summary>The longest a blocked filter waits to be released, in seconds.</summary>
    private const int DrainWaitSeconds = 10;

    /// <summary>The number of dispose-versus-delivery races run per view kind.</summary>
    private const int RaceRounds = 200;

    /// <summary>The number of batches the producer sends in each race.</summary>
    private const int RaceBatches = 20;

    /// <summary>A batch of items added in one operation.</summary>
    private static readonly int[] BatchOfThree = [1, 2, 3];

    /// <summary>A coalescing window long enough that a queued notification is never applied during a test.</summary>
    private static readonly TimeSpan NeverDrains = TimeSpan.FromHours(1);

    /// <summary>The view kinds whose disposal is checked.</summary>
    public enum EngineKind
    {
        /// <summary>A filtered view engine.</summary>
        Filtered = 0,

        /// <summary>A sorted view engine.</summary>
        Sorted = 1,

        /// <summary>A grouped view engine.</summary>
        Grouped = 2,

        /// <summary>A view over a source.</summary>
        SourceView = 3,

        /// <summary>A dynamic view over a source.</summary>
        DynamicView = 4,

        /// <summary>A view over a bare notification stream.</summary>
        StreamView = 5,
    }

    /// <summary>Verifies every pooled batch a view still holds is returned when the view is disposed.</summary>
    /// <param name="kind">The view kind.</param>
    /// <param name="action">The batch action that is queued.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EngineKind.Filtered, CacheAction.BatchAdded)]
    [Arguments(EngineKind.Filtered, CacheAction.BatchRemoved)]
    [Arguments(EngineKind.Filtered, CacheAction.Cleared)]
    [Arguments(EngineKind.Sorted, CacheAction.BatchAdded)]
    [Arguments(EngineKind.Sorted, CacheAction.BatchRemoved)]
    [Arguments(EngineKind.Grouped, CacheAction.BatchAdded)]
    [Arguments(EngineKind.Grouped, CacheAction.BatchRemoved)]
    [Arguments(EngineKind.SourceView, CacheAction.BatchAdded)]
    [Arguments(EngineKind.SourceView, CacheAction.BatchRemoved)]
    [Arguments(EngineKind.DynamicView, CacheAction.BatchAdded)]
    [Arguments(EngineKind.DynamicView, CacheAction.BatchRemoved)]
    [Arguments(EngineKind.StreamView, CacheAction.BatchAdded)]
    [Arguments(EngineKind.StreamView, CacheAction.BatchOperation)]
    public async Task Dispose_ReturnsQueuedPooledBatches(EngineKind kind, CacheAction action)
    {
        using var source = new FakeSource();
        using var filters = new BehaviorSignal<Func<string, bool>>(static _ => true);
        var view = Create(kind, source, filters, NeverDrains);

        var rented = ArrayPool<string>.Shared.Rent(BatchLength);
        for (var i = 0; i < BatchLength; i++)
        {
            rented[i] = $"item{i}";
        }

        var batch = new PooledBatch<string>(rented, BatchLength);
        source.Emit(new(action, default, batch));
        await Assert.That(rented[0]).IsNotNull();

        view.Dispose();

        await Assert.That(rented[0]).IsNull();
    }

    /// <summary>Verifies a filtered engine makes no change after disposal returns, even when a drain was running on another thread.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilteredEngineDispose_WaitsForARunningDrain()
    {
        using var source = new FakeSource();
        using var inFilter = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var engine = new FilteredViewEngine<string>(
            source,
            item =>
            {
                if (item == BlockingItem)
                {
                    inFilter.Set();
                    _ = release.Wait(TimeSpan.FromSeconds(DrainWaitSeconds));
                }

                return true;
            });
        engine.Start(TimeSpan.Zero, Sequencer.Immediate);
        var changes = 0;
        engine.Filtered.CollectionChanged += (_, _) => Interlocked.Increment(ref changes);

        var emitter = Task.Run(() => source.AddItem(BlockingItem));
        await TestWaitHelpers.WaitUntilAsync(() => inFilter.IsSet);

        // Disposal must return while the drain is still blocked in the filter, and must stop that drain from changing the view.
        await Task.Run(engine.Dispose).WaitAsync(TimeSpan.FromSeconds(DrainWaitSeconds));
        var atDispose = Volatile.Read(ref changes);
        var countAtDispose = engine.Filtered.Count;

        release.Set();
        await emitter;
        await Assert.That(Volatile.Read(ref changes)).IsEqualTo(atDispose);
        await Assert.That(engine.Filtered.Count).IsEqualTo(countAtDispose);
    }

    /// <summary>Verifies a view over a source makes no change after disposal returns, even when a drain was running on another thread.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SourceViewDispose_WaitsForARunningDrain()
    {
        using var source = new FakeSource();
        using var inFilter = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var throttle = TimeSpan.Zero;
        var view = new ReactiveView<string>(
            source,
            item =>
            {
                if (item == BlockingItem)
                {
                    inFilter.Set();
                    _ = release.Wait(TimeSpan.FromSeconds(DrainWaitSeconds));
                }

                return true;
            },
            throttle,
            Sequencer.Immediate);
        var changes = 0;
        ((INotifyCollectionChanged)view.Items).CollectionChanged += (_, _) => Interlocked.Increment(ref changes);

        var emitter = Task.Run(() => source.AddItem(BlockingItem));
        await TestWaitHelpers.WaitUntilAsync(() => inFilter.IsSet);

        // Disposal must return while the drain is still blocked in the filter, and must stop that drain from changing the view.
        await Task.Run(view.Dispose).WaitAsync(TimeSpan.FromSeconds(DrainWaitSeconds));
        var atDispose = Volatile.Read(ref changes);
        var countAtDispose = view.Items.Count;

        release.Set();
        await emitter;
        await Assert.That(Volatile.Read(ref changes)).IsEqualTo(atDispose);
        await Assert.That(view.Items.Count).IsEqualTo(countAtDispose);
    }

    /// <summary>Verifies disposing from inside a change handler returns and stops the rest of the batch from raising.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EngineKind.Filtered)]
    [Arguments(EngineKind.Sorted)]
    [Arguments(EngineKind.SourceView)]
    public async Task Dispose_FromInsideAHandler_StopsTheRestOfTheBatch(EngineKind kind)
    {
        using var list = new ReactiveList<int>();
        var events = 0;
        IDisposable? view = null;
        NotifyCollectionChangedEventHandler onChanged = (_, _) =>
        {
            if (Interlocked.Increment(ref events) == 1)
            {
                view!.Dispose();
            }
        };

        switch (kind)
        {
            case EngineKind.Filtered:
            {
                var filtered = new FilteredReactiveView<int>(list, static _ => true, Sequencer.Immediate, TimeSpan.Zero);
                ((INotifyCollectionChanged)filtered.Items).CollectionChanged += onChanged;
                view = filtered;
                break;
            }

            case EngineKind.Sorted:
            {
                var sorted = new SortedReactiveView<int>(list, Comparer<int>.Default, Sequencer.Immediate, TimeSpan.Zero);
                ((INotifyCollectionChanged)sorted.Items).CollectionChanged += onChanged;
                view = sorted;
                break;
            }

            default:
            {
                var sourceView = new ReactiveView<int>(list, static _ => true, TimeSpan.Zero, Sequencer.Immediate);
                ((INotifyCollectionChanged)sourceView.Items).CollectionChanged += onChanged;
                view = sourceView;
                break;
            }
        }

        await Task.Run(() => list.AddRange(BatchOfThree)).WaitAsync(TimeSpan.FromSeconds(DrainWaitSeconds));
        list.Add(BatchLength);

        await Assert.That(Volatile.Read(ref events)).IsEqualTo(1);
    }

    /// <summary>Verifies no pooled batch is left unreturned when disposal races with notifications being delivered.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EngineKind.Filtered)]
    [Arguments(EngineKind.Grouped)]
    [Arguments(EngineKind.SourceView)]
    [Arguments(EngineKind.StreamView)]
    public async Task Dispose_RacingDelivery_ReturnsEveryBatch(EngineKind kind)
    {
        for (var round = 0; round < RaceRounds; round++)
        {
            using var source = new FakeSource();
            using var filters = new BehaviorSignal<Func<string, bool>>(static _ => true);
            var view = Create(kind, source, filters, (round & 1) == 0 ? NeverDrains : TimeSpan.Zero);
            var rented = new string[]?[RaceBatches];
            using var start = new ManualResetEventSlim();

            var producer = Task.Run(() =>
            {
                start.Wait();
                for (var i = 0; i < RaceBatches; i++)
                {
                    // A fresh array of a pooled size, so a returned and re-rented array cannot be mistaken for an unreturned one.
                    var array = new string[PooledLength];
                    for (var j = 0; j < BatchLength; j++)
                    {
                        array[j] = $"race{j}";
                    }

                    rented[i] = array;
                    source.Emit(new(CacheAction.BatchAdded, default, new PooledBatch<string>(array, BatchLength)));
                }
            });
            var disposer = Task.Run(() =>
            {
                start.Wait();
                source.MarkDisposing();
                view.Dispose();
            });

            start.Set();
            await Task.WhenAll(producer, disposer);

            // Delivery after disposal is dropped by the unsubscribed view, so the producer's own batches are the ones
            // checked: each was either applied and returned, or never delivered. Delivered ones must all be returned.
            await Assert.That(source.DeliveredAndUnreturned(rented)).IsEqualTo(0);
        }
    }

    /// <summary>Creates a view of a kind over a source.</summary>
    /// <param name="kind">The view kind.</param>
    /// <param name="source">The source.</param>
    /// <param name="filters">The filter signal for dynamic views.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The view.</returns>
    private static IDisposable Create(EngineKind kind, FakeSource source, BehaviorSignal<Func<string, bool>> filters, TimeSpan throttle)
    {
        switch (kind)
        {
            case EngineKind.Filtered:
            {
                var engine = new FilteredViewEngine<string>(source, static _ => true);
                engine.Start(throttle, Sequencer.Immediate);
                return engine;
            }

            case EngineKind.Sorted:
            {
                var engine = new SortedViewEngine<string>(source, Comparer<string>.Default);
                engine.Start(throttle, Sequencer.Immediate);
                return engine;
            }

            case EngineKind.Grouped:
            {
                var engine = new GroupedViewEngine<string, int>(source, static item => item.Length);
                engine.Start(throttle, Sequencer.Immediate);
                return engine;
            }

            case EngineKind.SourceView:
            {
                return new ReactiveView<string>(source, static _ => true, throttle, Sequencer.Immediate);
            }

            case EngineKind.DynamicView:
            {
                return new DynamicReactiveView<string>(source, filters, throttle, Sequencer.Immediate);
            }

            default:
            {
                return new ReactiveView<string>(source.Stream, [], static _ => true, throttle, Sequencer.Immediate);
            }
        }
    }

    /// <summary>A source that sends the notifications a test gives it.</summary>
    private sealed class FakeSource : IReactiveSource<string>
    {
        /// <summary>The source items.</summary>
        private readonly List<string> _items = [];

        /// <summary>The notification stream.</summary>
        private readonly Signal<CacheNotify<string>> _stream = new();

        /// <summary>The arrays carried by notifications that reached a subscriber.</summary>
        private readonly HashSet<string[]> _delivered = [];

        /// <summary>Non-zero once the test started disposing the view.</summary>
        private int _disposing;

        /// <summary>The number of notifications sent.</summary>
        private long _version;

        /// <summary>Non-zero once disposed.</summary>
        private int _disposed;

        /// <inheritdoc/>
        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
            }

            remove
            {
            }
        }

        /// <inheritdoc/>
        public int Count
        {
            get
            {
                lock (_items)
                {
                    return _items.Count;
                }
            }
        }

        /// <inheritdoc/>
        public bool IsReadOnly => false;

        /// <inheritdoc/>
        public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        /// <inheritdoc/>
        public long Version => Interlocked.Read(ref _version);

        /// <inheritdoc/>
        public IObservable<CacheNotify<string>> Stream => new Tap(_stream, _delivered, IsDisposing);

        /// <summary>Notes that the test is about to dispose the view.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void MarkDisposing() => Volatile.Write(ref _disposing, 1);

        /// <summary>Adds an item and announces it.</summary>
        /// <param name="item">The item.</param>
        public void AddItem(string item)
        {
            lock (_items)
            {
                _items.Add(item);
            }

            Emit(new(CacheAction.Added, item));
        }

        /// <summary>Announces a notification under a new version.</summary>
        /// <param name="notification">The notification.</param>
        public void Emit(CacheNotify<string> notification)
        {
            _ = Interlocked.Increment(ref _version);
            _stream.OnNext(notification);
        }

        /// <summary>Counts the arrays that reached a subscriber and still hold their items.</summary>
        /// <param name="arrays">The arrays rented by the producer, some of which may be unset.</param>
        /// <returns>The number of arrays that were delivered to a subscriber and not returned.</returns>
        public int DeliveredAndUnreturned(string[]?[] arrays)
        {
            var count = 0;
            for (var i = 0; i < arrays.Length; i++)
            {
                if (arrays[i] is { } array && array[0] is not null && WasDelivered(array))
                {
                    count++;
                }
            }

            return count;
        }

        /// <inheritdoc/>
        public string[] ToArray()
        {
            lock (_items)
            {
                return [.. _items];
            }
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)ToArray()).GetEnumerator();

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _stream.Dispose();
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>Checks whether a subscriber was handed an array.</summary>
        /// <param name="array">The array.</param>
        /// <returns><see langword="true"/> when a subscriber received it.</returns>
        private bool WasDelivered(string[] array)
        {
            lock (_delivered)
            {
                return _delivered.Contains(array);
            }
        }

        /// <summary>Checks whether the test has started disposing the view.</summary>
        /// <returns><see langword="true"/> once disposal has started.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsDisposing() => Volatile.Read(ref _disposing) != 0;

        /// <summary>Records the arrays whose delivery finished before disposal started.</summary>
        /// <param name="stream">The notification stream.</param>
        /// <param name="delivered">Receives the arrays that were handed over completely.</param>
        /// <param name="disposing">Reports whether disposal has started.</param>
        private sealed class Tap(IObservable<CacheNotify<string>> stream, HashSet<string[]> delivered, Func<bool> disposing) : IObservable<CacheNotify<string>>
        {
            /// <inheritdoc/>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public IDisposable Subscribe(IObserver<CacheNotify<string>> observer) => stream.Subscribe(new Relay(observer, delivered, disposing));
        }

        /// <summary>Passes a notification on and notes its array when the hand over finished before disposal started.</summary>
        /// <param name="inner">The subscriber.</param>
        /// <param name="delivered">Receives the arrays that were handed over completely.</param>
        /// <param name="disposing">Reports whether disposal has started.</param>
        private sealed class Relay(IObserver<CacheNotify<string>> inner, HashSet<string[]> delivered, Func<bool> disposing) : IObserver<CacheNotify<string>>
        {
            /// <inheritdoc/>
            public void OnNext(CacheNotify<string> value)
            {
                inner.OnNext(value);

                // Read after the hand over: a flag that is still clear means disposal had not started when it finished.
                if (value.Batch is { } batch && !disposing())
                {
                    lock (delivered)
                    {
                        _ = delivered.Add(batch.Items);
                    }
                }
            }

            /// <inheritdoc/>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void OnError(Exception error) => inner.OnError(error);

            /// <inheritdoc/>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void OnCompleted() => inner.OnCompleted();
        }
    }
}
