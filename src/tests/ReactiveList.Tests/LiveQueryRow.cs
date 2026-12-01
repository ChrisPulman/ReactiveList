// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>An item with a unique identity, a small grouping tag and a small rank that is often tied.</summary>
/// <param name="Id">The unique identity.</param>
/// <param name="Tag">The grouping tag.</param>
/// <param name="Rank">The rank used for ordering.</param>
internal sealed record LiveQueryRow(int Id, int Tag, int Rank);
