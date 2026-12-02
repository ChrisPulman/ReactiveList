// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how <see cref="GroupedViewEngine{T, TKey}"/> finds items whose group key changed and groups created inside a silent batch.</summary>
public sealed class GroupedViewEngineTests
{
    /// <summary>The key of the first group.</summary>
    private const int FirstKey = 1;

    /// <summary>The key of the second group.</summary>
    private const int SecondKey = 2;

    /// <summary>The key a changed item moves to.</summary>
    private const int MovedKey = 5;

    /// <summary>The key of a group that does not exist yet.</summary>
    private const int NewKey = 8;

    /// <summary>The number of members of a group that holds two items.</summary>
    private const int PairSize = 2;

    /// <summary>The number of groups the initial values form.</summary>
    private const int GroupCount = 2;

    /// <summary>The divisor that turns a value into a group key.</summary>
    private const int KeyDivisor = 10;

    /// <summary>The values the source starts with.</summary>
    private static readonly int[] _initialValues = [FirstKey, SecondKey, FirstKey + KeyDivisor];

    /// <summary>Verifies a replacement of an item the groups do not hold adds the new item.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemReplaced_PreviousNotInGroups_AddsTheNewItem()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.ItemReplaced(0, new(NewKey), new(NewKey));

            await Assert.That(engine.ContainsKey(NewKey)).IsTrue();
        }
    }

    /// <summary>Verifies a refreshed item that the groups do not hold is added.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_ItemNotInGroups_AddsIt()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.ItemRefreshed(0, new(NewKey));
            engine.ItemRefreshed(0, new(SecondKey));

            await Assert.That(engine.ContainsKey(NewKey)).IsTrue();
            await Assert.That(engine.GetItems(SecondKey).Count).IsEqualTo(PairSize);
        }
    }

    /// <summary>Verifies a refreshed item keeps its group while its key is unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_KeyUnchanged_StaysInItsGroup()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.ItemRefreshed(0, list[0]);

            await Assert.That(engine.GetItems(FirstKey).Count).IsEqualTo(PairSize);
        }
    }

    /// <summary>Verifies a refreshed item whose key changed is found in its old group and moved.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_KeyChanged_MovesToTheNewGroup()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            list[0].Value = MovedKey;

            engine.ItemRefreshed(0, list[0]);

            await Assert.That(engine.GetItems(FirstKey).Count).IsEqualTo(1);
            await Assert.That(engine.GetItems(MovedKey).Count).IsEqualTo(1);
        }
    }

    /// <summary>Verifies a removal of an item that no group holds changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRemoved_ItemNotInGroups_ChangesNothing()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.ItemRemoved(0, new(NewKey));

            await Assert.That(engine.Count).IsEqualTo(GroupCount);
        }
    }

    /// <summary>Verifies a group created inside a silent batch is silent too and announced when the batch ends.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BatchStarted_NewGroupInsideSilentBatch_IsAnnouncedByTheReset()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.ResetLimit = 0;
            engine.BatchStarted(1);
            engine.ItemReplaced(0, new(NewKey), new(NewKey));
            List<NotifyCollectionChangedAction> actions = [];
            ((INotifyCollectionChanged)engine.GetItems(NewKey)).CollectionChanged += (_, args) => actions.Add(args.Action);

            engine.BatchEnded();

            await Assert.That(actions).IsEquivalentTo([NotifyCollectionChangedAction.Reset]);
        }
    }

    /// <summary>Creates a list of the initial values and an engine that groups it by the last digit.</summary>
    /// <returns>The list and the engine.</returns>
    private static (ReactiveList<MutableValue> List, GroupedViewEngine<MutableValue, int> Engine) Create()
    {
        ReactiveList<MutableValue> list = [];
        foreach (var value in _initialValues)
        {
            list.Add(new(value));
        }

        return (list, new(list, static item => item.Value % KeyDivisor));
    }
}
