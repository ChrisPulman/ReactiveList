// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif
/// <summary>Provides target-framework-compatible guard helpers.</summary>
internal static class ThrowHelper
{
    /// <summary>Throws when the supplied argument is null.</summary>
    /// <typeparam name="T">The argument type.</typeparam>
    /// <param name="argument">The argument value.</param>
    /// <param name="paramName">The parameter name, supplied by the compiler.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="argument"/> is <see langword="null"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#if NETFRAMEWORK
    internal static void ThrowIfNull<T>(
        T? argument,
        [CallerArgumentExpression(nameof(argument))] string? paramName = null)
    {
        if (argument is not null)
        {
            return;
        }

        throw new ArgumentNullException(paramName);
    }
#else
    internal static void ThrowIfNull<T>(
        T? argument,
        [CallerArgumentExpression(nameof(argument))] string? paramName = null) =>
        ArgumentNullException.ThrowIfNull(argument, paramName);
#endif
}
