// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>One source item together with what the query made of it.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
internal sealed class LiveEntry<TRaw, T> : IEquatable<LiveEntry<TRaw, T>>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>The binding that evaluates and compares entries.</summary>
    private readonly LiveBinding<TRaw, T> _binding;

    /// <summary>Whether <see cref="Value"/> was evaluated.</summary>
    private bool _resolved;

    /// <summary>Initializes a new instance of the <see cref="LiveEntry{TRaw, T}"/> class.</summary>
    /// <param name="raw">The source item.</param>
    /// <param name="binding">The binding that evaluates and compares entries.</param>
    internal LiveEntry(TRaw raw, LiveBinding<TRaw, T> binding)
    {
        Raw = raw;
        _binding = binding;
        Value = default!;
    }

    /// <summary>Gets the source item.</summary>
    internal TRaw Raw { get; }

    /// <summary>Gets the exposed item, which is meaningful once the entry was evaluated and passed.</summary>
    internal T Value { get; private set; }

    /// <summary>Gets or sets a value indicating whether the entry currently sits in the query's sequence.</summary>
    internal bool Included { get; set; }

    /// <summary>Gets or sets the subscription a merge holds for this entry.</summary>
    internal IDisposable? Subscription { get; set; }

    /// <inheritdoc/>
    public bool Equals(LiveEntry<TRaw, T>? other) =>
        other is not null && _binding.Comparer.Equals(Raw, other.Raw);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as LiveEntry<TRaw, T>);

    /// <inheritdoc/>
    public override int GetHashCode() => _binding.Comparer.GetHashCode(Raw);

    /// <summary>Evaluates the recorded filters and projections without recording the outcome as membership.</summary>
    /// <returns><see langword="true"/> when the source item belongs in the query.</returns>
    internal bool Evaluate()
    {
        _resolved = true;
        var passes = _binding.Map(Raw, out var value);
        Value = value;
        return passes;
    }

    /// <summary>Evaluates the entry once and records whether it belongs in the query.</summary>
    internal void Resolve()
    {
        if (!_resolved)
        {
            Included = Evaluate();
        }
    }
}
