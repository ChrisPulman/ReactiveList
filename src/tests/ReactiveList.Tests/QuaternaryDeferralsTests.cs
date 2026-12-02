// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the begin and end rules of <see cref="QuaternaryDeferrals"/>.</summary>
public class QuaternaryDeferralsTests
{
    /// <summary>Releasing the same scope a second time changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task End_ReleasedTwice_SecondReleaseDoesNothing()
    {
        var state = CreateState();
        NotificationDeferralState? release = null;
        var token = QuaternaryDeferrals.Begin(state, captured => release = captured);
        token.Dispose();

        var first = QuaternaryDeferrals.End(state, release!, static () => []);
        var second = QuaternaryDeferrals.End(state, release!, static () => []);

        await Assert.That(first).IsFalse();
        await Assert.That(second).IsFalse();
    }

    /// <summary>Opening a scope while holding a shard lock is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Begin_ShardLockHeld_Throws()
    {
        var state = CreateState();
        state.Locks[0].EnterReadLock();
        try
        {
            await Assert.That(() => QuaternaryDeferrals.Begin(state, static _ => { })).Throws<InvalidOperationException>();
        }
        finally
        {
            state.Locks[0].ExitReadLock();
        }
    }

    /// <summary>Creates a state with four empty shards.</summary>
    /// <returns>The state.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static QuaternaryState<int, int> CreateState() =>
        QuaternaryCore.CreateState<int, int>([new QuadList<int>(), new QuadList<int>(), new QuadList<int>(), new QuadList<int>()], "test");
}
