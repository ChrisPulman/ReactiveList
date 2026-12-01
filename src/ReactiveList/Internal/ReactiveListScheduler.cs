// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Provides scheduler access across the Primitives and System.Reactive package variants.</summary>
internal static class ReactiveListScheduler
{
    /// <summary>Gets the current-thread scheduler.</summary>
    internal static ISequencer CurrentThread =>
#if REACTIVELIST_REACTIVE
        System.Reactive.Concurrency.CurrentThreadScheduler.Instance;
#else
        Sequencer.CurrentThread;
#endif

    /// <summary>Gets the scheduler that runs work inline on the calling thread.</summary>
    /// <returns>The immediate scheduler.</returns>
    internal static ISequencer Immediate =>
#if REACTIVELIST_REACTIVE
        System.Reactive.Concurrency.ImmediateScheduler.Instance;
#else
        Sequencer.Immediate;
#endif

    /// <summary>Gets the default scheduler.</summary>
    internal static ISequencer Default =>
#if REACTIVELIST_REACTIVE
        System.Reactive.Concurrency.Scheduler.Default;
#else
        Sequencer.Default;
#endif

    /// <summary>Schedules an action after a relative delay.</summary>
    /// <param name="scheduler">The scheduler.</param>
    /// <param name="dueTime">The relative delay.</param>
    /// <param name="action">The action to run.</param>
    /// <returns>The scheduled action disposable.</returns>
    internal static IDisposable Schedule(ISequencer scheduler, TimeSpan dueTime, Action action)
    {
        ArgumentExceptionHelper.ThrowIfNull(scheduler);
        ArgumentExceptionHelper.ThrowIfNull(action);

#if REACTIVELIST_REACTIVE
        return System.Reactive.Concurrency.Scheduler.Schedule(scheduler, dueTime, action);
#else
        return scheduler.Schedule(dueTime, action);
#endif
    }
}
