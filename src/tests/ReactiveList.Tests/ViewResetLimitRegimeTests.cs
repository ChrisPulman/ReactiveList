// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies the batch reset limit is the only thing that turns a batch into a reset, on both sides of the limit, for every list view kind.</summary>
public sealed class ViewResetLimitRegimeTests
{
    /// <summary>The number of items in the batch, which is above the size a fixed internal threshold would have used.</summary>
    private const int BatchSize = 100;

    /// <summary>A limit below the batch size.</summary>
    private const int SmallLimit = 10;

    /// <summary>The number of groups the grouped view splits the items into.</summary>
    private const int GroupCount = 4;

    /// <summary>The index of the first batch item in the source.</summary>
    private const int FirstBatchIndex = GroupCount;

    /// <summary>The items the source holds before the batch, one per group.</summary>
    private static readonly int[] Seed = [0, 1, 2, 3];

    /// <summary>The view kinds checked.</summary>
    public enum ViewKind
    {
        /// <summary>A filtered view.</summary>
        Filtered = 0,

        /// <summary>A sorted view.</summary>
        Sorted = 1,

        /// <summary>A dynamic view.</summary>
        Dynamic = 2,

        /// <summary>A view over a source.</summary>
        SourceView = 3,

        /// <summary>A grouped view.</summary>
        Grouped = 4,
    }

    /// <summary>The limit regimes checked.</summary>
    public enum LimitRegime
    {
        /// <summary>The limit was left at its default.</summary>
        Default = 0,

        /// <summary>The limit equals the batch size, so the batch is within it.</summary>
        WithinLimit = 1,

        /// <summary>The limit is below the batch size.</summary>
        OverLimit = 2,
    }

    /// <summary>A batch add raises one notification per item unless it is larger than the limit, and then raises one reset per changed collection.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BatchAdd_NotificationShapeFollowsTheLimit()
    {
        foreach (var kind in Enum.GetValues<ViewKind>())
        {
            foreach (var regime in Enum.GetValues<LimitRegime>())
            {
                using var list = new ReactiveList<int>();
                list.AddRange(Seed);
                using var probe = Create(kind, list, regime);
                var actions = new List<NotifyCollectionChangedAction>();
                probe.Watch((_, args) => actions.Add(args.Action));

                list.AddRange(Batch());

                await AssertShapeAsync(actions, kind, regime, NotifyCollectionChangedAction.Add);
                await Assert.That(probe.Values()).IsEquivalentTo(Expected(0, Seed.Length + BatchSize), CollectionOrdering.Matching);
            }
        }
    }

    /// <summary>A batch removed by position follows the same limit rules.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BatchRemoveByPosition_NotificationShapeFollowsTheLimit()
    {
        foreach (var kind in Enum.GetValues<ViewKind>())
        {
            foreach (var regime in Enum.GetValues<LimitRegime>())
            {
                using var list = new ReactiveList<int>();
                list.AddRange(Seed);
                list.AddRange(Batch());
                using var probe = Create(kind, list, regime);
                var actions = new List<NotifyCollectionChangedAction>();
                probe.Watch((_, args) => actions.Add(args.Action));

                list.RemoveRange(FirstBatchIndex, BatchSize);

                await AssertShapeAsync(actions, kind, regime, NotifyCollectionChangedAction.Remove);
                await Assert.That(probe.Values()).IsEquivalentTo(Expected(0, Seed.Length), CollectionOrdering.Matching);
            }
        }
    }

    /// <summary>A batch removed by value follows the same limit rules.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BatchRemoveByValue_NotificationShapeFollowsTheLimit()
    {
        foreach (var kind in Enum.GetValues<ViewKind>())
        {
            foreach (var regime in Enum.GetValues<LimitRegime>())
            {
                using var list = new ReactiveList<int>();
                list.AddRange(Seed);
                list.AddRange(Batch());
                using var probe = Create(kind, list, regime);
                var actions = new List<NotifyCollectionChangedAction>();
                probe.Watch((_, args) => actions.Add(args.Action));

                list.Remove(Batch().AsEnumerable());

                await AssertShapeAsync(actions, kind, regime, NotifyCollectionChangedAction.Remove);
                await Assert.That(probe.Values()).IsEquivalentTo(Expected(0, Seed.Length), CollectionOrdering.Matching);
            }
        }
    }

    /// <summary>Gets the batch values, which follow the seed values.</summary>
    /// <returns>The values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int[] Batch() => Expected(Seed.Length, BatchSize);

    /// <summary>Gets a run of consecutive values.</summary>
    /// <param name="first">The first value.</param>
    /// <param name="count">The number of values.</param>
    /// <returns>The values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int[] Expected(int first, int count) => [.. Enumerable.Range(first, count)];

    /// <summary>Checks the notifications raised for a batch.</summary>
    /// <param name="actions">The notifications raised.</param>
    /// <param name="kind">The view kind.</param>
    /// <param name="regime">The limit regime.</param>
    /// <param name="perItem">The action expected once per item when the batch is within the limit.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertShapeAsync(List<NotifyCollectionChangedAction> actions, ViewKind kind, LimitRegime regime, NotifyCollectionChangedAction perItem)
    {
        if (regime != LimitRegime.OverLimit)
        {
            await Assert.That(actions.Count).IsEqualTo(BatchSize);
            await Assert.That(actions.TrueForAll(action => action == perItem)).IsTrue();
            return;
        }

        // One reset per collection the batch changed: the view's own collection, or each of the groups.
        var expected = kind == ViewKind.Grouped ? GroupCount : 1;
        await Assert.That(actions.Count).IsEqualTo(expected);
        await Assert.That(actions.TrueForAll(static action => action == NotifyCollectionChangedAction.Reset)).IsTrue();
    }

    /// <summary>Creates a view with its limit set for a regime.</summary>
    /// <param name="kind">The view kind.</param>
    /// <param name="list">The source list.</param>
    /// <param name="regime">The limit regime.</param>
    /// <returns>The probe over the view.</returns>
    private static ViewProbe Create(ViewKind kind, ReactiveList<int> list, LimitRegime regime)
    {
        var limit = regime switch
        {
            LimitRegime.WithinLimit => BatchSize,
            LimitRegime.OverLimit => SmallLimit,
            _ => int.MaxValue,
        };

        switch (kind)
        {
            case ViewKind.Filtered:
            {
                var view = new FilteredReactiveView<int>(list, static _ => true, Sequencer.Immediate, TimeSpan.Zero) { BatchResetLimit = limit };
                return ViewProbe.ForList(view, view.Items);
            }

            case ViewKind.Sorted:
            {
                var view = new SortedReactiveView<int>(list, Comparer<int>.Default, Sequencer.Immediate, TimeSpan.Zero) { BatchResetLimit = limit };
                return ViewProbe.ForList(view, view.Items);
            }

            case ViewKind.Dynamic:
            {
                var filters = new BehaviorSignal<Func<int, bool>>(static _ => true);
                var view = new DynamicReactiveView<int>(list, filters, TimeSpan.Zero, Sequencer.Immediate) { BatchResetLimit = limit };
                return ViewProbe.ForList(new DisposePair(view, filters), view.Items);
            }

            case ViewKind.SourceView:
            {
                var view = new ReactiveView<int>(list, static _ => true, TimeSpan.Zero, Sequencer.Immediate) { BatchResetLimit = limit };
                return ViewProbe.ForList(view, view.Items);
            }

            default:
            {
                var view = new GroupedReactiveView<int, int>(list, static value => value % GroupCount, Sequencer.Immediate, TimeSpan.Zero) { BatchResetLimit = limit };
                return ViewProbe.ForGroups(view);
            }
        }
    }

    /// <summary>A view under test.</summary>
    private sealed class ViewProbe : IDisposable
    {
        /// <summary>The view to dispose.</summary>
        private readonly IDisposable _view;

        /// <summary>Reads the items, sorted.</summary>
        private readonly Func<int[]> _values;

        /// <summary>Subscribes to every collection the view publishes changes on.</summary>
        private readonly Action<NotifyCollectionChangedEventHandler> _watch;

        /// <summary>Initializes a new instance of the <see cref="ViewProbe"/> class.</summary>
        /// <param name="view">The view to dispose.</param>
        /// <param name="values">Reads the items, sorted.</param>
        /// <param name="watch">Subscribes to every collection the view publishes changes on.</param>
        private ViewProbe(IDisposable view, Func<int[]> values, Action<NotifyCollectionChangedEventHandler> watch)
        {
            _view = view;
            _values = values;
            _watch = watch;
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => _view.Dispose();

        /// <summary>Creates a probe over a view that publishes one collection.</summary>
        /// <param name="view">The view to dispose.</param>
        /// <param name="items">The collection.</param>
        /// <returns>The probe.</returns>
        internal static ViewProbe ForList(IDisposable view, ReadOnlyObservableCollection<int> items) =>
            new(view, () => ViewFuzzSupport.Sorted(items), handler => ((INotifyCollectionChanged)items).CollectionChanged += handler);

        /// <summary>Creates a probe over a grouped view, watching the group collection and every group present now.</summary>
        /// <param name="view">The view.</param>
        /// <returns>The probe.</returns>
        internal static ViewProbe ForGroups(GroupedReactiveView<int, int> view) =>
            new(
                view,
                () => ViewFuzzSupport.Sorted(view.Groups.SelectMany(static group => group.Items)),
                handler =>
                {
                    ((INotifyCollectionChanged)view.Groups).CollectionChanged += handler;
                    foreach (var group in view.Groups)
                    {
                        ((INotifyCollectionChanged)group.Items).CollectionChanged += handler;
                    }
                });

        /// <summary>Reads the items, sorted.</summary>
        /// <returns>The items.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int[] Values() => _values();

        /// <summary>Subscribes to every collection the view publishes changes on.</summary>
        /// <param name="handler">The handler.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Watch(NotifyCollectionChangedEventHandler handler) => _watch(handler);
    }

    /// <summary>Disposes a view and the signal that feeds it.</summary>
    /// <param name="view">The view.</param>
    /// <param name="signal">The signal.</param>
    private sealed class DisposePair(IDisposable view, IDisposable signal) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose()
        {
            view.Dispose();
            signal.Dispose();
        }
    }
}
