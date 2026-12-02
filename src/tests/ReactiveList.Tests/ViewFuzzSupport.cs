// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>Generators, mutation drivers and model helpers shared by the view fuzz tests.</summary>
internal static class ViewFuzzSupport
{
    /// <summary>The exclusive upper bound of generated item values. Small so duplicates are common.</summary>
    internal const int ValueRange = 12;

    /// <summary>The exclusive upper bound of generated dictionary keys. Small so keys collide and entries are updated.</summary>
    internal const int KeyRange = 8;

    /// <summary>The number of times a racing copy of a view collection is retried.</summary>
    internal const int CopyAttempts = 100;

    /// <summary>The value written last to prove every earlier notification has been processed.</summary>
    internal const int Sentinel = 1000;

    /// <summary>The largest generated index or count.</summary>
    private const int MaxNumber = 30;

    /// <summary>The longest generated item array.</summary>
    private const int MaxItems = 5;

    /// <summary>The longest generated initial item array.</summary>
    private const int MaxInitial = 12;

    /// <summary>The smallest divisor used by the generated remove-many predicate.</summary>
    private const int DivisorBase = 2;

    /// <summary>The number of distinct divisors used by the generated remove-many predicate.</summary>
    private const int DivisorSpan = 4;

    /// <summary>Values divisible by this number fail the default filter.</summary>
    private const int FilterDivisor = 3;

    /// <summary>The timeout, in milliseconds, for waiting on background delivery.</summary>
    private const int SettleTimeoutMilliseconds = 10_000;

    /// <summary>Gets a generator for a single mutation.</summary>
    internal static Gen<ViewFuzzOp> OpGen { get; } = Gen.Select(
        Gen.Enum<ViewFuzzKind>(),
        Gen.Int[0, MaxNumber],
        Gen.Int[0, MaxNumber],
        Gen.Int[0, ValueRange - 1].Array[0, MaxItems],
        static (kind, a, b, items) => new ViewFuzzOp(kind, a, b, items));

    /// <summary>Gets a generator for an initial item array.</summary>
    internal static Gen<int[]> InitialGen { get; } = Gen.Int[0, ValueRange - 1].Array[0, MaxInitial];

    /// <summary>Gets a generator for a sequence of mutations.</summary>
    /// <param name="maxLength">The longest sequence.</param>
    /// <returns>The sequence generator.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Gen<ViewFuzzOp[]> OpsGen(int maxLength) => OpGen.Array[0, maxLength];

    /// <summary>The default filter used by the fuzz tests. Roughly two thirds of the values pass.</summary>
    /// <param name="value">The value to test.</param>
    /// <returns><see langword="true"/> when the value passes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Passes(int value) => value % FilterDivisor != 0;

    /// <summary>Copies a view collection that a scheduler thread may still be changing.</summary>
    /// <param name="items">The view collection.</param>
    /// <returns>The copy, which is empty when no consistent copy could be taken.</returns>
    internal static int[] Copy(IReadOnlyList<int> items)
    {
        for (var attempt = 0; attempt < CopyAttempts; attempt++)
        {
            try
            {
                var copy = new int[items.Count];
                for (var i = 0; i < copy.Length; i++)
                {
                    copy[i] = items[i];
                }

                return copy;
            }
            catch (ArgumentOutOfRangeException)
            {
                // The collection shrank during the copy.
            }
        }

        return [];
    }

    /// <summary>Returns whether a view collection holds a value while a scheduler thread may still be changing it.</summary>
    /// <param name="items">The view collection.</param>
    /// <param name="value">The value to look for.</param>
    /// <returns><see langword="true"/> when the value is present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Holds(IReadOnlyList<int> items, int value) => Array.IndexOf(Copy(items), value) >= 0;

    /// <summary>Returns the values sorted ascending so unordered collections compare as multisets.</summary>
    /// <param name="values">The values to sort.</param>
    /// <returns>The sorted values.</returns>
    internal static int[] Sorted(IEnumerable<int> values)
    {
        var array = values is IReadOnlyList<int> list ? Copy(list) : values.ToArray();
        Array.Sort(array);
        return array;
    }

    /// <summary>Applies one mutation to a reactive list, skipping operations that are invalid for its current size.</summary>
    /// <param name="list">The list to mutate.</param>
    /// <param name="op">The mutation.</param>
    internal static void Apply(ReactiveList<int> list, ViewFuzzOp op)
    {
        if (ApplyAdditions(list, op) || ApplyRemovals(list, op) || ApplyChanges(list, op))
        {
            return;
        }

        list.Add(op.A % ValueRange);
    }

    /// <summary>Applies one mutation to a quaternary list, mapping index based operations to value based ones.</summary>
    /// <param name="list">The list to mutate.</param>
    /// <param name="op">The mutation.</param>
    internal static void Apply(QuaternaryList<int> list, ViewFuzzOp op)
    {
        var divisor = (op.A % DivisorSpan) + DivisorBase;
        switch (op.Kind)
        {
            case ViewFuzzKind.AddRange or ViewFuzzKind.InsertRange:
            {
                list.AddRange(op.Items);
                break;
            }

            case ViewFuzzKind.Remove or ViewFuzzKind.RemoveAt:
            {
                _ = list.Remove(op.A % ValueRange);
                break;
            }

            case ViewFuzzKind.RemoveRange or ViewFuzzKind.RemoveItems:
            {
                list.RemoveRange(op.Items);
                break;
            }

            case ViewFuzzKind.RemoveMany:
            {
                _ = list.RemoveMany(item => item % divisor == 0);
                break;
            }

            case ViewFuzzKind.Clear:
            {
                list.Clear();
                break;
            }

            case ViewFuzzKind.ReplaceAll:
            {
                list.ReplaceAll(op.Items);
                break;
            }

            case ViewFuzzKind.Edit:
            {
                list.Edit(edit =>
                {
                    foreach (var item in op.Items)
                    {
                        edit.Add(item);
                    }

                    _ = edit.Remove(op.B % ValueRange);
                });
                break;
            }

            default:
            {
                list.Add(op.A % ValueRange);
                break;
            }
        }
    }

    /// <summary>Applies one mutation to a quaternary dictionary, mapping list style operations to key based ones.</summary>
    /// <param name="dictionary">The dictionary to mutate.</param>
    /// <param name="op">The mutation.</param>
    internal static void Apply(QuaternaryDictionary<int, int> dictionary, ViewFuzzOp op)
    {
        var key = op.A % KeyRange;
        var value = op.B % ValueRange;
        var divisor = (op.A % DivisorSpan) + DivisorBase;
        switch (op.Kind)
        {
            case ViewFuzzKind.Remove or ViewFuzzKind.RemoveAt:
            {
                _ = dictionary.Remove(key);
                break;
            }

            case ViewFuzzKind.RemoveRange or ViewFuzzKind.RemoveItems:
            {
                dictionary.RemoveKeys(op.Items);
                break;
            }

            case ViewFuzzKind.RemoveMany:
            {
                _ = dictionary.RemoveMany(entry => entry.Value % divisor == 0);
                break;
            }

            case ViewFuzzKind.Clear:
            {
                dictionary.Clear();
                break;
            }

            case ViewFuzzKind.ReplaceAll or ViewFuzzKind.Edit:
            {
                dictionary.Edit(edit =>
                {
                    if (op.Kind == ViewFuzzKind.ReplaceAll)
                    {
                        edit.Clear();
                    }

                    foreach (var item in op.Items)
                    {
                        edit[item % KeyRange] = value;
                    }

                    _ = edit.Remove(key);
                });
                break;
            }

            default:
            {
                dictionary.AddOrUpdate(key, value);
                break;
            }
        }
    }

    /// <summary>Waits until the view holds the sentinel that was written after every other mutation.</summary>
    /// <param name="isSettled">Returns whether the sentinel reached the view.</param>
    /// <returns>A task that completes when the view has caught up.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task SettleAsync(Func<bool> isSettled) =>
        TestWaitHelpers.WaitUntilAsync(isSettled, SettleTimeoutMilliseconds, 1);

    /// <summary>Captures the view on its scheduler after the drain that applied the final mutation.</summary>
    /// <param name="view">The view that notifies after each completed drain.</param>
    /// <param name="items">The view items.</param>
    /// <param name="sentinel">The value that marks the final mutation.</param>
    /// <param name="mutate">Writes the sentinel to the source.</param>
    /// <returns>A snapshot from the completed drain.</returns>
    internal static async Task<int[]> CaptureAfterDrainAsync(INotifyPropertyChanged view, IReadOnlyList<int> items, int sentinel, Action mutate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(SettleTimeoutMilliseconds));
        var drained = new TaskCompletionSource<int[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        PropertyChangedEventHandler capture = (_, _) =>
        {
            var snapshot = Copy(items);
            if (Array.IndexOf(snapshot, sentinel) >= 0)
            {
                _ = drained.TrySetResult(snapshot);
            }
        };

        view.PropertyChanged += capture;
        try
        {
            mutate();
            return await drained.Task.WaitAsync(timeout.Token);
        }
        finally
        {
            view.PropertyChanged -= capture;
        }
    }

    /// <summary>Applies the mutations that add or replace items.</summary>
    /// <param name="list">The list to mutate.</param>
    /// <param name="op">The mutation.</param>
    /// <returns><see langword="true"/> when the mutation was handled.</returns>
    private static bool ApplyAdditions(ReactiveList<int> list, ViewFuzzOp op)
    {
        var count = list.Count;
        switch (op.Kind)
        {
            case ViewFuzzKind.AddRange:
            {
                list.AddRange(op.Items);
                return true;
            }

            case ViewFuzzKind.Insert:
            {
                list.Insert(op.A % (count + 1), op.B % ValueRange);
                return true;
            }

            case ViewFuzzKind.InsertRange:
            {
                list.InsertRange(op.A % (count + 1), op.Items);
                return true;
            }

            case ViewFuzzKind.ReplaceAll:
            {
                list.ReplaceAll(op.Items);
                return true;
            }

            case ViewFuzzKind.Edit:
            {
                // An edit whose added and removed values cancel reorders the list without any notification, which is
                // quarantined in ReactiveListEditOrderQuarantineTests, so the shared generator avoids it.
                var removed = op.B % ValueRange;
                var cancels = Array.IndexOf(op.Items, removed) >= 0;
                list.Edit(edit =>
                {
                    edit.AddRange(op.Items);
                    if (!cancels)
                    {
                        _ = edit.Remove(removed);
                    }
                });
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Applies the mutations that remove items.</summary>
    /// <param name="list">The list to mutate.</param>
    /// <param name="op">The mutation.</param>
    /// <returns><see langword="true"/> when the mutation was handled.</returns>
    private static bool ApplyRemovals(ReactiveList<int> list, ViewFuzzOp op)
    {
        var count = list.Count;
        var divisor = (op.A % DivisorSpan) + DivisorBase;
        switch (op.Kind)
        {
            case ViewFuzzKind.Remove:
            {
                _ = list.Remove(op.A % ValueRange);
                return true;
            }

            case ViewFuzzKind.RemoveAt when count > 0:
            {
                list.RemoveAt(op.A % count);
                return true;
            }

            case ViewFuzzKind.RemoveRange when count > 0:
            {
                var start = op.A % count;
                list.RemoveRange(start, op.B % (count - start + 1));
                return true;
            }

            case ViewFuzzKind.RemoveMany:
            {
                _ = list.RemoveMany(item => item % divisor == 0);
                return true;
            }

            case ViewFuzzKind.Clear:
            {
                list.Clear();
                return true;
            }

            case ViewFuzzKind.RemoveItems:
            {
                list.Remove((IEnumerable<int>)op.Items);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Applies the mutations that replace or reorder items in place.</summary>
    /// <param name="list">The list to mutate.</param>
    /// <param name="op">The mutation.</param>
    /// <returns><see langword="true"/> when the mutation was handled.</returns>
    private static bool ApplyChanges(ReactiveList<int> list, ViewFuzzOp op)
    {
        var count = list.Count;
        switch (op.Kind)
        {
            case ViewFuzzKind.Update when count > 0:
            {
                list.Update(list[op.A % count], op.B % ValueRange);
                return true;
            }

            case ViewFuzzKind.SetIndex when count > 0:
            {
                list[op.A % count] = op.B % ValueRange;
                return true;
            }

            case ViewFuzzKind.Move when count > 1:
            {
                list.Move(op.A % count, op.B % count);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }
}
