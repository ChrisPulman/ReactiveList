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
    /// <returns>The rules.</returns>
    internal static ProjectionRules<T> Create<T>(IReactiveSource<T> source, Func<T, bool> filter)
        where T : notnull =>
        new(filter, () => Snapshot(source, filter), null);

    /// <summary>Copies a source, retrying when a concurrent mutation makes the copy fail.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source to copy.</param>
    /// <returns>The copied items.</returns>
    internal static T[] ReadSource<T>(IReactiveSource<T> source)
        where T : notnull
    {
        for (var attempt = 1; attempt < CopyAttempts; attempt++)
        {
            try
            {
                return source.ToArray();
            }
            catch (ArgumentException)
            {
                // The source changed size while it was being copied.
            }
            catch (InvalidOperationException)
            {
                // The source was modified while it was being enumerated.
            }
        }

        return source.ToArray();
    }

    /// <summary>Reads the matching items of a source together with its size.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source to read.</param>
    /// <param name="filter">The membership predicate.</param>
    /// <returns>The matching items and the source size.</returns>
    private static SourceSnapshot<T> Snapshot<T>(IReactiveSource<T> source, Func<T, bool> filter)
        where T : notnull
    {
        var (all, version) = ReadVersioned(source);
        var matching = new List<T>(all.Length);
        for (var i = 0; i < all.Length; i++)
        {
            if (filter(all[i]))
            {
                matching.Add(all[i]);
            }
        }

        return new(matching, all.Length, version);
    }

    /// <summary>Copies a source and the revision it had, retrying while the revision moves during the copy.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source to copy.</param>
    /// <returns>The copied items and their revision.</returns>
    private static (T[] Items, long Version) ReadVersioned<T>(IReactiveSource<T> source)
        where T : notnull
    {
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
}
