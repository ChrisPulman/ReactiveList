// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies a view raises one reset for a batch larger than its limit and ends in the same state either way.</summary>
public sealed class ViewBatchResetLimitTests
{
    /// <summary>The number of generated cases per property.</summary>
    private const int Iterations = 200;

    /// <summary>The longest generated mutation sequence.</summary>
    private const int MaxOps = 25;

    /// <summary>The largest generated limit.</summary>
    private const int MaxLimit = 8;

    /// <summary>The number of items in the batch of the notification tests.</summary>
    private const int BatchSize = 10;

    /// <summary>A limit smaller than the batch.</summary>
    private const int SmallLimit = 4;

    /// <summary>Which view type is built.</summary>
    public enum LimitedView
    {
        /// <summary>A filtered view.</summary>
        Filtered = 0,

        /// <summary>A sorted view.</summary>
        Sorted = 1,

        /// <summary>A dynamic view.</summary>
        Dynamic = 2,
    }

    /// <summary>Verifies a batch larger than the limit raises exactly one reset on every view that supports the limit.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LimitedView.Filtered)]
    [Arguments(LimitedView.Sorted)]
    [Arguments(LimitedView.Dynamic)]
    public async Task BatchLargerThanLimit_RaisesOneReset(LimitedView kind)
    {
        using var list = new ReactiveList<int>();
        using var view = Create(kind, list);
        view.SetLimit(SmallLimit);
        var actions = new List<NotifyCollectionChangedAction>();
        view.Watch((_, args) => actions.Add(args.Action));

        list.AddRange(Enumerable.Range(0, BatchSize).ToArray());

        await Assert.That(actions).IsEquivalentTo([NotifyCollectionChangedAction.Reset]);
        await Assert.That(ViewFuzzSupport.Sorted(view.Items)).IsEquivalentTo(Expected(kind, 0, BatchSize), CollectionOrdering.Matching);

        actions.Clear();
        list.Remove(Enumerable.Range(0, BatchSize - 1).ToArray().AsEnumerable());
        await Assert.That(actions).IsEquivalentTo([NotifyCollectionChangedAction.Reset]);
        await Assert.That(ViewFuzzSupport.Sorted(view.Items)).IsEquivalentTo(Expected(kind, BatchSize - 1, 1), CollectionOrdering.Matching);
    }

    /// <summary>Verifies a batch within the limit and the default limit raise one notification per item.</summary>
    /// <param name="kind">The view kind.</param>
    /// <param name="limit">The limit to apply.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LimitedView.Filtered, BatchSize)]
    [Arguments(LimitedView.Filtered, int.MaxValue)]
    [Arguments(LimitedView.Sorted, BatchSize)]
    [Arguments(LimitedView.Sorted, int.MaxValue)]
    [Arguments(LimitedView.Dynamic, BatchSize)]
    [Arguments(LimitedView.Dynamic, int.MaxValue)]
    public async Task BatchWithinLimit_RaisesOneNotificationPerItem(LimitedView kind, int limit)
    {
        using var list = new ReactiveList<int>();
        using var view = Create(kind, list);
        view.SetLimit(limit);
        var actions = new List<NotifyCollectionChangedAction>();
        view.Watch((_, args) => actions.Add(args.Action));

        list.AddRange(Enumerable.Range(0, BatchSize).ToArray());

        await Assert.That(actions.Count).IsEqualTo(Expected(kind, 0, BatchSize).Length);
        await Assert.That(actions.Contains(NotifyCollectionChangedAction.Reset)).IsFalse();
    }

    /// <summary>Verifies a negative limit is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BatchResetLimit_Negative_Throws()
    {
        using var list = new ReactiveList<int>();
        using var view = new FilteredReactiveView<int>(list, static _ => true, Sequencer.Immediate, TimeSpan.Zero);
        await Assert.That(view.BatchResetLimit).IsEqualTo(int.MaxValue);
        await Assert.That(() => view.BatchResetLimit = -1).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies a view with a random limit ends with the same items as a view without one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Limit_DoesNotChangeTheFinalItems() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps), Gen.Int[0, MaxLimit], Gen.Enum<LimitedView>()),
            RunAsync,
            iter: Iterations,
            threads: 1);

    /// <summary>Applies the mutations to a list watched by a limited and an unlimited view and compares them.</summary>
    /// <param name="initial">The initial items.</param>
    /// <param name="ops">The mutations.</param>
    /// <param name="limit">The limit of the limited view.</param>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task RunAsync(int[] initial, ViewFuzzOp[] ops, int limit, LimitedView kind)
    {
        using var list = new ReactiveList<int>();
        list.AddRange(initial);
        using var limited = Create(kind, list);
        using var unlimited = Create(kind, list);
        limited.SetLimit(limit);

        // An observer that mirrors the collection from its notifications proves a reset leaves nothing out.
        var mirror = new List<int>(limited.Items);
        limited.Watch((_, args) => Mirror(mirror, limited.Items, args));

        foreach (var op in ops)
        {
            ViewFuzzSupport.Apply(list, op);
        }

        await Assert.That(ViewFuzzSupport.Copy(limited.Items)).IsEquivalentTo(ViewFuzzSupport.Copy(unlimited.Items), CollectionOrdering.Matching);
        await Assert.That(mirror).IsEquivalentTo(ViewFuzzSupport.Copy(limited.Items), CollectionOrdering.Matching);
    }

    /// <summary>Gets the items a view of a kind holds after the source holds a range of values.</summary>
    /// <param name="kind">The view kind.</param>
    /// <param name="first">The first value.</param>
    /// <param name="count">The number of values.</param>
    /// <returns>The values the view holds, sorted.</returns>
    private static int[] Expected(LimitedView kind, int first, int count)
    {
        var values = Enumerable.Range(first, count);
        return kind == LimitedView.Sorted ? [.. values] : [.. values.Where(ViewFuzzSupport.Passes)];
    }

    /// <summary>Applies a notification to a mirror of the collection.</summary>
    /// <param name="mirror">The mirror.</param>
    /// <param name="items">The collection that raised the notification.</param>
    /// <param name="args">The notification.</param>
    private static void Mirror(List<int> mirror, IReadOnlyList<int> items, NotifyCollectionChangedEventArgs args)
    {
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Add:
            {
                mirror.Insert(args.NewStartingIndex, (int)args.NewItems![0]!);
                break;
            }

            case NotifyCollectionChangedAction.Remove:
            {
                mirror.RemoveAt(args.OldStartingIndex);
                break;
            }

            case NotifyCollectionChangedAction.Replace:
            {
                mirror[args.NewStartingIndex] = (int)args.NewItems![0]!;
                break;
            }

            case NotifyCollectionChangedAction.Move:
            {
                var item = mirror[args.OldStartingIndex];
                mirror.RemoveAt(args.OldStartingIndex);
                mirror.Insert(args.NewStartingIndex, item);
                break;
            }

            default:
            {
                mirror.Clear();
                mirror.AddRange(ViewFuzzSupport.Copy(items));
                break;
            }
        }
    }

    /// <summary>Creates a view over a list.</summary>
    /// <param name="kind">The view kind.</param>
    /// <param name="list">The source list.</param>
    /// <returns>The view.</returns>
    private static LimitedHandle Create(LimitedView kind, ReactiveList<int> list)
    {
        switch (kind)
        {
            case LimitedView.Filtered:
            {
                var view = new FilteredReactiveView<int>(list, ViewFuzzSupport.Passes, Sequencer.Immediate, TimeSpan.Zero);
                return new(view, view.Items, limit => view.BatchResetLimit = limit);
            }

            case LimitedView.Sorted:
            {
                var view = new SortedReactiveView<int>(list, Comparer<int>.Default, Sequencer.Immediate, TimeSpan.Zero);
                return new(view, view.Items, limit => view.BatchResetLimit = limit);
            }

            default:
            {
                var filters = new BehaviorSignal<Func<int, bool>>(ViewFuzzSupport.Passes);
                var view = new DynamicReactiveView<int>(list, filters, TimeSpan.Zero, Sequencer.Immediate);
                return new(new DisposePair(view, filters), view.Items, limit => view.BatchResetLimit = limit);
            }
        }
    }

    /// <summary>A view with a setter for its limit.</summary>
    /// <param name="view">The view to dispose.</param>
    /// <param name="items">The view's collection.</param>
    /// <param name="setLimit">Sets the limit.</param>
    private sealed class LimitedHandle(IDisposable view, ReadOnlyObservableCollection<int> items, Action<int> setLimit) : IDisposable
    {
        /// <summary>Gets the view's collection.</summary>
        public ReadOnlyObservableCollection<int> Items => items;

        /// <summary>Sets the limit.</summary>
        /// <param name="limit">The limit.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetLimit(int limit) => setLimit(limit);

        /// <summary>Subscribes to the view's collection notifications.</summary>
        /// <param name="handler">The handler.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Watch(NotifyCollectionChangedEventHandler handler) => ((INotifyCollectionChanged)items).CollectionChanged += handler;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => view.Dispose();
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
