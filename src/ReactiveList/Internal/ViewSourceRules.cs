// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Builds projection rules that filter a whole source.</summary>
internal static class ViewSourceRules
{
    /// <summary>The number of times a source copy is attempted before the failure is allowed to surface.</summary>
    private const int CopyAttempts = 64;

    /// <summary>Creates rules that rebuild a projection by filtering every source item.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source to read.</param>
    /// <param name="filter">The membership predicate.</param>
    /// <param name="sameEntry">Tells whether two items are the same source entry, when updates do not name the replaced item.</param>
    /// <returns>The rules.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ProjectionRules<T> Create<T>(IReactiveSource<T> source, Func<T, bool> filter, Func<T, T, bool>? sameEntry = null)
        where T : notnull =>
        Create(source, static item => item, filter, sameEntry, previousIsReliable: sameEntry is null);

    /// <summary>Creates rules that rebuild a projection of selected source items by filtering every source item.</summary>
    /// <typeparam name="TSource">The source item type.</typeparam>
    /// <typeparam name="T">The projected element type.</typeparam>
    /// <param name="source">The source to read.</param>
    /// <param name="select">Converts a source item to a projected element.</param>
    /// <param name="filter">The membership predicate over projected elements.</param>
    /// <param name="sameEntry">Tells whether two elements are the same source entry, when updates do not name the replaced item.</param>
    /// <param name="previousIsReliable">Whether the source names the replaced item in update notifications.</param>
    /// <returns>The rules.</returns>
    internal static ProjectionRules<T> Create<TSource, T>(
        IReactiveSource<TSource> source,
        Func<TSource, T> select,
        Func<T, bool> filter,
        Func<T, T, bool>? sameEntry = null,
        bool previousIsReliable = true)
        where TSource : notnull =>
        new(filter, () => Snapshot(source, select, filter), null, sameEntry, previousIsReliable);

    /// <summary>Copies a source, retrying when a concurrent mutation makes the copy fail.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source to copy.</param>
    /// <returns>The copied items.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T[] ReadSource<T>(IReactiveSource<T> source)
        where T : notnull =>
        CopyWithRetry(source, static current => current.ToArray());

    /// <summary>Runs a copy, retrying when a concurrent mutation makes it fail, and lets the failure surface on the last attempt.</summary>
    /// <typeparam name="TState">The state the copy reads.</typeparam>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="state">The state passed to <paramref name="copy"/>.</param>
    /// <param name="copy">Copies the items.</param>
    /// <returns>The copied items.</returns>
    internal static T[] CopyWithRetry<TState, T>(TState state, Func<TState, T[]> copy)
    {
        for (var attempt = 1; attempt < CopyAttempts; attempt++)
        {
            try
            {
                return copy(state);
            }
            catch (ArgumentException)
            {
                // The source changed size while it was being copied.
            }
            catch (InvalidOperationException)
            {
                // The source was modified while it was being enumerated.
            }
            catch (IndexOutOfRangeException)
            {
                // The source shrank between sizing the copy and filling it.
            }
        }

        return copy(state);
    }

    /// <summary>Copies a source and the revision it had, retrying while the revision moves during the copy.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source to copy.</param>
    /// <returns>The copied items and their revision.</returns>
    internal static (T[] Items, long Version) ReadVersioned<T>(IReactiveSource<T> source)
        where T : notnull
    {
        if (source is IVersionedSnapshotSource<T> versioned)
        {
            // The copy and its version come from one consistent read, so no retry or later confirmation is needed.
            var copy = versioned.CopyVersioned(out var copyVersion);
            return (copy, copyVersion);
        }

        var items = Array.Empty<T>();
        var version = 0L;
        for (var attempt = 0; attempt < CopyAttempts; attempt++)
        {
            // Reporting the earlier revision when it keeps moving errs towards re-applying a change, which the
            // projection's size check repairs, rather than skipping one.
            version = source.Version;
            items = ReadSource(source);
            if (version == source.Version)
            {
                break;
            }
        }

        return (items, version);
    }

    /// <summary>Reads the matching items of a source together with its size.</summary>
    /// <typeparam name="TSource">The source item type.</typeparam>
    /// <typeparam name="T">The projected element type.</typeparam>
    /// <param name="source">The source to read.</param>
    /// <param name="select">Converts a source item to a projected element.</param>
    /// <param name="filter">The membership predicate.</param>
    /// <returns>The matching items and the source size.</returns>
    private static SourceSnapshot<T> Snapshot<TSource, T>(IReactiveSource<TSource> source, Func<TSource, T> select, Func<T, bool> filter)
        where TSource : notnull
    {
        var (all, version) = ReadVersioned(source);
        var matching = new List<T>(all.Length);
        for (var i = 0; i < all.Length; i++)
        {
            var item = select(all[i]);
            if (filter(item))
            {
                matching.Add(item);
            }
        }

        return new(matching, all.Length, version);
    }
}
