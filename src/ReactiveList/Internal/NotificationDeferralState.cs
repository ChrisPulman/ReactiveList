// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Shares one release across all copies of a deferral token.</summary>
internal sealed class NotificationDeferralState
{
    /// <summary>Releases the deferral under the source's mutation locks.</summary>
    private Action<NotificationDeferralState>? _release;

    /// <summary>Initializes a new instance of the <see cref="NotificationDeferralState"/> class.</summary>
    /// <param name="release">The source's release callback.</param>
    internal NotificationDeferralState(Action<NotificationDeferralState> release) => _release = release;

    /// <summary>Asks the source to release this deferral.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Release() => Volatile.Read(ref _release)?.Invoke(this);

    /// <summary>Claims the release after the source has entered its mutation locks.</summary>
    /// <returns>Whether this is the first release.</returns>
    internal bool TryRelease() => Interlocked.Exchange(ref _release, null) is not null;
}
