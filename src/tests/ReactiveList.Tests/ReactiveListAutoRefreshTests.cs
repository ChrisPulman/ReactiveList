// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Tests that <c>AutoRefresh</c> attaches and detaches its per-item handlers at the right moments.</summary>
public class ReactiveListAutoRefreshTests
{
    /// <summary>The property name used by most tests.</summary>
    private const string Watched = "Name";

    /// <summary>The number of raising threads in the concurrency test.</summary>
    private const int RaiserCount = 4;

    /// <summary>The number of property changes raised by each thread.</summary>
    private const int RaisesPerThread = 500;

    /// <summary>The number of items in the end-to-end test.</summary>
    private const int ItemCount = 5;

    /// <summary>The number of refreshes expected when two handlers would each have fired.</summary>
    private const int DuplicateRefreshes = 1;

    /// <summary>Removing an item detaches its handler immediately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Remove_DetachesHandlerAtOnce()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        var refreshes = new List<ChangeSet<CountingItem>>();
        using var subscription = source.AutoRefresh(Watched).Subscribe(refreshes.Add);

        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        await Assert.That(item.HandlerCount).IsEqualTo(1);

        source.OnNext(new(Change<CountingItem>.CreateRemove(item, 0)));
        await Assert.That(item.HandlerCount).IsEqualTo(0);

        var before = refreshes.Count;
        item.Raise(Watched);
        await Assert.That(refreshes.Count).IsEqualTo(before);
    }

    /// <summary>Replacing an item moves the handler from the old item to the new one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Update_MovesHandlerToNewItem()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var oldItem = new CountingItem();
        var newItem = new CountingItem();
        using var subscription = source.AutoRefresh(Watched).Subscribe(static _ => { });

        source.OnNext(new(Change<CountingItem>.CreateAdd(oldItem, 0)));
        source.OnNext(new(Change<CountingItem>.CreateUpdate(newItem, oldItem, 0)));

        await Assert.That(oldItem.HandlerCount).IsEqualTo(0);
        await Assert.That(newItem.HandlerCount).IsEqualTo(1);
    }

    /// <summary>Updating an item with itself keeps its handler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Update_WithSameInstance_KeepsHandler()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        var refreshCount = 0;
        using var subscription = source.AutoRefresh(Watched)
            .Subscribe(changes => refreshCount += CountRefreshes(changes));

        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        source.OnNext(new(Change<CountingItem>.CreateUpdate(item, item, 0)));
        item.Raise(Watched);

        await Assert.That(item.HandlerCount).IsEqualTo(1);
        await Assert.That(refreshCount).IsEqualTo(1);
    }

    /// <summary>A clear detaches every handler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Clear_DetachesEveryHandler()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var first = new CountingItem();
        var second = new CountingItem();
        using var subscription = source.AutoRefresh(Watched).Subscribe(static _ => { });

        source.OnNext(new(
        [
            Change<CountingItem>.CreateAdd(first, 0),
            Change<CountingItem>.CreateAdd(second, 1),
        ]));
        source.OnNext(new(new Change<CountingItem>(ChangeReason.Clear, first)));

        await Assert.That(first.HandlerCount).IsEqualTo(0);
        await Assert.That(second.HandlerCount).IsEqualTo(0);
    }

    /// <summary>Disposing the subscription detaches every handler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_DetachesEveryHandler()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var first = new CountingItem();
        var second = new CountingItem();
        var subscription = source.AutoRefresh(Watched).Subscribe(static _ => { });

        source.OnNext(new(
        [
            Change<CountingItem>.CreateAdd(first, 0),
            Change<CountingItem>.CreateAdd(second, 1),
        ]));
        subscription.Dispose();

        await Assert.That(first.HandlerCount).IsEqualTo(0);
        await Assert.That(second.HandlerCount).IsEqualTo(0);
        await Assert.That(source.HasObservers).IsFalse();
    }

    /// <summary>An item added twice is watched once, refreshes once per change and stays watched until its last occurrence is removed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DuplicateItem_IsWatchedOnceUntilLastOccurrenceLeaves()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        var refreshCount = 0;
        using var subscription = source.AutoRefresh(Watched)
            .Subscribe(changes => refreshCount += CountRefreshes(changes));

        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 1)));
        await Assert.That(item.HandlerCount).IsEqualTo(1);

        item.Raise(Watched);
        await Assert.That(refreshCount).IsEqualTo(DuplicateRefreshes);

        source.OnNext(new(Change<CountingItem>.CreateRemove(item, 1)));
        await Assert.That(item.HandlerCount).IsEqualTo(1);
        item.Raise(Watched);
        await Assert.That(refreshCount).IsEqualTo(DuplicateRefreshes + 1);

        source.OnNext(new(Change<CountingItem>.CreateRemove(item, 0)));
        await Assert.That(item.HandlerCount).IsEqualTo(0);
    }

    /// <summary>Only the watched property, or an unnamed change, produces a refresh.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PropertyFilter_PassesWatchedAndUnnamedChangesOnly()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        var refreshCount = 0;
        using var subscription = source.AutoRefresh(Watched)
            .Subscribe(changes => refreshCount += CountRefreshes(changes));

        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        item.Raise("Other");
        await Assert.That(refreshCount).IsEqualTo(0);

        item.Raise(Watched);
        item.Raise(string.Empty);
        await Assert.That(refreshCount).IsEqualTo(DuplicateRefreshes + 1);
    }

    /// <summary>Source completion detaches every handler and completes the output.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SourceCompletion_DetachesHandlersAndCompletes()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        var completed = false;
        using var subscription = source.AutoRefresh(Watched).Subscribe(static _ => { }, static _ => { }, () => completed = true);

        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        source.OnCompleted();

        await Assert.That(completed).IsTrue();
        await Assert.That(item.HandlerCount).IsEqualTo(0);
    }

    /// <summary>A source error detaches every handler and reaches the observer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SourceError_DetachesHandlersAndForwardsError()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        Exception? received = null;
        using var subscription = source.AutoRefresh(Watched).Subscribe(static _ => { }, ex => received = ex, static () => { });
        var failure = new InvalidOperationException("boom");

        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        source.OnError(failure);

        await Assert.That(received).IsSameReferenceAs(failure);
        await Assert.That(item.HandlerCount).IsEqualTo(0);
    }

    /// <summary>A throwing observer does not leave delivery stuck, and handlers are still detached on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ThrowingObserver_DoesNotStickDelivery()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        var calls = 0;
        var subscription = source.AutoRefresh(Watched).Subscribe(ignored =>
        {
            calls++;
            if (calls == 1)
            {
                throw new InvalidOperationException("observer failed");
            }
        });

        try
        {
            source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        }
        catch (InvalidOperationException)
        {
            // The first notification throws on purpose.
        }

        item.Raise(Watched);
        await Assert.That(calls).IsGreaterThanOrEqualTo(1 + DuplicateRefreshes);

        subscription.Dispose();
        await Assert.That(item.HandlerCount).IsEqualTo(0);
    }

    /// <summary>Property changes on several threads reach the observer one at a time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConcurrentPropertyChanges_AreDeliveredSerially()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        var inside = 0;
        var overlaps = 0;
        var received = 0;
        using var subscription = source.AutoRefresh(Watched).Subscribe(ignored =>
        {
            if (Interlocked.Increment(ref inside) != 1)
            {
                _ = Interlocked.Increment(ref overlaps);
            }

            _ = Interlocked.Increment(ref received);
            _ = Interlocked.Decrement(ref inside);
        });

        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        var tasks = new Task[RaiserCount];
        for (var i = 0; i < tasks.Length; i++)
        {
            tasks[i] = Task.Run(() =>
            {
                for (var n = 0; n < RaisesPerThread; n++)
                {
                    item.Raise(Watched);
                }
            });
        }

        await Task.WhenAll(tasks);
        await Assert.That(overlaps).IsEqualTo(0);
        await Assert.That(received).IsEqualTo(1 + (RaiserCount * RaisesPerThread));
    }

    /// <summary>Removing items from a real list detaches their handlers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConnectedList_RemoveClearAndDispose_DetachHandlers()
    {
        using var list = new ReactiveList<CountingItem>();
        var items = new CountingItem[ItemCount];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = new();
        }

        var subscription = list.Connect().AutoRefresh(Watched).Subscribe(static _ => { });
        list.AddRange(items);
        await Assert.That(items[0].HandlerCount).IsEqualTo(1);

        _ = list.Remove(items[0]);
        await Assert.That(items[0].HandlerCount).IsEqualTo(0);

        list.RemoveAt(0);
        await Assert.That(items[1].HandlerCount).IsEqualTo(0);

        list.Clear();
        for (var i = 0; i < items.Length; i++)
        {
            await Assert.That(items[i].HandlerCount).IsEqualTo(0);
        }

        list.Add(items[0]);
        await Assert.That(items[0].HandlerCount).IsEqualTo(1);
        subscription.Dispose();
        await Assert.That(items[0].HandlerCount).IsEqualTo(0);
    }

    /// <summary>Notifications that arrive after the subscription ended are ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Notifications_AfterTheSubscriptionEnded_AreIgnored()
    {
        List<ChangeSet<CountingItem>> received = [];
        var completions = 0;
        AutoRefreshSubscription<CountingItem> subscription = new(new RecordingObserver(received, () => completions++), Watched);
        var item = new CountingItem();

        subscription.OnCompleted();
        subscription.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        subscription.OnError(new InvalidOperationException());

        await Assert.That(item.HandlerCount).IsEqualTo(0);
        await Assert.That(received).IsEmpty();
        await Assert.That(completions).IsEqualTo(1);
    }

    /// <summary>Connecting after the subscription ended releases the source subscription at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Connect_AfterDispose_ReleasesTheSourceSubscription()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        AutoRefreshSubscription<CountingItem> subscription = new(new RecordingObserver([], static () => { }), Watched);
        subscription.Dispose();

        subscription.Connect(source);

        await Assert.That(source.HasObservers).IsFalse();
    }

    /// <summary>Removing an item that was never watched changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Remove_ItemThatWasNeverWatched_IsIgnored()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        using var subscription = source.AutoRefresh(Watched).Subscribe(static _ => { });

        source.OnNext(new(Change<CountingItem>.CreateRemove(item, 0)));

        await Assert.That(item.HandlerCount).IsEqualTo(0);
    }

    /// <summary>A property change delivered to a handler that was just detached raises no refresh.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PropertyChanged_HandlerDetachedDuringTheEvent_RaisesNoRefresh()
    {
        using var source = new Signal<ChangeSet<CountingItem>>();
        var item = new CountingItem();
        var refreshCount = 0;
        var subscription = source.AutoRefresh(Watched).Subscribe(changes => refreshCount += CountRefreshes(changes));

        // This handler runs before the refresh handler and ends the subscription; the event still reaches the detached refresh handler.
        item.PropertyChanged += (_, _) => subscription.Dispose();
        source.OnNext(new(Change<CountingItem>.CreateAdd(item, 0)));
        item.Raise(Watched);

        await Assert.That(refreshCount).IsEqualTo(0);
    }

    /// <summary>Counts the refresh changes in a change set.</summary>
    /// <param name="changes">The change set.</param>
    /// <returns>The number of refresh changes.</returns>
    private static int CountRefreshes(ChangeSet<CountingItem> changes)
    {
        var count = 0;
        for (var i = 0; i < changes.Count; i++)
        {
            if (changes[i].Reason == ChangeReason.Refresh)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>An observer that records change sets and counts completions.</summary>
    /// <param name="received">The list that receives the change sets.</param>
    /// <param name="onCompleted">Called when the sequence completes.</param>
    private sealed class RecordingObserver(List<ChangeSet<CountingItem>> received, Action onCompleted) : IObserver<ChangeSet<CountingItem>>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => onCompleted();

        /// <inheritdoc/>
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(ChangeSet<CountingItem> value) => received.Add(value);
    }

    /// <summary>An item that counts how many handlers are attached to its property-changed event.</summary>
    private sealed class CountingItem : INotifyPropertyChanged
    {
        /// <summary>The attached handlers.</summary>
        private PropertyChangedEventHandler? _handlers;

        /// <summary>The number of attached handlers.</summary>
        private int _handlerCount;

        /// <inheritdoc/>
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                _ = Interlocked.Increment(ref _handlerCount);
                _handlers += value;
            }

            remove
            {
                _ = Interlocked.Decrement(ref _handlerCount);
                _handlers -= value;
            }
        }

        /// <summary>Gets the number of attached handlers.</summary>
        public int HandlerCount => Volatile.Read(ref _handlerCount);

        /// <summary>Raises the property-changed event.</summary>
        /// <param name="propertyName">The property name.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Raise(string propertyName) => _handlers?.Invoke(this, new(propertyName));
    }
}
