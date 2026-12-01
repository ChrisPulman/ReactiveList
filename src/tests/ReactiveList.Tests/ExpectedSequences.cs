// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Provides shared expected sequences for collection assertions.</summary>
internal static class ExpectedSequences
{
    /// <summary>The two items enumerated by a non-generic wrapper.</summary>
    internal static readonly IReadOnlyList<object?> WrapperItems = System.Array.AsReadOnly<object?>(["one", "two"]);

    /// <summary>The items copied by a non-generic list.</summary>
    internal static readonly IReadOnlyList<object> CopiedItems = System.Array.AsReadOnly<object>(["zero", "two", TestData.ThreeText]);

    /// <summary>The indexer property notification name.</summary>
    internal static readonly IReadOnlyList<string?> IndexerPropertyNames = System.Array.AsReadOnly<string?>([TestData.IndexerPropertyName]);
}
