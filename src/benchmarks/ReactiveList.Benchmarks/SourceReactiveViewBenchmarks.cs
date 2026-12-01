// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveList.Benchmarks;

/// <summary>Measures <see cref="ReactiveView{T}"/> built from a reactive source.</summary>
public sealed class SourceReactiveViewBenchmarks : ReactiveViewBenchmarkBase
{
    /// <inheritdoc/>
    protected override IDisposable CreateView(ReactiveList<int> source) =>
        ((IReactiveSource<int>)source).CreateView(IsEven, Sequencer.Immediate, throttleMs: 0);
}
