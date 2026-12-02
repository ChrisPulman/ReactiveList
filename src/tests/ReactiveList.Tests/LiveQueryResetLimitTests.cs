// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that live views honour their reset limit on both sides of it.</summary>
public class LiveQueryResetLimitTests
{
    /// <summary>The reset limit the tests set.</summary>
    private const int Limit = TestData.TestValueFive;

    /// <summary>The number of items a batch under the limit adds.</summary>
    private const int SmallBatch = TestData.TestValueThree;

    /// <summary>The number of items a batch over the limit adds.</summary>
    private const int LargeBatch = TestData.TestValueTen;

    /// <summary>The size of a window page.</summary>
    private const int Page = TestData.TestValueFour;

    /// <summary>A view starts with no reset limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Default_IsUnlimited()
    {
        using var list = new ReactiveList<LiveQueryRow>();
        using var view = list.Live.ToView(Sequencer.Immediate, 0);
        using var grouped = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);

        await Assert.That(view.BatchResetLimit).IsEqualTo(int.MaxValue);
        await Assert.That(grouped.BatchResetLimit).IsEqualTo(int.MaxValue);
    }

    /// <summary>A negative limit is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Negative_IsRejected()
    {
        using var list = new ReactiveList<LiveQueryRow>();
        using var view = list.Live.ToView(Sequencer.Immediate, 0);
        using var grouped = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);

        await Assert.That(() => view.BatchResetLimit = -1).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => grouped.BatchResetLimit = -1).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A batch over the limit raises one reset and a batch within it raises a notification per item, on every kind of source.</summary>
    /// <param name="sharded">Whether the source is a sharded list.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Batch_RaisesOneResetOnlyAboveTheLimit(bool sharded)
    {
        using var source = new SourcePair(sharded);
        using var view = source.Source.Live.Where(static r => r.Tag == 0).ToView(Sequencer.Immediate, 0);
        view.BatchResetLimit = Limit;
        var actions = new List<NotifyCollectionChangedAction>();
        view.CollectionChanged += (_, e) =>
        {
            lock (actions)
            {
                actions.Add(e.Action);
            }
        };

        source.AddRange(0, SmallBatch);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == SmallBatch);
        await Assert.That(Snapshot(actions)).DoesNotContain(NotifyCollectionChangedAction.Reset);

        source.AddRange(SmallBatch, LargeBatch);

        // A sharded source delivers on its own thread, and the view holds its new items before it raises the event.
        await TestWaitHelpers.WaitUntilAsync(() =>
            view.Count == SmallBatch + LargeBatch && Snapshot(actions).Contains(NotifyCollectionChangedAction.Reset));
        await Assert.That(Snapshot(actions).Count(static a => a == NotifyCollectionChangedAction.Reset)).IsEqualTo(1);
    }

    /// <summary>Sliding a window past the limit raises one reset, and sliding within it changes only the items that move.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WindowSlide_RaisesOneResetOnlyAboveTheLimit()
    {
        using var list = new ReactiveList<LiveQueryRow>(Enumerable.Range(0, LargeBatch * TestData.TestValueTwo).Select(static i => new LiveQueryRow(i, 0, i)));
        var skip = new Signal<int>();
        using var view = list.Live.OrderBy(static r => r.Rank).Skip(skip).Take(Page).ToView(Sequencer.Immediate, 0);
        view.BatchResetLimit = Page - 1;
        skip.OnNext(0);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == Page);
        var actions = new List<NotifyCollectionChangedAction>();
        view.CollectionChanged += (_, e) => actions.Add(e.Action);

        skip.OnNext(1);
        await TestWaitHelpers.WaitUntilAsync(() => view[0].Id == 1);
        await Assert.That(actions).DoesNotContain(NotifyCollectionChangedAction.Reset);

        actions.Clear();
        skip.OnNext(LargeBatch);
        await TestWaitHelpers.WaitUntilAsync(() => view[0].Id == LargeBatch);
        await Assert.That(actions.Count(static a => a == NotifyCollectionChangedAction.Reset)).IsEqualTo(1);
        int[] expected = [LargeBatch, LargeBatch + 1, LargeBatch + TestData.TestValueTwo, LargeBatch + TestData.TestValueThree];
        await Assert.That(view.Select(static r => r.Id).ToArray()).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>A projected view over an ordered query honours the limit it is given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ProjectedView_RaisesOneResetOnlyAboveTheLimit()
    {
        using var list = new ReactiveList<LiveQueryRow>();
        using var view = list.Live.OrderBy(static r => r.Rank).Select(static r => r.Id).ToView(Sequencer.Immediate, 0);
        view.BatchResetLimit = Limit;
        var actions = new List<NotifyCollectionChangedAction>();
        view.CollectionChanged += (_, e) => actions.Add(e.Action);

        list.AddRange(Enumerable.Range(0, SmallBatch).Select(static i => new LiveQueryRow(i, 0, i)));
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == SmallBatch);
        await Assert.That(actions).DoesNotContain(NotifyCollectionChangedAction.Reset);

        list.AddRange(Enumerable.Range(SmallBatch, LargeBatch).Select(static i => new LiveQueryRow(i, 0, i)));
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == SmallBatch + LargeBatch);
        await Assert.That(actions.Count(static a => a == NotifyCollectionChangedAction.Reset)).IsGreaterThanOrEqualTo(1);
    }

    /// <summary>Copies the recorded actions.</summary>
    /// <param name="actions">The recorded actions.</param>
    /// <returns>The copy.</returns>
    private static NotifyCollectionChangedAction[] Snapshot(List<NotifyCollectionChangedAction> actions)
    {
        lock (actions)
        {
            return [.. actions];
        }
    }

    /// <summary>An ordered list or a sharded list that tests fill the same way.</summary>
    private sealed class SourcePair : IDisposable
    {
        /// <summary>The list when the source is ordered.</summary>
        private readonly ReactiveList<LiveQueryRow>? _list;

        /// <summary>The list when the source is sharded.</summary>
        private readonly QuaternaryList<LiveQueryRow>? _sharded;

        /// <summary>Initializes a new instance of the <see cref="SourcePair"/> class.</summary>
        /// <param name="sharded">Whether the source is a sharded list.</param>
        internal SourcePair(bool sharded)
        {
            if (sharded)
            {
                _sharded = new();
            }
            else
            {
                _list = new();
            }
        }

        /// <summary>Gets the source.</summary>
        internal IReactiveSource<LiveQueryRow> Source => _list is not null ? _list : _sharded!;

        /// <inheritdoc/>
        public void Dispose()
        {
            _list?.Dispose();
            _sharded?.Dispose();
        }

        /// <summary>Adds rows with consecutive identities in one batch.</summary>
        /// <param name="first">The identity of the first row.</param>
        /// <param name="count">The number of rows.</param>
        internal void AddRange(int first, int count)
        {
            var rows = Enumerable.Range(first, count).Select(static i => new LiveQueryRow(i, 0, i)).ToArray();
            if (_list is not null)
            {
                _list.AddRange(rows);
            }
            else
            {
                _sharded!.AddRange(rows);
            }
        }
    }
}
