// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Sorts arrays stably and never throws for inconsistent comparers.</summary>
internal static class StableMergeSort
{
    /// <summary>The run length below which insertion sort is used.</summary>
    private const int InsertionThreshold = 8;

    /// <summary>Sorts the items so equal elements keep their original relative order.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="items">The items to sort in place.</param>
    /// <param name="comparer">The comparer that orders the items.</param>
    internal static void Sort<T>(T[] items, IComparer<T> comparer)
    {
        if (items.Length < 2)
        {
            return;
        }

        var scratch = new T[items.Length];
        SortRange(items, scratch, 0, items.Length, comparer);
    }

    /// <summary>Sorts one half-open range.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="items">The items being sorted.</param>
    /// <param name="scratch">The merge buffer.</param>
    /// <param name="start">The inclusive start.</param>
    /// <param name="end">The exclusive end.</param>
    /// <param name="comparer">The comparer.</param>
    private static void SortRange<T>(T[] items, T[] scratch, int start, int end, IComparer<T> comparer)
    {
        var length = end - start;
        if (length <= InsertionThreshold)
        {
            InsertionSort(items, start, end, comparer);
            return;
        }

        var middle = start + (length >> 1);
        SortRange(items, scratch, start, middle, comparer);
        SortRange(items, scratch, middle, end, comparer);
        if (comparer.Compare(items[middle - 1], items[middle]) <= 0)
        {
            return;
        }

        Merge(items, scratch, start, middle, end, comparer);
    }

    /// <summary>Sorts a short range by insertion.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="items">The items being sorted.</param>
    /// <param name="start">The inclusive start.</param>
    /// <param name="end">The exclusive end.</param>
    /// <param name="comparer">The comparer.</param>
    private static void InsertionSort<T>(T[] items, int start, int end, IComparer<T> comparer)
    {
        for (var i = start + 1; i < end; i++)
        {
            var value = items[i];
            var j = i - 1;
            while (j >= start && comparer.Compare(items[j], value) > 0)
            {
                items[j + 1] = items[j];
                j--;
            }

            items[j + 1] = value;
        }
    }

    /// <summary>Merges two adjacent sorted runs.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="items">The items being sorted.</param>
    /// <param name="scratch">The merge buffer.</param>
    /// <param name="start">The inclusive start of the left run.</param>
    /// <param name="middle">The exclusive end of the left run and start of the right run.</param>
    /// <param name="end">The exclusive end of the right run.</param>
    /// <param name="comparer">The comparer.</param>
    private static void Merge<T>(T[] items, T[] scratch, int start, int middle, int end, IComparer<T> comparer)
    {
        Array.Copy(items, start, scratch, start, middle - start);
        var left = start;
        var right = middle;
        var write = start;
        while (left < middle && right < end)
        {
            if (comparer.Compare(items[right], scratch[left]) < 0)
            {
                items[write] = items[right];
                right++;
            }
            else
            {
                items[write] = scratch[left];
                left++;
            }

            write++;
        }

        while (left < middle)
        {
            items[write] = scratch[left];
            left++;
            write++;
        }
    }
}
