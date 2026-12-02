// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how <see cref="ViewSourceRules.ReadSource{T}"/> retries a copy that fails because the source changed.</summary>
public sealed class ViewSourceRulesTests
{
    /// <summary>The value a reset batch carries.</summary>
    private const int Copied = 7;

    /// <summary>The number of changes a one item reset becomes.</summary>
    private const int ChangeCount = 2;

    /// <summary>The kinds of failure a concurrent change can cause while a source is copied.</summary>
    public enum CopyFailure
    {
        /// <summary>The source changed size during the copy.</summary>
        Argument = 0,

        /// <summary>The source was modified during enumeration.</summary>
        InvalidOperation = 1,

        /// <summary>The source shrank between sizing the copy and filling it.</summary>
        IndexOutOfRange = 2,
    }

    /// <summary>Verifies a copy that fails once because the source changed is retried and returns the items.</summary>
    /// <param name="failure">The failure the first copy throws.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CopyFailure.Argument)]
    [Arguments(CopyFailure.InvalidOperation)]
    [Arguments(CopyFailure.IndexOutOfRange)]
    public async Task ReadSource_FirstCopyFails_RetriesAndReturnsTheItems(CopyFailure failure)
    {
        using var source = new ScriptedViewSource<int>();
        source.Add(1);
        source.OnCopy = () => Fail(failure);

        var items = ViewSourceRules.ReadSource(source);

        await Assert.That(items).IsEquivalentTo([1], CollectionOrdering.Matching);
    }

    /// <summary>Verifies a copy that keeps failing lets the exception surface on the last attempt.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyWithRetry_AlwaysFails_Throws() =>
        await Assert.That(static () => ViewSourceRules.CopyWithRetry<int, int>(0, static _ => throw new ArgumentException("changed"))).Throws<ArgumentException>();

    /// <summary>Verifies a reset notification without a batch is dropped by the filter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilterNotification_ResetWithoutBatch_IsDropped()
    {
        CacheNotify<int> reset = new(CacheAction.Reset, default);

        await Assert.That(ReactiveListExtensions.FilterNotification(reset, static _ => true)).IsNull();
    }

    /// <summary>Verifies a reset batch becomes a clear followed by one addition per item.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToResetChanges_Batch_ClearsThenAddsEveryItem()
    {
        var items = ArrayPool<int>.Shared.Rent(1);
        items[0] = Copied;
        using PooledBatch<int> batch = new(items, 1);

        var changes = CacheNotifyExtensions.ToResetChanges(batch);

        await Assert.That(changes.Count).IsEqualTo(ChangeCount);
        await Assert.That(changes[0].Reason).IsEqualTo(ChangeReason.Clear);
        await Assert.That(changes[1].Current).IsEqualTo(Copied);
    }

    /// <summary>Throws the exception of a failure kind.</summary>
    /// <param name="failure">The failure kind.</param>
    /// <exception cref="ArgumentException">The failure kind is <see cref="CopyFailure.Argument"/>.</exception>
    /// <exception cref="InvalidOperationException">The failure kind is <see cref="CopyFailure.InvalidOperation"/>.</exception>
    private static void Fail(CopyFailure failure)
    {
        switch (failure)
        {
            case CopyFailure.Argument:
            {
                throw new ArgumentException("The source changed size.");
            }

            case CopyFailure.InvalidOperation:
            {
                throw new InvalidOperationException("The source was modified.");
            }

            default:
            {
                // The runtime raises this when an array read lands past the end, which is what a shrinking source causes.
                int[] values = [];
                _ = values[values.Length];
                break;
            }
        }
    }
}
