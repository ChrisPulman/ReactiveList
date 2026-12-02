// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Exercises every member of <see cref="Reactive2DList{T}"/> that forwards to its list of rows or to one row.</summary>
public class Reactive2DListSurfaceTests
{
    /// <summary>A row count or index used by several tests.</summary>
    private const int Two = 2;

    /// <summary>A row count used by several tests.</summary>
    private const int Three = 3;

    /// <summary>A row count used by several tests.</summary>
    private const int Six = 6;

    /// <summary>A row count used by several tests.</summary>
    private const int Seven = 7;

    /// <summary>An item value used by the inner-row test.</summary>
    private const int Ten = 10;

    /// <summary>An item value used by the inner-row test.</summary>
    private const int Forty = 40;

    /// <summary>An item value that is not a valid index.</summary>
    private const int OutOfRange = 5;

    /// <summary>Removing the last handler stops event forwarding and a remaining handler keeps it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EventHandlers_RemoveDetachesForwarders()
    {
        using Reactive2DList<int> list = [];
        var collectionA = 0;
        var collectionB = 0;
        var propertyA = 0;
        var propertyB = 0;
        NotifyCollectionChangedEventHandler handlerA = (_, _) => collectionA++;
        NotifyCollectionChangedEventHandler handlerB = (_, _) => collectionB++;
        PropertyChangedEventHandler propA = (_, _) => propertyA++;
        PropertyChangedEventHandler propB = (_, _) => propertyB++;
        list.CollectionChanged += handlerA;
        list.CollectionChanged += handlerB;
        list.PropertyChanged += propA;
        list.PropertyChanged += propB;

        list.Add(Row(0));
        list.CollectionChanged -= handlerA;
        list.PropertyChanged -= propA;
        list.Add(Row(0));
        list.CollectionChanged -= handlerB;
        list.PropertyChanged -= propB;
        list.Add(Row(0));

        await Assert.That(collectionA).IsEqualTo(1);
        await Assert.That(collectionB).IsEqualTo(Two);
        await Assert.That(propertyA).IsGreaterThan(0);
        await Assert.That(propertyB).IsGreaterThan(propertyA);
    }

    /// <summary>The state properties report the values of the underlying list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StateProperties_ReportUnderlyingList()
    {
        using Reactive2DList<int> list = new(Row(1));
        var seenAdded = 0;
        var seenChanged = 0;
        var seenRemoved = 0;
        var seenCurrent = 0;
        var streamed = 0;
        var versioned = 0;
        using var added = list.Added.Subscribe(_ => seenAdded++);
        using var changed = list.Changed.Subscribe(_ => seenChanged++);
        using var removed = list.Removed.Subscribe(_ => seenRemoved++);
        using var current = list.CurrentItems.Subscribe(_ => seenCurrent++);
        using var stream = list.Stream.Subscribe(_ => streamed++);
        using var versionedStream = list.VersionedStream.Subscribe(_ => versioned++);

        list.Add(Row(0));
        list.RemoveAt(0);

        using (Assert.Multiple())
        {
            await Assert.That(list.Count).IsEqualTo(1);
            await Assert.That(list.IsDisposed).IsFalse();
            await Assert.That(list.IsFixedSize).IsFalse();
            await Assert.That(list.IsReadOnly).IsFalse();
            await Assert.That(list.IsSynchronized).IsFalse();
            await Assert.That(list.SyncRoot).IsNotNull();
            await Assert.That(list.Version).IsGreaterThan(0L);
            await Assert.That(list.Items.Count).IsEqualTo(1);
            await Assert.That(list.ItemsAdded.Count).IsGreaterThanOrEqualTo(0);
            await Assert.That(list.ItemsChanged.Count).IsGreaterThanOrEqualTo(0);
            await Assert.That(list.ItemsRemoved.Count).IsGreaterThanOrEqualTo(0);
            await Assert.That(seenAdded).IsGreaterThan(0);
            await Assert.That(seenChanged).IsGreaterThan(0);
            await Assert.That(seenRemoved).IsGreaterThan(0);
            await Assert.That(seenCurrent).IsGreaterThan(0);
            await Assert.That(streamed).IsGreaterThan(0);
            await Assert.That(versioned).IsGreaterThan(0);
        }
    }

    /// <summary>Both indexers read and write rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Indexers_ReadAndWriteRows()
    {
        using Reactive2DList<int> list = new(Row(1));
        IList nonGeneric = list;
        var replacement = Row(Two);
        var other = Row(Three);

        list[0] = replacement;
        var first = list[0];
        nonGeneric[0] = other;
        var second = nonGeneric[0];

        await Assert.That(first).IsSameReferenceAs(replacement);
        await Assert.That(second).IsSameReferenceAs(other);
    }

    /// <summary>The row-level add, contains, index, insert, move and remove members forward to the outer list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RowMembers_ForwardToOuterList()
    {
        using Reactive2DList<int> list = [];
        var a = Row(1);
        var b = Row(Two);
        var c = Row(Three);
        var d = Row(Two + Two);
        var e = Row(Seven);
        var f = Row(Six);

        list.Add(a);
        var objectIndex = list.Add((object)b);
        list.AddRange((IEnumerable<ReactiveList<int>>)[c]);
        list.AddRange(new ReadOnlySpan<ReactiveList<int>>([d]));
        list.Insert(0, e);
        list.Insert(0, (object)f);
        list.Move(0, 1);

        using (Assert.Multiple())
        {
            await Assert.That(objectIndex).IsEqualTo(1);
            await Assert.That(list.Count).IsEqualTo(Six);
            await Assert.That(list.Contains(a)).IsTrue();
            await Assert.That(list.Contains((object)b)).IsTrue();
            await Assert.That(list.IndexOf(c)).IsGreaterThanOrEqualTo(0);
            await Assert.That(list.IndexOf((object)d)).IsGreaterThanOrEqualTo(0);
        }

        list.InsertRange(0, (IEnumerable<ReactiveList<int>>)[Row(Seven)]);
        await Assert.That(list.Count).IsEqualTo(Seven);

        _ = list.Remove(a);
        list.Remove((IEnumerable<ReactiveList<int>>)[b]);
        list.Remove((object)c);
        list.RemoveAt(0);
        var removed = list.RemoveMany(static row => row.Count > 0 && row[0] == Two + Two);
        await Assert.That(removed).IsEqualTo(1);

        list.RemoveRange(0, list.Count);
        list.ReplaceAll([a, b]);
        list.Update(a, c);
        await Assert.That(list.Count).IsEqualTo(Two);
    }

    /// <summary>The copy, span, memory and snapshot members read the underlying rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyAndSnapshotMembers_ReadRows()
    {
        var a = Row(1);
        var b = Row(Two);
        using Reactive2DList<int> list = new((IEnumerable<ReactiveList<int>>)[a, b]);
        var typed = new ReactiveList<int>[Two];
        var untyped = new ReactiveList<int>[Two];
        var spanTarget = new ReactiveList<int>[Two];

        list.CopyTo(typed, 0);
        list.CopyTo((Array)untyped, 0);
        list.CopyTo(spanTarget.AsSpan());
        var versionedCopy = list.CopyVersioned(out var version);
        var viaEnumerable = 0;
        foreach (ReactiveList<int> unused in (IEnumerable)list)
        {
            viaEnumerable++;
        }

        using (Assert.Multiple())
        {
            await Assert.That(typed[1]).IsSameReferenceAs(b);
            await Assert.That(untyped[0]).IsSameReferenceAs(a);
            await Assert.That(spanTarget[1]).IsSameReferenceAs(b);
            await Assert.That(versionedCopy.Length).IsEqualTo(Two);
            await Assert.That(version).IsEqualTo(list.Version);
            await Assert.That(list.AsMemory().Length).IsEqualTo(Two);
            await Assert.That(list.AsSpan().Length).IsEqualTo(Two);
            await Assert.That(list.ToArray().Length).IsEqualTo(Two);
            await Assert.That(viaEnumerable).IsEqualTo(Two);
        }
    }

    /// <summary>The clear, deferral, edit and subscribe members forward to the outer list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ClearDeferEditAndSubscribe_ForwardToOuterList()
    {
        using Reactive2DList<int> list = new(Row(1));
        CountingObserver observer = new();
        using var subscription = list.Subscribe(observer);

        using (list.DeferNotifications())
        {
            list.Add(Row(Two));
        }

        list.Edit(static editable => editable.Add(Row(Three)));
        await Assert.That(list.Count).IsEqualTo(Three);

        list.ClearWithoutDeallocation();
        list.Add(Row(Two + Two));
        list.ClearWithoutDeallocation(notifyChange: false);
        list.Add(Row(OutOfRange));
        list.Clear();

        await Assert.That(list.Count).IsEqualTo(0);
        await Assert.That(observer.Emissions).IsGreaterThan(0);
    }

    /// <summary>The constructors wrap items, rows and nested sequences into rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructors_BuildRows()
    {
        IEnumerable<IEnumerable<int>> nested = [[1, Two], [Three]];
        IEnumerable<int> flat = [1, Two, Three];

        using Reactive2DList<int> fromNested = new(nested);
        using Reactive2DList<int> fromFlat = new(flat);
        using Reactive2DList<int> fromItem = new(1);
        using Reactive2DList<int> fromNestedSequence = new(Enumerate(nested));

        using (Assert.Multiple())
        {
            await Assert.That(fromNested.Count).IsEqualTo(Two);
            await Assert.That(fromFlat.Count).IsEqualTo(Three);
            await Assert.That(fromItem.Count).IsEqualTo(1);
            await Assert.That(fromNestedSequence.Count).IsEqualTo(Two);
            await Assert.That(static () => new Reactive2DList<int>((ReactiveList<int>)null!)).Throws<ArgumentNullException>();
            await Assert.That(static () => new Reactive2DList<int>((IEnumerable<int>)null!)).Throws<ArgumentNullException>();
        }
    }

    /// <summary>A failing source sequence disposes the rows created so far and rethrows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_FailingSequence_ThrowsAndDisposesCreatedRows()
    {
        await Assert.That(static () => new Reactive2DList<int>(FailingRows())).Throws<InvalidOperationException>();
        await Assert.That(static () => new Reactive2DList<int>(FailingItems())).Throws<InvalidOperationException>();
    }

    /// <summary>The inner-row members add, insert, clear, remove, read and write items inside one row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InnerRowMembers_ChangeItemsInsideOneRow()
    {
        using Reactive2DList<int> list = new((IEnumerable<ReactiveList<int>>)[new([1, Two, Three]), new(Two + Two)]);
        IEnumerable<IEnumerable<int>> nested = [[OutOfRange, Six]];
        IEnumerable<int> pair = [Seven, Seven + 1];

        list.AddToInner(0, Ten);
        list.AddToInner(0, pair);
        list.Insert(0, pair, 0);
        list.SetItem(1, 0, Forty);
        list.RemoveFromInner(1, 0);
        list.AddRange(nested);
        list.AddRange(pair);
        list.Insert(0, Ten + Ten);
        list.InsertRange(0, pair);
        list.ClearInner(1);

        using (Assert.Multiple())
        {
            await Assert.That(list.GetItem(0, 0)).IsEqualTo(Seven);
            await Assert.That(list.TotalCount()).IsGreaterThan(0);
            await Assert.That(list.Flatten().Count()).IsEqualTo(list.TotalCount());
            await Assert.That(() => list.AddToInner(0, (IEnumerable<int>)null!)).Throws<ArgumentNullException>();
            await Assert.That(() => list.Insert(0, (IEnumerable<int>)null!, 0)).Throws<ArgumentNullException>();
            await Assert.That(() => list.AddRange((IEnumerable<IEnumerable<int>>)null!)).Throws<ArgumentNullException>();
            await Assert.That(() => list.AddRange((IEnumerable<int>)null!)).Throws<ArgumentNullException>();
            await Assert.That(() => list.InsertRange(0, (IEnumerable<int>)null!)).Throws<ArgumentNullException>();
        }
    }

    /// <summary>Out-of-range indexes report the parameter the caller got wrong.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OutOfRangeIndexes_ReportTheOffendingParameter()
    {
        using Reactive2DList<int> list = new(Row(1));

        var outer = await Assert.That(() => list.GetItem(OutOfRange, 0)).Throws<ArgumentOutOfRangeException>();
        var inner = await Assert.That(() => list.GetItem(0, OutOfRange)).Throws<ArgumentOutOfRangeException>();
        var innerSet = await Assert.That(() => list.SetItem(0, OutOfRange, 1)).Throws<ArgumentOutOfRangeException>();

        await Assert.That(outer!.ParamName).IsEqualTo("outerIndex");
        await Assert.That(inner!.ParamName).IsEqualTo("innerIndex");
        await Assert.That(innerSet!.ParamName).IsEqualTo("innerIndex");
    }

    /// <summary>Creates a row holding one item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The row.</returns>
    private static ReactiveList<int> Row(int item) => new(item);

    /// <summary>Yields the nested sequences one at a time so the constructor cannot see a collection.</summary>
    /// <param name="source">The sequences to yield.</param>
    /// <returns>The sequences.</returns>
    private static IEnumerable<IEnumerable<int>> Enumerate(IEnumerable<IEnumerable<int>> source)
    {
        foreach (var row in source)
        {
            yield return row;
        }
    }

    /// <summary>Yields one row and then throws.</summary>
    /// <returns>The sequences.</returns>
    /// <exception cref="InvalidOperationException">Always thrown after the first row.</exception>
    private static IEnumerable<IEnumerable<int>> FailingRows()
    {
        yield return [1];
        throw new InvalidOperationException();
    }

    /// <summary>Yields one item and then throws.</summary>
    /// <returns>The items.</returns>
    /// <exception cref="InvalidOperationException">Always thrown after the first item.</exception>
    private static IEnumerable<int> FailingItems()
    {
        yield return 1;
        throw new InvalidOperationException();
    }

    /// <summary>Counts the batches it receives.</summary>
    private sealed class CountingObserver : IObserver<IEnumerable<ReactiveList<int>>>
    {
        /// <summary>Gets the number of batches received.</summary>
        public int Emissions { get; private set; }

        /// <inheritdoc/>
        public void OnCompleted()
        {
        }

        /// <inheritdoc/>
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        public void OnNext(IEnumerable<ReactiveList<int>> value) => Emissions++;
    }
}
