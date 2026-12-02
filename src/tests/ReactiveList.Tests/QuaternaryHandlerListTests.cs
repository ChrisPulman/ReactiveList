// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how the sharded collections swap their collection-changed handler list when another thread changed it first.</summary>
public class QuaternaryHandlerListTests
{
    /// <summary>Adding with a stale list fails and reports the list that is stored; adding with the current list succeeds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCombine_StaleList_FailsAndReturnsTheStoredList()
    {
        var stored = new NotifyCollectionChangedEventHandler(static (_, _) => { });
        var added = new NotifyCollectionChangedEventHandler(static (_, _) => { });
        var field = stored;
        NotifyCollectionChangedEventHandler? current = null;

        var staleResult = QuaternaryEvents.TryCombine(ref field, ref current, added);
        var observed = current;
        var freshResult = QuaternaryEvents.TryCombine(ref field, ref current, added);

        await Assert.That(staleResult).IsFalse();
        await Assert.That(observed).IsSameReferenceAs(stored);
        await Assert.That(freshResult).IsTrue();
        await Assert.That(field!.GetInvocationList().Length).IsEqualTo(1 + 1);
    }

    /// <summary>Removing with a stale list fails and reports the list that is stored; removing with the current list succeeds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRemove_StaleList_FailsAndReturnsTheStoredList()
    {
        var stored = new NotifyCollectionChangedEventHandler(static (_, _) => { });
        var field = stored;
        NotifyCollectionChangedEventHandler? current = null;

        var staleResult = QuaternaryEvents.TryRemove(ref field, ref current, stored);
        var observed = current;
        var freshResult = QuaternaryEvents.TryRemove(ref field, ref current, stored);

        await Assert.That(staleResult).IsFalse();
        await Assert.That(observed).IsSameReferenceAs(stored);
        await Assert.That(freshResult).IsTrue();
        await Assert.That(field).IsNull();
    }
}
