// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveListTestApp.Tests;

/// <summary>Holds projection callbacks until a test explicitly processes the dispatch queue.</summary>
internal sealed class QueuedViewSequencer : ISequencer
{
    /// <summary>The pause between passes over the queue while waiting for a condition.</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(1);

    /// <summary>Serializes work received from timer callbacks.</summary>
    private readonly Lock _gate = new();

    /// <summary>The projection callbacks awaiting execution.</summary>
    private readonly Queue<IWorkItem> _items = new();

    /// <summary>Signals that delayed work reached the dispatch queue.</summary>
    private readonly TaskCompletionSource<bool> _workAvailable = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc/>
    public DateTimeOffset Now => Sequencer.Immediate.Now;

    /// <inheritdoc/>
    public long Timestamp => Sequencer.Immediate.Timestamp;

    /// <summary>Gets a task that completes when a callback reaches the dispatch queue.</summary>
    internal Task WorkAvailable => _workAvailable.Task;

    /// <inheritdoc/>
    public void Schedule(IWorkItem item)
    {
        lock (_gate)
        {
            _items.Enqueue(item);
        }

        _ = _workAvailable.TrySetResult(true);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Schedule(IWorkItem item, long dueTimestamp) => Schedule(item);

    /// <summary>Executes queued callbacks until a condition holds, waiting for callbacks a background source has yet to deliver.</summary>
    /// <param name="settled">The condition checked after each pass over the queue.</param>
    /// <param name="timeout">The maximum wait.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns><see langword="true"/> when the condition held within the timeout.</returns>
    internal async Task<bool> RunUntilAsync(Func<bool> settled, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            RunAll();
            if (settled())
            {
                return true;
            }

            if (TimeProvider.System.GetElapsedTime(started) >= timeout)
            {
                return false;
            }

            await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Executes callbacks in their dispatch order, including callbacks they enqueue.</summary>
    internal void RunAll()
    {
        while (true)
        {
            IWorkItem item;
            lock (_gate)
            {
                if (_items.Count == 0)
                {
                    return;
                }

                item = _items.Dequeue();
            }

            item.Execute();
        }
    }
}
