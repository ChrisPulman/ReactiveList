// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the non-generic and option members of <see cref="ReactiveList{T}"/>.</summary>
public class ReactiveListNonGenericContractTests
{
    /// <summary>The number of requested items that is larger than the small-removal threshold.</summary>
    private const int LargeRequest = 12;

    /// <summary>The options set at initialization are the ones the list reports.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Options_Init_ReportsTheGivenOptions()
    {
        var options = ReactiveSourceOptions.Default;
        using ReactiveList<int> list = new() { Options = options };

        await Assert.That(list.Options).IsSameReferenceAs(options);
        await Assert.That(static () => new ReactiveList<int> { Options = null! }).Throws<ArgumentNullException>();
    }

    /// <summary>Copying to a non-generic array of an unrelated element type is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyTo_UnrelatedArrayType_Throws()
    {
        using ReactiveList<string> list = ["a"];

        await Assert.That(() => list.CopyTo((Array)new int[1], 0)).Throws<ArgumentException>();
    }

    /// <summary>A null inserted through the non-generic list is accepted by a list of references.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Insert_NullThroughNonGenericList_AddsNullForReferenceTypes()
    {
        using ReactiveList<string> list = [];

        list.Insert(0, (object?)null);

        await Assert.That(list.Count).IsEqualTo(1);
        await Assert.That(list[0]).IsNull();
    }

    /// <summary>Removing many items that include a null still removes the matching occurrences.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Remove_ManyItemsIncludingNull_RemovesMatches()
    {
        using ReactiveList<string> list = [];
        var requested = new string[LargeRequest];
        for (var i = 0; i < LargeRequest; i++)
        {
            requested[i] = $"item{i}";
            list.Add(requested[i]);
        }

        list.Add(null!);
        requested[0] = null!;

        list.Remove(requested);

        await Assert.That(list.Count).IsEqualTo(1);
        await Assert.That(list[0]).IsEqualTo("item0");
    }
}
