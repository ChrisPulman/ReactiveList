// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A clear that does not notify must still keep versioned observers equal to the list.</summary>
public sealed class ReactiveListSilentClearTests
{
    /// <summary>A versioned subscriber that copied the list before a silent clear hears a payloadless reset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VersionedStream_AfterSilentClear_ReplicaIsEmpty()
    {
        using var list = new ReactiveList<int>([1, TestData.TestValueTwo]);
        using var replica = new VersionedListReplica<int>(list);

        list.ClearWithoutDeallocation(notifyChange: false);

        await Assert.That(replica.Snapshot()).IsEmpty();
    }

    /// <summary>The silent clear announces exactly one reset, with the version of the clear and no payload.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VersionedStream_AfterSilentClear_CarriesOneVersionedReset()
    {
        using var list = new ReactiveList<int>([1, TestData.TestValueTwo]);
        var received = new List<VersionedNotification<int>>();
        using var subscription = list.VersionedStream.Subscribe(received.Add);

        list.ClearWithoutDeallocation(notifyChange: false);

        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].Notification.Action).IsEqualTo(CacheAction.Reset);
        await Assert.That(received[0].Notification.Batch).IsNull();
        await Assert.That(received[0].Version).IsEqualTo(list.Version);
    }

    /// <summary>The legacy stream and collection-changed event stay silent, as documented.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LegacyNotifications_AfterSilentClear_StayQuiet()
    {
        using var list = new ReactiveList<int>([1, TestData.TestValueTwo]);
        var streamed = new List<CacheNotify<int>>();
        var raised = 0;
        using var subscription = list.Stream.Subscribe(streamed.Add);
        list.CollectionChanged += (_, _) => raised++;

        list.ClearWithoutDeallocation(notifyChange: false);

        await Assert.That(streamed).IsEmpty();
        await Assert.That(raised).IsEqualTo(0);
        await Assert.That(list.Count).IsEqualTo(0);
    }
}
