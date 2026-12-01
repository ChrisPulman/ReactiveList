// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Core;
#else
namespace ReactiveList.Core;
#endif
/// <summary>Represents a grouped observable sequence keyed by <typeparamref name="TKey"/>.</summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="TElement">The element type.</typeparam>
/// <param name="key">The key value for this group.</param>
internal sealed class GroupedObservable<TKey, TElement>(TKey key) : IGroupedObservable<TKey, TElement>, IDisposable
{
    /// <summary>The signal that publishes values and terminal notifications to group subscribers.</summary>
    private readonly Signal<TElement> _signal = new();

    /// <summary>Gets the key identifying this group.</summary>
    public TKey Key { get; } = key;

    /// <summary>Subscribes an observer to this grouped stream.</summary>
    /// <param name="observer">The observer to register.</param>
    /// <returns>A disposable subscription.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IDisposable Subscribe(IObserver<TElement> observer) => _signal.Subscribe(observer);

    /// <summary>Disposes this group and releases resources.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _signal.Dispose();

    /// <summary>Pushes a new value into this group.</summary>
    /// <param name="value">The value to publish.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnNext(TElement value) => _signal.OnNext(value);

    /// <summary>Notifies subscribers that the source produced an error.</summary>
    /// <param name="error">The error.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnError(Exception error) => _signal.OnError(error);

    /// <summary>Notifies subscribers that the grouped stream has completed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnCompleted() => _signal.OnCompleted();
}
