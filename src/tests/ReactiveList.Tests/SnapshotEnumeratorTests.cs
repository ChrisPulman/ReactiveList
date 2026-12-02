// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks <see cref="PooledSnapshotEnumerator{T}"/> and <see cref="SnapshotArrayEnumerator{T}"/>.</summary>
public class SnapshotEnumeratorTests
{
    /// <summary>The value stored in the snapshots.</summary>
    private const int Stored = 7;

    /// <summary>Resetting a pooled enumerator starts it over, and disposing twice is harmless.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PooledEnumerator_ResetAndDoubleDispose_Work()
    {
        var buffer = ArrayPool<int>.Shared.Rent(1);
        buffer[0] = Stored;
        PooledSnapshotEnumerator<int> enumerator = new(buffer, 1);

        var first = enumerator.MoveNext();
        var boxed = ((IEnumerator)enumerator).Current;
        var finished = enumerator.MoveNext();
        enumerator.Reset();
        var again = enumerator.MoveNext();
        enumerator.Dispose();
        enumerator.Dispose();

        using (Assert.Multiple())
        {
            await Assert.That(first).IsTrue();
            await Assert.That(boxed).IsEqualTo(Stored);
            await Assert.That(finished).IsFalse();
            await Assert.That(again).IsTrue();
            await Assert.That(enumerator.Current).IsEqualTo(0);
        }
    }

    /// <summary>Resetting an array enumerator starts it over, and reading outside the elements throws.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ArrayEnumerator_ResetAndOutOfPositionRead_Work()
    {
        SnapshotArrayEnumerator<int> enumerator = new([Stored]);

        await Assert.That(() => enumerator.Current).Throws<InvalidOperationException>();
        var first = enumerator.MoveNext();
        var boxed = ((IEnumerator)enumerator).Current;
        var finished = enumerator.MoveNext();
        enumerator.Reset();
        var again = enumerator.MoveNext();
        enumerator.Dispose();

        using (Assert.Multiple())
        {
            await Assert.That(first).IsTrue();
            await Assert.That(boxed).IsEqualTo(Stored);
            await Assert.That(finished).IsFalse();
            await Assert.That(again).IsTrue();
        }
    }
}
