// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that <see cref="RangeObservableCollection{T}"/> raises one reset per range change and nothing for no-ops.</summary>
public class RangeObservableCollectionTests
{
    /// <summary>The value inserted by the tests.</summary>
    private const int Inserted = 7;

    /// <summary>The number of range changes that do something in the second test.</summary>
    private const int ResetCount = 4;

    /// <summary>Empty range operations and clearing an empty collection raise nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyOperations_RaiseNoNotification()
    {
        RangeObservableCollection<int> collection = [];
        var raised = 0;
        collection.CollectionChanged += (_, _) => raised++;

        collection.InsertRange(0, []);
        collection.RemoveRange(0, 0);
        collection.ClearIfNotEmpty();
        collection.ReplaceAll([]);

        await Assert.That(raised).IsEqualTo(0);
    }

    /// <summary>Each range change that does something raises exactly one reset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RangeOperations_RaiseOneResetEach()
    {
        RangeObservableCollection<int> collection = [];
        var raised = 0;
        collection.CollectionChanged += (_, _) => raised++;

        collection.InsertRange(0, [1, Inserted]);
        collection.RemoveRange(0, 1);
        collection.ReplaceAll([Inserted, Inserted]);
        collection.ClearIfNotEmpty();

        await Assert.That(raised).IsEqualTo(ResetCount);
        await Assert.That(collection).IsEmpty();
    }
}
