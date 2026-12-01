// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Holds everything one sharded collection shares between its public methods and the static helpers.</summary>
/// <typeparam name="TItem">The item type.</typeparam>
/// <typeparam name="TValue">The secondary index value type.</typeparam>
/// <param name="Quads">The shard containers.</param>
/// <param name="Locks">The per-shard reader-writer locks.</param>
/// <param name="Shards">The per-shard counters.</param>
/// <param name="Indices">The registered secondary indexes by name.</param>
/// <param name="SyncContext">The synchronization context captured when the collection was created.</param>
/// <param name="ObjectName">The name of the collection type, reported by <see cref="ObjectDisposedException"/>.</param>
/// <remarks>The mutable members are exposed as <see langword="ref"/> properties because they are changed through
/// <see cref="Interlocked"/> and <see cref="Volatile"/>. The static helpers in <see cref="QuaternaryCore"/> and
/// <see cref="QuaternaryEvents"/> are the only code that works on them.</remarks>
[System.Diagnostics.DebuggerDisplay("Disposed = {_disposed}")]
internal sealed record QuaternaryState<TItem, TValue>(
    IQuad<TItem>[] Quads,
    ReaderWriterLockSlim[] Locks,
    ShardCounter[] Shards,
    ConcurrentDictionary<string, ISecondaryIndex<TValue>> Indices,
    SynchronizationContext? SyncContext,
    string ObjectName)
    where TItem : notnull
{
    /// <summary>The collection that owns this state; it is the sender of legacy change events.</summary>
    private object? _owner;

    /// <summary>The channel used to queue collection notifications.</summary>
    private Channel<QueuedNotification<TItem>>? _eventChannel;

    /// <summary>The lazily created gate protecting event processor startup.</summary>
    private Lock? _eventGate;

    /// <summary>The signal that publishes queued notifications.</summary>
    private Signal<CacheNotify<TItem>>? _pipeline;

    /// <summary>The signal that publishes queued notifications together with their versions.</summary>
    private Signal<VersionedNotification<TItem>>? _versionedPipeline;

    /// <summary>The cached observable of notifications.</summary>
    private QuaternaryStreamSource<TItem, TValue>? _stream;

    /// <summary>The cached observable of versioned notifications.</summary>
    private QuaternaryVersionedStreamSource<TItem, TValue>? _versionedStream;

    /// <summary>The currently registered collection-change handlers.</summary>
    private NotifyCollectionChangedEventHandler? _collectionChanged;

    /// <summary>The registered indexes as an array, so mutations can notify them without allocating.</summary>
    private ISecondaryIndex<TValue>[] _indexList = [];

    /// <summary>Indicates whether the event processor has started.</summary>
    private int _eventProcessorStarted;

    /// <summary>The number of active stream subscribers.</summary>
    private int _subscriberCount;

    /// <summary>Set to one once the collection is disposed.</summary>
    private int _disposed;

    /// <summary>The version incremented by each change that someone observes.</summary>
    private long _version;

    /// <summary>The number of notification deferrals currently open.</summary>
    private int _deferralDepth;

    /// <summary>The version recorded when the first deferral started.</summary>
    private long _deferralVersion;

    /// <summary>Gets a reference to the collection that owns this state.</summary>
    internal ref object? Owner => ref _owner;

    /// <summary>Gets a reference to the channel used to queue collection notifications.</summary>
    internal ref Channel<QueuedNotification<TItem>>? EventChannel => ref _eventChannel;

    /// <summary>Gets a reference to the gate protecting event processor startup.</summary>
    internal ref Lock? EventGate => ref _eventGate;

    /// <summary>Gets a reference to the signal that publishes queued notifications.</summary>
    internal ref Signal<CacheNotify<TItem>>? Pipeline => ref _pipeline;

    /// <summary>Gets a reference to the signal that publishes notifications together with their versions.</summary>
    internal ref Signal<VersionedNotification<TItem>>? VersionedPipeline => ref _versionedPipeline;

    /// <summary>Gets a reference to the cached observable of notifications.</summary>
    internal ref QuaternaryStreamSource<TItem, TValue>? Stream => ref _stream;

    /// <summary>Gets a reference to the cached observable of versioned notifications.</summary>
    internal ref QuaternaryVersionedStreamSource<TItem, TValue>? VersionedStream => ref _versionedStream;

    /// <summary>Gets a reference to the registered collection-change handlers.</summary>
    internal ref NotifyCollectionChangedEventHandler? CollectionChanged => ref _collectionChanged;

    /// <summary>Gets a reference to the registered indexes.</summary>
    internal ref ISecondaryIndex<TValue>[] IndexList => ref _indexList;

    /// <summary>Gets a reference to the flag that says whether the event processor has started.</summary>
    internal ref int EventProcessorStarted => ref _eventProcessorStarted;

    /// <summary>Gets a reference to the number of active stream subscribers.</summary>
    internal ref int SubscriberCount => ref _subscriberCount;

    /// <summary>Gets a reference to the flag that is set to one once the collection is disposed.</summary>
    internal ref int Disposed => ref _disposed;

    /// <summary>Gets a reference to the version incremented by each change that someone observes.</summary>
    internal ref long Version => ref _version;

    /// <summary>Gets the number of active deferrals, written only while every shard lock is held.</summary>
    internal ref int DeferralDepth => ref _deferralDepth;

    /// <summary>Gets the collection version at the start of the first active deferral.</summary>
    internal ref long DeferralVersion => ref _deferralVersion;
}
