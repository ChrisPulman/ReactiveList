// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>
/// Quarantined: documents a defect in <c>ReactiveList.Edit</c>, which lives outside the view area. Edit publishes the
/// multiset difference before and after the edit, so an edit that reorders items without changing their multiset
/// publishes nothing and every ordered view drifts from the source.
/// </summary>
public class ReactiveListEditOrderQuarantineTests
{
    /// <summary>The value the edit both adds and removes. It fails the view filter.</summary>
    private const int Cancelled = 3;

    /// <summary>Values divisible by this number fail the view filter.</summary>
    private const int FilterDivisor = 3;

    /// <summary>The initial items.</summary>
    private static readonly int[] Initial = [Cancelled, 2, 1, 4];

    /// <summary>An edit that adds and removes the same value reorders the list but raises no notification.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Skip("Quarantined: ReactiveList.Edit publishes no notification when an edit reorders items without changing the multiset.")]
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
}
