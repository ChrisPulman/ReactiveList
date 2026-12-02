// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A source without version snapshots whose reads can be scripted to change or fail mid-read and whose notifications the test sends by hand.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class ScriptedViewSource<T> : IReactiveSource<T>, IReadOnlyList<T>
    where T : notnull
{
    /// <summary>The list that holds the items and the revision.</summary>
    private readonly ReactiveList<T> _inner = [];

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => _inner.CollectionChanged += value;
        remove => _inner.CollectionChanged -= value;
    }

    /// <inheritdoc/>
    public int Count => _inner.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => _inner.IsReadOnly;

    /// <inheritdoc/>
    public bool IsDisposed => _inner.IsDisposed;

    /// <inheritdoc/>
    public long Version => _inner.Version;

    /// <inheritdoc/>
    public IObservable<CacheNotify<T>> Stream => Notifications;

    /// <summary>Gets the stream of notifications, which carries only what the test sends.</summary>
    internal ManualObservable<CacheNotify<T>> Notifications { get; } = new();

    /// <summary>Gets or sets an action that runs once while the items are being copied.</summary>
    internal Action? OnCopy { get; set; }

    /// <summary>Gets or sets a value indicating whether reading an item by index fails as if the source shrank.</summary>
    internal bool IndexerShrinks { get; set; }

    /// <inheritdoc/>
    public T this[int index] => IndexerShrinks ? throw new ArgumentOutOfRangeException(nameof(index)) : _inner[index];

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_inner.ToArray()).GetEnumerator();

    /// <inheritdoc/>
    public T[] ToArray()
    {
        var snapshot = _inner.ToArray();
        var action = OnCopy;
        OnCopy = null;
        action?.Invoke();
        return snapshot;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _inner.Dispose();

    /// <summary>Appends an item.</summary>
    /// <param name="item">The item to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Add(T item) => _inner.Add(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
