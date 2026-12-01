// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if NETFRAMEWORK
namespace System.Runtime.CompilerServices;

/// <summary>Indicates that local variables should not be zero-initialized.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Module)]
internal sealed class SkipLocalsInitAttribute : Attribute;
#elif REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;

/// <summary>Marks the runtime-provided local-initialization compatibility path.</summary>
file enum SkipLocalsInitAttribute
{
    /// <summary>Indicates that the target runtime provides the attribute.</summary>
    RuntimeProvided = 0,
}
#else
namespace ReactiveList.Internal;

/// <summary>Marks the runtime-provided local-initialization compatibility path.</summary>
file enum SkipLocalsInitAttribute
{
    /// <summary>Indicates that the target runtime provides the attribute.</summary>
    RuntimeProvided = 0,
}
#endif
