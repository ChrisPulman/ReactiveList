// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>One randomly generated source mutation used by the view fuzz tests.</summary>
/// <param name="Kind">The mutation kind.</param>
/// <param name="A">The first generated number, used as an index or value.</param>
/// <param name="B">The second generated number, used as an index or value.</param>
/// <param name="Items">The generated items for range operations.</param>
internal readonly record struct ViewFuzzOp(ViewFuzzKind Kind, int A, int B, int[] Items);
