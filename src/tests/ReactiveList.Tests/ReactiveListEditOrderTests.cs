// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that <see cref="ReactiveList{T}.Edit"/> announces edits that only change the order of the items.</summary>
public class ReactiveListEditOrderTests
{
    /// <summary>The value the edit both adds and removes. It fails the view filter.</summary>
    private const int Cancelled = 3;

    /// <summary>Values divisible by this number fail the view filter.</summary>
    private const int FilterDivisor = 3;

    /// <summary>The initial items.</summary>
    private static readonly int[] Initial = [Cancelled, 2, 1, 4];

    /// <summary>An edit that adds and removes the same value reorders the list and still reaches the views.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Edit_ReorderingWithoutNetChange_NotifiesViews()
    {
        using var list = new ReactiveList<int>();
        list.AddRange(Initial);
        using var view = list.CreateView(static value => value % FilterDivisor != 0, Sequencer.Immediate, 0);

        list.Edit(static edit =>
        {
            edit.Add(Cancelled);
            _ = edit.Remove(Cancelled);
        });
        list.Move(1, 0);
        list.Add(ViewFuzzSupport.Sentinel);

        await ViewFuzzSupport.SettleAsync(() => view.Items.Contains(ViewFuzzSupport.Sentinel));
        await Assert.That(view.Items.ToArray()).IsEquivalentTo(list.Where(static value => value % FilterDivisor != 0).ToArray(), CollectionOrdering.Matching);
    }

    /// <summary>An edit that only reorders raises one reset on the list and a stream that rebuilds the order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Edit_ReorderingWithoutNetChange_RaisesCollectionChangedAndStream()
    {
        using var list = new ReactiveList<int>(Initial);
        var resets = 0;
        list.CollectionChanged += (_, _) => resets++;
        var actions = new List<CacheAction>();
        using var subscription = list.Stream.Subscribe(notification => actions.Add(notification.Action));

        list.Edit(static edit =>
        {
            edit.Add(Cancelled);
            _ = edit.Remove(Cancelled);
        });

        await Assert.That(resets).IsEqualTo(1);
        await Assert.That(actions.ToArray()).IsEquivalentTo([CacheAction.Cleared, CacheAction.BatchAdded], CollectionOrdering.Matching);
    }

    /// <summary>An edit with no net effect announces nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Edit_WithNoNetEffect_AnnouncesNothing()
    {
        using var list = new ReactiveList<int>(Initial);
        var notifications = 0;
        using var subscription = list.Stream.Subscribe(_ => notifications++);

        list.Edit(static edit =>
        {
            edit.Add(Cancelled);
            edit.RemoveAt(edit.Count - 1);
        });

        await Assert.That(notifications).IsEqualTo(0);
    }
}
