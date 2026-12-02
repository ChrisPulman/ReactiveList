// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies silent batches, population and disposal gating of <see cref="BatchObservableCollection{T}"/>.</summary>
public sealed class BatchObservableCollectionTests
{
    /// <summary>The first item the collections start with.</summary>
    private const int First = 1;

    /// <summary>The second item the collections start with.</summary>
    private const int Second = 2;

    /// <summary>The third item the collections start with.</summary>
    private const int Third = 3;

    /// <summary>An item inserted at the front.</summary>
    private const int Inserted = 9;

    /// <summary>An item written over an existing one.</summary>
    private const int Replacement = 10;

    /// <summary>The index of the last of the starting items.</summary>
    private const int LastIndex = 2;

    /// <summary>An item added to the collection after it was emptied.</summary>
    private const int FinalItem = 5;

    /// <summary>Verifies every kind of change applied silently is announced by one reset when the batch ends.</summary>
    /// <param name="synchronizeReads">Whether the collection publishes snapshots for other threads.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EndBatch_AfterSilentChanges_RaisesOneReset(bool synchronizeReads)
    {
        var collection = new BatchObservableCollection<int>(synchronizeReads);
        collection.Add(First);
        collection.Add(Second);
        collection.Add(Third);
        List<NotifyCollectionChangedAction> actions = [];
        ((INotifyCollectionChanged)collection).CollectionChanged += (_, args) => actions.Add(args.Action);

        collection.BeginQuiet();
        collection.Insert(0, Inserted);
        collection[1] = Replacement;
        collection.Move(0, LastIndex);
        collection.RemoveAt(1);
        collection.Clear();
        collection.Add(FinalItem);

        await Assert.That(actions).IsEmpty();

        collection.EndBatch();

        await Assert.That(actions).IsEquivalentTo([NotifyCollectionChangedAction.Reset]);
        await Assert.That(collection).IsEquivalentTo([FinalItem], CollectionOrdering.Matching);
    }

    /// <summary>Verifies a batch that ends after the gate closed raises nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EndBatch_GateClosed_RaisesNothing()
    {
        var gate = new DisposalGate();
        var collection = new BatchObservableCollection<int> { Gate = gate };
        var raised = 0;
        ((INotifyCollectionChanged)collection).CollectionChanged += (_, _) => raised++;
        collection.BeginQuiet();
        collection.Add(First);
        gate.Close();

        collection.EndBatch();

        await Assert.That(raised).IsEqualTo(0);
    }

    /// <summary>Verifies populating adds the items without raising an event.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Populate_Items_AddsThemWithoutEvents()
    {
        var collection = new BatchObservableCollection<int>();
        var raised = 0;
        ((INotifyCollectionChanged)collection).CollectionChanged += (_, _) => raised++;

        collection.Populate([First, Second, Third]);

        await Assert.That(collection).IsEquivalentTo([First, Second, Third], CollectionOrdering.Matching);
        await Assert.That(raised).IsEqualTo(0);
    }
}
