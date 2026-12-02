// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how <see cref="ViewSourceRules"/> retries source copies and how notification filtering handles resets.</summary>
public class ViewSourceRulesTests
{
    /// <summary>The value the copies return.</summary>
    private const int Copied = 7;

    /// <summary>The failure kind that throws an index-out-of-range exception.</summary>
    private const int IndexFailure = 2;

    /// <summary>The number of attempts when the first one fails and the second succeeds.</summary>
    private const int TwoAttempts = 2;

    /// <summary>A copy that fails with a concurrent-modification exception is retried until it succeeds.</summary>
    /// <param name="failureKind">Which exception the first attempts throw.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(IndexFailure)]
    public async Task CopyWithRetry_ConcurrentModification_RetriesUntilTheCopySucceeds(int failureKind)
    {
        FlakyCopy copy = new(failureKind);

        var result = ViewSourceRules.CopyWithRetry(copy, static current => current.Next());

        await Assert.That(result).IsEquivalentTo([Copied], CollectionOrdering.Matching);
        await Assert.That(copy.Calls).IsEqualTo(TwoAttempts);
    }

    /// <summary>A copy that keeps failing lets the exception surface on the last attempt.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyWithRetry_AlwaysFails_Throws()
    {
        FlakyCopy copy = new(0, alwaysFail: true);

        await Assert.That(() => ViewSourceRules.CopyWithRetry(copy, static current => current.Next())).Throws<ArgumentException>();
    }

    /// <summary>A reset notification without a batch is dropped by the filter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilterNotification_ResetWithoutBatch_IsDropped()
    {
        CacheNotify<int> reset = new(CacheAction.Reset, default);

        await Assert.That(ReactiveListExtensions.FilterNotification(reset, static _ => true)).IsNull();
    }

    /// <summary>A reset batch becomes a clear followed by one addition per item.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToResetChanges_Batch_ClearsThenAddsEveryItem()
    {
        var items = ArrayPool<int>.Shared.Rent(1);
        items[0] = Copied;
        using PooledBatch<int> batch = new(items, 1);

        var changes = CacheNotifyExtensions.ToResetChanges(batch);

        await Assert.That(changes.Count).IsEqualTo(TwoAttempts);
        await Assert.That(changes[0].Reason).IsEqualTo(ChangeReason.Clear);
        await Assert.That(changes[1].Current).IsEqualTo(Copied);
    }

    /// <summary>A copy that throws a chosen exception on its first attempt.</summary>
    /// <param name="failureKind">0 throws an argument exception, 1 an invalid-operation exception, 2 an index-out-of-range exception.</param>
    /// <param name="alwaysFail">Whether every attempt fails.</param>
    private sealed class FlakyCopy(int failureKind, bool alwaysFail = false)
    {
        /// <summary>Gets the number of attempts made.</summary>
        public int Calls { get; private set; }

        /// <summary>Makes one attempt.</summary>
        /// <returns>The copied items.</returns>
        /// <exception cref="ArgumentException">Thrown on a failing attempt of kind 0 and on every attempt when always failing.</exception>
        /// <exception cref="InvalidOperationException">Thrown on a failing attempt of kind 1.</exception>
        /// <exception cref="IndexOutOfRangeException">Thrown on a failing attempt of kind 2.</exception>
        public int[] Next()
        {
            Calls++;
            if (failureKind == IndexFailure && Calls == 1)
            {
                // A real out-of-range read, which is how a source that shrank during the copy fails.
                return [Array.Empty<int>()[Calls]];
            }

            if (alwaysFail || Calls == 1)
            {
                throw failureKind == 1 ? new InvalidOperationException() : new ArgumentException("changed");
            }

            return [Copied];
        }
    }
}
