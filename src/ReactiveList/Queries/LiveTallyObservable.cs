// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A cold observable that reports a value derived from how many source items pass a test.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="TOut">The reported value type.</typeparam>
internal sealed class LiveTallyObservable<TRaw, TOut> : IObservable<TOut>
    where TRaw : notnull
{
    /// <summary>The source.</summary>
    private readonly IReactiveSource<TRaw> _source;

    /// <summary>The test an item must pass to be counted, or <see langword="null"/> to count every item.</summary>
    private readonly Func<TRaw, bool>? _match;

    /// <summary>Derives the reported value from the count.</summary>
    private readonly Func<int, TOut> _project;

    /// <summary>Reads the reported value straight from the source, or <see langword="null"/> when items are counted.</summary>
    private readonly Func<TOut>? _read;

    /// <summary>Initializes a new instance of the <see cref="LiveTallyObservable{TRaw, TOut}"/> class.</summary>
    /// <param name="source">The source.</param>
    /// <param name="match">The test an item must pass to be counted.</param>
    /// <param name="project">Derives the reported value from the count.</param>
    /// <param name="read">Reads the reported value straight from the source, or <see langword="null"/> to count items that pass <paramref name="match"/>.</param>
    internal LiveTallyObservable(IReactiveSource<TRaw> source, Func<TRaw, bool>? match, Func<int, TOut> project, Func<TOut>? read)
    {
        _source = source;
        _match = match;
        _project = project;
        _read = read;
    }

    /// <inheritdoc/>
    public IDisposable Subscribe(IObserver<TOut> observer)
    {
        ArgumentExceptionHelper.ThrowIfNull(observer);

        var subscription = new LiveTallySubscription<TRaw, TOut>(observer, _source, _match, _project, _read);
        subscription.Start();
        return subscription;
    }
}
