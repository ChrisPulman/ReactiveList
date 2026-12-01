// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Follows the observables that supply a window's skips and takes and hands changes to the view's drain.</summary>
internal sealed class LiveWindowDriver : IDisposable
{
    /// <summary>Guards the current values.</summary>
    private readonly Lock _gate = new();

    /// <summary>The window the query recorded.</summary>
    private readonly LiveWindow _window;

    /// <summary>Asks the owner to apply a pending change.</summary>
    private readonly Action _requestApply;

    /// <summary>The subscriptions to the observables.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>The current value of every recorded skip and take.</summary>
    private readonly int[] _values;

    /// <summary>The change waiting to be applied, or <see langword="null"/>.</summary>
    private object? _pending;

    /// <summary>Initializes a new instance of the <see cref="LiveWindowDriver"/> class.</summary>
    /// <param name="window">The window the query recorded.</param>
    /// <param name="requestApply">Asks the owner to apply a pending change.</param>
    internal LiveWindowDriver(LiveWindow window, Action requestApply)
    {
        _window = window;
        _requestApply = requestApply;
        var ops = window.Ops;
        _values = new int[ops.Length];
        for (var i = 0; i < ops.Length; i++)
        {
            // A value that is supplied over time exposes nothing, or skips nothing, until its first value arrives.
            _values[i] = ops[i].Source is null ? ops[i].Value : 0;
        }
    }

    /// <summary>Gets a value indicating whether a change waits to be applied.</summary>
    internal bool HasPending => Volatile.Read(ref _pending) is not null;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscriptions.Dispose();

    /// <summary>Subscribes to the observables that supply skips and takes.</summary>
    internal void Start()
    {
        var ops = _window.Ops;
        for (var i = 0; i < ops.Length; i++)
        {
            if (ops[i].Source is { } source)
            {
                _subscriptions.Add(source.Subscribe(new Subscriber(this, i)));
            }
        }
    }

    /// <summary>Reads the current skip and take.</summary>
    /// <param name="skip">Receives the skip.</param>
    /// <param name="take">Receives the take, or -1 for all.</param>
    internal void Current(out int skip, out int take)
    {
        lock (_gate)
        {
            LiveWindow.Fold(_window.Ops, _values, out skip, out take);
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

        Current(out skip, out take);
        return true;
    }

    /// <summary>Records a new value for a skip or take.</summary>
    /// <param name="index">The position of the skip or take.</param>
    /// <param name="value">The value.</param>
    private void OnValue(int index, int value)
    {
        lock (_gate)
        {
            _values[index] = Math.Max(0, value);
        }

        Volatile.Write(ref _pending, this);
        _requestApply();
    }

    /// <summary>Receives the values of one skip or take.</summary>
    /// <param name="owner">The driver.</param>
    /// <param name="index">The position of the skip or take.</param>
    private sealed class Subscriber(LiveWindowDriver owner, int index) : IObserver<int>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(int value) => owner.OnValue(index, value);

        /// <inheritdoc/>
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        public void OnCompleted()
        {
        }
    }
}
