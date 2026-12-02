// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A small deterministic random source, so a stress seed reproduces the same operation sequence.</summary>
internal sealed class StressRandom
{
    /// <summary>The multiplier that spreads small seeds across the state space.</summary>
    private const uint SeedMultiplier = 2_654_435_761;

    /// <summary>The first xorshift shift amount.</summary>
    private const int FirstShift = 13;

    /// <summary>The second xorshift shift amount.</summary>
    private const int SecondShift = 17;

    /// <summary>The third xorshift shift amount.</summary>
    private const int ThirdShift = 5;

    /// <summary>The generator state, which is never zero.</summary>
    private uint _state;

    /// <summary>Initializes a new instance of the <see cref="StressRandom"/> class.</summary>
    /// <param name="seed">The seed that selects the sequence.</param>
    internal StressRandom(int seed) => _state = (unchecked((uint)seed) * SeedMultiplier) | 1U;

    /// <summary>Returns <see langword="true"/> on roughly one call in <paramref name="odds"/>.</summary>
    /// <param name="odds">The odds against, which must be positive.</param>
    /// <returns>Whether the rare event happens.</returns>
    internal bool OneIn(int odds) => Next(odds) == 0;

    /// <summary>Returns the next value in the sequence.</summary>
    /// <param name="maxExclusive">The exclusive upper bound, which must be positive.</param>
    /// <returns>A value from zero up to but not including <paramref name="maxExclusive"/>.</returns>
    internal int Next(int maxExclusive)
    {
        var x = _state;
        x ^= x << FirstShift;
        x ^= x >> SecondShift;
        x ^= x << ThirdShift;
        _state = x;
        return (int)(x % (uint)maxExclusive);
    }
}
