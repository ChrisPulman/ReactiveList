// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>The slice of an ordered query a view exposes: the skips and takes applied in the order they were recorded, as LINQ applies them.</summary>
/// <param name="Operations">The recorded skips and takes, or <see langword="null"/> for none.</param>
internal readonly record struct LiveWindow(LiveWindowOp[]? Operations)
{
    /// <summary>Gets a window that exposes every item.</summary>
    internal static LiveWindow None => default;

    /// <summary>Gets the recorded skips and takes.</summary>
    internal ReadOnlySpan<LiveWindowOp> Ops => Operations;

    /// <summary>Gets a value indicating whether a skip or a take is supplied over time.</summary>
    internal bool HasSources
    {
        get
        {
            var ops = Ops;
            for (var i = 0; i < ops.Length; i++)
            {
                if (ops[i].Source is not null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Gets a value indicating whether the window leaves anything out or can change.</summary>
    internal bool IsSet => HasSources || Skip > 0 || Take >= 0;

    /// <summary>Gets the number of leading items left out before any value arrives over time.</summary>
    internal int Skip
    {
        get
        {
            Initial(out var skip, out _);
            return skip;
        }
    }

    /// <summary>Gets the most items exposed before any value arrives over time, or -1 for all of them.</summary>
    internal int Take
    {
        get
        {
            Initial(out _, out var take);
            return take;
        }
    }

    /// <summary>Combines the skips and takes into the number of leading items left out and the most items exposed.</summary>
    /// <param name="ops">The recorded skips and takes.</param>
    /// <param name="values">The current value of each one.</param>
    /// <param name="skip">Receives the number of leading items left out.</param>
    /// <param name="take">Receives the most items exposed, or -1 for all of them.</param>
    internal static void Fold(ReadOnlySpan<LiveWindowOp> ops, ReadOnlySpan<int> values, out int skip, out int take)
    {
        long skipped = 0;
        long taken = -1;
        for (var i = 0; i < ops.Length; i++)
        {
            long value = Math.Max(0, values[i]);
            if (ops[i].IsTake)
            {
                taken = taken < 0 ? value : Math.Min(taken, value);
                continue;
            }

            skipped += value;
            if (taken >= 0)
            {
                taken = Math.Max(0, taken - value);
            }
        }

        skip = (int)Math.Min(skipped, int.MaxValue);
        take = (int)taken;
    }

    /// <summary>Finds the positions of a sequence a window exposes.</summary>
    /// <param name="skip">The number of leading items left out.</param>
    /// <param name="take">The most items exposed, or -1 for all.</param>
    /// <param name="count">The number of items in the sequence.</param>
    /// <param name="start">Receives the position of the first exposed item.</param>
    /// <param name="end">Receives the position after the last exposed item.</param>
    internal static void Range(int skip, int take, int count, out int start, out int end)
    {
        start = skip;
        end = take < 0 ? count : (int)Math.Min(count, (long)skip + take);
        end = Math.Max(start, end);
    }

    /// <summary>Records one more skip or take after the ones already recorded.</summary>
    /// <param name="operation">The skip or take.</param>
    /// <returns>The extended window.</returns>
    internal LiveWindow With(LiveWindowOp operation)
    {
        var existing = Operations ?? [];
        var extended = new LiveWindowOp[existing.Length + 1];
        Array.Copy(existing, extended, existing.Length);
        extended[existing.Length] = operation;
        return new(extended);
    }

    /// <summary>Combines the values the window starts with, where a value supplied over time is zero until it arrives.</summary>
    /// <param name="skip">Receives the number of leading items left out.</param>
    /// <param name="take">Receives the most items exposed, or -1 for all of them.</param>
    private void Initial(out int skip, out int take)
    {
        var ops = Ops;
        var values = new int[ops.Length];
        for (var i = 0; i < ops.Length; i++)
        {
            values[i] = ops[i].Source is null ? ops[i].Value : 0;
        }

        Fold(ops, values, out skip, out take);
    }
}
