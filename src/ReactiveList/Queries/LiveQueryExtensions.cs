// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Provides the <c>Live</c> entry point of every reactive source.</summary>
public static class LiveQueryExtensions
{
    /// <summary>Extensions for dictionaries.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="dictionary">The dictionary.</param>
    extension<TKey, TValue>(IQuaternaryDictionary<TKey, TValue> dictionary)
        where TKey : notnull
    {
        /// <summary>Gets a live query over the entries of the dictionary.</summary>
        /// <exception cref="ArgumentNullException">Thrown when the dictionary is <see langword="null"/>.</exception>
        public LiveQuery<KeyValuePair<TKey, TValue>> Live
        {
            get
            {
                ArgumentExceptionHelper.ThrowIfNull(dictionary);
                return new(new LiveFeed<KeyValuePair<TKey, TValue>, KeyValuePair<TKey, TValue>>(
                    dictionary,
                    LiveMaps.Identity,
                    true,
                    false,
                    LiveKeyValueComparer<TKey, TValue>.Instance,
                    LiveMaps.SameKey,
                    dictionary));
            }
        }
    }

    /// <summary>Extensions for reactive sources.</summary>
    /// <typeparam name="T">The item type of the source.</typeparam>
    /// <param name="source">The source.</param>
    extension<T>(IReactiveSource<T> source)
        where T : notnull
    {
        /// <summary>Gets a live query over the source, whose members carry the LINQ operator names and run as one fused view or subscription.</summary>
        /// <exception cref="ArgumentNullException">Thrown when the source is <see langword="null"/>.</exception>
        public LiveQuery<T> Live
        {
            get
            {
                ArgumentExceptionHelper.ThrowIfNull(source);
                return new(new LiveFeed<T, T>(source, LiveMaps.Identity, true, false, EqualityComparer<T>.Default, null, null));
            }
        }
    }

    /// <summary>Extensions for live queries over dictionary entries.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="query">The query.</param>
    extension<TKey, TValue>(LiveQuery<KeyValuePair<TKey, TValue>> query)
        where TKey : notnull
    {
        /// <summary>Reports the value stored under a key, now and whenever it changes, using the dictionary's keyed lookup.</summary>
        /// <param name="key">The key.</param>
        /// <returns>The state stream, which completes when the dictionary is disposed.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the query was not made directly from a dictionary with filters only.</exception>
        public IObservable<LiveValue<TValue>> ObserveValue(TKey key)
        {
            if (query.Feed is not LiveFeed<KeyValuePair<TKey, TValue>, KeyValuePair<TKey, TValue>> { Keyed: IQuaternaryDictionary<TKey, TValue> dictionary } feed)
            {
                throw new InvalidOperationException("ObserveValue needs a query made directly from a dictionary, with at most Where clauses.");
            }

            var reader = new LiveKeyReader<TKey, TValue>(dictionary, key, feed.PlainPredicate);
            return new LiveTallyObservable<KeyValuePair<TKey, TValue>, LiveValue<TValue>>(dictionary, null, static _ => default, reader.Read);
        }
    }
}
