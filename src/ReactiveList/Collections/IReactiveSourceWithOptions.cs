// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <summary>Lets a reactive source specify optional behavior for views that subscribe to it.</summary>
public interface IReactiveSourceWithOptions
{
    /// <summary>Gets the options that apply for the lifetime of the source.</summary>
    ReactiveSourceOptions Options { get; }
}
