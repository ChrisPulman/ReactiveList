// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveList.Benchmarks;

/// <summary>Measures <see cref="DynamicFilteredReactiveView{T}"/>.</summary>
public sealed class DynamicFilteredReactiveViewBenchmarks : ReactiveViewBenchmarkBase
{
    /// <inheritdoc/>
    protected override IDisposable CreateView(ReactiveList<int> source) =>
        new DynamicFilteredReactiveView<int>(source, Filters, Sequencer.Immediate, TimeSpan.Zero);
}
