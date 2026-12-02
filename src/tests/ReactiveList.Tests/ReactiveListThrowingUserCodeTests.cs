// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>User equality code that throws in the middle of an operation must neither corrupt the list nor leave a change unannounced.</summary>
public sealed class ReactiveListThrowingUserCodeTests
{
    /// <summary>The number of requested items that selects the hashing removal path.</summary>
    private const int HashedRemovalSize = 12;

    /// <summary>The first item name.</summary>
    private const string Alpha = "alpha";

    /// <summary>The second item name.</summary>
    private const string Beta = "beta";

    /// <summary>The third item name.</summary>
    private const string Gamma = "gamma";

    /// <summary>The name of the item that replaces the second one.</summary>
    private const string Replacement = "replacement";

    /// <summary>The name of the item that a removal asks for.</summary>
    private const string Wanted = "wanted";

    /// <summary>An edit whose difference calculation throws is still committed and announced, and the exception reaches the caller.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Edit_WhenEqualityThrowsWhileComparing_CommitsAndAnnouncesTheEdit()
    {
        var (first, second, third, other) = Create(Alpha, Beta, Gamma, Replacement);
        using var list = new ReactiveList<ThrowingEqualityItem>([first, second, third]);
        using var replica = new VersionedListReplica<ThrowingEqualityItem>(list);
        var versionBefore = list.Version;
        other.Failure.OnHash = true;

        Action edit = () => list.Edit(editor => editor[1] = other);

        await Assert.That(edit).Throws<InvalidOperationException>();
        await Assert.That(Names(list.ToArray())).IsEquivalentTo([Alpha, Replacement, Gamma], CollectionOrdering.Matching);
        await Assert.That(list.Count).IsEqualTo(TestData.TestValueThree);
        await Assert.That(list.Version).IsGreaterThan(versionBefore);
        await Assert.That(Names(replica.Snapshot())).IsEquivalentTo([Alpha, Replacement, Gamma], CollectionOrdering.Matching);
    }

    /// <summary>Releasing a deferral whose difference calculation throws still announces the scope and leaves the list usable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeferralRelease_WhenEqualityThrowsWhileComparing_AnnouncesTheScope()
    {
        var (first, second, third, other) = Create(Alpha, Beta, Gamma, Replacement);
        using var list = new ReactiveList<ThrowingEqualityItem>([first, second, third]);
        using var replica = new VersionedListReplica<ThrowingEqualityItem>(list);
        var deferral = list.DeferNotifications();
        list[1] = other;
        other.Failure.OnHash = true;

        Action release = deferral.Dispose;

        await Assert.That(release).Throws<InvalidOperationException>();
        await Assert.That(Names(replica.Snapshot())).IsEquivalentTo([Alpha, Replacement, Gamma], CollectionOrdering.Matching);

        other.Failure.OnHash = false;
        list.Add(new("delta"));
        await Assert.That(Names(replica.Snapshot())).IsEquivalentTo([Alpha, Replacement, Gamma, "delta"], CollectionOrdering.Matching);
    }

    /// <summary>A hash code that throws part-way through a hashed removal leaves the list exactly as it was.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemoveRange_WhenHashingThrowsPartWay_LeavesTheListUnchanged()
    {
        var (first, wanted, third, last) = Create(Alpha, Wanted, Beta, Gamma);
        using var list = new ReactiveList<ThrowingEqualityItem>([first, wanted, third, last]);
        using var replica = new VersionedListReplica<ThrowingEqualityItem>(list);
        var versionBefore = list.Version;
        var requested = new List<ThrowingEqualityItem> { new(Wanted) };
        for (var i = 0; i < HashedRemovalSize; i++)
        {
            requested.Add(new($"missing{i}"));
        }

        last.Failure.OnHash = true;
        Action remove = () => list.Remove(requested);

        await Assert.That(remove).Throws<InvalidOperationException>();
        await Assert.That(Names(list.ToArray())).IsEquivalentTo([Alpha, Wanted, Beta, Gamma], CollectionOrdering.Matching);
        await Assert.That(list.Count).IsEqualTo(list.ToArray().Length);
        await Assert.That(list.Version).IsEqualTo(versionBefore);
        await Assert.That(Names(replica.Snapshot())).IsEquivalentTo([Alpha, Wanted, Beta, Gamma], CollectionOrdering.Matching);
    }

    /// <summary>An equality check that throws part-way through a short removal leaves the list exactly as it was.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemoveRange_WhenEqualsThrowsPartWayOnTheScanPath_LeavesTheListUnchanged()
    {
        var (first, wanted, third, last) = Create(Alpha, Wanted, Beta, Gamma);
        using var list = new ReactiveList<ThrowingEqualityItem>([first, wanted, third, last]);
        last.Failure.OnEquals = true;

        Action remove = () => list.Remove([new ThrowingEqualityItem(Wanted), new ThrowingEqualityItem("never")]);

        await Assert.That(remove).Throws<InvalidOperationException>();
        await Assert.That(Names(list.ToArray())).IsEquivalentTo([Alpha, Wanted, Beta, Gamma], CollectionOrdering.Matching);
        await Assert.That(list.Count).IsEqualTo(list.ToArray().Length);
    }

    /// <summary>Creates four items with the given names.</summary>
    /// <param name="first">The first name.</param>
    /// <param name="second">The second name.</param>
    /// <param name="third">The third name.</param>
    /// <param name="fourth">The fourth name.</param>
    /// <returns>The items.</returns>
    private static (ThrowingEqualityItem First, ThrowingEqualityItem Second, ThrowingEqualityItem Third, ThrowingEqualityItem Fourth) Create(
        string first,
        string second,
        string third,
        string fourth) => (new(first), new(second), new(third), new(fourth));

    /// <summary>Projects the names of items.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The names.</returns>
    private static string[] Names(ThrowingEqualityItem[] items) => [.. items.Select(static item => item.Name)];
}
