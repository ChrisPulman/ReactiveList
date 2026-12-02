// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Coordinates collection-wide notification deferrals across every shard.</summary>
internal static class QuaternaryDeferrals
{
    /// <summary>Opens a scope at the boundary between committed writes.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The index value type.</typeparam>
    /// <param name="state">The source state.</param>
    /// <param name="resume">The source's release callback.</param>
    /// <returns>The token for this scope.</returns>
    internal static NotificationDeferral Begin<TItem, TValue>(
        QuaternaryState<TItem, TValue> state,
        Action<NotificationDeferralState> resume)
        where TItem : notnull
    {
        var release = new NotificationDeferralState(resume);
        EnterWriteLocks(state.Locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(state);
            if (state.DeferralDepth == 0)
            {
                state.DeferralVersion = QuaternaryCore.Version(state);
            }

            state.DeferralDepth++;
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(state.Locks);
        }

        return new(release);
    }

    /// <summary>Releases a scope and queues its reset before any following write can publish.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The index value type.</typeparam>
    /// <param name="state">The source state.</param>
    /// <param name="release">The token's shared state.</param>
    /// <param name="copyLocked">Copies the contents with the write locks held.</param>
    /// <returns>Whether the source should raise property changes.</returns>
    internal static bool End<TItem, TValue>(
        QuaternaryState<TItem, TValue> state,
        NotificationDeferralState release,
        Func<TItem[]> copyLocked)
        where TItem : notnull
    {
        EnterWriteLocks(state.Locks);
        try
        {
            if (!release.TryRelease() || Volatile.Read(ref state.Disposed) != 0)
            {
                return false;
            }

            state.DeferralDepth--;
            if (state.DeferralDepth != 0 || state.DeferralVersion == QuaternaryCore.Version(state))
            {
                return false;
            }

            if (QuaternaryCore.HasChangeObservers(state))
            {
                var items = copyLocked();
                var version = Interlocked.Increment(ref state.Version);
                QuaternaryEvents.Enqueue(state, new(CacheAction.Reset, default, new(items, items.Length, ReturnToPool: false)), version);
            }

            return true;
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(state.Locks);
        }
    }

    /// <summary>Enters the write locks without risking lock-order inversion from a source callback.</summary>
    /// <param name="locks">The collection's shard locks.</param>
    /// <exception cref="InvalidOperationException">The current thread holds a shard lock.</exception>
    private static void EnterWriteLocks(ReaderWriterLockSlim[] locks)
    {
        for (var i = 0; i < locks.Length; i++)
        {
            if (locks[i].IsWriteLockHeld || locks[i].IsReadLockHeld)
            {
                throw new InvalidOperationException("Open and release deferrals outside callbacks that run under a shard lock.");
            }
        }

        QuaternaryShardHelpers.EnterAllWriteLocks(locks);
    }
}
