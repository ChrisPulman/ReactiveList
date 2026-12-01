// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Tests when and in what order <see cref="ReactiveList{T}"/> delivers notifications to its observers.</summary>
public class ReactiveListDeliveryTests
{
    /// <summary>The message of the exception thrown by the failing handlers.</summary>
    private const string HandlerFailure = "handler failed";

    /// <summary>An item value used by single-step mutations.</summary>
    private const int Probe = 10;

    /// <summary>The number of stream notifications that announce a rewrite: a clear and the new contents.</summary>
    private const int RewriteNotifications = 2;

    /// <summary>The base of the values added in ranges.</summary>
    private const int Batch = 20;

    /// <summary>The base of the values that replace the whole list.</summary>
    private const int Replacement = 30;

    /// <summary>The total number of items added by all writers.</summary>
    private const int TotalItems = WriterCount * ItemsPerWriter;

    /// <summary>The number of writer threads in the ordering test.</summary>
    private const int WriterCount = 4;

    /// <summary>The number of items added by each writer.</summary>
    private const int ItemsPerWriter = 250;

    /// <summary>The number of lists the handover test creates.</summary>
    private const int HandoverRounds = 200;

    /// <summary>The number of items each writer adds in the handover test.</summary>
    private const int HandoverItemsPerWriter = 50;

    /// <summary>The first item of the reentrancy tests.</summary>
    private const int First = 1;

    /// <summary>The item added from inside a handler.</summary>
    private const int Nested = 2;

    /// <summary>A list that has observers on every notification surface sees them all before each mutation returns.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SingleThread_DeliversEveryNotificationBeforeTheCallReturns()
    {
        using var list = new ReactiveList<int>([First, Nested, Nested + 1]);
        using var recorder = new Recorder(list);

        foreach (var (name, mutate) in CreateSteps())
        {
            var before = recorder.Snapshot();
            mutate(list);
            var after = recorder.Snapshot();

            await Assert.That(after.Stream).IsGreaterThan(before.Stream).Because(name);
            await Assert.That(after.Collection).IsGreaterThan(before.Collection).Because(name);
            await Assert.That(after.Property).IsGreaterThan(before.Property).Because(name);
            await Assert.That(after.Current).IsGreaterThan(before.Current).Because(name);
            await Assert.That(after.Changed).IsGreaterThan(before.Changed).Because(name);
        }
    }

    /// <summary>Added and Removed observables fire for the matching mutations before the call returns.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SingleThread_AddedAndRemovedObservablesFireSynchronously()
    {
        using var list = new ReactiveList<int>();
        using var recorder = new Recorder(list);

        list.Add(First);
        await Assert.That(recorder.Snapshot().Added).IsEqualTo(1);

        _ = list.Remove(First);
        await Assert.That(recorder.Snapshot().Removed).IsEqualTo(1);
    }

    /// <summary>Concurrent writers are announced in the order their mutations were applied.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConcurrentWriters_AreDeliveredInMutationOrder()
    {
        using var list = new ReactiveList<int>();
        var streamed = new List<int>();
        var indexes = new List<int>();
        var propertyChanges = 0;
        using var subscription = list.Stream.Subscribe(notification => streamed.Add(notification.Item));
        list.CollectionChanged += (sender, args) => indexes.Add(args.NewStartingIndex);
        list.PropertyChanged += (sender, args) => propertyChanges++;

        var tasks = new Task[WriterCount];
        for (var writer = 0; writer < tasks.Length; writer++)
        {
            var offset = writer * ItemsPerWriter;
            tasks[writer] = Task.Run(() =>
            {
                for (var i = 0; i < ItemsPerWriter; i++)
                {
                    list.Add(offset + i);
                }
            });
        }

        await Task.WhenAll(tasks);

        await Assert.That(streamed.Count).IsEqualTo(TotalItems);
        await Assert.That(streamed).IsEquivalentTo(list.ToArray(), CollectionOrdering.Matching);
        await Assert.That(indexes).IsEquivalentTo(Enumerable.Range(0, TotalItems), CollectionOrdering.Matching);
        await Assert.That(propertyChanges).IsGreaterThanOrEqualTo(TotalItems);
    }

    /// <summary>Writers that keep handing delivery to each other never leave a committed change undelivered.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConcurrentWriters_HandingOverDelivery_LoseNoNotification()
    {
        for (var round = 0; round < HandoverRounds; round++)
        {
            using var list = new ReactiveList<int>();
            var streamed = 0;
            var lastVersion = 0L;
            var inOrder = true;
            using var subscription = list.VersionedStream.Subscribe(notification =>
            {
                streamed++;
                inOrder &= notification.Version > lastVersion;
                lastVersion = notification.Version;
            });

            var tasks = new Task[WriterCount];
            for (var writer = 0; writer < tasks.Length; writer++)
            {
                tasks[writer] = Task.Run(() =>
                {
                    for (var i = 0; i < HandoverItemsPerWriter; i++)
                    {
                        list.Add(i);
                    }
                });
            }

            await Task.WhenAll(tasks);

            await Assert.That(streamed).IsEqualTo(WriterCount * HandoverItemsPerWriter).Because($"round {round}");
            await Assert.That(inOrder).IsTrue().Because($"round {round}");
        }
    }

    /// <summary>A handler that mutates the list has its nested notifications delivered after the current one, to every observer, in order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReentrantMutation_IsDeliveredAfterTheCurrentNotificationInOrder()
    {
        using var list = new ReactiveList<int>();
        var mutator = new List<int>();
        var bystander = new List<int>();
        var collection = new List<int>();
        var bystanderSawNestedInsideHandler = false;
        var nestedCallReturned = false;
        using var mutatorSubscription = list.Stream.Subscribe(notification =>
        {
            mutator.Add(notification.Item);
            if (notification.Item != First)
            {
                return;
            }

            list.Add(Nested);
            nestedCallReturned = true;
            bystanderSawNestedInsideHandler = bystander.Contains(Nested);
        });
        using var bystanderSubscription = list.Stream.Subscribe(notification => bystander.Add(notification.Item));
        list.CollectionChanged += (sender, args) => collection.Add((int)args.NewItems![0]!);

        list.Add(First);

        await Assert.That(nestedCallReturned).IsTrue();
        await Assert.That(bystanderSawNestedInsideHandler).IsFalse();
        await Assert.That(mutator).IsEquivalentTo([First, Nested], CollectionOrdering.Matching);
        await Assert.That(bystander).IsEquivalentTo([First, Nested], CollectionOrdering.Matching);
        await Assert.That(collection).IsEquivalentTo([First, Nested], CollectionOrdering.Matching);
        await Assert.That(list.ToArray()).IsEquivalentTo([First, Nested], CollectionOrdering.Matching);
    }

    /// <summary>A throwing handler reaches the caller, does not stop the other observers, and leaves delivery working.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ThrowingHandler_ReachesCallerAndDeliveryContinues()
    {
        using var list = new ReactiveList<int>();
        var streamed = new List<int>();
        var propertyChanges = 0;
        var calls = 0;
        using var subscription = list.Stream.Subscribe(notification => streamed.Add(notification.Item));
        list.PropertyChanged += (sender, args) => propertyChanges++;
        list.CollectionChanged += (sender, args) =>
        {
            calls++;
            if (calls == 1)
            {
                throw new InvalidOperationException(HandlerFailure);
            }
        };

        var thrown = Assert.Throws<InvalidOperationException>(() => list.Add(First));
        await Assert.That(thrown.Message).IsEqualTo(HandlerFailure);
        await Assert.That(streamed).IsEquivalentTo([First], CollectionOrdering.Matching);
        await Assert.That(propertyChanges).IsGreaterThan(0);

        list.Add(Nested);
        await Assert.That(streamed).IsEquivalentTo([First, Nested], CollectionOrdering.Matching);
        await Assert.That(calls).IsEqualTo(Nested);
    }

    /// <summary>A handler that throws while a nested change is queued still gets the nested change delivered and the error reaches the original caller.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ThrowingHandler_WithQueuedNestedChange_DeliversNestedAndRethrowsToOuterCaller()
    {
        using var list = new ReactiveList<int>();
        var streamed = new List<int>();
        using var subscription = list.Stream.Subscribe(notification => streamed.Add(notification.Item));
        list.CollectionChanged += (sender, args) =>
        {
            if ((int)args.NewItems![0]! != First)
            {
                return;
            }

            list.Add(Nested);
            throw new InvalidOperationException(HandlerFailure);
        };

        _ = Assert.Throws<InvalidOperationException>(() => list.Add(First));

        await Assert.That(streamed).IsEquivalentTo([First, Nested], CollectionOrdering.Matching);
    }

    /// <summary>After Dispose returns nothing more is delivered, even for changes that were queued behind the current notification.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_FromHandler_DropsQueuedChangesAndCompletesOnce()
    {
        var list = new ReactiveList<int>();
        var streamed = new List<int>();
        var completions = 0;
        var disposedReturned = false;
        var afterDispose = 0;
        using var subscription = list.Stream.Subscribe(
            notification =>
            {
                streamed.Add(notification.Item);
                if (disposedReturned)
                {
                    afterDispose++;
                }
            },
            static _ => { },
            () => completions++);
        list.CollectionChanged += (sender, args) =>
        {
            list.Add(Nested);
            list.Dispose();
            disposedReturned = true;
        };

        list.Add(First);

        await Assert.That(streamed.Count).IsEqualTo(0);
        await Assert.That(afterDispose).IsEqualTo(0);
        await Assert.That(completions).IsEqualTo(1);
        await Assert.That(list.IsDisposed).IsTrue();
    }

    /// <summary>Disposing an idle list completes its observables once and later mutations throw without notifying.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_StopsAllDelivery()
    {
        var list = new ReactiveList<int>();
        using var recorder = new Recorder(list);
        list.Add(First);
        var before = recorder.Snapshot();

        list.Dispose();
        list.Dispose();

        _ = Assert.Throws<ObjectDisposedException>(() => list.Add(Nested));
        var after = recorder.Snapshot();
        await Assert.That(after.Stream).IsEqualTo(before.Stream);
        await Assert.That(after.Collection).IsEqualTo(before.Collection);
        await Assert.That(after.Property).IsEqualTo(before.Property);
        await Assert.That(after.Completions).IsEqualTo(1);
    }

    /// <summary>An edit whose changes cancel out announces nothing, while an edit with a net change announces the rewrite as a clear plus the new contents.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Edit_AnnouncesOnlyTheNetChange()
    {
        using var list = new ReactiveList<int>([1, Nested]);
        using var recorder = new Recorder(list);
        var start = recorder.Snapshot();

        list.Edit(static editor =>
        {
            editor.Add(Probe);
            _ = editor.Remove(Probe);
        });
        var afterNetZero = recorder.Snapshot();
        await Assert.That(afterNetZero.Stream).IsEqualTo(start.Stream);
        await Assert.That(afterNetZero.Collection).IsEqualTo(start.Collection);

        list.Edit(static editor => editor.Add(Nested + 1));
        var afterNetChange = recorder.Snapshot();
        await Assert.That(afterNetChange.Stream).IsEqualTo(start.Stream + RewriteNotifications);
        await Assert.That(afterNetChange.Collection).IsEqualTo(start.Collection + 1);
    }

    /// <summary>Creates one mutation for each way of changing a list.</summary>
    /// <returns>The named mutations, which are valid to run in this order against a three-item list.</returns>
    private static (string Name, Action<ReactiveList<int>> Mutate)[] CreateSteps() =>
    [
        ("Add", static l => l.Add(Probe)),
        ("Insert", static l => l.Insert(0, Probe + 1)),
        ("Remove", static l => _ = l.Remove(Probe)),
        ("RemoveAt", static l => l.RemoveAt(0)),
        ("Move", static l => l.Move(0, 1)),
        ("Update", static l => l.Update(First, Probe + Nested)),
        ("AddRange", static l => l.AddRange([Batch, Batch + 1])),
        ("InsertRange", static l => l.InsertRange(0, [Batch + Nested, Batch + Nested + 1])),
        ("RemoveRange", static l => l.RemoveRange(0, Nested)),
        ("ReplaceAll", static l => l.ReplaceAll([Replacement, Replacement + 1, Replacement + Nested])),
        ("Indexer", static l => l[0] = Replacement + Nested + 1),
        ("RemoveMany", static l => _ = l.RemoveMany(static value => value > Replacement + 1)),
        ("Edit", static l => l.Edit(static editor => editor.Add(Replacement + Batch))),
        ("Clear", static l => l.Clear()),
    ];

    /// <summary>A snapshot of the recorder counters.</summary>
    /// <param name="Stream">The stream notifications.</param>
    /// <param name="Collection">The collection-changed events.</param>
    /// <param name="Property">The property-changed events.</param>
    /// <param name="Current">The current-items snapshots.</param>
    /// <param name="Added">The added batches.</param>
    /// <param name="Removed">The removed batches.</param>
    /// <param name="Changed">The changed batches.</param>
    /// <param name="Completions">The stream completions.</param>
    private readonly record struct Counts(int Stream, int Collection, int Property, int Current, int Added, int Removed, int Changed, int Completions);

    /// <summary>Counts the notifications received on every surface of a list.</summary>
    private sealed class Recorder : IDisposable
    {
        /// <summary>The list being observed.</summary>
        private readonly ReactiveList<int> _list;

        /// <summary>The subscriptions to release.</summary>
        private readonly List<IDisposable> _subscriptions = [];

        /// <summary>The number of stream notifications.</summary>
        private int _stream;

        /// <summary>The number of collection-changed events.</summary>
        private int _collection;

        /// <summary>The number of property-changed events.</summary>
        private int _property;

        /// <summary>The number of current-items snapshots.</summary>
        private int _current;

        /// <summary>The number of added batches.</summary>
        private int _added;

        /// <summary>The number of removed batches.</summary>
        private int _removed;

        /// <summary>The number of changed batches.</summary>
        private int _changed;

        /// <summary>The number of stream completions.</summary>
        private int _completions;

        /// <summary>Initializes a new instance of the <see cref="Recorder"/> class.</summary>
        /// <param name="list">The list to observe.</param>
        public Recorder(ReactiveList<int> list)
        {
            _list = list;
            _subscriptions.Add(list.Stream.Subscribe(
                notification => _ = Interlocked.Increment(ref _stream),
                static _ => { },
                () => Interlocked.Increment(ref _completions)));
            _subscriptions.Add(list.CurrentItems.Subscribe(items => _ = Interlocked.Increment(ref _current)));
            _subscriptions.Add(list.Added.Subscribe(items => _ = Interlocked.Increment(ref _added)));
            _subscriptions.Add(list.Removed.Subscribe(items => _ = Interlocked.Increment(ref _removed)));
            _subscriptions.Add(list.Changed.Subscribe(items => _ = Interlocked.Increment(ref _changed)));
            list.CollectionChanged += OnCollectionChanged;
            list.PropertyChanged += OnPropertyChanged;
        }

        /// <summary>Takes a snapshot of every counter.</summary>
        /// <returns>The counters.</returns>
        public Counts Snapshot() => new(
            Volatile.Read(ref _stream),
            Volatile.Read(ref _collection),
            Volatile.Read(ref _property),
            Volatile.Read(ref _current),
            Volatile.Read(ref _added),
            Volatile.Read(ref _removed),
            Volatile.Read(ref _changed),
            Volatile.Read(ref _completions));

        /// <inheritdoc/>
        public void Dispose()
        {
            _list.CollectionChanged -= OnCollectionChanged;
            _list.PropertyChanged -= OnPropertyChanged;
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }
        }

        /// <summary>Counts a collection-changed event.</summary>
        /// <param name="sender">The list.</param>
        /// <param name="args">The event arguments.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args) => Interlocked.Increment(ref _collection);

        /// <summary>Counts a property-changed event.</summary>
        /// <param name="sender">The list.</param>
        /// <param name="args">The event arguments.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void OnPropertyChanged(object? sender, PropertyChangedEventArgs args) => Interlocked.Increment(ref _property);
    }
}
