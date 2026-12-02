// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Asks a view to drain only when a change is waiting for it.</summary>
internal static class LiveDrainRequests
{
    /// <summary>Runs a drain request when a change is queued.</summary>
    /// <param name="queued">Whether a change is waiting.</param>
    /// <param name="requestDrain">Asks the owner to drain.</param>
    internal static void RequestIf(bool queued, Action requestDrain)
    {
        if (queued)
        {
            requestDrain();
        }
    }
}
