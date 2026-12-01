// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if NETFRAMEWORK
namespace System.Diagnostics.CodeAnalysis;

/// <summary>Specifies that an output may be null when the method returns the specified value.</summary>
/// <param name="returnValue">The return value condition.</param>
[AttributeUsage(AttributeTargets.Parameter)]
internal sealed class MaybeNullWhenAttribute(bool returnValue) : Attribute
{
    /// <summary>Gets a value indicating whether the attribute condition applies on true returns.</summary>
    public bool ReturnValue { get; } = returnValue;
}
#elif REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;

/// <summary>Marks the runtime-provided nullable-annotation compatibility path.</summary>
file enum MaybeNullWhenAttribute
{
    /// <summary>Indicates that the target runtime provides the attribute.</summary>
    RuntimeProvided = 0,
}
#else
namespace ReactiveList.Internal;

/// <summary>Marks the runtime-provided nullable-annotation compatibility path.</summary>
file enum MaybeNullWhenAttribute
{
    /// <summary>Indicates that the target runtime provides the attribute.</summary>
    RuntimeProvided = 0,
}
#endif
