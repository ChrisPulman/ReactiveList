// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>Checks that <see cref="Reactive2DList{T}"/> behaves exactly like the <see cref="ReactiveList{T}"/> of rows it forwards to.</summary>
public class Reactive2DListForwardingTests
{
    /// <summary>The number of distinct rows a scenario draws from.</summary>
    private const int RowPool = 5;

    /// <summary>The number of operation kinds.</summary>
    private const int OperationKinds = 9;

    /// <summary>The largest generated operation count.</summary>
    private const int MaxOperations = 20;

    /// <summary>The number of random inputs.</summary>
    private const int Iterations = 300;

    /// <summary>The number of CsCheck worker threads; one keeps runs repeatable per seed.</summary>
    private const int Threads = 1;

    /// <summary>The operations the generator picks from; operations that do not fit the current contents do nothing.</summary>
    private static readonly Action<IReactiveList<ReactiveList<int>>, ReactiveList<int>[], int, int>[] Operations =
    [
        static (list, pool, a, _) => list.Add(pool[a]),
        static (list, pool, a, b) => list.Insert(list.Count == 0 ? 0 : b % (list.Count + 1), pool[a]),
        static (list, pool, a, b) => _ = list.Remove(pool[a]) && b >= 0,
        static (list, _, a, _) =>
        {
            if (list.Count > 0)
            {
                list.RemoveAt(a % list.Count);
            }
        },
        static (list, _, a, b) =>
        {
            if (list.Count > 1)
            {
                list.Move(a % list.Count, b % list.Count);
            }
        },
        static (list, pool, a, b) =>
        {
            if (list.Count > 0)
            {
                list[a % list.Count] = pool[b];
            }
        },
        static (list, pool, a, b) => list.AddRange([pool[a], pool[b]]),
        static (list, pool, a, b) => list.ReplaceAll([pool[b], pool[a]]),
        static (list, _, _, _) => list.Clear(),
    ];

    /// <summary>The generator for one operation.</summary>
    private static readonly Gen<(int Kind, int A, int B)> Op = Gen.Select(
        Gen.Int[0, OperationKinds - 1],
        Gen.Int[0, RowPool - 1],
        Gen.Int[0, RowPool - 1],
        static (kind, a, b) => (kind, a, b));

    /// <summary>Random operations give the same list contents, version, count and stream as the plain list of rows.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task RandomOperations_MatchAPlainListOfRows()
    {
        Op.Array[0, MaxOperations].Sample(
            static operations =>
            {
                ReactiveList<int>[] pool = [new(), new(), new(), new(), new()];
                using Reactive2DList<int> wrapped = [];
                using ReactiveList<ReactiveList<int>> plain = [];
                var wrappedActions = new List<CacheAction>();
                var plainActions = new List<CacheAction>();
                var wrappedChanges = 0;
                var plainChanges = 0;
                using var wrappedStream = wrapped.Stream.Subscribe(n => wrappedActions.Add(n.Action));
                using var plainStream = plain.Stream.Subscribe(n => plainActions.Add(n.Action));
                wrapped.CollectionChanged += (_, _) => wrappedChanges++;
                plain.CollectionChanged += (_, _) => plainChanges++;

                for (var i = 0; i < operations.Length; i++)
                {
                    Apply(wrapped, pool, operations[i]);
                    Apply(plain, pool, operations[i]);
                }

                return wrapped.ToArray().SequenceEqual(plain.ToArray())
                    && wrapped.Count == plain.Count
                    && wrapped.Version == plain.Version
                    && wrappedActions.SequenceEqual(plainActions)
                    && wrappedChanges == plainChanges;
            },
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Disposing the wrapper disposes the rows it holds and the outer list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_DisposesRowsAndOuterList()
    {
        ReactiveList<int> row = new(1);
        Reactive2DList<int> wrapped = new(row);

        wrapped.Dispose();
        wrapped.Dispose();

        await Assert.That(row.IsDisposed).IsTrue();
        await Assert.That(wrapped.IsDisposed).IsTrue();
    }

    /// <summary>The wrapper reports itself as the sender of forwarded events.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForwardedEvents_UseTheWrapperAsSender()
    {
        using Reactive2DList<int> wrapped = [];
        object? collectionSender = null;
        object? propertySender = null;
        wrapped.CollectionChanged += (sender, _) => collectionSender = sender;
        wrapped.PropertyChanged += (sender, _) => propertySender = sender;

        ReactiveList<int> row = new(1);
        wrapped.Add(row);

        await Assert.That(collectionSender).IsSameReferenceAs(wrapped);
        await Assert.That(propertySender).IsSameReferenceAs(wrapped);
    }

    /// <summary>Applies one operation to a list of rows.</summary>
    /// <param name="list">The list.</param>
    /// <param name="pool">The rows to draw from.</param>
    /// <param name="operation">The operation.</param>
    private static void Apply(IReactiveList<ReactiveList<int>> list, ReactiveList<int>[] pool, (int Kind, int A, int B) operation)
    {
        var (kind, a, b) = operation;
        Operations[kind](list, pool, a, b);
    }
}
