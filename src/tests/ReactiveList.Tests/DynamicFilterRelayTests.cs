// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the first-value relays and the dynamic filter subscription that feed dynamic views.</summary>
public class DynamicFilterRelayTests
{
    /// <summary>A value sent through the relays.</summary>
    private const int Value = 7;

    /// <summary>The first value is recorded and later values reach the view, skipping the replay of the first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FirstValueRelay_RecordsFirstValueThenForwardsLaterOnes()
    {
        FirstValueRelay<int> relay = new();
        List<int> applied = [];

        relay.OnNext(Value);
        relay.OnNext(Value + 1);
        relay.Attach(applied.Add);
        relay.OnNext(Value);
        relay.OnNext(Value + 1);
        relay.OnCompleted();

        await Assert.That(relay.HasInitial).IsTrue();
        await Assert.That(relay.Initial).IsEqualTo(Value);
        await Assert.That(applied).IsEquivalentTo([Value + 1], CollectionOrdering.Matching);
    }

    /// <summary>A failure while probing is ignored and a failure of the live subscription is rethrown.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FirstValueRelay_OnError_ThrowsOnlyOnceLive()
    {
        FirstValueRelay<int> relay = new();
        InvalidOperationException failure = new();

        relay.OnError(failure);
        relay.Attach(static _ => { });

        await Assert.That(() => relay.OnError(failure)).Throws<InvalidOperationException>();
    }

    /// <summary>The dynamic filter relay ignores completion and a failure while probing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DynamicFilterRelay_ProbeFailureAndCompletion_AreIgnored()
    {
        using ReactiveList<int> source = [];
        DynamicFilterRelay<int> relay = new(source);

        relay.OnNext(static _ => true);
        relay.OnError(new InvalidOperationException());
        relay.OnCompleted();

        await Assert.That(relay.HasInitial).IsTrue();
    }

    /// <summary>A failure of the dynamic filter relay's live subscription is rethrown.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DynamicFilterRelay_LiveFailure_IsRethrown()
    {
        using ReactiveList<int> source = [];
        using StreamProjection<int, int> projection = new(source, static item => item, ViewSourceRules.Create(source, static _ => true), "Items");
        DynamicFilterRelay<int> relay = new(source);
        relay.Attach(projection);

        await Assert.That(() => relay.OnError(new InvalidOperationException())).Throws<InvalidOperationException>();
    }

    /// <summary>A failing filter source ends the subscription before the stream is subscribed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DynamicFilterSubscription_FilterSourceFailsOnSubscribe_ReleasesAndReportsTheError()
    {
        RecordingObserver observer = new();
        DynamicFilterSubscription<int> subscription = new(observer);
        InvalidOperationException failure = new();

        subscription.Connect(new ManualObservable<CacheNotify<int>>(), new FailingObservable(failure));

        await Assert.That(observer.Error).IsSameReferenceAs(failure);
    }

    /// <summary>A second error or completion after the subscription ended is ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DynamicFilterSubscription_EndingTwice_ReportsOnlyTheFirst()
    {
        RecordingObserver completedObserver = new();
        DynamicFilterSubscription<int> completing = new(completedObserver);
        ManualObservable<CacheNotify<int>> completingStream = new();
        completing.Connect(completingStream, new ManualObservable<Func<int, bool>>());

        completingStream.Observers[0].OnCompleted();
        completingStream.Observers[0].OnCompleted();

        RecordingObserver failedObserver = new();
        DynamicFilterSubscription<int> failing = new(failedObserver);
        ManualObservable<CacheNotify<int>> failingStream = new();
        failing.Connect(failingStream, new ManualObservable<Func<int, bool>>());

        failingStream.Observers[0].OnError(new InvalidOperationException());
        failingStream.Observers[0].OnError(new ArgumentException());

        await Assert.That(completedObserver.Completions).IsEqualTo(1);
        await Assert.That(failedObserver.Error).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>An observable that hands its observers to the test.</summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    private sealed class ManualObservable<TValue> : IObservable<TValue>
    {
        /// <summary>Gets the observers that subscribed.</summary>
        public List<IObserver<TValue>> Observers { get; } = [];

        /// <inheritdoc/>
        public IDisposable Subscribe(IObserver<TValue> observer)
        {
            Observers.Add(observer);
            return Scope.Empty;
        }
    }

    /// <summary>A filter source that fails as soon as it is subscribed.</summary>
    /// <param name="failure">The failure to report.</param>
    private sealed class FailingObservable(Exception failure) : IObservable<Func<int, bool>>
    {
        /// <inheritdoc/>
        public IDisposable Subscribe(IObserver<Func<int, bool>> observer)
        {
            observer.OnError(failure);
            return Scope.Empty;
        }
    }

    /// <summary>An observer that records the error and the completions it receives.</summary>
    private sealed class RecordingObserver : IObserver<CacheNotify<int>>
    {
        /// <summary>Gets the received error.</summary>
        public Exception? Error { get; private set; }

        /// <summary>Gets the number of completions received.</summary>
        public int Completions { get; private set; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => Completions++;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => Error = error;

        /// <inheritdoc/>
        public void OnNext(CacheNotify<int> value)
        {
        }
    }
}
