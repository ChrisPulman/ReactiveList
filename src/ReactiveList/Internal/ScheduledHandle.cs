// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>A scheduled drain handle numbered in the order the drains were requested.</summary>
/// <param name="Ticket">The request number.</param>
/// <param name="Handle">The handle returned by the scheduler.</param>
internal sealed record ScheduledHandle(long Ticket, IDisposable Handle);
