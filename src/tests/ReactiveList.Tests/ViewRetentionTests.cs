// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>
/// Proves a disposed view, its collections and every item removed from its source become unreachable while the source
/// stays alive, and that a disposed view raises nothing further.
/// </summary>
public sealed class ViewRetentionTests
{
    /// <summary>The name of the secondary index.</summary>
    private const string IndexName = "parity";

    /// <summary>The number of items added before the view is built.</summary>
    private const int SeedCount = 20;

    /// <summary>The number of items added in one batch.</summary>
    private const int BatchCount = 40;

    /// <summary>The first identifier of the batch items.</summary>
    private const int BatchFirst = 100;

    /// <summary>The first identifier of the items added after disposal.</summary>
    private const int LateFirst = 200;

    /// <summary>The identifier of the single item added after disposal.</summary>
    private const int LateSingle = 300;

    /// <summary>The first identifier of the untracked items that replace the list's last removal batch.</summary>
    private const int FlushFirst = 400;

    /// <summary>The number of untracked items that replace the list's last removal batch.</summary>
    private const int FlushCount = 3;

    /// <summary>The number of groups.</summary>
    private const int GroupCount = 4;

    /// <summary>The size of each block allocated to push the runtime into a full collection.</summary>
    private const int PressureBlockSize = 4 * 1024 * 1024;

    /// <summary>The longest time spent waiting for the full collections, in milliseconds.</summary>
    private const int PressureTimeoutMilliseconds = 3000;

    /// <summary>A window long enough that a throttled view never drains during a test.</summary>
    private static readonly TimeSpan NeverDrains = TimeSpan.FromHours(1);

    /// <summary>The block most recently allocated while applying memory pressure.</summary>
    private static byte[]? _pressure;

    /// <summary>Which view is built.</summary>
    public enum ViewCase
    {
        /// <summary>A filtered view over a reactive list.</summary>
        FilteredOverList = 0,

        /// <summary>A dynamic filtered view over a reactive list.</summary>
        DynamicFilteredOverList = 1,

        /// <summary>A sorted view over a reactive list.</summary>
        SortedOverList = 2,

        /// <summary>A grouped view over a reactive list.</summary>
        GroupedOverList = 3,

        /// <summary>A dynamic view over a reactive list.</summary>
        DynamicOverList = 4,

        /// <summary>A view over the stream of a reactive list.</summary>
        StreamOverList = 5,

        /// <summary>A dynamic view over a quaternary list.</summary>
        DynamicOverQuaternaryList = 6,

        /// <summary>A secondary index view over a quaternary list.</summary>
        IndexedOverQuaternaryList = 7,

        /// <summary>A dynamic secondary index view over a quaternary list.</summary>
        DynamicIndexedOverQuaternaryList = 8,

        /// <summary>A dynamic view over a quaternary dictionary.</summary>
        DynamicOverDictionary = 9,

        /// <summary>A secondary index view over a quaternary dictionary.</summary>
        IndexedOverDictionary = 10,

        /// <summary>A dynamic secondary index view over a quaternary dictionary.</summary>
        DynamicIndexedOverDictionary = 11,
    }

    /// <summary>Changes a source and owns what it needs.</summary>
    private interface ISourceDriver : IDisposable
    {
        /// <summary>Adds an item.</summary>
        /// <param name="item">The item.</param>
        void Add(Tracked item);

        /// <summary>Adds items in one batch.</summary>
        /// <param name="items">The items.</param>
        void AddRange(Tracked[] items);

        /// <summary>Removes an item.</summary>
        /// <param name="item">The item.</param>
        void Remove(Tracked item);

        /// <summary>Removes items in one batch.</summary>
        /// <param name="items">The items.</param>
        void RemoveRange(Tracked[] items);
    }

    /// <summary>Verifies a disposed view and every removed item are released, whether the view applied changes or still held them queued.</summary>
    /// <param name="viewCase">The view under test.</param>
    /// <param name="queued">Whether the view coalesces for so long that it never applies a change.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ViewCase.FilteredOverList, false)]
    [Arguments(ViewCase.FilteredOverList, true)]
    [Arguments(ViewCase.DynamicFilteredOverList, false)]
    [Arguments(ViewCase.DynamicFilteredOverList, true)]
    [Arguments(ViewCase.SortedOverList, false)]
    [Arguments(ViewCase.SortedOverList, true)]
    [Arguments(ViewCase.GroupedOverList, false)]
    [Arguments(ViewCase.GroupedOverList, true)]
    [Arguments(ViewCase.DynamicOverList, false)]
    [Arguments(ViewCase.DynamicOverList, true)]
    [Arguments(ViewCase.StreamOverList, false)]
    [Arguments(ViewCase.StreamOverList, true)]
    [Arguments(ViewCase.DynamicOverQuaternaryList, false)]
    [Arguments(ViewCase.DynamicOverQuaternaryList, true)]
    [Arguments(ViewCase.IndexedOverQuaternaryList, false)]
    [Arguments(ViewCase.IndexedOverQuaternaryList, true)]
    [Arguments(ViewCase.DynamicIndexedOverQuaternaryList, false)]
    [Arguments(ViewCase.DynamicIndexedOverQuaternaryList, true)]
    [Arguments(ViewCase.DynamicOverDictionary, false)]
    [Arguments(ViewCase.DynamicOverDictionary, true)]
    [Arguments(ViewCase.IndexedOverDictionary, false)]
    [Arguments(ViewCase.IndexedOverDictionary, true)]
    [Arguments(ViewCase.DynamicIndexedOverDictionary, false)]
    [Arguments(ViewCase.DynamicIndexedOverDictionary, true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DisposedView_IsReleasedWithItsRemovedItems(ViewCase viewCase, bool queued) =>
        AssertReleasedAsync(viewCase, queued ? NeverDrains : TimeSpan.Zero);

    /// <summary>Gets whether an item has an even identifier.</summary>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> for even identifiers.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsEven(Tracked item) => (item.Id & 1) == 0;

    /// <summary>Gets whether a dictionary entry has an even identifier.</summary>
    /// <param name="pair">The entry.</param>
    /// <returns><see langword="true"/> for even identifiers.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool PairIsEven(KeyValuePair<int, Tracked> pair) => IsEven(pair.Value);

    /// <summary>Gets the parity of an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The parity.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ParityOf(Tracked item) => item.Id & 1;

    /// <summary>Gets the group of an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The group.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GroupOf(Tracked item) => item.Id % GroupCount;

    /// <summary>Creates tracked items with consecutive identifiers.</summary>
    /// <param name="first">The first identifier.</param>
    /// <param name="count">The number of items.</param>
    /// <returns>The items.</returns>
    private static Tracked[] Items(int first, int count)
    {
        var items = new Tracked[count];
        for (var i = 0; i < count; i++)
        {
            items[i] = new(first + i);
        }

        return items;
    }

    /// <summary>Builds a view and the driver for its source.</summary>
    /// <param name="viewCase">The view to build.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The run.</returns>
    private static Run Create(ViewCase viewCase, TimeSpan throttle)
    {
        switch (viewCase)
        {
            case ViewCase.FilteredOverList:
            {
                var list = new ReactiveList<Tracked>();
                var view = new FilteredReactiveView<Tracked>(list, IsEven, Sequencer.Immediate, throttle);
                return new(view, view, view.Items, new ListDriver(list, null));
            }

            case ViewCase.DynamicFilteredOverList:
            {
                var list = new ReactiveList<Tracked>();
                var filters = new BehaviorSignal<Func<Tracked, bool>>(IsEven);
                var view = new DynamicFilteredReactiveView<Tracked>(list, filters, Sequencer.Immediate, throttle);
                return new(view, view, view.Items, new ListDriver(list, filters));
            }

            case ViewCase.SortedOverList:
            {
                var list = new ReactiveList<Tracked>();
                var view = new SortedReactiveView<Tracked>(list, new TrackedComparer(), Sequencer.Immediate, throttle);
                return new(view, view, view.Items, new ListDriver(list, null));
            }

            case ViewCase.GroupedOverList:
            {
                var list = new ReactiveList<Tracked>();
                var view = new GroupedReactiveView<Tracked, int>(list, GroupOf, Sequencer.Immediate, throttle);
                return new(view, view, view.Groups, new ListDriver(list, null));
            }

            case ViewCase.DynamicOverList:
            {
                var list = new ReactiveList<Tracked>();
                var filters = new BehaviorSignal<Func<Tracked, bool>>(IsEven);
                var view = new DynamicReactiveView<Tracked>(list, filters, throttle, Sequencer.Immediate);
                return new(view, view, view.Items, new ListDriver(list, filters));
            }

            case ViewCase.StreamOverList:
            {
                var list = new ReactiveList<Tracked>();
                var view = new ReactiveView<Tracked>(list.Stream, [], IsEven, throttle, Sequencer.Immediate);
                return new(view, view, view.Items, new ListDriver(list, null));
            }

            default:
            {
                return CreateQuaternary(viewCase, throttle);
            }
        }
    }

    /// <summary>Builds a view over a quaternary source and the driver for it.</summary>
    /// <param name="viewCase">The view to build.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The run.</returns>
    private static Run CreateQuaternary(ViewCase viewCase, TimeSpan throttle)
    {
        var throttleMs = (int)throttle.TotalMilliseconds;
        switch (viewCase)
        {
            case ViewCase.DynamicOverQuaternaryList:
            {
                var list = new QuaternaryList<Tracked>();
                var filters = new BehaviorSignal<Func<Tracked, bool>>(IsEven);
                var view = new DynamicReactiveView<Tracked>(list, filters, throttle, Sequencer.Immediate);
                return new(view, view, view.Items, new QuaternaryListDriver(list, filters));
            }

            case ViewCase.IndexedOverQuaternaryList:
            {
                var list = new QuaternaryList<Tracked>();
                list.AddIndex(IndexName, ParityOf);
                var view = list.CreateViewBySecondaryIndex(IndexName, 0, Sequencer.Immediate, throttleMs);
                return new(view, view, view.Items, new QuaternaryListDriver(list, null));
            }

            case ViewCase.DynamicIndexedOverQuaternaryList:
            {
                var list = new QuaternaryList<Tracked>();
                list.AddIndex(IndexName, ParityOf);
                var keys = new BehaviorSignal<int[]>([0]);
                var view = new DynamicSecondaryIndexReactiveView<Tracked, int>(list, IndexName, keys, Sequencer.Immediate, throttle);
                return new(view, view, view.Items, new QuaternaryListDriver(list, keys));
            }

            case ViewCase.DynamicOverDictionary:
            {
                var dictionary = new QuaternaryDictionary<int, Tracked>();
                var filters = new BehaviorSignal<Func<KeyValuePair<int, Tracked>, bool>>(PairIsEven);
                var view = new DynamicReactiveView<KeyValuePair<int, Tracked>>(dictionary, filters, throttle, Sequencer.Immediate);
                return new(view, view, view.Items, new DictionaryDriver(dictionary, filters));
            }

            case ViewCase.IndexedOverDictionary:
            {
                var dictionary = new QuaternaryDictionary<int, Tracked>();
                dictionary.AddValueIndex(IndexName, ParityOf);
                var view = dictionary.CreateViewBySecondaryIndex(IndexName, 0, Sequencer.Immediate, throttleMs);
                return new(view, view, view.Items, new DictionaryDriver(dictionary, null));
            }

            default:
            {
                var dictionary = new QuaternaryDictionary<int, Tracked>();
                dictionary.AddValueIndex(IndexName, ParityOf);
                var keys = new BehaviorSignal<int[]>([0]);
                var view = DynamicSecondaryIndexDictionaryReactiveView<int, Tracked>.Create(dictionary, IndexName, keys, Sequencer.Immediate, throttle);
                return new(view, view, view.Items, new DictionaryDriver(dictionary, keys));
            }
        }
    }

    /// <summary>Drives a view through its life and returns only weak references to what must be released.</summary>
    /// <param name="viewCase">The view to build.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The outcome.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Outcome Execute(ViewCase viewCase, TimeSpan throttle)
    {
        var run = Create(viewCase, throttle);
        var events = 0;
        run.Notifier.PropertyChanged += (_, _) => Interlocked.Increment(ref events);
        run.Items.CollectionChanged += (_, _) => Interlocked.Increment(ref events);

        var seed = Items(0, SeedCount);
        run.Driver.AddRange(seed);
        var singles = Items(SeedCount, SeedCount / GroupCount);
        for (var i = 0; i < singles.Length; i++)
        {
            run.Driver.Add(singles[i]);
        }

        var batch = Items(BatchFirst, BatchCount);
        run.Driver.AddRange(batch);
        var removed = new List<WeakReference>();
        RemoveEach(run, removed, seed[3], seed[4], batch[1]);
        RemoveTogether(run, removed, batch[2], batch[3], batch[4], batch[5]);

        var view = new WeakReference(run.View);
        var items = new WeakReference(run.Items);
        run.View.Dispose();
        var atDispose = Volatile.Read(ref events);

        var late = Items(LateFirst, SeedCount);
        run.Driver.AddRange(late);
        run.Driver.Add(new(LateSingle));
        RemoveEach(run, removed, late[1], seed[5]);
        RemoveTogether(run, removed, late[2], late[3], late[4]);

        // The reactive list keeps the items of its most recent batch removal, so an untracked batch replaces it and the
        // assertions below speak about the view rather than the list.
        var flush = Items(FlushFirst, FlushCount);
        run.Driver.AddRange(flush);
        run.Driver.RemoveRange(flush);

        return new(run.Driver, view, items, [.. removed], atDispose, () => Volatile.Read(ref events));
    }

    /// <summary>Removes items one at a time and tracks them weakly.</summary>
    /// <param name="run">The run.</param>
    /// <param name="removed">Receives the weak references.</param>
    /// <param name="items">The items to remove.</param>
    private static void RemoveEach(Run run, List<WeakReference> removed, params Tracked[] items)
    {
        for (var i = 0; i < items.Length; i++)
        {
            removed.Add(new(items[i]));
            run.Driver.Remove(items[i]);
        }
    }

    /// <summary>Removes items in one batch and tracks them weakly.</summary>
    /// <param name="run">The run.</param>
    /// <param name="removed">Receives the weak references.</param>
    /// <param name="items">The items to remove.</param>
    private static void RemoveTogether(Run run, List<WeakReference> removed, params Tracked[] items)
    {
        for (var i = 0; i < items.Length; i++)
        {
            removed.Add(new(items[i]));
        }

        run.Driver.RemoveRange(items);
    }

    /// <summary>Counts the weakly held objects that are still reachable.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The number of survivors, with the view and its collection counted first.</returns>
    private static string Survivors(Outcome outcome)
    {
        var survivors = new System.Text.StringBuilder();
        if (outcome.View.IsAlive)
        {
            _ = survivors.Append("view ");
        }

        if (outcome.Items.IsAlive)
        {
            _ = survivors.Append("items ");
        }

        for (var i = 0; i < outcome.Removed.Length; i++)
        {
            if (outcome.Removed[i].IsAlive)
            {
                _ = survivors.Append("removed").Append(i).Append(' ');
            }
        }

        return survivors.ToString();
    }

    /// <summary>Allocates large blocks until the runtime has collected everything unreachable or the time runs out.</summary>
    /// <param name="outcome">The outcome whose weak references are watched.</param>
    private static void CollectByPressure(Outcome outcome)
    {
        var start = Stopwatch.GetTimestamp();
        while (Survivors(outcome).Length != 0 && Stopwatch.GetElapsedTime(start).TotalMilliseconds < PressureTimeoutMilliseconds)
        {
            Volatile.Write(ref _pressure, new byte[PressureBlockSize]);
        }

        Volatile.Write(ref _pressure, null);
    }

    /// <summary>Runs a scenario and asserts the disposed view and every removed item were released.</summary>
    /// <param name="viewCase">The view to build.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task AssertReleasedAsync(ViewCase viewCase, TimeSpan throttle)
    {
        var outcome = Execute(viewCase, throttle);
        CollectByPressure(outcome);
        var leakedItems = Survivors(outcome);

        await Assert.That(leakedItems).IsEqualTo(string.Empty);
        await Assert.That(outcome.EventsNow()).IsEqualTo(outcome.EventsAtDispose);
        outcome.Driver.Dispose();
    }

    /// <summary>Changes a reactive list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="signal">A signal that feeds the view, or <see langword="null"/>.</param>
    private sealed class ListDriver(ReactiveList<Tracked> list, IDisposable? signal) : ISourceDriver
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(Tracked item) => list.Add(item);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddRange(Tracked[] items) => list.AddRange(items.AsEnumerable());

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Remove(Tracked item) => _ = list.Remove(item);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void RemoveRange(Tracked[] items) => list.Remove(items.AsEnumerable());

        /// <inheritdoc/>
        public void Dispose()
        {
            signal?.Dispose();
            list.Dispose();
        }
    }

    /// <summary>Changes a quaternary list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="signal">A signal that feeds the view, or <see langword="null"/>.</param>
    private sealed class QuaternaryListDriver(QuaternaryList<Tracked> list, IDisposable? signal) : ISourceDriver
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(Tracked item) => list.Add(item);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddRange(Tracked[] items) => list.AddRange(items);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Remove(Tracked item) => _ = list.Remove(item);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void RemoveRange(Tracked[] items) => list.RemoveRange(items);

        /// <inheritdoc/>
        public void Dispose()
        {
            signal?.Dispose();
            list.Dispose();
        }
    }

    /// <summary>Changes a quaternary dictionary keyed by identifier.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="signal">A signal that feeds the view, or <see langword="null"/>.</param>
    private sealed class DictionaryDriver(QuaternaryDictionary<int, Tracked> dictionary, IDisposable? signal) : ISourceDriver
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(Tracked item) => dictionary.AddOrUpdate(item.Id, item);

        /// <inheritdoc/>
        public void AddRange(Tracked[] items)
        {
            var pairs = new KeyValuePair<int, Tracked>[items.Length];
            for (var i = 0; i < items.Length; i++)
            {
                pairs[i] = new(items[i].Id, items[i]);
            }

            dictionary.AddRange(pairs);
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Remove(Tracked item) => _ = dictionary.Remove(item.Id);

        /// <inheritdoc/>
        public void RemoveRange(Tracked[] items)
        {
            var keys = new int[items.Length];
            for (var i = 0; i < items.Length; i++)
            {
                keys[i] = items[i].Id;
            }

            dictionary.RemoveKeys(keys);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            signal?.Dispose();
            dictionary.Dispose();
        }
    }

    /// <summary>Orders items by identifier.</summary>
    private sealed class TrackedComparer : IComparer<Tracked>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(Tracked? x, Tracked? y) => (x?.Id ?? 0).CompareTo(y?.Id ?? 0);
    }

    /// <summary>An item whose lifetime is observed.</summary>
    /// <param name="Id">The identifier.</param>
    private sealed record Tracked(int Id);

    /// <summary>A view with the driver that changes its source.</summary>
    /// <param name="View">The view.</param>
    /// <param name="Notifier">The view's property notifications.</param>
    /// <param name="Items">The view's collection notifications.</param>
    /// <param name="Driver">The driver.</param>
    private sealed record Run(IDisposable View, INotifyPropertyChanged Notifier, INotifyCollectionChanged Items, ISourceDriver Driver);

    /// <summary>What a scenario leaves behind.</summary>
    /// <param name="Driver">The driver, which keeps the source alive.</param>
    /// <param name="View">The disposed view.</param>
    /// <param name="Items">The disposed view's collection.</param>
    /// <param name="Removed">The items removed from the source.</param>
    /// <param name="EventsAtDispose">The notifications seen when the view was disposed.</param>
    /// <param name="EventsNow">Reads the notifications seen so far.</param>
    private sealed record Outcome(
        ISourceDriver Driver,
        WeakReference View,
        WeakReference Items,
        WeakReference[] Removed,
        int EventsAtDispose,
        Func<int> EventsNow);
}
