// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive;
#else
namespace ReactiveList;
#endif
/// <summary>Provides extension methods for reactive list operations including filtering, transforming, and observing changes.</summary>
public static class ReactiveListExtensions
{
    /// <summary>The default view throttle interval in milliseconds.</summary>
    private const int DefaultThrottleMs = 50;

    /// <summary>Extensions for key-value cache notification streams.</summary>
    /// <typeparam name="TKey">The key type carried by the receiver.</typeparam>
    /// <typeparam name="TValue">The value type carried by the receiver.</typeparam>
    /// <param name="stream">The source sequence.</param>
    extension<TKey, TValue>(IObservable<CacheNotify<KeyValuePair<TKey, TValue>>> stream)
        where TKey : notnull
    {
        /// <summary>
        /// Creates a filtered observable sequence where notifications are transformed based on a custom predicate that
        /// re-evaluates on each emission.
        /// </summary>
        /// <param name="filterObservable">An observable that emits filter predicates. Each new predicate is used to filter subsequent notifications.</param>
        /// <returns>An observable sequence of cache notifications filtered by the most recent predicate.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>stream is null</c>.</exception>
        /// <remarks>This extension provides dynamic filtering capabilities where the filter predicate is provided by
        /// an observable. When a new filter is emitted, subsequent cache notifications are filtered using that predicate.</remarks>
        public IObservable<CacheNotify<KeyValuePair<TKey, TValue>>> FilterDynamic(IObservable<Func<KeyValuePair<TKey, TValue>, bool>> filterObservable)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(stream);
            ThrowHelper.ThrowIfNull(filterObservable);
#else
            if (stream is null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            if (filterObservable is null)
            {
                throw new ArgumentNullException(nameof(filterObservable));
            }
#endif

            return Signal.Create<CacheNotify<KeyValuePair<TKey, TValue>>>(observer =>
            {
                var subscription = new DynamicFilterSubscription<KeyValuePair<TKey, TValue>>(observer);
                subscription.Connect(stream, filterObservable);
                return subscription;
            });
        }
    }

    /// <summary>Extensions for cache notification streams.</summary>
    /// <typeparam name="T">The item type carried by the receiver.</typeparam>
    /// <param name="stream">The source sequence.</param>
    extension<T>(IObservable<CacheNotify<T>> stream)
        where T : notnull
    {
        /// <summary>
        /// Creates a filtered observable sequence where notifications are transformed based on a custom predicate that
        /// re-evaluates on each emission.
        /// </summary>
        /// <param name="filterObservable">An observable that emits filter predicates. Each new predicate is used to filter subsequent notifications.</param>
        /// <returns>An observable sequence of cache notifications filtered by the most recent predicate.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>stream is null</c>.</exception>
        /// <remarks>This extension provides dynamic filtering capabilities where the filter predicate is provided by
        /// an observable. When a new filter is emitted, subsequent cache notifications are filtered using that predicate.</remarks>
        public IObservable<CacheNotify<T>> FilterDynamic(IObservable<Func<T, bool>> filterObservable)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(stream);
            ThrowHelper.ThrowIfNull(filterObservable);
#else
            if (stream is null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            if (filterObservable is null)
            {
                throw new ArgumentNullException(nameof(filterObservable));
            }
#endif

            return Signal.Create<CacheNotify<T>>(observer =>
            {
                var subscription = new DynamicFilterSubscription<T>(observer);
                subscription.Connect(stream, filterObservable);
                return subscription;
            });
        }

        /// <summary>Filters the items in each cache notification emitted by the stream observable according to the specified predicate.</summary>
        /// <param name="predicate">A function that defines the conditions each item must satisfy to be included.</param>
        /// <returns>An observable sequence of cache notifications containing only notifications with items that satisfy the predicate.</returns>
        /// <remarks>This method produces a new sequence where each notification's item is checked against the predicate.
        /// Notifications with items that don't match are filtered out.</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<CacheNotify<T>> WhereItems(Func<T, bool> predicate) =>
            stream.Keep(notification =>
            {
                // Check if this is a single-item action (where Item property is meaningful)
                var isSingleItemAction = notification.Action is CacheAction.Added
                    or CacheAction.Removed
                    or CacheAction.Updated
                    or CacheAction.Moved
                    or CacheAction.Refreshed;

                return isSingleItemAction && notification.Item is not null
                    ? predicate(notification.Item)
                    : notification.Action is CacheAction.Cleared or
                      CacheAction.BatchOperation or
                      CacheAction.BatchAdded or
                      CacheAction.BatchRemoved;
            });
    }

    /// <summary>Extensions for observable change-set streams.</summary>
    /// <typeparam name="T">The item type carried by the receiver.</typeparam>
    /// <param name="source">The source sequence.</param>
    extension<T>(IObservable<ChangeSet<T>> source)
    {
        /// <summary>Filters the change stream to only include changes matching the specified predicate.</summary>
        /// <param name="predicate">A function to test each change for a condition.</param>
        /// <returns>An observable containing only changes that satisfy the predicate.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>source is null</c>.</exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<ChangeSet<T>> WhereChanges(Func<Change<T>, bool> predicate)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(predicate);
#else
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (predicate is null)
            {
                throw new ArgumentNullException(nameof(predicate));
            }
#endif

            return source.Map(changeSet =>
            {
                if (changeSet.Count == 0)
                {
                    return ChangeSet<T>.Empty;
                }

                // Count matching items first to avoid resizing
                var matchCount = 0;
                for (var i = 0; i < changeSet.Count; i++)
                {
                    if (predicate(changeSet[i]))
                    {
                        matchCount++;
                    }
                }

                if (matchCount == 0)
                {
                    return ChangeSet<T>.Empty;
                }

                // If all match, return original (avoid copy)
                if (matchCount == changeSet.Count)
                {
                    return changeSet;
                }

                // Allocate exactly what's needed
                var filtered = new Change<T>[matchCount];
                var idx = 0;
                for (var i = 0; i < changeSet.Count; i++)
                {
                    var change = changeSet[i];
                    if (!predicate(change))
                    {
                        continue;
                    }

                    filtered[idx] = change;
                    idx++;
                }

                return new ChangeSet<T>(filtered);
            }).Where(static cs => cs.Count > 0);
        }

        /// <summary>Filters the change stream to only include changes of a specific reason.</summary>
        /// <param name="reason">The change reason to filter for.</param>
        /// <returns>An observable containing only changes with the specified reason.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<ChangeSet<T>> WhereReason(ChangeReason reason) => source.WhereChanges(c => c.Reason == reason);

        /// <summary>Projects each item in a sequence of change sets into a new form using the specified selector function.</summary>
        /// <typeparam name="TResult">The type of the elements produced by the selector function.</typeparam>
        /// <param name="selector">A function that projects each item in the change set to a new result value.</param>
        /// <returns>An observable sequence of change sets containing the projected result items.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>source is null</c>.</exception>
        /// <remarks>This method preserves the change reasons and indices from the source change sets while
        /// transforming the items. The selector function is applied to each item as changes are observed.</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<ChangeSet<TResult>> SelectChanges<TResult>(Func<T, TResult> selector)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(selector);
#else
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (selector is null)
            {
                throw new ArgumentNullException(nameof(selector));
            }
#endif

            return source.Map(changes =>
            {
                if (changes.Count == 0)
                {
                    return ChangeSet<TResult>.Empty;
                }

                var transformed = new Change<TResult>[changes.Count];
                for (var i = 0; i < changes.Count; i++)
                {
                    var c = changes[i];
                    transformed[i] = new(
                        c.Reason,
                        selector(c.Current),
                        c.Previous is not null ? selector(c.Previous) : default,
                        c.CurrentIndex,
                        c.PreviousIndex);
                }

                return new ChangeSet<TResult>(transformed);
            });
        }

        /// <summary>Projects each change in the change stream into a new form, including the change metadata.</summary>
        /// <typeparam name="TResult">The type of elements in the result.</typeparam>
        /// <param name="selector">A transform function to apply to each change.</param>
        /// <returns>An observable of transformed results.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>source is null</c>.</exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<TResult> SelectChanges<TResult>(Func<Change<T>, TResult> selector)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(selector);
#else
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (selector is null)
            {
                throw new ArgumentNullException(nameof(selector));
            }
#endif

            return source.FlatMap(changeSet =>
            {
                if (changeSet.Count == 0)
                {
                    return [];
                }

                var results = new TResult[changeSet.Count];
                for (var i = 0; i < changeSet.Count; i++)
                {
                    results[i] = selector(changeSet[i]);
                }

                return results;
            });
        }

        /// <summary>Subscribes to adds only from the change stream.</summary>
        /// <returns>An observable of added items.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<T> OnAdd() =>
            source.WhereReason(ChangeReason.Add).SelectChanges(static c => c.Current);

        /// <summary>Subscribes to removes only from the change stream.</summary>
        /// <returns>An observable of removed items.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<T> OnRemove() =>
            source.WhereReason(ChangeReason.Remove).SelectChanges(static c => c.Current);

        /// <summary>Subscribes to updates only from the change stream.</summary>
        /// <returns>An observable of update tuples containing (Previous, Current) values.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<(T? Previous, T Current)> OnUpdate() =>
            source.WhereReason(ChangeReason.Update).SelectChanges(static c => (c.Previous, c.Current));

        /// <summary>Subscribes to moves only from the change stream.</summary>
        /// <returns>An observable of move tuples containing (Item, OldIndex, NewIndex).</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<(T Item, int OldIndex, int NewIndex)> OnMove() =>
            source.WhereReason(ChangeReason.Move).SelectChanges(static c => (c.Current, c.PreviousIndex, c.CurrentIndex));

        /// <summary>
        /// Projects each item in the source change set into groups based on a specified key, emitting an observable
        /// sequence of grouped observables as items change.
        /// </summary>
        /// <typeparam name="TKey">The type of the key used to group items.</typeparam>
        /// <param name="keySelector">A function that extracts the grouping key from each item.</param>
        /// <returns>An observable sequence of grouped observables, where each group corresponds to a unique key and emits items as
        /// they change.</returns>
        /// <remarks>Each group is represented by an <see cref="IGroupedObservable{TKey, T}"/> that emits items
        /// sharing the same key. Groups are created and removed dynamically as items are added or removed from the source
        /// change set.</remarks>
        public IObservable<IGroupedObservable<TKey, T>> GroupByChanges<TKey>(Func<T, TKey> keySelector)
        {
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(keySelector);
            return Signal.Create<IGroupedObservable<TKey, T>>(observer =>
            {
                var groups = new List<GroupedObservable<TKey, T>>();
                var subscription = source.Subscribe(
                    changeSet =>
                    {
                        for (var i = 0; i < changeSet.Count; i++)
                        {
                            var item = changeSet[i].Current;
                            var key = keySelector(item);
                            GroupedObservable<TKey, T>? group = null;
                            for (var groupIndex = 0; groupIndex < groups.Count; groupIndex++)
                            {
                                var candidate = groups[groupIndex];
                                if (!EqualityComparer<TKey>.Default.Equals(candidate.Key, key))
                                {
                                    continue;
                                }

                                group = candidate;
                                break;
                            }

                            if (group is null)
                            {
                                group = new(key);
                                groups.Add(group);
                                observer.OnNext(group);
                            }

                            group.OnNext(item);
                        }
                    },
                    error =>
                    {
                        foreach (var group in groups)
                        {
                            group.OnError(error);
                        }

                        observer.OnError(error);
                    },
                    () =>
                    {
                        foreach (var group in groups)
                        {
                            group.OnCompleted();
                        }

                        observer.OnCompleted();
                    });

                return Scope.Create(
                    (Subscription: subscription, Groups: groups),
                    static state => DisposeGroups(state.Subscription, state.Groups));
            });
        }

        /// <summary>Groups the change stream by a key selector.</summary>
        /// <typeparam name="TKey">The type of the grouping key.</typeparam>
        /// <param name="keySelector">A function to extract the key for grouping.</param>
        /// <returns>An observable of grouped changes.</returns>
        public IObservable<IGrouping<TKey, Change<T>>> GroupingByChanges<TKey>(Func<T, TKey> keySelector)
            where TKey : notnull
        {
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(keySelector);

            return source.FlatMap(changeSet =>
            {
                var groups = new Dictionary<TKey, List<Change<T>>>();
                for (var i = 0; i < changeSet.Count; i++)
                {
                    var change = changeSet[i];
                    var key = keySelector(change.Current);
#if NET5_0_OR_GREATER
                    ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(groups, key, out var exists);
                    if (!exists)
                    {
                        list = [];
                    }

                    list!.Add(change);
#else
                    if (!groups.TryGetValue(key, out var list))
                    {
                        list = [];
                        groups[key] = list;
                    }

                    list.Add(change);
#endif
                }

                var result = new ChangeGrouping<TKey, Change<T>>[groups.Count];
                var index = 0;
                foreach (var group in groups)
                {
                    result[index] = new(group.Key, group.Value);
                    index++;
                }

                return result;
            });
        }

        /// <summary>Projects each change set in the observable sequence into a sorted batch using the specified key selector.</summary>
        /// <typeparam name="TKey">The type of the key used for sorting the elements.</typeparam>
        /// <param name="keySelector">A function that extracts the key from each element for sorting purposes. Cannot be null.</param>
        /// <returns>An observable sequence of change sets, where each batch is sorted according to the specified key
        /// selector.</returns>
        /// <remarks>The sorting is applied to each batch as it is emitted by the source sequence. The method does
        /// not maintain a global sort order across batches.</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<ChangeSet<T>> SortBy<TKey>(Func<T, TKey> keySelector) => source.Map(changes =>
        {
            var keyedChanges = new (Change<T> Change, TKey Key, int OriginalIndex)[changes.Count];
            for (var i = 0; i < changes.Count; i++)
            {
                var change = changes[i];
                keyedChanges[i] = (change, keySelector(change.Current), i);
            }

            Array.Sort(
                keyedChanges,
                static (left, right) =>
                {
                    var comparison = Comparer<TKey>.Default.Compare(left.Key, right.Key);
                    return comparison != 0 ? comparison : left.OriginalIndex.CompareTo(right.OriginalIndex);
                });

            var sorted = new Change<T>[keyedChanges.Length];
            for (var i = 0; i < keyedChanges.Length; i++)
            {
                sorted[i] = keyedChanges[i].Change;
            }

            return new ChangeSet<T>(sorted);
        });
    }

    /// <summary>Extensions for observable change-set streams.</summary>
    /// <typeparam name="T">The item type carried by the receiver.</typeparam>
    /// <param name="source">The source sequence.</param>
    extension<T>(IObservable<ChangeSet<T>> source)
        where T : INotifyPropertyChanged
    {
        /// <summary>Emits the source change sets plus a refresh whenever a watched item raises <see cref="INotifyPropertyChanged.PropertyChanged"/>.</summary>
        /// <param name="propertyName">The name of the property to watch for changes. If null or empty, watches all properties.</param>
        /// <returns>An observable that includes refresh notifications when property changes occur.</returns>
        /// <remarks>
        /// An item is watched from the time it is added or swapped in until it is removed, replaced or cleared, the source ends, or the subscription is
        /// disposed; a handler is detached at that moment. An item that appears several times is watched once and stays watched until its last
        /// occurrence leaves. Items already in the source before the subscription are not watched. Notifications reach the observer one at a time.
        /// </remarks>
        public IObservable<ChangeSet<T>> AutoRefresh(string? propertyName)
        {
            ThrowHelper.ThrowIfNull(source);

            return Signal.Create<ChangeSet<T>>(observer =>
            {
                var subscription = new AutoRefreshSubscription<T>(observer, propertyName);
                subscription.Connect(source);
                return subscription;
            });
        }

        /// <summary>Automatically refreshes items when any property changes (via INotifyPropertyChanged).</summary>
        /// <returns>An observable that includes refresh notifications when any property changes.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IObservable<ChangeSet<T>> AutoRefresh() => source.AutoRefresh(string.Empty);
    }

    /// <summary>Extensions for reactive lists.</summary>
    /// <typeparam name="T">The item type carried by the receiver.</typeparam>
    /// <param name="list">The source.</param>
    extension<T>(IReactiveList<T> list)
        where T : notnull
    {
        /// <summary>Creates a filtered view of the reactive list that updates automatically when the source changes.</summary>
        /// <param name="filter">A predicate to filter items.</param>
        /// <returns>A read-only observable collection that stays synchronized with the filtered source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FilteredReactiveView<T> CreateView(Func<T, bool> filter) =>
            list.CreateView(filter, null, DefaultThrottleMs);

        /// <summary>Creates a filtered view using the specified scheduler and default throttling.</summary>
        /// <param name="filter">A predicate to filter items.</param>
        /// <param name="scheduler">The scheduler for dispatching updates, or <see langword="null"/> to use the default.</param>
        /// <returns>A read-only observable collection that stays synchronized with the filtered source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FilteredReactiveView<T> CreateView(Func<T, bool> filter, ISequencer? scheduler) =>
            list.CreateView(filter, scheduler, DefaultThrottleMs);

        /// <summary>Creates a filtered view using the default scheduler and specified throttling.</summary>
        /// <param name="filter">A predicate to filter items.</param>
        /// <param name="throttleMs">The throttle interval in milliseconds.</param>
        /// <returns>A read-only observable collection that stays synchronized with the filtered source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FilteredReactiveView<T> CreateView(Func<T, bool> filter, int throttleMs) =>
            list.CreateView(filter, null, throttleMs);

        /// <summary>Creates a filtered view of the reactive list that updates automatically when the source changes.</summary>
        /// <param name="filter">A predicate to filter items.</param>
        /// <param name="scheduler">Optional scheduler for dispatching updates. Defaults to CurrentThreadScheduler.</param>
        /// <param name="throttleMs">Throttle interval in milliseconds. Defaults to 50ms.</param>
        /// <returns>A read-only observable collection that stays synchronized with the filtered source.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>list is null</c>.</exception>
        public FilteredReactiveView<T> CreateView(
            Func<T, bool> filter,
            ISequencer? scheduler,
            int throttleMs)
        {
            var options = ReactiveViewHelpers.ResolveListViewOptions(list, filter, scheduler, throttleMs);
            return new(list, filter, options.Scheduler, options.Throttle);
        }

        /// <summary>Creates an unfiltered view of the reactive list that updates automatically when the source changes.</summary>
        /// <returns>A read-only observable collection that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FilteredReactiveView<T> CreateView() =>
            list.CreateView((ISequencer?)null, DefaultThrottleMs);

        /// <summary>Creates an unfiltered view using the specified scheduler and default throttling.</summary>
        /// <param name="scheduler">The scheduler for dispatching updates, or <see langword="null"/> to use the default.</param>
        /// <returns>A read-only observable collection that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FilteredReactiveView<T> CreateView(ISequencer? scheduler) =>
            list.CreateView(scheduler, DefaultThrottleMs);

        /// <summary>Creates an unfiltered view using the default scheduler and specified throttling.</summary>
        /// <param name="throttleMs">The throttle interval in milliseconds.</param>
        /// <returns>A read-only observable collection that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FilteredReactiveView<T> CreateView(int throttleMs) =>
            list.CreateView((ISequencer?)null, throttleMs);

        /// <summary>Creates an unfiltered view of the reactive list that updates automatically when the source changes.</summary>
        /// <param name="scheduler">Optional scheduler for dispatching updates. Defaults to CurrentThreadScheduler.</param>
        /// <param name="throttleMs">Throttle interval in milliseconds. Defaults to 50ms.</param>
        /// <returns>A read-only observable collection that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FilteredReactiveView<T> CreateView(
            ISequencer? scheduler,
            int throttleMs) =>
            list.CreateView(static _ => true, scheduler, throttleMs);

        /// <summary>Creates a dynamically filtered view that rebuilds when the filter predicate changes.</summary>
        /// <param name="filterObservable">An observable that emits filter predicates.</param>
        /// <returns>A read-only observable collection that updates when the source or filter changes.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public DynamicFilteredReactiveView<T> CreateView(IObservable<Func<T, bool>> filterObservable) =>
            list.CreateView(filterObservable, null, DefaultThrottleMs);

        /// <summary>Creates a dynamically filtered view using the specified scheduler and default throttling.</summary>
        /// <param name="filterObservable">An observable that emits filter predicates.</param>
        /// <param name="scheduler">The scheduler for dispatching updates, or <see langword="null"/> to use the default.</param>
        /// <returns>A read-only observable collection that updates when the source or filter changes.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public DynamicFilteredReactiveView<T> CreateView(IObservable<Func<T, bool>> filterObservable, ISequencer? scheduler) =>
            list.CreateView(filterObservable, scheduler, DefaultThrottleMs);

        /// <summary>Creates a dynamically filtered view using the default scheduler and specified throttling.</summary>
        /// <param name="filterObservable">An observable that emits filter predicates.</param>
        /// <param name="throttleMs">The throttle interval in milliseconds.</param>
        /// <returns>A read-only observable collection that updates when the source or filter changes.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public DynamicFilteredReactiveView<T> CreateView(IObservable<Func<T, bool>> filterObservable, int throttleMs) =>
            list.CreateView(filterObservable, null, throttleMs);

        /// <summary>Creates a dynamically filtered view that rebuilds when the filter predicate changes.</summary>
        /// <param name="filterObservable">An observable that emits filter predicates.</param>
        /// <param name="scheduler">Optional scheduler for dispatching updates. Defaults to CurrentThreadScheduler.</param>
        /// <param name="throttleMs">Throttle interval in milliseconds. Defaults to 50ms.</param>
        /// <returns>A read-only observable collection that updates when the source or filter changes.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>list is null</c>.</exception>
        public DynamicFilteredReactiveView<T> CreateView(
            IObservable<Func<T, bool>> filterObservable,
            ISequencer? scheduler,
            int throttleMs)
        {
            var options = ReactiveViewHelpers.ResolveListViewOptions(list, filterObservable, scheduler, throttleMs);
            return new(list, filterObservable, options.Scheduler, options.Throttle);
        }

        /// <summary>Creates a sorted view of the reactive list that updates automatically when the source changes.</summary>
        /// <param name="comparer">The comparer to use for sorting.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy(IComparer<T> comparer) =>
            list.SortBy(comparer, null, DefaultThrottleMs);

        /// <summary>Creates a sorted view using the specified scheduler and default throttling.</summary>
        /// <param name="comparer">The comparer to use for sorting.</param>
        /// <param name="scheduler">The scheduler for dispatching updates, or <see langword="null"/> to use the default.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy(IComparer<T> comparer, ISequencer? scheduler) =>
            list.SortBy(comparer, scheduler, DefaultThrottleMs);

        /// <summary>Creates a sorted view using the default scheduler and specified throttling.</summary>
        /// <param name="comparer">The comparer to use for sorting.</param>
        /// <param name="throttleMs">The throttle interval in milliseconds.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy(IComparer<T> comparer, int throttleMs) =>
            list.SortBy(comparer, null, throttleMs);

        /// <summary>Creates a sorted view of the reactive list that updates automatically when the source changes.</summary>
        /// <param name="comparer">The comparer to use for sorting.</param>
        /// <param name="scheduler">Optional scheduler for dispatching updates. Defaults to CurrentThreadScheduler.</param>
        /// <param name="throttleMs">Throttle interval in milliseconds. Zero disables throttling; updates use the specified scheduler.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>list is null</c>.</exception>
        public SortedReactiveView<T> SortBy(
            IComparer<T> comparer,
            ISequencer? scheduler,
            int throttleMs)
        {
            var options = ReactiveViewHelpers.ResolveListViewOptions(list, comparer, scheduler, throttleMs);
            return new(list, comparer, options.Scheduler, options.Throttle);
        }

        /// <summary>Creates a sorted view of the reactive list using a key selector.</summary>
        /// <typeparam name="TKey">The type of the sort key.</typeparam>
        /// <param name="keySelector">A function to extract the sort key.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy<TKey>(Func<T, TKey> keySelector) =>
            list.SortBy(keySelector, false, null, DefaultThrottleMs);

        /// <summary>Creates a sorted view using a key selector and direction.</summary>
        /// <typeparam name="TKey">The type of the sort key.</typeparam>
        /// <param name="keySelector">A function to extract the sort key.</param>
        /// <param name="descending">Whether to sort in descending order.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy<TKey>(Func<T, TKey> keySelector, bool descending) =>
            list.SortBy(keySelector, descending, null, DefaultThrottleMs);

        /// <summary>Creates an ascending sorted view using the specified scheduler and default throttling.</summary>
        /// <typeparam name="TKey">The type of the sort key.</typeparam>
        /// <param name="keySelector">A function to extract the sort key.</param>
        /// <param name="scheduler">The scheduler for dispatching updates, or <see langword="null"/> to use the default.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy<TKey>(Func<T, TKey> keySelector, ISequencer? scheduler) =>
            list.SortBy(keySelector, false, scheduler, DefaultThrottleMs);

        /// <summary>Creates an ascending sorted view using the default scheduler and specified throttling.</summary>
        /// <typeparam name="TKey">The type of the sort key.</typeparam>
        /// <param name="keySelector">A function to extract the sort key.</param>
        /// <param name="throttleMs">The throttle interval in milliseconds.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy<TKey>(Func<T, TKey> keySelector, int throttleMs) =>
            list.SortBy(keySelector, false, null, throttleMs);

        /// <summary>Creates a sorted view using the specified direction and scheduler with default throttling.</summary>
        /// <typeparam name="TKey">The type of the sort key.</typeparam>
        /// <param name="keySelector">A function to extract the sort key.</param>
        /// <param name="descending">Whether to sort in descending order.</param>
        /// <param name="scheduler">The scheduler for dispatching updates, or <see langword="null"/> to use the default.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy<TKey>(Func<T, TKey> keySelector, bool descending, ISequencer? scheduler) =>
            list.SortBy(keySelector, descending, scheduler, DefaultThrottleMs);

        /// <summary>Creates a sorted view using the specified direction, default scheduler, and throttling.</summary>
        /// <typeparam name="TKey">The type of the sort key.</typeparam>
        /// <param name="keySelector">A function to extract the sort key.</param>
        /// <param name="descending">Whether to sort in descending order.</param>
        /// <param name="throttleMs">The throttle interval in milliseconds.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy<TKey>(Func<T, TKey> keySelector, bool descending, int throttleMs) =>
            list.SortBy(keySelector, descending, null, throttleMs);

        /// <summary>Creates an ascending sorted view using the specified scheduler and throttling.</summary>
        /// <typeparam name="TKey">The type of the sort key.</typeparam>
        /// <param name="keySelector">A function to extract the sort key.</param>
        /// <param name="scheduler">The scheduler for dispatching updates, or <see langword="null"/> to use the default.</param>
        /// <param name="throttleMs">The throttle interval in milliseconds.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SortedReactiveView<T> SortBy<TKey>(Func<T, TKey> keySelector, ISequencer? scheduler, int throttleMs) =>
            list.SortBy(keySelector, false, scheduler, throttleMs);

        /// <summary>Creates a sorted view of the reactive list using a key selector.</summary>
        /// <typeparam name="TKey">The type of the sort key.</typeparam>
        /// <param name="keySelector">A function to extract the sort key.</param>
        /// <param name="descending">Whether to sort in descending order.</param>
        /// <param name="scheduler">Optional scheduler for dispatching updates. Defaults to CurrentThreadScheduler.</param>
        /// <param name="throttleMs">Throttle interval in milliseconds. Zero disables throttling; updates use the specified scheduler.</param>
        /// <returns>A sorted view that stays synchronized with the source.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>list is null</c>.</exception>
        public SortedReactiveView<T> SortBy<TKey>(
            Func<T, TKey> keySelector,
            bool descending,
            ISequencer? scheduler,
            int throttleMs)
        {
            var options = ReactiveViewHelpers.ResolveListViewOptions(list, keySelector, scheduler, throttleMs);
            var comparer = descending
                ? Comparer<T>.Create((x, y) => Comparer<TKey>.Default.Compare(keySelector(y), keySelector(x)))
                : Comparer<T>.Create((x, y) => Comparer<TKey>.Default.Compare(keySelector(x), keySelector(y)));

            return new(list, comparer, options.Scheduler, options.Throttle);
        }

        /// <summary>Creates a grouped view of the reactive list.</summary>
        /// <typeparam name="TKey">The type of the grouping key.</typeparam>
        /// <param name="keySelector">A function to extract the key for grouping.</param>
        /// <returns>A grouped view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public GroupedReactiveView<T, TKey> GroupBy<TKey>(Func<T, TKey> keySelector)
            where TKey : notnull =>
            list.GroupBy(keySelector, null, DefaultThrottleMs);

        /// <summary>Creates a grouped view using the specified scheduler and default throttling.</summary>
        /// <typeparam name="TKey">The type of the grouping key.</typeparam>
        /// <param name="keySelector">A function to extract the key for grouping.</param>
        /// <param name="scheduler">The scheduler for dispatching updates, or <see langword="null"/> to use the default.</param>
        /// <returns>A grouped view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public GroupedReactiveView<T, TKey> GroupBy<TKey>(Func<T, TKey> keySelector, ISequencer? scheduler)
            where TKey : notnull =>
            list.GroupBy(keySelector, scheduler, DefaultThrottleMs);

        /// <summary>Creates a grouped view using the default scheduler and specified throttling.</summary>
        /// <typeparam name="TKey">The type of the grouping key.</typeparam>
        /// <param name="keySelector">A function to extract the key for grouping.</param>
        /// <param name="throttleMs">The throttle interval in milliseconds.</param>
        /// <returns>A grouped view that stays synchronized with the source.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public GroupedReactiveView<T, TKey> GroupBy<TKey>(Func<T, TKey> keySelector, int throttleMs)
            where TKey : notnull =>
            list.GroupBy(keySelector, null, throttleMs);

        /// <summary>Creates a grouped view of the reactive list.</summary>
        /// <typeparam name="TKey">The type of the grouping key.</typeparam>
        /// <param name="keySelector">A function to extract the key for grouping.</param>
        /// <param name="scheduler">Optional scheduler for dispatching updates. Defaults to CurrentThreadScheduler.</param>
        /// <param name="throttleMs">Throttle interval in milliseconds. Zero disables throttling; updates use the specified scheduler.</param>
        /// <returns>A grouped view that stays synchronized with the source.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>list is null</c>.</exception>
        public GroupedReactiveView<T, TKey> GroupBy<TKey>(
            Func<T, TKey> keySelector,
            ISequencer? scheduler,
            int throttleMs)
            where TKey : notnull
        {
            var options = ReactiveViewHelpers.ResolveListViewOptions(list, keySelector, scheduler, throttleMs);
            return new(list, keySelector, options.Scheduler, options.Throttle);
        }
    }

    /// <summary>Extensions for reactive sources.</summary>
    /// <typeparam name="T">The item type carried by the receiver.</typeparam>
    /// <param name="source">The source sequence.</param>
    extension<T>(IReactiveSource<T> source)
        where T : notnull
    {
        /// <summary>
        /// Creates a dynamic, reactive view of the source that updates in response to changes in a query observable and
        /// applies a filter to determine which items are included.
        /// </summary>
        /// <typeparam name="TQuery">The type of the query values emitted by the observable that influence the filtering logic.</typeparam>
        /// <param name="queryObservable">An observable sequence that emits query values used to update the filter applied to the source. Cannot be null.</param>
        /// <param name="filter">A function that determines whether a given item in the source matches the current query. The function receives the
        /// current query and an item, and returns <see langword="true"/> to include the item in the view; otherwise, <see
        /// langword="false"/>. Cannot be null.</param>
        /// <param name="scheduler">The scheduler used to observe and process updates to the view.</param>
        /// <returns>A dynamic view that uses the default throttle interval.</returns>
        /// <remarks>The returned view updates in response to both changes in the source and changes in the
        /// query observable. Updates are throttled according to the specified interval to avoid excessive refreshes when
        /// queries change rapidly.</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public DynamicReactiveView<T> CreateView<TQuery>(
            IObservable<TQuery> queryObservable,
            Func<TQuery, T, bool> filter,
            ISequencer scheduler) =>
            source.CreateView(queryObservable, filter, scheduler, DefaultThrottleMs);

        /// <summary>Creates a dynamic reactive view using a query observable.</summary>
        /// <typeparam name="TQuery">The type of query values.</typeparam>
        /// <param name="queryObservable">The observable sequence of query values.</param>
        /// <param name="filter">The query-aware item predicate.</param>
        /// <param name="scheduler">The scheduler used to process updates.</param>
        /// <param name="throttleMs">The minimum time, in milliseconds, to wait before applying updates after a query change. Defaults to 50
        /// milliseconds.</param>
        /// <returns>A <see cref="DynamicReactiveView{T}"/> that reflects the filtered view of the source and updates automatically as
        /// the query observable emits new values.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>source is null</c>.</exception>
        public DynamicReactiveView<T> CreateView<TQuery>(IObservable<TQuery> queryObservable, Func<TQuery, T, bool> filter, ISequencer scheduler, int throttleMs)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(queryObservable);
            ThrowHelper.ThrowIfNull(filter);
#else
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (queryObservable is null)
            {
                throw new ArgumentNullException(nameof(queryObservable));
            }

            if (filter is null)
            {
                throw new ArgumentNullException(nameof(filter));
            }
#endif

            // Convert query observable to a filter observable
            var filterObservable = queryObservable.Map<TQuery, Func<T, bool>>(query => item => filter(query, item));

            return new(source, filterObservable, TimeSpan.FromMilliseconds(throttleMs), scheduler);
        }

        /// <summary>Creates a reactive view with a dynamic filter that rebuilds when the filter observable emits a new predicate.</summary>
        /// <param name="filterObservable">An observable that emits filter predicates. When a new predicate is emitted, the view rebuilds its contents.</param>
        /// <param name="scheduler">The scheduler used to manage update notifications for the view.</param>
        /// <returns>A dynamic view that uses the default throttle interval.</returns>
        /// <remarks>The view automatically rebuilds its contents when the filter observable emits a new predicate.
        /// This is useful for implementing dynamic search functionality where the search criteria can change over time.</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public DynamicReactiveView<T> CreateView(IObservable<Func<T, bool>> filterObservable, ISequencer scheduler) =>
            source.CreateView(filterObservable, scheduler, DefaultThrottleMs);

        /// <summary>Creates a reactive view with a dynamic filter.</summary>
        /// <param name="filterObservable">An observable that emits filter predicates.</param>
        /// <param name="scheduler">The scheduler used to manage update notifications.</param>
        /// <param name="throttleMs">The minimum time interval, in milliseconds, to wait before propagating updates to the view. Defaults to 50
        /// milliseconds.</param>
        /// <returns>A <see cref="DynamicReactiveView{T}"/> that reflects the filtered contents of the source and updates reactively
        /// as the source changes or the filter predicate changes.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>source is null</c>.</exception>
        public DynamicReactiveView<T> CreateView(IObservable<Func<T, bool>> filterObservable, ISequencer scheduler, int throttleMs)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(filterObservable);
#else
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (filterObservable is null)
            {
                throw new ArgumentNullException(nameof(filterObservable));
            }
#endif

            return new(source, filterObservable, TimeSpan.FromMilliseconds(throttleMs), scheduler);
        }

        /// <summary>
        /// Creates a reactive view over the specified quaternary source that updates in response to changes, with optional
        /// throttling.
        /// </summary>
        /// <param name="scheduler">The scheduler used to dispatch change notifications to the reactive view. Cannot be null.</param>
        /// <returns>A <see cref="ReactiveView{T}"/> that reflects the current state of the source and updates when the source changes, subject to the
        /// specified throttling.</returns>
        /// <remarks>The returned view provides a thread-safe, observable snapshot of the source. Change
        /// notifications are throttled to avoid excessive updates when the source changes rapidly. Use this method to
        /// efficiently bind UI or other observers to dynamic data sources.</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ReactiveView<T> CreateView(ISequencer scheduler) =>
            source.CreateView(scheduler, DefaultThrottleMs);

        /// <summary>Creates a reactive view over the source with explicit throttling.</summary>
        /// <param name="scheduler">The scheduler used to dispatch change notifications.</param>
        /// <param name="throttleMs">The minimum interval, in milliseconds, between change notifications.</param>
        /// <returns>A reactive view that reflects the source.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>source is null</c>.</exception>
        public ReactiveView<T> CreateView(ISequencer scheduler, int throttleMs)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(source);
#else
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }
#endif

            // Thread-safe snapshot
            var snapshot = source.ToArray();
            return new(source.Stream, snapshot, static _ => true, TimeSpan.FromMilliseconds(throttleMs), scheduler);
        }

        /// <summary>
        /// Creates a reactive view of the specified quaternary source that updates in response to changes, applying the given
        /// filter and throttling updates as specified.
        /// </summary>
        /// <param name="filter">A function that determines whether an element should be included in the view. Only elements for which this
        /// function returns <see langword="true"/> are included.</param>
        /// <param name="scheduler">The scheduler used to manage update notifications for the view.</param>
        /// <returns>A filtered reactive view that uses the default throttle interval.</returns>
        /// <remarks>The returned view is updated in a thread-safe manner and only includes items that satisfy the
        /// specified filter. Updates are throttled to avoid excessive notifications when the source changes
        /// rapidly.</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ReactiveView<T> CreateView(Func<T, bool> filter, ISequencer scheduler) =>
            source.CreateView(filter, scheduler, DefaultThrottleMs);

        /// <summary>Creates a filtered reactive view over the source.</summary>
        /// <param name="filter">The predicate that selects included elements.</param>
        /// <param name="scheduler">The scheduler used to manage update notifications.</param>
        /// <param name="throttleMs">The minimum time interval, in milliseconds, to wait before propagating updates to the view. Defaults to 50
        /// milliseconds.</param>
        /// <returns>A <see cref="ReactiveView{T}"/> that reflects the filtered contents of the source and updates reactively as
        /// the source changes.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <c>source is null</c>.</exception>
        public ReactiveView<T> CreateView(Func<T, bool> filter, ISequencer scheduler, int throttleMs)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(source);
#else
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }
#endif

            // Thread-safe snapshot
            var snapshot = source.ToArray();
            return new(source.Stream, snapshot, filter, TimeSpan.FromMilliseconds(throttleMs), scheduler);
        }

        /// <summary>Connects to the change stream and converts to ChangeSet format for compatibility with DynamicData-style processing.</summary>
        /// <returns>An observable stream of change sets representing all modifications to the source.</returns>
        /// <remarks>
        /// This is a convenience method that bridges the Stream-based notification model
        /// with ChangeSet-based processing patterns.
        /// </remarks>
        public IObservable<ChangeSet<T>> Connect()
        {
            ThrowHelper.ThrowIfNull(source);

            return Observable.Defer(() =>
            {
                var initialItems = source.ToArray();
                var changeStream = source.Stream.ToChangeSets();
                if (initialItems.Length == 0)
                {
                    return changeStream;
                }

                var initialChanges = new Change<T>[initialItems.Length];
                for (var i = 0; i < initialItems.Length; i++)
                {
                    initialChanges[i] = Change<T>.CreateAdd(initialItems[i], i);
                }

                return Signal.Emit(new ChangeSet<T>(initialChanges)).Chain(changeStream);
            });
        }

        /// <summary>Validates a property expression and returns the source's change stream.</summary>
        /// <param name="property">An expression specifying a property of <typeparamref name="T"/>.</param>
        /// <returns>The source's <see cref="IReactiveSource{T}.Stream"/>.</returns>
        /// <exception cref="ArgumentException">Thrown if <paramref name="property"/> does not refer to a property.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <c>source is null</c>.</exception>
        /// <remarks>This overload only validates that <paramref name="property"/> names a property and then returns the source's own
        /// <see cref="IReactiveSource{T}.Stream"/> unchanged. It does not watch items for property changes. To receive refreshes, connect the source
        /// with <see cref="Connect{T}(IReactiveSource{T})"/> and use the change-set <c>AutoRefresh</c> overload.</remarks>
        public IObservable<CacheNotify<T>> AutoRefresh(Expression<Func<T, object>> property)
        {
#if NET8_0_OR_GREATER
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(property);
#else
            if (source is null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (property is null)
            {
                throw new ArgumentNullException(nameof(property));
            }
#endif

            _ = (property.Body as MemberExpression)?.Member
                ?? throw new ArgumentException("Expression must be a property", nameof(property));

            // Return the Stream directly - it already provides all change notifications
            // The caller can subscribe and handle refresh logic based on item property changes
            return source.Stream;
        }
    }

    /// <summary>Applies a dynamic filter to one notification.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="notification">The notification.</param>
    /// <param name="filter">The current filter.</param>
    /// <returns>The notification to forward, or <see langword="null"/> when the filter drops it.</returns>
    /// <remarks>
    /// Additions, moves and refreshes pass when the item matches. Removals and clears always pass so downstream collections can drop items that
    /// matched an earlier filter. An update becomes an update, an addition, a removal or nothing depending on whether the old and new items match.
    /// </remarks>
    internal static CacheNotify<T>? FilterNotification<T>(CacheNotify<T> notification, Func<T, bool> filter)
        where T : notnull =>
        notification.Action switch
        {
            CacheAction.Cleared or CacheAction.Removed => notification,
            CacheAction.Added or CacheAction.Moved or CacheAction.Refreshed =>
                notification.Item is not null && filter(notification.Item) ? notification : null,
            CacheAction.Updated => FilterUpdate(notification, filter),
            CacheAction.BatchAdded or CacheAction.BatchRemoved or CacheAction.BatchOperation when notification.Batch is not null =>
                NarrowBatch(notification, filter),
            _ => null
        };

    /// <summary>Keeps the matching items of a batch notification and its action.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="notification">The batch notification.</param>
    /// <param name="filter">The predicate.</param>
    /// <returns>The original notification when every item matches, a narrowed copy when some do, or <see langword="null"/> when none do.</returns>
    /// <remarks>The narrowed batch is a new array that the pipeline never returns to a pool.</remarks>
    internal static CacheNotify<T>? NarrowBatch<T>(CacheNotify<T> notification, Func<T, bool> filter)
        where T : notnull
    {
        // The predicate runs once per item, so an unstable or side-effecting predicate cannot disagree with itself.
        var batch = notification.Batch!;
        var kept = new T[batch.Count];
        var written = 0;
        for (var i = 0; i < batch.Count; i++)
        {
            var item = batch.Items[i];
            if (!filter(item))
            {
                continue;
            }

            kept[written] = item;
            written++;
        }

        if (written == 0)
        {
            return null;
        }

        return written == batch.Count
            ? notification
            : new(notification.Action, default, new PooledBatch<T>(kept, written, ReturnToPool: false));
    }

    /// <summary>Applies a dynamic filter to an update notification.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="notification">The update notification.</param>
    /// <param name="filter">The current filter.</param>
    /// <returns>The notification to forward, or <see langword="null"/> when neither the old nor the new item matches.</returns>
    internal static CacheNotify<T>? FilterUpdate<T>(CacheNotify<T> notification, Func<T, bool> filter)
        where T : notnull
    {
        var current = notification.Item;
        var previous = notification.Previous;
        var currentMatches = current is not null && filter(current);
        var previousMatches = previous is not null && filter(previous);
        if (currentMatches && previousMatches)
        {
            return notification;
        }

        if (currentMatches)
        {
            return new(CacheAction.Added, current, null, notification.CurrentIndex);
        }

        return previousMatches ? new(CacheAction.Removed, previous, null, notification.CurrentIndex) : null;
    }

    /// <summary>Filters the items in a batch notification based on a specified predicate.</summary>
    /// <typeparam name="T">The type of items contained in the batch notification. Must be non-nullable.</typeparam>
    /// <param name="notification">The batch notification containing the items to filter.</param>
    /// <param name="filter">A predicate function used to determine whether an item in the batch should be included in the result.</param>
    /// <returns>A new batch notification containing only the items that satisfy the predicate, or <see langword="null"/> when none match.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static CacheNotify<T>? FilterBatchByPredicate<T>(CacheNotify<T> notification, Func<T, bool> filter)
        where T : notnull =>
        BatchFilterHelper.FilterBatch(notification, filter, static (item, predicate) => predicate(item));

    /// <summary>Filters the items in a batch notification to include only those present in <paramref name="matchingItems"/>.</summary>
    /// <typeparam name="T">The type of items contained in the batch. Must be non-nullable.</typeparam>
    /// <param name="notification">The batch notification containing the items to filter.</param>
    /// <param name="matchingItems">A set of items to match against.</param>
    /// <returns>A new batch notification containing only the matching items, or <see langword="null"/> when none match.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static CacheNotify<T>? FilterBatch<T>(CacheNotify<T> notification, HashSet<T> matchingItems)
        where T : notnull =>
        BatchFilterHelper.FilterBatch(notification, matchingItems, static (item, set) => set.Contains(item));

    /// <summary>Disposes a grouped subscription and every group it created.</summary>
    /// <typeparam name="TKey">The grouping key type.</typeparam>
    /// <typeparam name="T">The grouped item type.</typeparam>
    /// <param name="subscription">The source subscription.</param>
    /// <param name="groups">The groups created by the subscription.</param>
    private static void DisposeGroups<TKey, T>(IDisposable subscription, List<GroupedObservable<TKey, T>> groups)
    {
        subscription.Dispose();
        foreach (var group in groups)
        {
            group.Dispose();
        }
    }
}
