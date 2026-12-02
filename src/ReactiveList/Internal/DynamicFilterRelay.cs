// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>
/// Receives the filters of a dynamic view. The first value is only recorded, so the view can start with it, and every later value
/// replaces the rules of the view's projection. One observer serves both subscriptions, so neither needs a closure or a wrapper.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
internal sealed class DynamicFilterRelay<T> : IObserver<Func<T, bool>>
    where T : notnull
{
    /// <summary>The source the rules are built for.</summary>
    private readonly IReactiveSource<T> _source;

    /// <summary>The projection that receives later filters, or <see langword="null"/> while the first value is being probed.</summary>
    private StreamProjection<T, T>? _projection;

    /// <summary>Whether the next live value is the replay of the first value.</summary>
    private bool _skipFirst;

    /// <summary>Initializes a new instance of the <see cref="DynamicFilterRelay{T}"/> class.</summary>
    /// <param name="source">The source the rules are built for.</param>
    internal DynamicFilterRelay(IReactiveSource<T> source) => _source = source;

    /// <summary>Gets a value indicating whether a first value was recorded.</summary>
    internal bool HasInitial { get; private set; }

    /// <summary>Gets the first value that was recorded.</summary>
    internal Func<T, bool>? Initial { get; private set; }

    /// <inheritdoc/>
    public void OnNext(Func<T, bool> value)
    {
        if (Volatile.Read(ref _projection) is { } projection)
        {
            if (_skipFirst)
            {
                _skipFirst = false;
                return;
            }

            projection.SetRules(ViewSourceRules.Create(_source, value ?? AllItems));
            return;
        }

        if (HasInitial)
        {
            return;
        }

        Initial = value;
        HasInitial = true;
    }

    /// <inheritdoc/>
    public void OnError(Exception error)
    {
        // A failure while probing only ends the probe. A failure of the live subscription surfaces to its publisher.
        if (Volatile.Read(ref _projection) is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnCompleted()
    {
    }

    /// <summary>Sends every later value to a projection.</summary>
    /// <param name="projection">The projection that applies the filters.</param>
    internal void Attach(StreamProjection<T, T> projection)
    {
        // The live subscription replays the first value again, which the projection already started with.
        _skipFirst = HasInitial;
        Volatile.Write(ref _projection, projection);
    }

    /// <summary>Accepts every element.</summary>
    /// <param name="item">The element.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool AllItems(T item) => true;
}
