// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Applies generated mutations to each kind of source.</summary>
internal static class LiveQueryOps
{
    /// <summary>The number of distinct mutation kinds.</summary>
    internal const int KindCount = RefreshKind + 1;

    /// <summary>The number of distinct tags.</summary>
    private const int Tags = TestData.TestValueFour;

    /// <summary>The number of distinct ranks.</summary>
    private const int Ranks = TestData.TestValueThree;

    /// <summary>Inserts an item at an index.</summary>
    private const int Insert = 1;

    /// <summary>Removes the item at an index.</summary>
    private const int RemoveAt = TestData.TestValueTwo;

    /// <summary>Clears the source, or adds an item.</summary>
    private const int ClearOrAdd = TestData.TestValueThree;

    /// <summary>Moves an item.</summary>
    private const int Move = TestData.TestValueFour;

    /// <summary>Adds two items at once.</summary>
    private const int AddPair = TestData.TestValueFive;

    /// <summary>Replaces the item at an index.</summary>
    private const int Replace = TestData.TestValueSix;

    /// <summary>Removes an existing item by value.</summary>
    private const int RemoveItem = TestData.TestValueSeven;

    /// <summary>Adds an equal copy of an item that is already present.</summary>
    private const int Duplicate = 8;

    /// <summary>Changes the source in one edit.</summary>
    private const int EditKind = 9;

    /// <summary>Replaces every item at once.</summary>
    private const int ReplaceAllKind = 10;

    /// <summary>Removes the items with one tag in one call.</summary>
    private const int RemoveManyKind = 11;

    /// <summary>Adds items while notifications are deferred.</summary>
    private const int Deferred = 12;

    /// <summary>Changes the tag and rank of an item in place, then assigns the item back to its own position so the list announces the change.</summary>
    private const int RefreshKind = 13;

    /// <summary>Applies a mutation to an ordered list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="op">The mutation.</param>
    /// <param name="nextId">The next unused identity.</param>
    internal static void Apply(ReactiveList<LiveQueryRow> list, LiveQueryOp op, ref int nextId)
    {
        var count = list.Count;
        switch (op.Kind)
        {
            case Insert:
            {
                list.Insert(op.A % (count + 1), Row(ref nextId, op));
                break;
            }

            case RemoveAt:
            {
                if (count > 0)
                {
                    list.RemoveAt(op.A % count);
                }

                break;
            }

            case ClearOrAdd:
            {
                if (op.A == 0)
                {
                    list.Clear();
                }
                else
                {
                    list.Add(Row(ref nextId, op));
                }

                break;
            }

            default:
            {
                if (!ApplyBulk(list, op, ref nextId))
                {
                    ApplyOther(list, op, ref nextId);
                }

                break;
            }
        }
    }

    /// <summary>Applies a mutation to a sharded list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="op">The mutation.</param>
    /// <param name="nextId">The next unused identity.</param>
    internal static void Apply(QuaternaryList<LiveQueryRow> list, LiveQueryOp op, ref int nextId)
    {
        switch (op.Kind)
        {
            case ClearOrAdd or RemoveManyKind:
            {
                _ = list.RemoveMany(r => r.Tag == op.A % Tags);
                break;
            }

            case AddPair:
            {
                list.AddRange([Row(ref nextId, op), Row(ref nextId, op)]);
                break;
            }

            case RemoveAt or RemoveItem:
            {
                var snapshot = list.ToArray();
                if (snapshot.Length > 0)
                {
                    _ = list.Remove(snapshot[op.A % snapshot.Length]);
                }

                break;
            }

            default:
            {
                ApplyShardedBulk(list, op, ref nextId);
                break;
            }
        }
    }

    /// <summary>Applies a mutation to a sharded dictionary.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="op">The mutation.</param>
    /// <param name="nextId">The next unused identity.</param>
    internal static void Apply(QuaternaryDictionary<int, LiveQueryRow> dictionary, LiveQueryOp op, ref int nextId)
    {
        switch (op.Kind)
        {
            case RemoveAt or RemoveItem:
            {
                _ = dictionary.Remove(op.A);
                break;
            }

            case ClearOrAdd:
            {
                _ = dictionary.RemoveMany(kv => kv.Value.Tag == op.A % Tags);
                break;
            }

            case AddPair:
            {
                dictionary.AddRange([new(op.A, Row(ref nextId, op)), new(op.B, Row(ref nextId, op))]);
                break;
            }

            case Duplicate:
            {
                var snapshot = dictionary.ToArray();
                if (snapshot.Length > 0)
                {
                    var entry = snapshot[op.A % snapshot.Length];
                    dictionary.AddOrUpdate(entry.Key, entry.Value);
                }

                break;
            }

            case EditKind:
            {
                var first = Row(ref nextId, op);
                var second = Row(ref nextId, op);
                dictionary.Edit(d =>
                {
                    d[op.A] = first;
                    d[op.B] = second;
                });
                break;
            }

            case Deferred:
            {
                using (dictionary.DeferNotifications())
                {
                    dictionary.AddOrUpdate(op.A, Row(ref nextId, op));
                    dictionary.AddOrUpdate(op.B, Row(ref nextId, op));
                }

                break;
            }

            default:
            {
                dictionary.AddOrUpdate(op.A, Row(ref nextId, op));
                break;
            }
        }
    }

    /// <summary>Applies a duplicate, edit, replace-all, bulk removal or deferred mutation to an ordered list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="op">The mutation.</param>
    /// <param name="nextId">The next unused identity.</param>
    /// <returns><see langword="true"/> when the mutation was one of those kinds.</returns>
    private static bool ApplyBulk(ReactiveList<LiveQueryRow> list, LiveQueryOp op, ref int nextId)
    {
        switch (op.Kind)
        {
            case Duplicate:
            {
                list.Add(list.Count > 0 ? list[op.A % list.Count] with { } : Row(ref nextId, op));
                return true;
            }

            case EditKind:
            {
                var first = Row(ref nextId, op);
                var second = Row(ref nextId, op);
                list.Edit(e =>
                {
                    e.Add(first);
                    e.AddRange([second]);
                    if (e.Count > TestData.TestValueThree)
                    {
                        e.Move(0, e.Count - 1);
                    }
                });
                return true;
            }

            case ReplaceAllKind:
            {
                list.ReplaceAll([Row(ref nextId, op), Row(ref nextId, op), Row(ref nextId, op)]);
                return true;
            }

            case RemoveManyKind:
            {
                _ = list.RemoveMany(r => r.Tag == op.A % Tags);
                return true;
            }

            case Deferred:
            {
                using (list.DeferNotifications())
                {
                    list.Add(Row(ref nextId, op));
                    list.Add(Row(ref nextId, op));
                    if (list.Count > 0)
                    {
                        list.RemoveAt(op.A % list.Count);
                    }
                }

                return true;
            }

            case RefreshKind:
            {
                RefreshInPlace(list, op, ref nextId);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Changes an item of an ordered list in place and announces the change, or adds an item when the list is empty.</summary>
    /// <param name="list">The list.</param>
    /// <param name="op">The mutation.</param>
    /// <param name="nextId">The next unused identity.</param>
    private static void RefreshInPlace(ReactiveList<LiveQueryRow> list, LiveQueryOp op, ref int nextId)
    {
        if (list.Count == 0)
        {
            list.Add(Row(ref nextId, op));
            return;
        }

        var index = op.A % list.Count;
        var row = list[index];
        row.Change(op.B % Tags, (op.A + op.B) % Ranks);

        // Assigning an item to its own position is how a list reports that the item changed in place.
        list[index] = row;
    }

    /// <summary>Applies a duplicate, edit, replace-all or deferred mutation to a sharded list, or adds an item.</summary>
    /// <param name="list">The list.</param>
    /// <param name="op">The mutation.</param>
    /// <param name="nextId">The next unused identity.</param>
    private static void ApplyShardedBulk(QuaternaryList<LiveQueryRow> list, LiveQueryOp op, ref int nextId)
    {
        switch (op.Kind)
        {
            case Duplicate:
            {
                var snapshot = list.ToArray();
                list.Add(snapshot.Length > 0 ? snapshot[op.A % snapshot.Length] : Row(ref nextId, op));
                break;
            }

            case EditKind:
            {
                var first = Row(ref nextId, op);
                var second = Row(ref nextId, op);
                list.Edit(c =>
                {
                    c.Add(first);
                    c.Add(second);
                });
                break;
            }

            case ReplaceAllKind:
            {
                list.ReplaceAll([Row(ref nextId, op), Row(ref nextId, op), Row(ref nextId, op)]);
                break;
            }

            case Deferred:
            {
                using (list.DeferNotifications())
                {
                    list.Add(Row(ref nextId, op));
                    list.Add(Row(ref nextId, op));
                }

                break;
            }

            default:
            {
                list.Add(Row(ref nextId, op));
                break;
            }
        }
    }

    /// <summary>Applies a move, bulk add, replacement or removal by value to an ordered list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="op">The mutation.</param>
    /// <param name="nextId">The next unused identity.</param>
    private static void ApplyOther(ReactiveList<LiveQueryRow> list, LiveQueryOp op, ref int nextId)
    {
        var count = list.Count;
        if (op.Kind == AddPair)
        {
            list.AddRange([Row(ref nextId, op), Row(ref nextId, op)]);
        }
        else if (count == 0 || op.Kind is not (Move or Replace or RemoveItem))
        {
            list.Add(Row(ref nextId, op));
        }
        else if (op.Kind == Move)
        {
            list.Move(op.A % count, op.B % count);
        }
        else if (op.Kind == Replace)
        {
            list[op.A % count] = Row(ref nextId, op);
        }
        else
        {
            _ = list.Remove(list[op.A % count]);
        }
    }

    /// <summary>Creates an item from a mutation.</summary>
    /// <param name="nextId">The next unused identity.</param>
    /// <param name="op">The mutation.</param>
    /// <returns>The item.</returns>
    private static LiveQueryRow Row(ref int nextId, LiveQueryOp op)
    {
        var id = nextId;
        nextId = id + 1;
        return new(id, op.A % Tags, op.B % Ranks);
    }
}
