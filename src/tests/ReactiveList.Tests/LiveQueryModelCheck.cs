// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Compares live views with the LINQ result computed from the source items.</summary>
internal static class LiveQueryModelCheck
{
    /// <summary>The number of random scripts each model test runs.</summary>
    internal const int Scripts = 30;

    /// <summary>The longest generated script.</summary>
    internal const int MaxScriptLength = 24;

    /// <summary>Generates mutation scripts.</summary>
    internal static readonly Gen<LiveQueryOp[]> ScriptGen =
        Gen.Select(Gen.Int[0, LiveQueryOps.KindCount - 1], Gen.Int[0, 9], Gen.Int[0, 9], static (kind, a, b) => new LiveQueryOp(kind, a, b)).Array[0, MaxScriptLength];

    /// <summary>Takes random scripts from the generator.</summary>
    /// <returns>The scripts.</returns>
    internal static List<LiveQueryOp[]> SampleScripts()
    {
        List<LiveQueryOp[]> scripts = [];
        ScriptGen.Sample(scripts.Add, iter: Scripts, threads: 1);
        return scripts;
    }

    /// <summary>Tells whether a view holds what the query should produce for the source items.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="actual">The view contents.</param>
    /// <param name="query">The query.</param>
    /// <param name="source">The source items.</param>
    /// <param name="strict">Whether ties must follow source order, as they do for an ordered source.</param>
    /// <returns><see langword="true"/> when the view agrees with the model.</returns>
    internal static bool Matches<T>(IReadOnlyList<T> actual, LiveQueryCase<T> query, T[] source, bool strict)
        where T : notnull
    {
        var expected = query.Expect(source).ToArray();
        if (strict || query.TotalOrder)
        {
            return actual.SequenceEqual(expected);
        }

        if (actual.Count != expected.Length)
        {
            return false;
        }

        if (query.Key is { } key && !actual.Select(key).SequenceEqual(expected.Select(key)))
        {
            return false;
        }

        return query.Windowed
            ? IsSubMultiset(actual.Select(query.Id), source.Select(query.Id))
            : actual.Select(query.Id).Order().SequenceEqual(expected.Select(query.Id).Order());
    }

    /// <summary>Waits until a view agrees with the model, then asserts it.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="view">The view.</param>
    /// <param name="query">The query.</param>
    /// <param name="read">Reads the current source items.</param>
    /// <param name="strict">Whether ties must follow source order.</param>
    /// <param name="script">The script, for the failure message.</param>
    /// <returns>A task that completes when the view agrees.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the view does not converge in time.</exception>
    internal static async Task AssertConvergedAsync<T>(LiveView<T> view, LiveQueryCase<T> query, Func<T[]> read, bool strict, LiveQueryOp[] script)
        where T : notnull
    {
        try
        {
            await TestWaitHelpers.WaitUntilAsync(() => Matches(view, query, read(), strict)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            var expected = string.Join(", ", query.Expect(read()));
            var actual = string.Join(", ", view);
            throw new InvalidOperationException($"{query.Name} did not converge. Script: {string.Join(' ', script)}. Expected: [{expected}]. Actual: [{actual}].");
        }
    }

    /// <summary>Tells whether every identity occurs in the whole at least as often as in the part.</summary>
    /// <param name="part">The identities of the part.</param>
    /// <param name="whole">The identities of the whole.</param>
    /// <returns><see langword="true"/> when the part is a sub-multiset of the whole.</returns>
    private static bool IsSubMultiset(IEnumerable<long> part, IEnumerable<long> whole)
    {
        Dictionary<long, int> available = [];
        foreach (var id in whole)
        {
            available[id] = available.GetValueOrDefault(id) + 1;
        }

        foreach (var id in part)
        {
            var remaining = available.GetValueOrDefault(id) - 1;
            if (remaining < 0)
            {
                return false;
            }

            available[id] = remaining;
        }

        return true;
    }
}
