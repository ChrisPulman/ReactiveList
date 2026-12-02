// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Describes one randomly generated collection operation.</summary>
/// <param name="Kind">The operation kind selector.</param>
/// <param name="A">The first item identity argument.</param>
/// <param name="B">The second item identity argument.</param>
/// <param name="C">The third item identity argument.</param>
internal readonly record struct FuzzOperation(int Kind, int A, int B, int C);
