// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>One generated mutation of a source.</summary>
/// <param name="Kind">Selects the mutation.</param>
/// <param name="A">The first operand.</param>
/// <param name="B">The second operand.</param>
internal readonly record struct LiveQueryOp(int Kind, int A, int B);
