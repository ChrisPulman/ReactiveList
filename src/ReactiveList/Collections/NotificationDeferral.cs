// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <summary>Releases one collection-wide notification deferral when disposed.</summary>
/// <remarks>Copies refer to the same deferral. Disposing a default value has no effect.</remarks>
[System.Diagnostics.DebuggerDisplay("Notification deferral")]
public readonly record struct NotificationDeferral : IDisposable
{
    /// <summary>The release shared by every copy of this token.</summary>
    private readonly NotificationDeferralState? _state;

    /// <summary>Initializes a new instance of the <see cref="NotificationDeferral"/> struct.</summary>
    /// <param name="state">The release state.</param>
    internal NotificationDeferral(NotificationDeferralState state) => _state = state;

    /// <summary>Releases this deferral. Notifications resume when the last deferral is released.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _state?.Release();
}
