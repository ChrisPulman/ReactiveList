// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Represents the resolved sequencer and debounce window used to dispatch reactive view updates.</summary>
/// <param name="Scheduler">The sequencer on which view updates execute.</param>
/// <param name="Throttle">The quiet period applied to buffered source updates.</param>
internal readonly record struct ViewDispatchOptions(ISequencer Scheduler, TimeSpan Throttle);
