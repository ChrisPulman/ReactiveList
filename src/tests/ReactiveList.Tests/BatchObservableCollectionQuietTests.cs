// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that <see cref="BatchObservableCollection{T}"/> applies changes silently during a quiet batch and raises one reset at its end.</summary>
public class BatchObservableCollectionQuietTests
{
    /// <summary>The value inserted at the front.</summary>
    private const int Front = 9;

    /// <summary>The value written over the first position.</summary>
    private const int Replacement = 5;

    /// <summary>The index the first item is moved to.</summary>
    private const int MoveTarget = 2;

    /// <summary>Every kind of change made while quiet raises nothing until the batch ends, then one reset.</summary>
    /// <param name="synchronizeReads">Whether the collection publishes reads from other threads.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task QuietBatch_AllChangeKinds_RaiseOneResetAtTheEnd(bool synchronizeReads)
    {
        BatchObservableCollection<int> collection = new(synchronizeReads);
        collection.Populate([1, MoveTarget, MoveTarget + 1]);
        var raised = 0;
        collection.CollectionChanged += (_, _) => raised++;
        collection.BeginQuiet();

        collection.Insert(0, Front);
        collection.RemoveAt(0);
        collection[0] = Replacement;
        collection.Move(0, MoveTarget);
        collection.Clear();
        var quietEvents = raised;
        collection.EndBatch();

        await Assert.That(quietEvents).IsEqualTo(0);
        await Assert.That(raised).IsEqualTo(1);
        await Assert.That(collection.Count).IsEqualTo(0);
    }

    /// <summary>A quiet batch that ends after the owning gate closed raises nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EndBatch_GateClosedDuringQuietBatch_RaisesNothing()
    {
        DisposalGate gate = new();
        BatchObservableCollection<int> collection = new() { Gate = gate };
        var raised = 0;
        collection.CollectionChanged += (_, _) => raised++;
        collection.BeginQuiet();
        collection.Insert(0, Front);

        gate.Close();
        collection.EndBatch();

        await Assert.That(raised).IsEqualTo(0);
    }
}
