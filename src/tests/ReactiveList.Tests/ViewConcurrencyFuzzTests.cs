// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Security.Cryptography;

namespace ReactiveList.Tests;

/// <summary>Concurrency tests for view disposal, handler registration and retained pooled notification batches.</summary>
public class ViewConcurrencyFuzzTests
{
    /// <summary>A filtered <see cref="ReactiveView{T}"/> over a reactive list.</summary>
    private const string ReactiveKind = "reactive";

    /// <summary>A <see cref="FilteredReactiveView{T}"/> over a reactive list.</summary>
    private const string FilteredKind = "filtered";

    /// <summary>A <see cref="DynamicFilteredReactiveView{T}"/> over a reactive list.</summary>
    private const string DynamicFilteredKind = "dynamicFiltered";

    /// <summary>A <see cref="SortedReactiveView{T}"/> over a reactive list.</summary>
    private const string SortedKind = "sorted";

    /// <summary>A <see cref="GroupedReactiveView{T, TKey}"/> over a reactive list.</summary>
    private const string GroupedKind = "grouped";

    /// <summary>A <see cref="DynamicReactiveView{T}"/> over a reactive list.</summary>
    private const string DynamicKind = "dynamic";

    /// <summary>A <see cref="ReactiveView{T}"/> over a quaternary list.</summary>
    private const string ReactiveQuaternaryKind = "reactiveQuaternary";

    /// <summary>A <see cref="DynamicReactiveView{T}"/> over a quaternary list.</summary>
    private const string DynamicQuaternaryKind = "dynamicQuaternary";

    /// <summary>A <see cref="DynamicSecondaryIndexReactiveView{T, TKey}"/> over a quaternary list.</summary>
    private const string SecondaryKind = "secondary";

    /// <summary>The number of storm rounds per kind.</summary>
    private const int Rounds = 10;

    /// <summary>The number of mutations a storm applies.</summary>
    private const int StormMutations = 300;

    /// <summary>The number of mutations applied after disposal.</summary>
    private const int AfterDisposalMutations = 20;

    /// <summary>The number of threads that add and remove handlers.</summary>
    private const int HandlerThreads = 3;

    /// <summary>The number of add and remove cycles per handler thread.</summary>
    private const int HandlerCycles = 200;

    /// <summary>The coalescing window of asynchronous rounds, in milliseconds.</summary>
    private const int ThrottleMilliseconds = 1;

    /// <summary>The delay of the marker scheduled to prove earlier scheduled work has run, in milliseconds.</summary>
    private const int MarkerMilliseconds = 20;

    /// <summary>The timeout for waiting on background delivery, in milliseconds.</summary>
    private const int WaitMilliseconds = 10_000;

    /// <summary>The smallest pooled array length the shared pool recycles.</summary>
    private const int PoolBucketLength = 16;

    /// <summary>The number of items the pooled batch claims.</summary>
    private const int PooledBatchCount = 2;

    /// <summary>The hour long window that keeps a view from draining on its own.</summary>
    private static readonly TimeSpan NeverDrains = TimeSpan.FromHours(1);

    /// <summary>Disposing a view while another thread mutates the source stops notifications once in-flight ones finish.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ReactiveKind)]
    [Arguments(FilteredKind)]
    [Arguments(DynamicFilteredKind)]
    [Arguments(SortedKind)]
    [Arguments(GroupedKind)]
    [Arguments(DynamicKind)]
    [Arguments(ReactiveQuaternaryKind)]
    [Arguments(DynamicQuaternaryKind)]
    [Arguments(SecondaryKind)]
    public async Task Dispose_DuringMutationStorm_StopsNotifyingAfterQuiescence(string kind)
    {
        for (var round = 0; round < Rounds; round++)
        {
            var immediate = (round & 1) == 0;
            var scheduler = immediate ? Sequencer.Immediate : ReactiveListScheduler.Default;
            var throttle = immediate ? TimeSpan.Zero : TimeSpan.FromMilliseconds(ThrottleMilliseconds);
            using var harness = ViewHarness.Create(kind, scheduler, throttle);
            var counter = new HandlerCounter();
            harness.Attach(counter);

            var storm = Task.Run(() => harness.Storm(StormMutations));
            await TestWaitHelpers.WaitUntilAsync(() => counter.Invocations > 0 || storm.IsCompleted, WaitMilliseconds, 1);
            harness.View.Dispose();
            await storm;

            await QuiesceAsync(harness, counter, scheduler);
            var settled = counter.Invocations;
            harness.Storm(AfterDisposalMutations);
            await QuiesceAsync(harness, counter, scheduler);
            await Assert.That(counter.Invocations).IsEqualTo(settled);
        }
    }

    /// <summary>Disposing a view twice, including from two threads at once, is harmless and later handlers are never invoked.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ReactiveKind)]
    [Arguments(FilteredKind)]
    [Arguments(DynamicFilteredKind)]
    [Arguments(SortedKind)]
    [Arguments(GroupedKind)]
    [Arguments(DynamicKind)]
    [Arguments(ReactiveQuaternaryKind)]
    [Arguments(DynamicQuaternaryKind)]
    [Arguments(SecondaryKind)]
    public async Task Dispose_CalledTwiceAndConcurrently_IsIdempotent(string kind)
    {
        for (var round = 0; round < Rounds; round++)
        {
            using var harness = ViewHarness.Create(kind, Sequencer.Immediate, TimeSpan.Zero);
            var counter = new HandlerCounter();
            harness.Attach(counter);
            harness.Storm(AfterDisposalMutations);

            var first = Task.Run(harness.View.Dispose);
            var second = Task.Run(harness.View.Dispose);
            await Task.WhenAll(first, second);
            harness.View.Dispose();

            await QuiesceAsync(harness, counter, Sequencer.Immediate);
            var settled = counter.Invocations;
            harness.Storm(AfterDisposalMutations);
            await QuiesceAsync(harness, counter, Sequencer.Immediate);
            await Assert.That(counter.Invocations).IsEqualTo(settled);
        }
    }

    /// <summary>Handlers added and removed from several threads while the source changes never throw, and removed handlers stay silent.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ReactiveKind)]
    [Arguments(FilteredKind)]
    [Arguments(DynamicFilteredKind)]
    [Arguments(SortedKind)]
    [Arguments(GroupedKind)]
    [Arguments(DynamicKind)]
    [Arguments(ReactiveQuaternaryKind)]
    [Arguments(DynamicQuaternaryKind)]
    [Arguments(SecondaryKind)]
    public async Task Handlers_AddedAndRemovedConcurrently_DoNotThrowAndRemovedHandlersStaySilent(string kind)
    {
        var scheduler = ReactiveListScheduler.Default;
        using var harness = ViewHarness.Create(kind, scheduler, TimeSpan.FromMilliseconds(ThrottleMilliseconds));
        var storm = Task.Run(() => harness.Storm(StormMutations));
        var workers = new Task[HandlerThreads];
        for (var i = 0; i < workers.Length; i++)
        {
            workers[i] = Task.Run(() =>
            {
                for (var cycle = 0; cycle < HandlerCycles; cycle++)
                {
                    var counter = new HandlerCounter();
                    harness.Attach(counter);
                    harness.Detach(counter);
                }
            });
        }

        await Task.WhenAll(workers);
        await storm;

        // Work the storm left queued must finish first, or it could legitimately reach the handler while it is attached.
        HandlerCounter removed = new();
        await QuiesceAsync(harness, removed, scheduler);
        harness.Attach(removed);
        harness.Detach(removed);
        HandlerCounter kept = new();
        harness.Attach(kept);
        harness.AddValue(1);
        await QuiesceAsync(harness, kept, scheduler);
        await Assert.That(removed.Invocations).IsEqualTo(0);
    }

    /// <summary>A pooled batch queued in a view that is disposed before it drains goes back to the pool.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueuedPooledBatch_WhenReactiveViewDisposed_ReturnsToPool()
    {
        using var stream = new Signal<CacheNotify<int>>();
        var items = new int[PoolBucketLength];
        var batch = new PooledBatch<int>(items, PooledBatchCount);
        var view = new ReactiveView<int>(stream, [], static _ => true, NeverDrains, ReactiveListScheduler.Default);

        stream.OnNext(new(CacheAction.BatchAdded, default, batch));
        view.Dispose();

        var rented = ArrayPool<int>.Shared.Rent(PoolBucketLength);
        var wasReturned = ReferenceEquals(rented, items);
        ArrayPool<int>.Shared.Return(rented);
        await Assert.That(wasReturned).IsTrue();
    }

    /// <summary>A pooled batch retained by a view change buffer that is disposed with work queued goes back to the pool.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueuedPooledBatch_WhenViewChangeBufferDisposed_ReturnsToPool()
    {
        using var source = new ReactiveList<int>();
        var buffer = new ViewChangeBuffer<int>(source);
        var items = new int[PoolBucketLength];
        var batch = new PooledBatch<int>(items, PooledBatchCount);

        _ = buffer.Capture(new(CacheAction.BatchAdded, default, batch), source.Version + 1);
        buffer.Dispose();

        var rented = ArrayPool<int>.Shared.Rent(PoolBucketLength);
        var wasReturned = ReferenceEquals(rented, items);
        ArrayPool<int>.Shared.Return(rented);
        await Assert.That(wasReturned).IsTrue();
    }

    /// <summary>Waits until everything the source and scheduler had pending has been delivered and no handler is running.</summary>
    /// <param name="harness">The harness whose source is flushed.</param>
    /// <param name="counter">The handler counter whose in-flight count must reach zero.</param>
    /// <param name="scheduler">The scheduler the view dispatches on.</param>
    /// <returns>A task that completes when the system is quiet.</returns>
    private static async Task QuiesceAsync(ViewHarness harness, HandlerCounter counter, ISequencer scheduler)
    {
        var seen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var probe = harness.Stream.Subscribe(new SentinelObserver(seen));
        harness.AddValue(ViewFuzzSupport.Sentinel);
        await TestWaitHelpers.WaitUntilAsync(() => seen.Task.IsCompleted, WaitMilliseconds, 1);

        // Earlier scheduled view work was due sooner than this marker, so it has run once the marker has.
        var marker = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var scheduled = ReactiveListScheduler.Schedule(scheduler, TimeSpan.FromMilliseconds(MarkerMilliseconds), () => marker.TrySetResult(true));
        await TestWaitHelpers.WaitUntilAsync(() => marker.Task.IsCompleted && counter.InFlight == 0, WaitMilliseconds, 1);
    }

    /// <summary>Counts handler invocations and how many are running.</summary>
    private sealed class HandlerCounter
    {
        /// <summary>The number of invocations.</summary>
        private int _invocations;

        /// <summary>The number of handlers running now.</summary>
        private int _inFlight;

        /// <summary>Gets the number of invocations.</summary>
        internal int Invocations => Volatile.Read(ref _invocations);

        /// <summary>Gets the number of handlers running now.</summary>
        internal int InFlight => Volatile.Read(ref _inFlight);

        /// <summary>Records a property change.</summary>
        /// <param name="sender">The sender.</param>
        /// <param name="args">The arguments.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void OnPropertyChanged(object? sender, PropertyChangedEventArgs args) => Record();

        /// <summary>Records a collection change.</summary>
        /// <param name="sender">The sender.</param>
        /// <param name="args">The arguments.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args) => Record();

        /// <summary>Counts one invocation.</summary>
        private void Record()
        {
            _ = Interlocked.Increment(ref _inFlight);
            _ = Interlocked.Increment(ref _invocations);
            _ = Interlocked.Decrement(ref _inFlight);
        }
    }

    /// <summary>Completes when the sentinel item arrives on a source stream.</summary>
    /// <param name="seen">The completion source set when the sentinel arrives.</param>
    private sealed class SentinelObserver(TaskCompletionSource<bool> seen) : IObserver<CacheNotify<int>>
    {
        /// <inheritdoc/>
        public void OnCompleted()
        {
        }

        /// <inheritdoc/>
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        public void OnNext(CacheNotify<int> value)
        {
            if (value.Item == ViewFuzzSupport.Sentinel)
            {
                _ = seen.TrySetResult(true);
            }
        }
    }

    /// <summary>Owns a source and a view over it and exposes the operations the tests need.</summary>
    private sealed class ViewHarness : IDisposable
    {
        /// <summary>The upper bound of generated operation numbers.</summary>
        private const int MaxNumber = 30;

        /// <summary>The upper bound of generated item values.</summary>
        private const int MaxValue = 12;

        /// <summary>The longest item array a generated operation carries.</summary>
        private const int MaxItems = 6;

        /// <summary>The number of distinct operation kinds.</summary>
        private const int OperationKinds = 15;

        /// <summary>The number of groups or index buckets items fall into.</summary>
        private const int Buckets = 3;

        /// <summary>The disposables released with the harness, last in first out.</summary>
        private readonly List<IDisposable> _owned;

        /// <summary>Applies one mutation to the source.</summary>
        private readonly Action<ViewFuzzOp> _mutate;

        /// <summary>Adds one value to the source.</summary>
        private readonly Action<int> _add;

        /// <summary>Initializes a new instance of the <see cref="ViewHarness"/> class.</summary>
        /// <param name="owned">The disposables released with the harness.</param>
        /// <param name="view">The view under test.</param>
        /// <param name="stream">The source notification stream.</param>
        /// <param name="mutate">Applies one mutation to the source.</param>
        /// <param name="add">Adds one value to the source.</param>
        private ViewHarness(
            List<IDisposable> owned,
            IDisposable view,
            IObservable<CacheNotify<int>> stream,
            Action<ViewFuzzOp> mutate,
            Action<int> add)
        {
            _owned = owned;
            View = view;
            Stream = stream;
            _mutate = mutate;
            _add = add;
        }

        /// <summary>Gets the view under test.</summary>
        internal IDisposable View { get; }

        /// <summary>Gets the source notification stream.</summary>
        internal IObservable<CacheNotify<int>> Stream { get; }

        /// <inheritdoc/>
        public void Dispose()
        {
            for (var i = _owned.Count - 1; i >= 0; i--)
            {
                _owned[i].Dispose();
            }
        }

        /// <summary>Creates a harness for a view kind.</summary>
        /// <param name="kind">The view kind.</param>
        /// <param name="scheduler">The scheduler the view dispatches on.</param>
        /// <param name="throttle">The coalescing window.</param>
        /// <returns>The harness.</returns>
        internal static ViewHarness Create(string kind, ISequencer scheduler, TimeSpan throttle) =>
            kind switch
            {
                ReactiveQuaternaryKind or DynamicQuaternaryKind or SecondaryKind => CreateQuaternary(kind, scheduler, throttle),
                _ => CreateReactive(kind, scheduler, throttle),
            };

        /// <summary>Attaches a counter to every notification event the view exposes.</summary>
        /// <param name="counter">The counter.</param>
        internal void Attach(HandlerCounter counter)
        {
            ((INotifyPropertyChanged)View).PropertyChanged += counter.OnPropertyChanged;
            if (View is INotifyCollectionChanged collection)
            {
                collection.CollectionChanged += counter.OnCollectionChanged;
            }
        }

        /// <summary>Detaches a counter from every notification event the view exposes.</summary>
        /// <param name="counter">The counter.</param>
        internal void Detach(HandlerCounter counter)
        {
            ((INotifyPropertyChanged)View).PropertyChanged -= counter.OnPropertyChanged;
            if (View is INotifyCollectionChanged collection)
            {
                collection.CollectionChanged -= counter.OnCollectionChanged;
            }
        }

        /// <summary>Adds a value to the source.</summary>
        /// <param name="value">The value.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void AddValue(int value) => _add(value);

        /// <summary>Applies random mutations to the source.</summary>
        /// <param name="count">The number of mutations.</param>
        internal void Storm(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var items = new int[RandomNumberGenerator.GetInt32(MaxItems)];
                for (var item = 0; item < items.Length; item++)
                {
                    items[item] = RandomNumberGenerator.GetInt32(MaxValue);
                }

                _mutate(new(
                    (ViewFuzzKind)RandomNumberGenerator.GetInt32(OperationKinds),
                    RandomNumberGenerator.GetInt32(MaxNumber),
                    RandomNumberGenerator.GetInt32(MaxNumber),
                    items));
            }
        }

        /// <summary>Creates a harness over a reactive list.</summary>
        /// <param name="kind">The view kind.</param>
        /// <param name="scheduler">The scheduler the view dispatches on.</param>
        /// <param name="throttle">The coalescing window.</param>
        /// <returns>The harness.</returns>
        private static ViewHarness CreateReactive(string kind, ISequencer scheduler, TimeSpan throttle)
        {
            var list = new ReactiveList<int>();
            List<IDisposable> owned = [list];
            IDisposable view;
            switch (kind)
            {
                case FilteredKind:
                {
                    view = new FilteredReactiveView<int>(list, ViewFuzzSupport.Passes, scheduler, throttle);
                    break;
                }

                case DynamicFilteredKind:
                {
                    var filters = new BehaviorSignal<Func<int, bool>>(ViewFuzzSupport.Passes);
                    owned.Add(filters);
                    view = new DynamicFilteredReactiveView<int>(list, filters, scheduler, throttle);
                    break;
                }

                case SortedKind:
                {
                    view = new SortedReactiveView<int>(list, Comparer<int>.Default, scheduler, throttle);
                    break;
                }

                case GroupedKind:
                {
                    view = new GroupedReactiveView<int, int>(list, static item => item % Buckets, scheduler, throttle);
                    break;
                }

                case DynamicKind:
                {
                    var filters = new BehaviorSignal<Func<int, bool>>(ViewFuzzSupport.Passes);
                    owned.Add(filters);
                    view = new DynamicReactiveView<int>(list, filters, throttle, scheduler);
                    break;
                }

                default:
                {
                    view = new ReactiveView<int>(list, ViewFuzzSupport.Passes, throttle, scheduler);
                    break;
                }
            }

            owned.Add(view);
            return new(owned, view, list.Stream, op => ViewFuzzSupport.Apply(list, op), list.Add);
        }

        /// <summary>Creates a harness over a quaternary list.</summary>
        /// <param name="kind">The view kind.</param>
        /// <param name="scheduler">The scheduler the view dispatches on.</param>
        /// <param name="throttle">The coalescing window.</param>
        /// <returns>The harness.</returns>
        private static ViewHarness CreateQuaternary(string kind, ISequencer scheduler, TimeSpan throttle)
        {
            var list = new QuaternaryList<int>();
            list.AddIndex("bucket", static item => item % Buckets);
            List<IDisposable> owned = [list];
            IDisposable view;
            switch (kind)
            {
                case DynamicQuaternaryKind:
                {
                    var filters = new BehaviorSignal<Func<int, bool>>(ViewFuzzSupport.Passes);
                    owned.Add(filters);
                    view = new DynamicReactiveView<int>(list, filters, throttle, scheduler);
                    break;
                }

                case SecondaryKind:
                {
                    var keys = new BehaviorSignal<int[]>([1]);
                    owned.Add(keys);
                    view = new DynamicSecondaryIndexReactiveView<int, int>(list, "bucket", keys, scheduler, throttle);
                    break;
                }

                default:
                {
                    view = new ReactiveView<int>(list, ViewFuzzSupport.Passes, throttle, scheduler);
                    break;
                }
            }

            owned.Add(view);
            return new(owned, view, list.Stream, op => ViewFuzzSupport.Apply(list, op), list.Add);
        }
    }
}
