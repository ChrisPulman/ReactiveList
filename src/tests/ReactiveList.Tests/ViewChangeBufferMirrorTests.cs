// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how a <see cref="ViewChangeBuffer{T}"/> repairs its mirror when notifications are incomplete or disagree with the source.</summary>
public sealed class ViewChangeBufferMirrorTests
{
    /// <summary>The event the recording sink writes when the mirror is rebuilt.</summary>
    private const string ResetEvent = "reset";

    /// <summary>The event the recording sink writes when one item is inserted at index one.</summary>
    private const string InsertSecond = "insert:1:1";

    /// <summary>The first source item.</summary>
    private const string First = "first";

    /// <summary>The second source item.</summary>
    private const string Second = "second";

    /// <summary>The third source item.</summary>
    private const string Third = "third";

    /// <summary>An item that is not in any source.</summary>
    private const string Absent = "absent";

    /// <summary>The number of mirror items that makes a removal use one pass instead of one search per item.</summary>
    private const int OnePassSize = 9;

    /// <summary>An index past the end of a two item mirror.</summary>
    private const int PastTheEnd = 2;

    /// <summary>The source items shared by independent test instances.</summary>
    private static readonly string[] _initialItems = [First, Second];

    /// <summary>Verifies a reset notification replaces the mirror with its snapshot.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyNext_ResetWithSnapshot_ReplacesMirror()
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        string[] replacement = [Third];
        _ = buffer.Capture(new(CacheAction.Reset, default, new PooledBatch<string>(replacement, replacement.Length, ReturnToPool: false)), source.Version + 1);

        await Assert.That(buffer.ApplyNext(sink)).IsTrue();

        await Assert.That(sink.Events).IsEquivalentTo([ResetEvent]);
        await Assert.That(buffer.Items).IsEquivalentTo(replacement, CollectionOrdering.Matching);
    }

    /// <summary>Verifies a notification that lacks the data it needs rebuilds the mirror from the source.</summary>
    /// <param name="action">The notification action.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CacheAction.Added)]
    [Arguments(CacheAction.Removed)]
    [Arguments(CacheAction.Updated)]
    [Arguments(CacheAction.Refreshed)]
    [Arguments(CacheAction.BatchAdded)]
    [Arguments(CacheAction.BatchRemoved)]
    public async Task ApplyNext_NotificationWithoutItems_ResetsFromSource(CacheAction action)
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        _ = buffer.Capture(new(action, default), source.Version + 1);

        await Assert.That(buffer.ApplyNext(sink)).IsTrue();

        await Assert.That(sink.Events).IsEquivalentTo([ResetEvent]);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Verifies a refresh of an item the mirror does not hold rebuilds the mirror.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyNext_RefreshOfAbsentItem_ResetsFromSource()
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        _ = buffer.Capture(new(CacheAction.Refreshed, Absent), source.Version + 1);

        await Assert.That(buffer.ApplyNext(sink)).IsTrue();

        await Assert.That(sink.Events).IsEquivalentTo([ResetEvent]);
    }

    /// <summary>Verifies a positional range removal that does not match the mirror rebuilds it.</summary>
    /// <param name="start">The first removed position.</param>
    /// <param name="item">The removed item.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, Second)]
    [Arguments(PastTheEnd, First)]
    public async Task ApplyNext_PositionalRemovalThatDisagrees_ResetsFromSource(int start, string item)
    {
        using var source = new ReactiveList<string>(_initialItems);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        string[] removed = [item];
        _ = buffer.Capture(new(CacheAction.BatchRemoved, default, new PooledBatch<string>(removed, removed.Length, ReturnToPool: false), CurrentIndex: start), source.Version + 1);

        await Assert.That(buffer.ApplyNext(sink)).IsTrue();

        await Assert.That(sink.Events).IsEquivalentTo([ResetEvent]);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Verifies a range removal without positions that names an absent item rebuilds the mirror, whichever search it uses.</summary>
    /// <param name="mirrorSize">The number of items the source holds.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(OnePassSize)]
    public async Task ApplyNext_UnpositionedRemovalOfAbsentItem_ResetsFromSource(int mirrorSize)
    {
        using var source = new ScriptedViewSource<string>();
        var items = new string[mirrorSize];
        for (var i = 0; i < mirrorSize; i++)
        {
            items[i] = $"item{i}";
            source.Add(items[i]);
        }

        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        items[^1] = Absent;
        _ = buffer.Capture(new(CacheAction.BatchRemoved, default, new PooledBatch<string>(items, items.Length, ReturnToPool: false)), source.Version + 1);

        await Assert.That(buffer.ApplyNext(sink)).IsTrue();

        // Items found before the absent one are removed first, then the rebuild restores them.
        await Assert.That(sink.Events[^1]).IsEqualTo(ResetEvent);
        await Assert.That(buffer.Items.Count).IsEqualTo(mirrorSize);
    }

    /// <summary>Verifies an unpositioned removal on a source without versions removes the first occurrence of a reference item.</summary>
    /// <param name="item">The removed item.</param>
    /// <param name="expectedEvent">The event the sink receives.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(First, "remove:0")]
    [Arguments(Second, "remove:1")]
    public async Task ApplyNext_UnpositionedRemovalOfReferenceItem_RemovesFirstOccurrence(string item, string expectedEvent)
    {
        using var source = new ScriptedViewSource<string>();
        source.Add(First);
        source.Add(Second);
        source.Add(First);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        string[] removed = [item];
        _ = buffer.Capture(new(CacheAction.BatchRemoved, default, new PooledBatch<string>(removed, removed.Length, ReturnToPool: false)), source.Version + 1);

        await Assert.That(buffer.ApplyNext(sink)).IsTrue();

        await Assert.That(sink.Events).IsEquivalentTo([expectedEvent]);
        await Assert.That(buffer.Items.Count).IsEqualTo(PastTheEnd);
    }

    /// <summary>Verifies an unpositioned removal on a source without versions removes the first occurrence of a value item.</summary>
    /// <param name="item">The removed item.</param>
    /// <param name="expectedEvent">The event the sink receives.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, "remove:0")]
    [Arguments(PastTheEnd, "remove:1")]
    public async Task ApplyNext_UnpositionedRemovalOfValueItem_RemovesFirstOccurrence(int item, string expectedEvent)
    {
        using var source = new ScriptedViewSource<int>();
        source.Add(1);
        source.Add(PastTheEnd);
        source.Add(1);
        var buffer = new ViewChangeBuffer<int>(source);
        var sink = new RecordingMirrorSink<int>();
        int[] removed = [item];
        _ = buffer.Capture(new(CacheAction.BatchRemoved, default, new PooledBatch<int>(removed, removed.Length, ReturnToPool: false)), source.Version + 1);

        await Assert.That(buffer.ApplyNext(sink)).IsTrue();

        await Assert.That(sink.Events).IsEquivalentTo([expectedEvent]);
        await Assert.That(buffer.Items.Count).IsEqualTo(PastTheEnd);
    }

    /// <summary>Verifies the mirror is left alone when the source moved on after the last applied notification.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VerifyAtHead_SourceMovedAfterApply_LeavesMirror()
    {
        using var source = new ScriptedViewSource<string>();
        source.Add(First);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        source.Add(Second);
        ApplyInsertedBatch(buffer, sink, source, Second, 1);
        source.Add(Third);

        buffer.VerifyAtHead(sink);

        await Assert.That(sink.Events).IsEquivalentTo([InsertSecond]);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Verifies a range check that agrees with the source needs no copy and no repair.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VerifyAtHead_InsertedRangeMatchesSource_LeavesMirror()
    {
        using var source = new ScriptedViewSource<string>();
        source.Add(First);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        source.Add(Second);
        ApplyInsertedBatch(buffer, sink, source, Second, 1);

        buffer.VerifyAtHead(sink);
        buffer.VerifyAtHead(sink);

        await Assert.That(sink.Events).IsEquivalentTo([InsertSecond]);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Verifies a source with a different size than the mirror is copied and the mirror is rebuilt.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VerifyAtHead_SourceSizeDiffers_RebuildsMirror()
    {
        using var source = new ScriptedViewSource<string>();
        source.Add(First);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        source.Add(Second);
        ApplyInsertedBatch(buffer, sink, source, Second, 0, Third);

        buffer.VerifyAtHead(sink);

        await Assert.That(sink.Events).IsEquivalentTo(["insert:0:2", ResetEvent]);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Verifies the mirror is left alone when the source changes while it is copied for the comparison.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VerifyAtHead_SourceChangesDuringCopy_LeavesMirror()
    {
        using var source = new ScriptedViewSource<string>();
        source.Add(First);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        source.Add(Second);
        ApplyInsertedBatch(buffer, sink, source, Third, 0);
        source.OnCopy = () => source.Add(Third);

        buffer.VerifyAtHead(sink);

        await Assert.That(sink.Events).IsEquivalentTo(["insert:0:1"]);
    }

    /// <summary>Verifies two unverified batches are compared in full and an agreeing mirror is kept.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VerifyAtHead_TwoUnverifiedBatchesThatAgree_LeavesMirror()
    {
        using var source = new ScriptedViewSource<string>();
        source.Add(First);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        source.Add(Second);
        ApplyInsertedBatch(buffer, sink, source, Second, 1);
        source.Add(Third);
        ApplyInsertedBatch(buffer, sink, source, Third, PastTheEnd);

        buffer.VerifyAtHead(sink);

        await Assert.That(sink.Events).IsEquivalentTo([InsertSecond, "insert:2:1"]);
        await Assert.That(buffer.Items).IsEquivalentTo([First, Second, Third], CollectionOrdering.Matching);
    }

    /// <summary>Verifies a source that shrinks while the range is checked falls back to the full comparison.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VerifyAtHead_SourceShrinksDuringRangeCheck_FallsBackToFullComparison()
    {
        using var source = new ScriptedViewSource<string>();
        source.Add(First);
        var buffer = new ViewChangeBuffer<string>(source);
        var sink = new RecordingMirrorSink<string>();
        source.Add(Second);
        ApplyInsertedBatch(buffer, sink, source, Second, 1);
        source.IndexerShrinks = true;

        buffer.VerifyAtHead(sink);

        await Assert.That(sink.Events).IsEquivalentTo([InsertSecond]);
        await Assert.That(buffer.Items).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Captures and applies a range add at the current source revision.</summary>
    /// <param name="buffer">The buffer to feed.</param>
    /// <param name="sink">The sink that records the changes.</param>
    /// <param name="source">The source whose revision the notification carries.</param>
    /// <param name="first">The first inserted item.</param>
    /// <param name="index">The mirror index of the insert.</param>
    /// <param name="more">The items inserted after the first.</param>
    private static void ApplyInsertedBatch(
        ViewChangeBuffer<string> buffer,
        RecordingMirrorSink<string> sink,
        ScriptedViewSource<string> source,
        string first,
        int index,
        params string[] more)
    {
        string[] inserted = [first, .. more];
        _ = buffer.Capture(new(CacheAction.BatchAdded, default, new PooledBatch<string>(inserted, inserted.Length, ReturnToPool: false), CurrentIndex: index), source.Version);
        _ = buffer.ApplyNext(sink);
    }
}
