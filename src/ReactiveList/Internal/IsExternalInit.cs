// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if NETFRAMEWORK
namespace System.Runtime.CompilerServices;

/// <summary>Reserved for compiler support.</summary>
internal sealed class IsExternalInit
{
    /// <summary>Initializes a new instance of the <see cref="IsExternalInit"/> class.</summary>
    internal IsExternalInit()
    {
    }
}
#elif REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;

/// <summary>Marks the runtime-provided init-only compatibility path.</summary>
file enum IsExternalInit
{
    /// <summary>Indicates that the target runtime provides init-only support.</summary>
    RuntimeProvided = 0,
}
#else
namespace ReactiveList.Internal;

/// <summary>Marks the runtime-provided init-only compatibility path.</summary>
file enum IsExternalInit
{
    /// <summary>Indicates that the target runtime provides init-only support.</summary>
    RuntimeProvided = 0,
}
#endif
