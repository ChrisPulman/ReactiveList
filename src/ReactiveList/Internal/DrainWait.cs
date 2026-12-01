// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Lets a disposing view wait for a drain that is running on another thread.</summary>
internal static class DrainWait
{
    /// <summary>The most spins the wait makes, which bounds it to roughly a tenth of a second.</summary>
    private const int MaxSpins = 2000;

    /// <summary>
    /// Waits for a drain on another thread to finish, so the owner can dispose the source afterwards without a reader
    /// still inside it. A drain on the calling thread is not waited for, because it is the one disposing.
    /// </summary>
    /// <param name="draining">Non-zero while a drain owns the view.</param>
    /// <param name="drainThread">The managed thread id of the drain that owns the view.</param>
    internal static void ForDrain(ref int draining, ref int drainThread)
    {
        var spinner = default(SpinWait);
        for (var spins = 0; spins < MaxSpins; spins++)
        {
            if (Volatile.Read(ref draining) == 0 || Volatile.Read(ref drainThread) == Environment.CurrentManagedThreadId)
            {
                return;
            }

            spinner.SpinOnce();
        }
    }
}
