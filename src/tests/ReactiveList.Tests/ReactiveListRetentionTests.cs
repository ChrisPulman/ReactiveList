// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Specialized;
using System.ComponentModel;

namespace ReactiveList.Tests;

/// <summary>Checks with weak references that a <see cref="ReactiveList{T}"/> does not keep items, observers or mirrors alive after they are released.</summary>
public class ReactiveListRetentionTests
{
    /// <summary>The number of collection rounds that give the runtime a fair chance to free unreachable objects.</summary>
    private const int CollectionRounds = 3;

    /// <summary>Removed items are released once the next change replaces the history that shows them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ClearedItems_AreReleased_OnceTheHistoryMovesOn()
    {
        using ReactiveList<Payload> list = new();
        var weak = Fill(list);
        using var subscription = list.Stream.Subscribe(static _ => { });
        _ = list.Items;

        list.Clear();
        list.Add(new());

        await Assert.That(IsAnyAlive(weak)).IsFalse();
    }

    /// <summary>An edit keeps the contents it saw for the stream only while delivering, not as history.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Edit_DoesNotRetainItsBeforeOrAfterContents()
    {
        using ReactiveList<Payload> list = new();
        var weak = Fill(list);
        using var subscription = list.Stream.Subscribe(static _ => { });
        _ = list.Items;

        list.Edit(static editor => editor.Add(new()));
        list.RemoveRange(0, weak.Length);
        list.Add(new());

        await Assert.That(IsAnyAlive(weak)).IsFalse();
    }

    /// <summary>Replacing all contents releases the old items once the next change replaces the history.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReplacedItems_AreReleased_OnceTheHistoryMovesOn()
    {
        using ReactiveList<Payload> list = new();
        var weak = Fill(list);
        _ = list.Items;

        list.ReplaceAll([new()]);
        list.Add(new());

        await Assert.That(IsAnyAlive(weak)).IsFalse();
    }

    /// <summary>A stream observer that unsubscribed is no longer referenced by the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnsubscribedStreamObserver_IsReleased()
    {
        using ReactiveList<Payload> list = new();
        var weak = SubscribeAndUnsubscribe(list);

        list.Add(new());

        await Assert.That(IsAnyAlive([weak])).IsFalse();
    }

    /// <summary>A handler removed from <see cref="ReactiveList{T}.CollectionChanged"/> is no longer referenced by the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemovedCollectionChangedHandler_IsReleased()
    {
        using ReactiveList<Payload> list = new();
        var weak = AttachAndDetachHandler(list);

        list.Add(new());

        await Assert.That(IsAnyAlive([weak])).IsFalse();
    }

    /// <summary>A disposed list, its mirrors and its observers can all be collected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DisposedList_WithMirrorsAndObservers_IsCollectible()
    {
        var weak = CreateDisposedList();

        await Assert.That(IsAnyAlive(weak)).IsFalse();
    }

    /// <summary>Auto refresh stops watching an item when it is removed, cleared or the subscription ends.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AutoRefresh_DetachesHandlers_OnRemovalClearAndDispose()
    {
        using var list = new ReactiveList<Notifier>();
        var removed = new Notifier();
        var cleared = new Notifier();
        var kept = new Notifier();
        var subscription = list.Connect().AutoRefresh().Subscribe(static _ => { });

        list.Add(removed);
        list.Add(kept);
        await Assert.That(removed.HandlerCount).IsEqualTo(1);
        await Assert.That(kept.HandlerCount).IsEqualTo(1);

        _ = list.Remove(removed);
        await Assert.That(removed.HandlerCount).IsEqualTo(0);

        list.Clear();
        await Assert.That(kept.HandlerCount).IsEqualTo(0);

        list.Add(cleared);
        await Assert.That(cleared.HandlerCount).IsEqualTo(1);
        subscription.Dispose();
        await Assert.That(cleared.HandlerCount).IsEqualTo(0);
    }

    /// <summary>Collects garbage until the given weak references are dead or the rounds run out.</summary>
    /// <param name="weak">The weak references.</param>
    /// <returns><see langword="true"/> when any target is still alive.</returns>
    private static bool IsAnyAlive(WeakReference[] weak)
    {
        // GetTotalMemory with forceFullCollection runs a blocking collection, which is what the weak references need.
        for (var round = 0; round < CollectionRounds; round++)
        {
            _ = GC.GetTotalMemory(forceFullCollection: true);
        }

        return Array.Exists(weak, static reference => reference.IsAlive);
    }

    /// <summary>Fills a list with items and returns weak references to them.</summary>
    /// <param name="list">The list.</param>
    /// <returns>Weak references to the items.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] Fill(ReactiveList<Payload> list)
    {
        Payload[] items = [new(), new(), new()];
        list.AddRange(items);
        return [.. items.Select(static item => new WeakReference(item))];
    }

    /// <summary>Subscribes an observer to the stream and unsubscribes it again.</summary>
    /// <param name="list">The list.</param>
    /// <returns>A weak reference to the observer.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference SubscribeAndUnsubscribe(ReactiveList<Payload> list)
    {
        CountingObserver observer = new();
        list.Stream.Subscribe(observer).Dispose();
        return new(observer);
    }

    /// <summary>Adds a collection-changed handler and removes it again.</summary>
    /// <param name="list">The list.</param>
    /// <returns>A weak reference to the handler target.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AttachAndDetachHandler(ReactiveList<Payload> list)
    {
        CountingObserver target = new();
        list.CollectionChanged += target.OnChanged;
        list.Add(new());
        list.CollectionChanged -= target.OnChanged;
        return new(target);
    }

    /// <summary>Creates a list with every kind of observer, uses it, disposes it and drops it.</summary>
    /// <returns>Weak references to the list, a mirror and the observers.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] CreateDisposedList()
    {
        ReactiveList<Payload> list = new();
        CountingObserver observer = new();
        _ = list.Stream.Subscribe(observer);
        list.CollectionChanged += observer.OnChanged;
        var mirror = list.Items;
        _ = list.ItemsAdded;
        _ = list.ItemsRemoved;
        _ = list.ItemsChanged;
        list.Add(new());
        list.AddRange([new(), new()]);
        list.Clear();
        list.Dispose();
        return [new(list), new(observer), new(mirror)];
    }

    /// <summary>An item that can be told apart by reference.</summary>
    private sealed class Payload
    {
        /// <summary>Gets a value that makes each item a distinct object.</summary>
        public Guid Identity { get; } = Guid.NewGuid();
    }

    /// <summary>An observer that counts what it receives.</summary>
    private sealed class CountingObserver : IObserver<CacheNotify<Payload>>
    {
        /// <summary>The number of notifications received.</summary>
        private int _count;

        /// <inheritdoc/>
        public void OnCompleted()
        {
        }

        /// <inheritdoc/>
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        public void OnNext(CacheNotify<Payload> value) => _count++;

        /// <summary>Counts a collection change.</summary>
        /// <param name="sender">The sender.</param>
        /// <param name="args">The arguments.</param>
        public void OnChanged(object? sender, NotifyCollectionChangedEventArgs args) => _count++;
    }

    /// <summary>An item that reports how many handlers are attached to its property-changed event.</summary>
    private sealed class Notifier : INotifyPropertyChanged
    {
        /// <summary>The attached handlers.</summary>
        private PropertyChangedEventHandler? _handlers;

        /// <inheritdoc/>
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => _handlers += value;
            remove => _handlers -= value;
        }

        /// <summary>Gets the number of attached handlers.</summary>
        public int HandlerCount => _handlers?.GetInvocationList().Length ?? 0;
    }
}
