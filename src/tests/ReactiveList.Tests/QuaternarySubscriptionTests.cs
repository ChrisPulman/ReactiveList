// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how <see cref="QuaternarySubscription{TItem, TValue, TPayload}"/> and <see cref="QuaternaryEvents"/> account for observer faults.</summary>
public class QuaternarySubscriptionTests
{
    /// <summary>An error reaches the observer and ends the subscription.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_ReportsToObserverAndEndsTheSubscription()
    {
        var state = CreateState();
        ScriptedObserver observer = new();
        QuaternarySubscription<int, int, int> subscription = new(state, observer);
        _ = Interlocked.Increment(ref state.SubscriberCount);
        InvalidOperationException failure = new();

        subscription.OnError(failure);
        subscription.OnError(new ArgumentException());
        subscription.OnNext(1);

        await Assert.That(observer.Error).IsSameReferenceAs(failure);
        await Assert.That(observer.Values).IsEmpty();
        await Assert.That(Volatile.Read(ref state.SubscriberCount)).IsEqualTo(0);
    }

    /// <summary>An observer that throws while receiving the error does not escape the subscription.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_ObserverThrows_IsSwallowed()
    {
        var state = CreateState();
        QuaternarySubscription<int, int, int> subscription = new(state, new ScriptedObserver(throwOnEnd: true));
        _ = Interlocked.Increment(ref state.SubscriberCount);

        subscription.OnError(new InvalidOperationException());

        await Assert.That(Volatile.Read(ref state.SubscriberCount)).IsEqualTo(0);
    }

    /// <summary>An observer that throws while completing is still released.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnCompleted_ObserverThrows_IsSwallowedAndReleased()
    {
        var state = CreateState();
        _ = Interlocked.Increment(ref state.SubscriberCount);
        QuaternarySubscription<int, int, int> subscription = new(state, new ScriptedObserver(throwOnEnd: true));

        subscription.OnCompleted();
        subscription.OnCompleted();

        await Assert.That(Volatile.Read(ref state.SubscriberCount)).IsEqualTo(0);
    }

    /// <summary>A pipeline subscription attached after the subscription ended is disposed at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Attach_AfterDispose_DisposesTheInnerSubscription()
    {
        var state = CreateState();
        QuaternarySubscription<int, int, int> subscription = new(state, new ScriptedObserver());
        StrongBox<int> disposals = new();
        subscription.Dispose();

        subscription.Attach(Scope.Create(disposals, static box => box.Value++));

        await Assert.That(disposals.Value).IsEqualTo(1);
    }

    /// <summary>A pipeline that fails to subscribe releases the subscriber count and rethrows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Attach_PipelineThrows_ReleasesTheSubscriberAndRethrows()
    {
        var state = CreateState();
        ScriptedObserver observer = new();

        await Assert.That(() => QuaternaryEvents.Attach(state, observer, new FailingPipeline())).Throws<InvalidOperationException>();

        await Assert.That(Volatile.Read(ref state.SubscriberCount)).IsEqualTo(0);
    }

    /// <summary>A pipeline that reports disposal while the collection is disposed completes the observer instead of failing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Attach_PipelineDisposedWithTheCollection_CompletesTheObserver()
    {
        var state = CreateState();
        _ = Interlocked.Exchange(ref state.Disposed, 1);
        ScriptedObserver observer = new();

        _ = QuaternaryEvents.Attach(state, observer, new DisposedPipeline());

        await Assert.That(observer.Completions).IsEqualTo(1);
    }

    /// <summary>A throwing subscriber of the pipeline does not escape delivery.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeliverToObservers_SubscriberThrows_IsSwallowed()
    {
        using Signal<int> pipeline = new();
        using var subscription = pipeline.Subscribe(new ScriptedObserver(throwOnNext: true));

        QuaternaryEvents.DeliverToObservers(pipeline, 1);

        await Assert.That(pipeline).IsNotNull();
    }

    /// <summary>Taking every write lock releases the locks already held when one cannot be taken.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EnterAllWriteLocks_LockCannotBeTaken_ReleasesHeldLocksAndRethrows()
    {
        ReaderWriterLockSlim[] locks = [new(), new()];
        locks[1].EnterWriteLock();

        await Assert.That(() => QuaternaryShardHelpers.EnterAllWriteLocks(locks)).Throws<LockRecursionException>();

        await Assert.That(locks[0].IsWriteLockHeld).IsFalse();
        locks[1].ExitWriteLock();
    }

    /// <summary>Taking every read lock releases the locks already held when one cannot be taken.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EnterAllReadLocks_LockCannotBeTaken_ReleasesHeldLocksAndRethrows()
    {
        ReaderWriterLockSlim[] locks = [new(), new()];
        locks[1].EnterWriteLock();

        await Assert.That(() => QuaternaryShardHelpers.EnterAllReadLocks(locks)).Throws<LockRecursionException>();

        await Assert.That(locks[0].IsReadLockHeld).IsFalse();
        locks[1].ExitWriteLock();
    }

    /// <summary>Creates an empty shared state for a subscription.</summary>
    /// <returns>The state.</returns>
    private static QuaternaryState<int, int> CreateState() => new([], [], [], null, "test");

    /// <summary>A pipeline that reports it was disposed when it is subscribed.</summary>
    private sealed class DisposedPipeline : IObservable<int>
    {
        /// <inheritdoc/>
        /// <exception cref="ObjectDisposedException">Always thrown.</exception>
        public IDisposable Subscribe(IObserver<int> observer) => throw new ObjectDisposedException(nameof(DisposedPipeline));
    }

    /// <summary>A pipeline whose subscription always fails.</summary>
    private sealed class FailingPipeline : IObservable<int>
    {
        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">Always thrown.</exception>
        public IDisposable Subscribe(IObserver<int> observer) => throw new InvalidOperationException();
    }

    /// <summary>An observer that records what it receives and throws from the callbacks selected at construction.</summary>
    /// <param name="throwOnNext">Whether <see cref="OnNext"/> throws.</param>
    /// <param name="throwOnEnd">Whether <see cref="OnError"/> and <see cref="OnCompleted"/> throw.</param>
    private sealed class ScriptedObserver(bool throwOnNext = false, bool throwOnEnd = false) : IObserver<int>
    {
        /// <summary>Gets the received values.</summary>
        public List<int> Values { get; } = [];

        /// <summary>Gets the received error.</summary>
        public Exception? Error { get; private set; }

        /// <summary>Gets the number of completions received.</summary>
        public int Completions { get; private set; }

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">Thrown when configured to fail on completion.</exception>
        public void OnCompleted()
        {
            Completions++;
            if (throwOnEnd)
            {
                throw new InvalidOperationException();
            }
        }

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">Thrown when configured to fail on errors.</exception>
        public void OnError(Exception error)
        {
            Error = error;
            if (throwOnEnd)
            {
                throw new InvalidOperationException();
            }
        }

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">Thrown when configured to fail on values.</exception>
        public void OnNext(int value)
        {
            if (throwOnNext)
            {
                throw new InvalidOperationException();
            }

            Values.Add(value);
        }
    }
}
