// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveListTestApp.Tests;

/// <summary>Supplies a stable UTC timestamp for deterministic market projections.</summary>
internal sealed class FixedTimeProvider : TimeProvider
{
    /// <summary>The timestamp shared by deterministic projections.</summary>
    private static readonly DateTimeOffset Timestamp = new(2026, 9, 30, 12, 34, 56, TimeSpan.Zero);

    /// <inheritdoc/>
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => Timestamp;

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        new InertTimer();

    /// <summary>Represents a non-firing timer for fixed-clock tests where time never advances.</summary>
    private sealed class InertTimer : ITimer
    {
        /// <summary>Tracks whether the timer has been disposed.</summary>
        private int _disposed;

        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period) => Volatile.Read(ref _disposed) == 0;

        /// <inheritdoc/>
        public void Dispose() => _ = Interlocked.Exchange(ref _disposed, 1);

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            Dispose();
            return default;
        }
    }
}
