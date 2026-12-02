// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>
/// Checks the lazily created signals, mirrors and subscriptions of <see cref="ReactiveList{T}"/> in the states a second thread
/// leaves behind when it wins a creation race.
/// </summary>
public class ReactiveListConcurrentCreationTests
{
    /// <summary>A value carried by the test items.</summary>
    private const int Value = 7;

    /// <summary>The count of the first two items of a three item array.</summary>
    private const int PartialCount = 2;

    /// <summary>A sequence number above any a fresh mirror holds.</summary>
    private const long NewerSequence = 10;

    /// <summary>A sequence number at or below the one a mirror already holds.</summary>
    private const long OlderSequence = 5;

    /// <summary>A failure raised while subscribing is treated as the end of the stream once the list is disposed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TrySubscribe_SourceDisposedWhileSubscribing_ReturnsNullOnlyForADisposedList()
    {
        DisposedObservable failing = new();
        var observer = new CountingObserver();
        var disposed = 1;
        var live = 0;

        var whenDisposed = SignalSubscription.TrySubscribe(failing, observer, ref disposed);
        ObjectDisposedException? escaped = null;
        try
        {
            _ = SignalSubscription.TrySubscribe(failing, observer, ref live);
        }
        catch (ObjectDisposedException ex)
        {
            escaped = ex;
        }

        await Assert.That(whenDisposed).IsNull();
        await Assert.That(escaped).IsNotNull();
    }

    /// <summary>A pooled batch is copied to an array of exactly its count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetItemsFromNotification_PartialBatch_CopiesOnlyTheCountedItems()
    {
        using PooledBatch<int> batch = new([1, PartialCount, Value], PartialCount, ReturnToPool: false);
        CacheNotify<int> notification = new(CacheAction.Added, default, batch);

        var items = ReactiveList<int>.GetItemsFromNotification(notification);

        await Assert.That(items).IsEquivalentTo([1, PartialCount], CollectionOrdering.Matching);
    }

    /// <summary>A change the items mirror already reflects is skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyToItems_ChangeAtOrBelowTheAppliedSequence_IsSkipped()
    {
        RangeObservableCollection<int> mirror = new() { AppliedSequence = NewerSequence };
        ListChange<int> change = new(ListChangeKind.Added, OlderSequence, Value, default, null, null, 0, -1, null);

        ReactiveList<int>.ApplyToItems(mirror, in change);

        await Assert.That(mirror).IsEmpty();
        await Assert.That(mirror.AppliedSequence).IsEqualTo(NewerSequence);
    }

    /// <summary>A pipeline another thread installed first is returned and the new signal is discarded.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateStreamPipeline_AlreadyInstalled_ReturnsTheInstalledSignal()
    {
        using ReactiveList<int> list = [];
        Signal<int>? slot = new();
        var installed = slot;

        var result = list.CreateStreamPipeline(ref slot);

        await Assert.That(result).IsSameReferenceAs(installed);
    }

    /// <summary>A current-items signal another thread created first is returned.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateCurrentSignal_CalledTwice_ReturnsTheFirstSignal()
    {
        using ReactiveList<int> list = [Value];

        var first = list.CreateCurrentSignal();
        var second = list.CreateCurrentSignal();

        await Assert.That(second).IsSameReferenceAs(first);
    }

    /// <summary>A current-items signal created after the list was disposed is already completed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateCurrentSignal_ListDisposed_ReturnsACompletedSignal()
    {
        ReactiveList<int> list = [Value];
        list.Dispose();
        var completed = false;

        var signal = list.CreateCurrentSignal();
        using var subscription = signal.Subscribe(static _ => { }, static _ => { }, () => completed = true);

        await Assert.That(completed).IsTrue();
    }

    /// <summary>A history mirror another thread created first is returned.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EnsureHistoryMirror_CalledTwice_ReturnsTheFirstMirror()
    {
        using ReactiveList<int> list = [Value];
        RangeObservableCollection<int>? slot = null;

        var first = list.EnsureHistoryMirror(ref slot, ReactiveList<int>.HistoryKind.Added);
        var second = list.EnsureHistoryMirror(ref slot, ReactiveList<int>.HistoryKind.Added);

        await Assert.That(second).IsSameReferenceAs(first);
    }

    /// <summary>A stale refresh that another thread already queued does nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueueStaleRefresh_NothingStale_ChangesNothing()
    {
        using ReactiveList<int> list = [Value];

        list.QueueStaleRefresh();

        await Assert.That(list.Count).IsEqualTo(1);
    }

    /// <summary>Restoring runtime state after deserialization recounts the items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnDeserialized_RestoresTheCount()
    {
        using ReactiveList<int> list = [Value, Value];

        list.OnDeserialized(default);

        await Assert.That(list.Count).IsEqualTo(PartialCount);
    }

    /// <summary>Releasing a deferral from inside an edit callback is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ResumeNotifications_FromInsideEditCallback_IsRejected()
    {
        using ReactiveList<int> list = [Value];
        var deferral = list.DeferNotifications();

        await Assert.That(() => list.Edit(_ => deferral.Dispose())).Throws<InvalidOperationException>();

        deferral.Dispose();
    }

    /// <summary>An observable whose signal was disposed, so every subscription fails.</summary>
    private sealed class DisposedObservable : IObservable<int>
    {
        /// <inheritdoc/>
        public IDisposable Subscribe(IObserver<int> observer) => throw new ObjectDisposedException(nameof(DisposedObservable));
    }

    /// <summary>An observer that ignores everything it receives.</summary>
    private sealed class CountingObserver : IObserver<int>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(int value)
        {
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
