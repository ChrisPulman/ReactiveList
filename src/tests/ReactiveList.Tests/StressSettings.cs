// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Holds the sizes shared by the multi-threaded collection workloads.</summary>
internal static class StressSettings
{
    /// <summary>The number of worker threads in a stress run.</summary>
    internal const int WorkerCount = 6;

    /// <summary>The number of operations each worker performs.</summary>
    internal const int OperationsPerWorker = 1500;

    /// <summary>The number of distinct item identities used by the stress workers.</summary>
    internal const int Universe = 16;

    /// <summary>The modulus of the predicate used by RemoveMany in the workloads.</summary>
    internal const int RemoveModulus = 7;

    /// <summary>The upper bound of dictionary values in the workloads.</summary>
    internal const int ValueRange = 100;

    /// <summary>The odds against a rare operation in the workloads.</summary>
    internal const int RareOdds = 8;

    /// <summary>The spare slots added to arrays that receive a copy.</summary>
    internal const int CopySpare = 8;

    /// <summary>The maximum time a stress run may take before it is treated as a deadlock.</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
}
