// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how <see cref="DynamicFilterSubscription{T}"/> ends when the stream or the predicates fail or complete.</summary>
public sealed class DynamicFilterSubscriptionTests
{
    /// <summary>Verifies a predicate sequence that fails while subscribing ends the subscription before the stream is observed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Connect_PredicatesFailImmediately_EndsWithTheError()
    {
        var observer = new CountingObserver();
        using var subscription = new DynamicFilterSubscription<int>(observer);
        var stream = new ManualObservable<CacheNotify<int>>();
        var filters = Signal.Create<Func<int, bool>>(static emit =>
        {
            emit.OnError(new InvalidOperationException());
            return Scope.Empty;
        });

        subscription.Connect(stream, filters);

        await Assert.That(observer.Errors).IsEqualTo(1);
        await Assert.That(stream.HasObserver).IsFalse();
    }

    /// <summary>Verifies a predicate failure that arrives while a stream failure is being delivered is ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fail_WhileAnotherFailureIsDelivered_IsIgnored()
    {
        var observer = new CountingObserver();
        using var subscription = new DynamicFilterSubscription<int>(observer);
        var stream = new ManualObservable<CacheNotify<int>>();
        var filters = new ManualObservable<Func<int, bool>>();
        subscription.Connect(stream, filters);
        observer.OnTerminal = () => filters.Fail(new InvalidOperationException());

        stream.Fail(new InvalidOperationException());

        await Assert.That(observer.Errors).IsEqualTo(1);
    }

    /// <summary>Verifies a stream completion that arrives while a predicate failure is being delivered is ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Complete_WhileAFailureIsDelivered_IsIgnored()
    {
        var observer = new CountingObserver();
        using var subscription = new DynamicFilterSubscription<int>(observer);
        var stream = new ManualObservable<CacheNotify<int>>();
        var filters = new ManualObservable<Func<int, bool>>();
        subscription.Connect(stream, filters);
        observer.OnTerminal = stream.Complete;

        filters.Fail(new InvalidOperationException());

        await Assert.That(observer.Errors).IsEqualTo(1);
        await Assert.That(observer.Completions).IsEqualTo(0);
    }

    /// <summary>Verifies a failure or completion called directly after the subscription ended is ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EndingTwice_ReportsOnlyTheFirstEnd()
    {
        var completedObserver = new CountingObserver();
        using var completing = new DynamicFilterSubscription<int>(completedObserver);
        var completingStream = new ManualObservable<CacheNotify<int>>();
        completing.Connect(completingStream, new ManualObservable<Func<int, bool>>());
        completingStream.Complete();
        completing.Complete();

        var failedObserver = new CountingObserver();
        using var failing = new DynamicFilterSubscription<int>(failedObserver);
        var failingStream = new ManualObservable<CacheNotify<int>>();
        failing.Connect(failingStream, new ManualObservable<Func<int, bool>>());
        failingStream.Fail(new InvalidOperationException());
        failing.Fail(new ArgumentException());

        await Assert.That(completedObserver.Completions).IsEqualTo(1);
        await Assert.That(failedObserver.Errors).IsEqualTo(1);
    }

    /// <summary>Counts the terminal calls an observer receives.</summary>
    private sealed class CountingObserver : IObserver<CacheNotify<int>>
    {
        /// <summary>The number of failures received.</summary>
        private int _errors;

        /// <summary>The number of completions received.</summary>
        private int _completions;

        /// <summary>Gets the number of failures received.</summary>
        internal int Errors => Volatile.Read(ref _errors);

        /// <summary>Gets the number of completions received.</summary>
        internal int Completions => Volatile.Read(ref _completions);

        /// <summary>Gets or sets an action that runs while a terminal call is being delivered.</summary>
        internal Action? OnTerminal { get; set; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(CacheNotify<int> value)
        {
        }

        /// <inheritdoc/>
        public void OnError(Exception error)
        {
            _ = Interlocked.Increment(ref _errors);
            OnTerminal?.Invoke();
        }

        /// <inheritdoc/>
        public void OnCompleted()
        {
            _ = Interlocked.Increment(ref _completions);
            OnTerminal?.Invoke();
        }
    }
}
