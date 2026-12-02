// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>CsCheck tests that replay <see cref="ReactiveList{T}.Stream"/> onto a copy of the list and expect the copy to end equal to the list.</summary>
public class ReactiveListStreamReplayFuzzTests
{
    /// <summary>The largest item value; a small range keeps duplicates frequent.</summary>
    private const int MaxValue = 7;

    /// <summary>The number of random inputs per test.</summary>
    private const int Iterations = 400;

    /// <summary>The number of CsCheck worker threads; one keeps runs repeatable per seed.</summary>
    private const int Threads = 1;

    /// <summary>The largest generated operation count.</summary>
    private const int MaxOperations = 24;

    /// <summary>The largest generated initial length.</summary>
    private const int MaxInitial = 8;

    /// <summary>The divisor used by predicate-based operations.</summary>
    private const int Divisor = 3;

    /// <summary>The index in <see cref="Operations"/> of the edit that adds, removes and reorders.</summary>
    private const int EditOperation = 10;

    /// <summary>The index in <see cref="Operations"/> of the whole-list replacement.</summary>
    private const int ReplaceAllOperation = 9;

    /// <summary>The operations the generator picks from; operations that do not fit the current contents do nothing.</summary>
    private static readonly Action<ReactiveList<int>, Operation>[] Operations =
    [
        static (list, op) => list.Add(op.A),
        static (list, op) => list.Insert(list.Count == 0 ? 0 : op.B % (list.Count + 1), op.A),
        static (list, op) => _ = list.Remove(op.A),
        static (list, op) =>
        {
            if (list.Count > 0)
            {
                list.RemoveAt(op.A % list.Count);
            }
        },
        static (list, op) =>
        {
            if (list.Count > 1)
            {
                list.Move(op.A % list.Count, op.B % list.Count);
            }
        },
        static (list, op) =>
        {
            if (list.Count > 0)
            {
                list[op.A % list.Count] = op.B;
            }
        },
        static (list, op) => list.AddRange([op.A, op.B, op.A]),
        static (list, op) => _ = list.RemoveMany(value => value % Divisor == op.A % Divisor),
        static (list, op) => list.Remove([op.A, op.B]),
        static (list, op) => list.ReplaceAll([op.B, op.A, op.B]),
        static (list, op) => list.Edit(editor =>
        {
            editor.Add(op.A);
            _ = editor.Remove(op.B);
            if (editor.Count > 1)
            {
                editor.Move(0, editor.Count - 1);
            }
        }),
        static (list, _) => list.Clear(),
    ];

    /// <summary>The generator for one operation.</summary>
    private static readonly Gen<Operation> Op = Gen.Select(
        Gen.Int[0, Operations.Length - 1],
        Gen.Int[0, MaxValue],
        Gen.Int[0, MaxValue],
        static (kind, a, b) => new Operation(kind, a, b));

    /// <summary>The generator for a whole scenario: initial contents, operations and the point at which the replica copies the list.</summary>
    private static readonly Gen<Scenario> Scenarios = Gen.Select(
        Gen.Int[0, MaxValue].Array[0, MaxInitial],
        Op.Array[0, MaxOperations],
        Gen.Int[0, MaxOperations],
        static (initial, operations, copyAt) => new Scenario(initial, operations, copyAt));

    /// <summary>A replica copied from the list at any point and then fed the stream ends equal to the list.</summary>
    /// <param name="defer">Whether the changes are deferred.</param>
    /// <returns>A completed task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task Replay_FromAnySnapshot_EndsEqualToTheList(bool defer)
    {
        Scenarios.Sample(
            scenario =>
            {
                using var list = new ReactiveList<int>(scenario.Initial);
                var replica = new Replica();
                IDisposable? subscription = null;
                try
                {
                    using (defer ? list.DeferNotifications() : default)
                    {
                        for (var i = 0; i < scenario.Operations.Length; i++)
                        {
                            if (i == scenario.CopyAt)
                            {
                                subscription = Attach(list, replica);
                            }

                            Apply(list, scenario.Operations[i]);
                        }

                        subscription ??= Attach(list, replica);
                    }

                    return replica.Items.SequenceEqual(list.ToArray());
                }
                finally
                {
                    subscription?.Dispose();
                }
            },
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Replaying the notifications of rewriting changes onto a copy that already includes them leaves the copy equal to the list.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task Replay_OfRewritesOntoTheirOwnResult_EndsEqualToTheList()
    {
        Scenarios.Sample(
            static scenario =>
            {
                using var list = new ReactiveList<int>(scenario.Initial);
                for (var i = 0; i < scenario.Operations.Length; i++)
                {
                    Apply(list, scenario.Operations[i]);
                }

                var recorded = new List<CacheNotify<int>>();
                using var recording = list.Stream.Subscribe(recorded.Add);
                Apply(list, new(EditOperation, scenario.CopyAt, scenario.Initial.Length));
                Apply(list, new(ReplaceAllOperation, scenario.Initial.Length, scenario.CopyAt));

                var replica = new Replica();
                replica.Items.AddRange(list.ToArray());
                for (var i = 0; i < recorded.Count; i++)
                {
                    replica.Apply(recorded[i]);
                }

                return replica.Items.SequenceEqual(list.ToArray());
            },
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Copies the list into a replica and starts feeding it from the stream.</summary>
    /// <param name="list">The list.</param>
    /// <param name="replica">The replica.</param>
    /// <returns>The subscription.</returns>
    private static IDisposable Attach(ReactiveList<int> list, Replica replica)
    {
        replica.Items.Clear();
        replica.Items.AddRange(list.ToArray());
        return list.Stream.Subscribe(replica.Apply);
    }

    /// <summary>Applies one generated operation to the list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="op">The operation.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Apply(ReactiveList<int> list, Operation op) => Operations[op.Kind](list, op);

    /// <summary>One generated list operation.</summary>
    /// <param name="Kind">The index of the operation in <see cref="Operations"/>.</param>
    /// <param name="A">The first argument.</param>
    /// <param name="B">The second argument.</param>
    private readonly record struct Operation(int Kind, int A, int B);

    /// <summary>A copy of a list that is kept up to date from its stream.</summary>
    private sealed class Replica
    {
        /// <summary>Gets the copied items.</summary>
        public List<int> Items { get; } = [];

        /// <summary>Applies one notification.</summary>
        /// <param name="notification">The notification.</param>
        public void Apply(CacheNotify<int> notification)
        {
            switch (notification.Action)
            {
                case CacheAction.Added:
                {
                    Items.Insert(notification.CurrentIndex, notification.Item);
                    break;
                }

                case CacheAction.Removed:
                {
                    Items.RemoveAt(notification.CurrentIndex);
                    break;
                }

                case CacheAction.Updated:
                {
                    Items[notification.CurrentIndex] = notification.Item;
                    break;
                }

                case CacheAction.Moved:
                {
                    Items.RemoveAt(notification.PreviousIndex);
                    Items.Insert(notification.CurrentIndex, notification.Item);
                    break;
                }

                case CacheAction.Cleared:
                {
                    Items.Clear();
                    break;
                }

                case CacheAction.BatchAdded:
                {
                    InsertBatch(notification);
                    break;
                }

                case CacheAction.BatchRemoved:
                {
                    RemoveBatch(notification);
                    break;
                }

                case CacheAction.Reset:
                {
                    Items.Clear();
                    InsertBatch(notification);
                    break;
                }

                case CacheAction.Refreshed or CacheAction.BatchOperation:
                {
                    break;
                }
            }
        }

        /// <summary>Inserts a batch at its index, or at the end when it has none.</summary>
        /// <param name="notification">The notification.</param>
        private void InsertBatch(CacheNotify<int> notification)
        {
            var batch = notification.Batch!;
            var index = notification.CurrentIndex < 0 ? Items.Count : notification.CurrentIndex;
            for (var i = 0; i < batch.Count; i++)
            {
                Items.Insert(index + i, batch.Items[i]);
            }
        }

        /// <summary>Removes a batch by position, or by value when it has no position.</summary>
        /// <param name="notification">The notification.</param>
        private void RemoveBatch(CacheNotify<int> notification)
        {
            var batch = notification.Batch!;
            if (notification.CurrentIndex >= 0)
            {
                Items.RemoveRange(notification.CurrentIndex, batch.Count);
                return;
            }

            for (var i = 0; i < batch.Count; i++)
            {
                _ = Items.Remove(batch.Items[i]);
            }
        }
    }

    /// <summary>One generated scenario.</summary>
    /// <param name="Initial">The initial contents.</param>
    /// <param name="Operations">The operations.</param>
    /// <param name="CopyAt">The operation index before which the replica copies the list.</param>
    private sealed record Scenario(int[] Initial, Operation[] Operations, int CopyAt);
}
