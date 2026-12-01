// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#define SHARDLOCK_MON

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>A per-shard lock with reader and writer entry points.</summary>
internal sealed class ShardLock
{
#if SHARDLOCK_MON
    /// <summary>The mutual exclusion gate.</summary>
    private readonly Lock _gate = new();

    /// <summary>Enters the lock for reading.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void EnterReadLock() => Enter();

    /// <summary>Exits the lock after reading.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ExitReadLock() => Exit();

    /// <summary>Enters the lock for writing.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void EnterWriteLock() => EnterReadLock();

    /// <summary>Exits the lock after writing.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ExitWriteLock() => ExitReadLock();

    /// <summary>Acquires the gate.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Enter()
    {
#if NETFRAMEWORK
        Monitor.Enter(_gate);
#else
        _gate.Enter();
#endif
    }

    /// <summary>Releases the gate.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Exit()
    {
#if NETFRAMEWORK
        Monitor.Exit(_gate);
#else
        _gate.Exit();
#endif
    }
#elif SHARDLOCK_SPIN
    private const int WriterHeld = 1 << 31;
    private const int WriterWaiting = 1 << 30;
    private const int ReaderMask = WriterWaiting - 1;
    private int _state;

    internal void EnterReadLock()
    {
        var spin = new SpinWait();
        while (true)
        {
            var s = Volatile.Read(ref _state);
            if ((s & (WriterHeld | WriterWaiting)) == 0 && Interlocked.CompareExchange(ref _state, s + 1, s) == s)
            {
                return;
            }

            spin.SpinOnce();
        }
    }

    internal void ExitReadLock() => Interlocked.Decrement(ref _state);

    internal void EnterWriteLock()
    {
        var spin = new SpinWait();
        while (true)
        {
            var s = Volatile.Read(ref _state);
            if ((s & (WriterHeld | WriterWaiting)) == 0 && Interlocked.CompareExchange(ref _state, s | WriterWaiting, s) == s)
            {
                break;
            }

            spin.SpinOnce();
        }

        while ((Volatile.Read(ref _state) & ReaderMask) != 0)
        {
            spin.SpinOnce();
        }

        Volatile.Write(ref _state, WriterHeld);
    }

    internal void ExitWriteLock() => Volatile.Write(ref _state, 0);
#else
    private readonly ReaderWriterLockSlim _l = new(LockRecursionPolicy.NoRecursion);

    internal void EnterReadLock() => _l.EnterReadLock();

    internal void ExitReadLock() => _l.ExitReadLock();

    internal void EnterWriteLock() => _l.EnterWriteLock();

    internal void ExitWriteLock() => _l.ExitWriteLock();
#endif
}
