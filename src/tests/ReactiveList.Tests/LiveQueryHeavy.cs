// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A reference-type item whose collection can be observed through a weak reference.</summary>
/// <param name="Id">The identity.</param>
internal sealed record LiveQueryHeavy(int Id);
