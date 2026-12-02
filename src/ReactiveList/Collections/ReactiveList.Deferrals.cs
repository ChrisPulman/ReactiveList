// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <content>Collection-wide notification deferral.</content>
public partial class ReactiveList<T>
{
    /// <summary>The number of active deferrals, guarded by the mutation lock.</summary>
    [NonSerialized]
    private int _deferralDepth;

    /// <summary>The state against which deferred changes are compared.</summary>
    [NonSerialized]
    private DeferredListSnapshot _deferralStart;

    /// <summary>Defers change notifications until the last active deferral is disposed.</summary>
    /// <returns>The token that releases this deferral.</returns>
    /// <exception cref="ObjectDisposedException">The list is disposed.</exception>
    /// <remarks>Writes are immediately visible to readers. If the list changed, it publishes one reset when notifications resume.
    /// Open and release deferrals outside callbacks that run under the list lock.</remarks>
    public NotificationDeferral DeferNotifications()
    {
        var release = new NotificationDeferralState(ResumeNotifications);
        lock (SynchronizationLock)
        {
            EnterMutation();
            if (_deferralDepth == 0)
            {
                _deferralStart = new(SnapshotLocked(), _version);
            }

            _deferralDepth++;
        }

        return new(release);
    }

    /// <summary>Releases one token and dispatches the coalesced change outside the mutation lock.</summary>
    /// <param name="release">The token's shared state.</param>
    private void ResumeNotifications(NotificationDeferralState release)
    {
        ListChange<T> change;
        bool owner;
        Exception? failure;
        lock (SynchronizationLock)
        {
            if (_inCallback)
            {
                throw MutationRejection();
            }

            if (!release.TryRelease() || IsDisposed)
            {
                return;
            }

            _deferralDepth--;
            if (_deferralDepth != 0)
            {
                return;
            }

            var start = _deferralStart;
            _deferralStart = default;
            if (start.Version == _version)
            {
                return;
            }

            change = CreateDeferredChange(start.Items, out failure);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }

        RethrowIfFailed(failure);
    }

    /// <summary>Creates one reset and computes the added and removed history for the scope.</summary>
    /// <param name="before">The contents before the first deferral began.</param>
    /// <param name="failure">Receives the exception thrown by item equality while the history was worked out, or <see langword="null"/>.</param>
    /// <returns>The change to dispatch; its added and removed history is empty when the calculation failed.</returns>
    private ListChange<T> CreateDeferredChange(T[] before, out Exception? failure)
    {
        _ = TryComputeDifference(before, out var added, out var removed, out failure);

        return new(
            ListChangeKind.Deferred,
            Touch(),
            default,
            default,
            added,
            removed,
            -1,
            -1,
            NeedsContentsSnapshot() ? SnapshotLocked() : null);
    }

    /// <summary>The contents and version when the first deferral began.</summary>
    /// <param name="Items">The initial contents.</param>
    /// <param name="Version">The initial version.</param>
    private readonly record struct DeferredListSnapshot(T[] Items, long Version);
}
