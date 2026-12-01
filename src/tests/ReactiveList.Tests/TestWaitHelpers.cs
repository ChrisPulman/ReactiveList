// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Provides deterministic condition and notification waits for asynchronous view and stream tests.</summary>
internal static class TestWaitHelpers
{
    /// <summary>The default polling interval in milliseconds when waiting for an observable condition.</summary>
    internal const int DefaultPollIntervalMilliseconds = 10;

    /// <summary>The default maximum wait timeout in milliseconds before failing a test wait.</summary>
    internal const int DefaultTimeoutMilliseconds = 5000;

    /// <summary>Waits until <paramref name="condition"/> evaluates to <see langword="true"/> or throws on timeout.</summary>
    /// <param name="condition">The condition to evaluate.</param>
    /// <param name="timeoutMilliseconds">The maximum wait duration in milliseconds.</param>
    /// <param name="pollIntervalMilliseconds">The polling interval in milliseconds.</param>
    /// <returns>A task that completes once <paramref name="condition"/> returns <see langword="true"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="condition"/> is <see langword="null"/>.</exception>
    /// <exception cref="TimeoutException">Thrown when <paramref name="condition"/> remains <see langword="false"/> past the timeout.</exception>
    internal static Task WaitUntilAsync(
        Func<bool> condition,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds,
        int pollIntervalMilliseconds = DefaultPollIntervalMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(condition);

        return EvaluateConditionSafely(condition)
            ? Task.CompletedTask
            : WaitUntilCoreAsync(condition, timeoutMilliseconds, pollIntervalMilliseconds);
    }

    /// <summary>Subscribes to property notifications, invokes <paramref name="trigger"/>, and waits until <paramref name="postCondition"/> holds.</summary>
    /// <param name="source">The notifying view to observe.</param>
    /// <param name="postCondition">The post-condition evaluated on the dispatch thread after each property change.</param>
    /// <param name="trigger">The action that initiates the view update.</param>
    /// <param name="timeoutMilliseconds">The maximum wait duration in milliseconds.</param>
    /// <returns>A task that completes once a notification leaves <paramref name="postCondition"/> satisfied.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/>, <paramref name="postCondition"/>, or <paramref name="trigger"/> is <see langword="null"/>.</exception>
    /// <exception cref="TimeoutException">Thrown when <paramref name="postCondition"/> is not satisfied within the timeout.</exception>
    internal static async Task WaitForViewAsync(
        INotifyPropertyChanged source,
        Func<bool> postCondition,
        Action trigger,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(postCondition);
        ArgumentNullException.ThrowIfNull(trigger);

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        PropertyChangedEventHandler onPropertyChanged = (_, _) =>
        {
            if (EvaluateConditionSafely(postCondition))
            {
                _ = tcs.TrySetResult(true);
            }
        };

        source.PropertyChanged += onPropertyChanged;
        try
        {
            trigger();
            if (tcs.Task.IsCompleted)
            {
                await tcs.Task.ConfigureAwait(false);
                return;
            }

            var completed = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMilliseconds)).ConfigureAwait(false);
            if (!ReferenceEquals(completed, tcs.Task))
            {
                if (EvaluateConditionSafely(postCondition))
                {
                    return;
                }

                throw new TimeoutException($"Timed out after {timeoutMilliseconds} ms waiting for view post-condition.");
            }

            await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            source.PropertyChanged -= onPropertyChanged;
        }
    }

    /// <summary>Subscribes to <see cref="INotifyPropertyChanged.PropertyChanged"/>, invokes <paramref name="trigger"/>, and awaits the matching event.</summary>
    /// <param name="source">The notifying object to observe.</param>
    /// <param name="expectedPropertyName">The expected property name, or <see langword="null"/> to accept any property change.</param>
    /// <param name="trigger">The action that initiates the asynchronous notification.</param>
    /// <param name="timeoutMilliseconds">The maximum wait duration in milliseconds.</param>
    /// <returns>A task that completes when the matching property change arrives.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> or <paramref name="trigger"/> is <see langword="null"/>.</exception>
    /// <exception cref="TimeoutException">Thrown when no matching property notification arrives within the timeout.</exception>
    internal static async Task WaitForPropertyChangedAsync(
        INotifyPropertyChanged source,
        string? expectedPropertyName,
        Action trigger,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(trigger);

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        PropertyChangedEventHandler onPropertyChanged = (_, e) =>
        {
            if (expectedPropertyName is not null && !string.Equals(e.PropertyName, expectedPropertyName, StringComparison.Ordinal))
            {
                return;
            }

            _ = tcs.TrySetResult(true);
        };

        source.PropertyChanged += onPropertyChanged;
        try
        {
            trigger();
            if (tcs.Task.IsCompleted)
            {
                await tcs.Task.ConfigureAwait(false);
                return;
            }

            var completed = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMilliseconds)).ConfigureAwait(false);
            if (!ReferenceEquals(completed, tcs.Task))
            {
                throw new TimeoutException($"Timed out after {timeoutMilliseconds} ms waiting for PropertyChanged('{expectedPropertyName ?? "*"}').");
            }

            await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            source.PropertyChanged -= onPropertyChanged;
        }
    }

    /// <summary>Evaluates <paramref name="condition"/> while treating transient concurrent collection-modification exceptions as not yet ready.</summary>
    /// <param name="condition">The condition to evaluate.</param>
    /// <returns><see langword="true"/> when <paramref name="condition"/> succeeds; otherwise, <see langword="false"/>.</returns>
    private static bool EvaluateConditionSafely(Func<bool> condition)
    {
        try
        {
            return condition();
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>Polls <paramref name="condition"/> using a <see cref="PeriodicTimer"/> bounded by <paramref name="timeoutMilliseconds"/>.</summary>
    /// <param name="condition">The condition to evaluate.</param>
    /// <param name="timeoutMilliseconds">The maximum wait duration in milliseconds.</param>
    /// <param name="pollIntervalMilliseconds">The polling interval in milliseconds.</param>
    /// <returns>A task that completes once <paramref name="condition"/> returns <see langword="true"/>.</returns>
    /// <exception cref="TimeoutException">Thrown when <paramref name="condition"/> remains <see langword="false"/> past the timeout.</exception>
    private static async Task WaitUntilCoreAsync(
        Func<bool> condition,
        int timeoutMilliseconds,
        int pollIntervalMilliseconds)
    {
        var startTimestamp = Stopwatch.GetTimestamp();
        var timeout = TimeSpan.FromMilliseconds(timeoutMilliseconds);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(pollIntervalMilliseconds));

        while (Stopwatch.GetElapsedTime(startTimestamp) < timeout)
        {
            _ = await timer.WaitForNextTickAsync().ConfigureAwait(false);
            if (EvaluateConditionSafely(condition))
            {
                return;
            }
        }

        if (condition())
        {
            return;
        }

        throw new TimeoutException($"Timed out after {timeoutMilliseconds} ms waiting for condition.");
    }
}
