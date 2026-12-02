// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies structural buffering, snapshot revisions and missing-index fallbacks.</summary>
public sealed class ViewChangeBufferTests
{
    /// <summary>The event the recording sink writes when the mirror is rebuilt.</summary>
    private const string ResetEvent = "reset";

    /// <summary>The first source item.</summary>
    private const string FirstItem = "first";

    /// <summary>The second source item.</summary>
    private const string SecondItem = "second";

    /// <summary>An item not present in the source.</summary>
    private const string MissingItem = "missing";

    /// <summary>The replacement item.</summary>
    private const string ReplacementItem = "replacement";

    /// <summary>An index outside the fixture.</summary>
    private const int InvalidIndex = 99;

    /// <summary>The value installed during the first enumeration.</summary>
    private const int ReplacementValue = 2;

    /// <summary>The source snapshot shared by independent test instances.</summary>
    private static readonly string[] _initialItems = [FirstItem, SecondItem];

    /// <summary>Verifies a removal of an absent item repairs the mirror from the source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyNext_RemoveOfAbsentItem_ResetsFromSource()
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        _ = buffer.Capture(new(CacheAction.Removed, MissingItem), source.Version + 1);
        await Assert.That(buffer.ApplyNext(sink)).IsTrue();
        await Assert.That(sink.Events).IsEquivalentTo([ResetEvent]);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Verifies a removal without a usable index finds the item by membership.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyNext_RemoveWithoutIndex_UsesMembership()
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        _ = buffer.Capture(new(CacheAction.Removed, SecondItem), source.Version + 1);
        _ = buffer.ApplyNext(sink);
        await Assert.That(sink.Events).IsEquivalentTo(["remove:1"]);
        await Assert.That(buffer.Items).IsEquivalentTo([FirstItem], CollectionOrdering.Matching);
    }

    /// <summary>Verifies that removing a range does not remove an equal occurrence at a different index.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BatchRemoved_WithPosition_RemovesTheNamedOccurrence()
    {
        using ReactiveList<string> source = [FirstItem, SecondItem, FirstItem];
        using var view = new FilteredReactiveView<string>(source, static _ => true, Sequencer.Immediate, TimeSpan.Zero);

        source.RemoveRange(ReplacementValue, 1);

        await Assert.That(view.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Verifies updates replace the previous occurrence and updates without it reset the mirror.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyNext_Update_ReplacesPreviousOccurrenceOrResets()
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        _ = buffer.Capture(new(CacheAction.Updated, ReplacementItem, Previous: SecondItem, CurrentIndex: InvalidIndex), source.Version + 1);
        _ = buffer.ApplyNext(sink);
        _ = buffer.Capture(new(CacheAction.Updated, ReplacementItem, Previous: MissingItem, CurrentIndex: 0), source.Version + ReplacementValue);
        _ = buffer.ApplyNext(sink);
        await Assert.That(sink.Events).IsEquivalentTo(["replace:1", ResetEvent]);
    }

    /// <summary>Verifies moves outside the mirror reset it from the source.</summary>
    /// <param name="currentIndex">The requested destination.</param>
    /// <param name="previousIndex">The requested origin.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1, 0)]
    [Arguments(0, -1)]
    [Arguments(InvalidIndex, 0)]
    [Arguments(0, InvalidIndex)]
    public async Task ApplyNext_MoveOutsideBounds_ResetsFromSource(int currentIndex, int previousIndex)
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        _ = buffer.Capture(new(CacheAction.Moved, FirstItem, CurrentIndex: currentIndex, PreviousIndex: previousIndex), source.Version + 1);
        _ = buffer.ApplyNext(sink);
        await Assert.That(sink.Events).IsEquivalentTo([ResetEvent]);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Verifies refresh preserves membership while clear removes the complete mirror.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyNext_RefreshAndClear_PreserveThenRemoveItems()
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        _ = buffer.Capture(new(CacheAction.Refreshed, FirstItem), source.Version + 1);
        _ = buffer.ApplyNext(sink);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
        _ = buffer.Capture(new(CacheAction.Cleared, default), source.Version + ReplacementValue);
        _ = buffer.ApplyNext(sink);
        await Assert.That(sink.Events).IsEquivalentTo(["refresh:0", "clear"]);
        await Assert.That(buffer.Items).IsEmpty();
    }

    /// <summary>Verifies explicit snapshots supersede older queued changes but retain subsequent revisions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_QueuedChanges_DiscardsCoveredRevisions()
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        source.Add(MissingItem);
        await Assert.That(buffer.Capture(new(CacheAction.Added, MissingItem, CurrentIndex: 2), source.Version)).IsTrue();
        buffer.Reset();
        source.Add(ReplacementItem);
        await Assert.That(buffer.Capture(new(CacheAction.Added, ReplacementItem, CurrentIndex: 3), source.Version)).IsTrue();
        await Assert.That(buffer.HasPending).IsTrue();
        await Assert.That(buffer.ApplyNext(sink)).IsTrue();
        await Assert.That(sink.Events).IsEquivalentTo(["insert:3:1"]);
        await Assert.That(buffer.Items).IsEquivalentTo(source.ToArray(), CollectionOrdering.Matching);
        await Assert.That(buffer.ApplyNext(sink)).IsFalse();
        await Assert.That(buffer.HasPending).IsFalse();
    }

    /// <summary>Verifies batch notifications are verified against the source once every notification is applied.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VerifyAtHead_BatchWithWrongIndex_RepairsMirror()
    {
        using var source = new LiveQueryCountingList<string>(new(_initialItems));
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        source.AddRange([MissingItem]);
        using var batch = new PooledBatch<string>([MissingItem], 1, ReturnToPool: false);
        _ = buffer.Capture(new(CacheAction.BatchAdded, default, batch, CurrentIndex: 0), source.Version);
        _ = buffer.ApplyNext(sink);
        buffer.VerifyAtHead(sink);
        await Assert.That(sink.Events).IsEquivalentTo(["insert:0:1", ResetEvent]);
        await Assert.That(buffer.Items).IsEquivalentTo(source.ToArray(), CollectionOrdering.Matching);
    }

    /// <summary>Verifies a source change during enumeration causes a fresh version-consistent snapshot.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_SourceMutatesDuringEnumeration_RetriesSnapshot()
    {
        using var source = new EnumerationMutatingSource();
        var buffer = new ViewChangeBuffer<int>(source);
        await Assert.That(buffer.Items.Count).IsEqualTo(1);
        await Assert.That(buffer.Items[0]).IsEqualTo(ReplacementValue);
    }

    /// <summary>Mutates a composed source once after capturing its enumerated snapshot.</summary>
    private sealed class EnumerationMutatingSource : IReactiveSource<int>
    {
        /// <summary>The reactive source whose normal version tracking is retained.</summary>
        private readonly ReactiveList<int> _source = new([1]);

        /// <summary>Whether the enumeration-triggered mutation has occurred.</summary>
        private bool _mutated;

        /// <inheritdoc/>
        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => _source.CollectionChanged += value;
            remove => _source.CollectionChanged -= value;
        }

        /// <inheritdoc/>
        public int Count => _source.Count;

        /// <inheritdoc/>
        public bool IsReadOnly => _source.IsReadOnly;

        /// <inheritdoc/>
        public bool IsDisposed => _source.IsDisposed;

        /// <inheritdoc/>
        public long Version => _source.Version;

        /// <inheritdoc/>
        public IObservable<CacheNotify<int>> Stream => _source.Stream;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)ToArray()).GetEnumerator();

        /// <inheritdoc/>
        public int[] ToArray()
        {
            var snapshot = _source.ToArray();
            if (!_mutated)
            {
                _mutated = true;
                _source[0] = ReplacementValue;
            }

            return snapshot;
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => _source.Dispose();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
