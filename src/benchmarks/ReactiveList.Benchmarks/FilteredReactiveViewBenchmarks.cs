// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveList.Benchmarks;

/// <summary>Measures <see cref="FilteredReactiveView{T}"/>.</summary>
public sealed class FilteredReactiveViewBenchmarks : ReactiveViewBenchmarkBase
{
    /// <inheritdoc/>
    protected override IDisposable CreateView(ReactiveList<int> source) => source.CreateView(IsEven, Sequencer.Immediate, throttleMs: 0);
}
