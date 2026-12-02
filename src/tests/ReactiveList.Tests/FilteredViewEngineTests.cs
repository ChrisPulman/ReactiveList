// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how <see cref="FilteredViewEngine{T}"/> follows refreshed items and replaced filters.</summary>
public sealed class FilteredViewEngineTests
{
    /// <summary>The smallest value the starting filter accepts.</summary>
    private const int Threshold = 5;

    /// <summary>A value below the threshold that the first item starts with.</summary>
    private const int Low = 1;

    /// <summary>A value the starting filter accepts and the second item starts with.</summary>
    private const int Included = 6;

    /// <summary>A value below the threshold that the third item starts with.</summary>
    private const int LowThird = 3;

    /// <summary>A value the starting filter accepts.</summary>
    private const int Accepted = 9;

    /// <summary>The values the source starts with.</summary>
    private static readonly int[] _initialValues = [Low, Included, LowThird];

    /// <summary>Verifies a refreshed item enters, stays in and leaves the view as its value changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_ValueChanges_UpdatesMembership()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            list[0].Value = Accepted;
            engine.ItemRefreshed(0, list[0]);
            await Assert.That(MutableValue.Values(engine.Filtered)).IsEquivalentTo([Accepted, Included], CollectionOrdering.Matching);

            engine.ItemRefreshed(1, list[1]);
            await Assert.That(MutableValue.Values(engine.Filtered)).IsEquivalentTo([Accepted, Included], CollectionOrdering.Matching);

            list[1].Value = Low;
            engine.ItemRefreshed(1, list[1]);
            await Assert.That(MutableValue.Values(engine.Filtered)).IsEquivalentTo([Accepted], CollectionOrdering.Matching);
        }
    }

    /// <summary>Verifies a replacement filter that flips more items than the reset limit replaces the view in one step.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetFilter_FlipsMoreThanTheResetLimit_ReplacesTheView()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.Start(TimeSpan.Zero, ReactiveListScheduler.Immediate);
            engine.Filtered.ResetLimit = 1;
            List<NotifyCollectionChangedAction> actions = [];
            ((INotifyCollectionChanged)engine.Filtered).CollectionChanged += (_, args) => actions.Add(args.Action);

            engine.SetFilter(static item => item.Value < Threshold);

            await Assert.That(MutableValue.Values(engine.Filtered)).IsEquivalentTo([Low, LowThird], CollectionOrdering.Matching);
            await Assert.That(actions).IsEquivalentTo([NotifyCollectionChangedAction.Reset]);
        }
    }

    /// <summary>Creates a list of the initial values and an engine that accepts values from the threshold up.</summary>
    /// <returns>The list and the engine.</returns>
    private static (ReactiveList<MutableValue> List, FilteredViewEngine<MutableValue> Engine) Create()
    {
        ReactiveList<MutableValue> list = [];
        foreach (var value in _initialValues)
        {
            list.Add(new(value));
        }

        return (list, new(list, static item => item.Value >= Threshold));
    }
}
