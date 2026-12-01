// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if NET462 || NET47 || NET471
using System.Collections.Generic;

namespace System.Linq;

/// <summary>Provides LINQ helpers missing on .NET Framework.</summary>
internal static class EnumerableExtensions
{
    /// <summary>Extends enumerable sequences with missing LINQ helpers.</summary>
    /// <typeparam name="TSource">The element type.</typeparam>
    /// <param name="source">The source sequence.</param>
    extension<TSource>(IEnumerable<TSource> source)
    {
        /// <summary>Creates a hash set from a sequence.</summary>
        /// <returns>A hash set containing the source elements.</returns>
        internal HashSet<TSource> ToHashSet() => new(source);
    }
}
#elif REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;

/// <summary>Marks the runtime-provided enumerable-extension compatibility path.</summary>
file enum EnumerableExtensions
{
    /// <summary>Indicates that the target runtime provides the extension.</summary>
    RuntimeProvided = 0,
}
#else
namespace ReactiveList.Internal;

/// <summary>Marks the runtime-provided enumerable-extension compatibility path.</summary>
file enum EnumerableExtensions
{
    /// <summary>Indicates that the target runtime provides the extension.</summary>
    RuntimeProvided = 0,
}
#endif
