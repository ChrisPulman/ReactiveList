// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Provides generators and assertions shared by the CsCheck based collection tests.</summary>
internal static class FuzzSupport
{
    /// <summary>The number of operation kinds the model based generators can produce.</summary>
    internal const int OperationKindCount = 14;

    /// <summary>The number of distinct item identities in a generated universe.</summary>
    internal const int Universe = 12;

    /// <summary>The default number of iterations for a model based sample.</summary>
    internal const int DefaultIterations = 150;

    /// <summary>The maximum number of operations in one generated sequence.</summary>
    internal const int MaxOperations = 40;

    /// <summary>Creates a generator for sequences of random collection operations.</summary>
    /// <returns>A generator of operation lists.</returns>
    internal static Gen<List<FuzzOperation>> Operations()
    {
        var operation = Gen.Select(
            Gen.Int[0, OperationKindCount - 1],
            Gen.Int[0, Universe - 1],
            Gen.Int[0, Universe - 1],
            Gen.Int[0, Universe - 1],
            static (kind, a, b, c) => new FuzzOperation(kind, a, b, c));
        return operation.List[1, MaxOperations];
    }

    /// <summary>Formats an operation list for failure reports.</summary>
    /// <param name="operations">The operations to describe.</param>
    /// <returns>A readable description of the operations.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Describe(List<FuzzOperation> operations) =>
        string.Join("; ", operations);

    /// <summary>Throws when two sequences do not hold the same items with the same multiplicities.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="actual">The sequence produced by the collection under test.</param>
    /// <param name="expected">The sequence produced by the model.</param>
    /// <param name="what">A description of what is compared.</param>
    /// <exception cref="InvalidOperationException">The sequences differ.</exception>
    internal static void SameMultiset<T>(IEnumerable<T> actual, IEnumerable<T> expected, string what)
        where T : notnull
    {
        var counts = new Dictionary<T, int>();
        foreach (var item in expected)
        {
            counts[item] = counts.TryGetValue(item, out var existing) ? existing + 1 : 1;
        }

        var surplus = new List<T>();
        foreach (var item in actual)
        {
            if (counts.TryGetValue(item, out var remaining) && remaining > 0)
            {
                counts[item] = remaining - 1;
            }
            else
            {
                surplus.Add(item);
            }
        }

        var missing = new List<T>();
        foreach (var pair in counts)
        {
            for (var i = 0; i < pair.Value; i++)
            {
                missing.Add(pair.Key);
            }
        }

        if (surplus.Count == 0 && missing.Count == 0)
        {
            return;
        }

        throw new InvalidOperationException(
            $"{what}: unexpected [{string.Join(", ", surplus)}] missing [{string.Join(", ", missing)}]");
    }

    /// <summary>Throws when two values differ.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="actual">The value produced by the collection under test.</param>
    /// <param name="expected">The value produced by the model.</param>
    /// <param name="what">A description of what is compared.</param>
    /// <exception cref="InvalidOperationException">The values differ.</exception>
    internal static void AreEqual<T>(T actual, T expected, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
        {
            throw new InvalidOperationException($"{what}: expected {expected} but was {actual}");
        }
    }

    /// <summary>Throws when a condition does not hold.</summary>
    /// <param name="condition">The condition that must be true.</param>
    /// <param name="what">A description of the expectation.</param>
    /// <exception cref="InvalidOperationException">The condition is false.</exception>
    internal static void IsTrue(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException(what);
        }
    }
}
