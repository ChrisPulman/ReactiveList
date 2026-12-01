// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;

#if NETFRAMEWORK
namespace System.Runtime.CompilerServices;

/// <summary>Indicates that a method is a module initializer.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ModuleInitializerAttribute : Attribute;
#else
namespace ReactiveList.Tests.Compatibility;

/// <summary>Identifies the platform-provided module initializer attribute.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ModuleInitializerAttribute : Attribute;
#endif
