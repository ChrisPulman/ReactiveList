// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Follows the observables that supply a window's skip and take and hands changes to the view's drain.</summary>
internal sealed class LiveWindowDriver : IDisposable
{
    /// <summary>Guards the current values.</summary>
    private readonly Lock _gate = new();

    /// <summary>The window the query recorded.</summary>
    private readonly LiveWindow _window;

    /// <summary>Asks the owner to apply a pending change.</summary>
    private readonly Action _requestApply;

    /// <summary>The subscriptions to the skip and take observables.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>The latest skip.</summary>
    private int _skip;

    /// <summary>The latest take, or -1 for all.</summary>
    private int _take;

    /// <summary>The change waiting to be applied, or <see langword="null"/>.</summary>
    private object? _pending;

    /// <summary>Initializes a new instance of the <see cref="LiveWindowDriver"/> class.</summary>
    /// <param name="window">The window the query recorded.</param>
    /// <param name="requestApply">Asks the owner to apply a pending change.</param>
    internal LiveWindowDriver(LiveWindow window, Action requestApply)
    {
        _window = window;
        _requestApply = requestApply;
        _skip = window.Skip;

        // A take that is supplied over time exposes nothing until its first value arrives.
        _take = window.TakeSource is null ? window.Take : 0;
    }

    /// <summary>Gets the latest skip.</summary>
    internal int Skip
    {
        get
        {
            lock (_gate)
            {
                return _skip;
            }
        }
    }

    /// <summary>Gets the latest take, or -1 for all.</summary>
    internal int Take
    {
        get
        {
            lock (_gate)
            {
                return _take;
            }
        }
    }

    /// <summary>Gets a value indicating whether a change waits to be applied.</summary>
    internal bool HasPending => Volatile.Read(ref _pending) is not null;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscriptions.Dispose();

    /// <summary>Subscribes to the skip and take observables.</summary>
    internal void Start()
    {
        if (_window.SkipSource is { } skipSource)
        {
            _subscriptions.Add(skipSource.Subscribe(OnSkip, static _ => { }, static () => { }));
        }

        if (_window.TakeSource is { } takeSource)
        {
            _subscriptions.Add(takeSource.Subscribe(OnTake, static _ => { }, static () => { }));
        }
    }

    /// <summary>Takes the change waiting to be applied.</summary>
    /// <param name="skip">Receives the skip.</param>
    /// <param name="take">Receives the take, or -1 for all.</param>
    /// <returns><see langword="true"/> when a change was waiting.</returns>
    internal bool TryTakePending(out int skip, out int take)
    {
        if (Interlocked.Exchange(ref _pending, null) is null)
        {
            skip = 0;
            take = -1;
            return false;
        }

        lock (_gate)
        {
            skip = _skip;
            take = _take;
        }

        return true;
    }

    /// <summary>Records a new skip.</summary>
    /// <param name="value">The skip.</param>
    private void OnSkip(int value)
    {
        lock (_gate)
        {
            _skip = Math.Max(0, value);
        }

        Volatile.Write(ref _pending, this);
        _requestApply();
    }

    /// <summary>Records a new take.</summary>
    /// <param name="value">The take.</param>
    private void OnTake(int value)
    {
        lock (_gate)
        {
            _take = Math.Max(0, value);
        }

        Volatile.Write(ref _pending, this);
        _requestApply();
    }
}
