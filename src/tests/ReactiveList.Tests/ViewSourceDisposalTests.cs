// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies a view whose versioned source is disposed before the view drains stops quietly instead of failing on the scheduler thread.</summary>
public sealed class ViewSourceDisposalTests
{
    /// <summary>The name of the parity index.</summary>
    private const string IndexName = "parity";

    /// <summary>The index key the dictionary view selects.</summary>
    private const int OddKey = 1;

    /// <summary>The divisor of the index.</summary>
    private const int IndexKeyCount = 2;

    /// <summary>The items the source holds when a view is built.</summary>
    private static readonly int[] Existing = [1, 3, 5];

    /// <summary>The view kinds over a list source.</summary>
    public enum ListViewKind
    {
        /// <summary>A filtered engine.</summary>
        Filtered = 0,

        /// <summary>A sorted engine.</summary>
        Sorted = 1,

        /// <summary>A grouped engine.</summary>
        Grouped = 2,

        /// <summary>A view over a source.</summary>
        SourceView = 3,
    }

    /// <summary>A list view keeps its items and raises nothing when the list is disposed before the drain that needs a source read.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ListViewKind.Filtered)]
    [Arguments(ListViewKind.Sorted)]
    [Arguments(ListViewKind.Grouped)]
    [Arguments(ListViewKind.SourceView)]
    public async Task ListSourceDisposedBeforeDrain_ViewStopsQuietly(ListViewKind kind)
    {
        var inner = new QuaternaryList<int>();
        inner.AddRange(Existing);
        var source = new VersionedCountingSource<int>(inner);
        var sequencer = new ControllableSequencer();
        using var probe = CreateProbe(kind, source, sequencer);
        var events = 0;
        probe.Collection.CollectionChanged += (_, _) => Interlocked.Increment(ref events);
        var countBefore = probe.Count();

        using var delivered = new ManualResetEventSlim();
        using var watch = inner.VersionedStream.Subscribe(_ => delivered.Set());
        inner.Edit(static items => items.Add(Existing.Length));
        await TestWaitHelpers.WaitUntilAsync(() => delivered.IsSet);

        inner.Dispose();
        sequencer.RunAll();

        await Assert.That(probe.Count()).IsEqualTo(countBefore);
        await Assert.That(Volatile.Read(ref events)).IsEqualTo(0);
        await Assert.That(source.ActiveSubscriptions).IsEqualTo(0);
    }

    /// <summary>A secondary index view keeps its items and raises nothing when the dictionary is disposed before the drain.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionarySourceDisposedBeforeDrain_ViewStopsQuietly()
    {
        var dictionary = new QuaternaryDictionary<int, int>();
        dictionary.AddValueIndex(IndexName, static value => value % IndexKeyCount);
        foreach (var value in Existing)
        {
            dictionary.AddOrUpdate(value, value);
        }

        var sequencer = new ControllableSequencer();
        using var view = SecondaryIndexReactiveView<int, int>.Create(dictionary, IndexName, OddKey, sequencer, TimeSpan.Zero);
        var events = 0;
        ((INotifyCollectionChanged)view.Items).CollectionChanged += (_, _) => Interlocked.Increment(ref events);
        var countBefore = view.Count;

        using var delivered = new ManualResetEventSlim();
        using var watch = dictionary.VersionedStream.Subscribe(_ => delivered.Set());
        dictionary.Edit(static items => items[1] = Existing.Length);
        await TestWaitHelpers.WaitUntilAsync(() => delivered.IsSet);

        dictionary.Dispose();
        sequencer.RunAll();

        await Assert.That(view.Count).IsEqualTo(countBefore);
        await Assert.That(Volatile.Read(ref events)).IsEqualTo(0);
    }

    /// <summary>Builds a view of a kind.</summary>
    /// <param name="kind">The view kind.</param>
    /// <param name="source">The source.</param>
    /// <param name="sequencer">The scheduler that applies changes.</param>
    /// <returns>The probe over the view.</returns>
    private static ViewProbe CreateProbe(ListViewKind kind, VersionedCountingSource<int> source, ISequencer sequencer)
    {
        switch (kind)
        {
            case ListViewKind.Filtered:
            {
                var engine = new FilteredViewEngine<int>(source, static _ => true);
                engine.Start(TimeSpan.Zero, sequencer);
                return new(engine, engine.Filtered, () => engine.Filtered.Count);
            }

            case ListViewKind.Sorted:
            {
                var engine = new SortedViewEngine<int>(source, Comparer<int>.Default);
                engine.Start(TimeSpan.Zero, sequencer);
                return new(engine, engine.Sorted, () => engine.Sorted.Count);
            }

            case ListViewKind.Grouped:
            {
                var engine = new GroupedViewEngine<int, int>(source, static value => value);
                engine.Start(TimeSpan.Zero, sequencer);
                return new(engine, engine.Groups, () => engine.Groups.Count);
            }

            default:
            {
                var view = new ReactiveView<int>(source, static _ => true, TimeSpan.Zero, sequencer);
                return new(view, view.Items, () => view.Items.Count);
            }
        }
    }

    /// <summary>A view under test with the collection it publishes.</summary>
    /// <param name="View">The view, disposed after the test.</param>
    /// <param name="Collection">The collection whose changes are counted.</param>
    /// <param name="Count">Reads the number of items.</param>
    private sealed record ViewProbe(IDisposable View, INotifyCollectionChanged Collection, Func<int> Count) : IDisposable
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => View.Dispose();
    }
}
