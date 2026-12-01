// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Benchmarks;

/// <summary>Measures the time and bytes needed to create an empty quaternary collection with zero, one or three indexes.</summary>
[MemoryDiagnoser]
public sealed class QuaternaryCreateBenchmarks
{
    /// <summary>The first index modulus.</summary>
    private const int FirstModulus = 2;

    /// <summary>The second index modulus.</summary>
    private const int SecondModulus = 3;

    /// <summary>The third index modulus.</summary>
    private const int ThirdModulus = 5;

    /// <summary>Gets or sets the number of secondary indexes registered on the new collection.</summary>
    [Params(0, 1, 3)]
    public int IndexCount { get; set; }

    /// <summary>Creates a list.</summary>
    /// <returns>The list.</returns>
    [Benchmark]
    public QuaternaryList<int> NewList()
    {
        var list = new QuaternaryList<int>();
        if (IndexCount > 0)
        {
            list.AddIndex("A", static i => i % FirstModulus);
        }

        if (IndexCount > 1)
        {
            list.AddIndex("B", static i => i % SecondModulus);
            list.AddIndex("C", static i => i % ThirdModulus);
        }

        return list;
    }

    /// <summary>Creates a dictionary.</summary>
    /// <returns>The dictionary.</returns>
    [Benchmark]
    public QuaternaryDictionary<int, int> NewDictionary()
    {
        var dictionary = new QuaternaryDictionary<int, int>();
        if (IndexCount > 0)
        {
            dictionary.AddValueIndex("A", static i => i % FirstModulus);
        }

        if (IndexCount > 1)
        {
            dictionary.AddValueIndex("B", static i => i % SecondModulus);
            dictionary.AddValueIndex("C", static i => i % ThirdModulus);
        }

        return dictionary;
    }
}
