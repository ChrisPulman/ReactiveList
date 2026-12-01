// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies a view whose constructor throws does not leave a live subscription on its source.</summary>
public sealed class ViewConstructorFailureTests
{
    /// <summary>The items the source holds before a view is built.</summary>
    private static readonly int[] Existing = [1, 2, 3];

    /// <summary>The view kinds checked.</summary>
    public enum ThrowingKind
    {
        /// <summary>A filtered engine whose filter throws.</summary>
        Filtered = 0,

        /// <summary>A sorted engine whose comparer throws.</summary>
        Sorted = 1,

        /// <summary>A grouped engine whose key selector throws.</summary>
        Grouped = 2,

        /// <summary>A view over a source whose filter throws.</summary>
        SourceView = 3,
    }

    /// <summary>A constructor that throws while reading the existing items releases its subscription.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ThrowingKind.Filtered)]
    [Arguments(ThrowingKind.Sorted)]
    [Arguments(ThrowingKind.Grouped)]
    [Arguments(ThrowingKind.SourceView)]
    public async Task Constructor_ThrowsOnExistingItem_ReleasesTheSubscription(ThrowingKind kind)
    {
        using var inner = new QuaternaryList<int>();
        inner.AddRange(Existing);
        using var source = new VersionedCountingSource<int>(inner);

        await Assert.That(() => Construct(kind, source)).Throws<InvalidOperationException>();

        await Assert.That(source.ActiveSubscriptions).IsEqualTo(0);
    }

    /// <summary>Builds a view whose callback throws for an existing item.</summary>
    /// <param name="kind">The view kind.</param>
    /// <param name="source">The source.</param>
    private static void Construct(ThrowingKind kind, VersionedCountingSource<int> source)
    {
        switch (kind)
        {
            case ThrowingKind.Filtered:
            {
                _ = new FilteredViewEngine<int>(source, static _ => throw new InvalidOperationException());
                break;
            }

            case ThrowingKind.Sorted:
            {
                _ = new SortedViewEngine<int>(source, Comparer<int>.Create(static (_, _) => throw new InvalidOperationException()));
                break;
            }

            case ThrowingKind.Grouped:
            {
                _ = new GroupedViewEngine<int, int>(source, static _ => throw new InvalidOperationException());
                break;
            }

            default:
            {
                _ = new ReactiveView<int>(source, static _ => throw new InvalidOperationException(), TimeSpan.Zero, Sequencer.Immediate);
                break;
            }
        }
    }
}
