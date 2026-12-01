// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Wraps one observer so its faults and its disposal are accounted for exactly once.</summary>
/// <typeparam name="TItem">The item type.</typeparam>
/// <typeparam name="TValue">The secondary index value type.</typeparam>
/// <typeparam name="TPayload">The element type the observer receives.</typeparam>
[System.Diagnostics.DebuggerDisplay("QuaternarySubscription")]
internal sealed class QuaternarySubscription<TItem, TValue, TPayload> : IObserver<TPayload>, IDisposable
    where TItem : notnull
{
    /// <summary>The collection state whose observer count this subscription holds.</summary>
    private readonly QuaternaryState<TItem, TValue> _state;

    /// <summary>The observer receiving notifications.</summary>
    private readonly IObserver<TPayload> _downstream;

    /// <summary>The subscription to the shared pipeline.</summary>
    private IDisposable? _inner;

    /// <summary>Set to one once this subscription is disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="QuaternarySubscription{TItem, TValue, TPayload}"/> class.</summary>
    /// <param name="state">The collection state whose observer count this subscription holds.</param>
    /// <param name="downstream">The observer receiving notifications.</param>
    internal QuaternarySubscription(QuaternaryState<TItem, TValue> state, IObserver<TPayload> downstream)
    {
        _state = state;
        _downstream = downstream;
    }

    /// <inheritdoc/>
    public void OnNext(TPayload value)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            _downstream.OnNext(value);
        }
        catch (Exception ex)
        {
            Fault(ex);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnError(Exception error) => Fault(error);

    /// <inheritdoc/>
    public void OnCompleted()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            _downstream.OnCompleted();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A faulty observer must not affect the others.
        }
        finally
        {
            Dispose();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Volatile.Read(ref _inner)?.Dispose();
        _ = Interlocked.Decrement(ref _state.SubscriberCount);
    }

    /// <summary>Stores the pipeline subscription, disposing it at once if this subscription already ended.</summary>
    /// <param name="inner">The pipeline subscription.</param>
    internal void Attach(IDisposable inner)
    {
        Volatile.Write(ref _inner, inner);
        if (Volatile.Read(ref _disposed) != 0)
        {
            inner.Dispose();
        }
    }

    /// <summary>Ends this subscription and reports the exception to its observer.</summary>
    /// <param name="error">The exception to report.</param>
    private void Fault(Exception error)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        Dispose();
        try
        {
            _downstream.OnError(error);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The observer already failed; nothing more can be done.
        }
    }
}
