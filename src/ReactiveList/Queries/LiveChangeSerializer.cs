// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Lets one thread at a time mirror the changes of a collection into a derived structure. A change that arrives while another thread is
/// working is not applied on its own: the thread that is working rebuilds the structure from the collection once it is done, so no
/// change is lost and no lock is held while the structure raises its own notifications.
/// </summary>
/// <param name="apply">Applies one change, and returns <see langword="false"/> when the change cannot be applied exactly.</param>
/// <param name="rebuild">Rebuilds the structure from the whole collection.</param>
/// <param name="isStopped">Tells whether the owner was disposed.</param>
internal sealed class LiveChangeSerializer(
    Func<NotifyCollectionChangedEventArgs, bool> apply,
    Action rebuild,
    Func<bool> isStopped)
{
    /// <summary>Non-zero while a thread is working on the structure.</summary>
    private int _busy;

    /// <summary>Non-zero when the structure must be rebuilt from the collection.</summary>
    private int _full;

    /// <summary>Applies a change of the collection, or rebuilds when it cannot be applied.</summary>
    /// <param name="e">The change.</param>
    internal void Handle(NotifyCollectionChangedEventArgs e)
    {
        if (isStopped())
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) == 0)
        {
            try
            {
                if (Volatile.Read(ref _full) != 0)
                {
                    Volatile.Write(ref _full, 0);
                    rebuild();
                }
                else if (!apply(e))
                {
                    rebuild();
                }
            }
            finally
            {
                _ = Interlocked.Exchange(ref _busy, 0);
            }
        }
        else
        {
            Volatile.Write(ref _full, 1);
        }

        DrainRequests();
    }

    /// <summary>Rebuilds the structure from the collection, now or once the thread that is working is done.</summary>
    internal void Rebuild()
    {
        Volatile.Write(ref _full, 1);
        DrainRequests();
    }

    /// <summary>Rebuilds while a rebuild is requested and no other thread is working.</summary>
    private void DrainRequests()
    {
        while (Volatile.Read(ref _full) != 0 && !isStopped() && Interlocked.CompareExchange(ref _busy, 1, 0) == 0)
        {
            try
            {
                Volatile.Write(ref _full, 0);
                rebuild();
            }
            finally
            {
                _ = Interlocked.Exchange(ref _busy, 0);
            }
        }
    }
}
