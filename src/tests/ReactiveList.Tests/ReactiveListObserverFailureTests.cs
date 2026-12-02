// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that <see cref="ReactiveList{T}"/> finishes delivery and rethrows when an observer or handler fails.</summary>
public class ReactiveListObserverFailureTests
{
    /// <summary>A throwing collection-changed handler fails the mutation after the change committed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CollectionChangedHandler_Throws_MutationRethrows()
    {
        using ReactiveList<int> list = [];
        list.CollectionChanged += static (_, _) => throw new InvalidOperationException();

        await Assert.That(() => list.Add(1)).Throws<InvalidOperationException>();
        await Assert.That(list.Count).IsEqualTo(1);
    }

    /// <summary>A throwing property-changed handler fails the mutation after the change committed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PropertyChangedHandler_Throws_MutationRethrows()
    {
        using ReactiveList<int> list = [];
        list.PropertyChanged += static (_, _) => throw new InvalidOperationException();

        await Assert.That(() => list.Add(1)).Throws<InvalidOperationException>();
        await Assert.That(list.Count).IsEqualTo(1);
    }

    /// <summary>A throwing handler on the items mirror fails the mutation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemsMirrorHandler_Throws_MutationRethrows()
    {
        using ReactiveList<int> list = [];
        ((INotifyCollectionChanged)list.Items).CollectionChanged += static (_, _) => throw new InvalidOperationException();

        await Assert.That(() => list.Add(1)).Throws<InvalidOperationException>();
    }

    /// <summary>A throwing stream observer fails the mutation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamObserver_Throws_MutationRethrows()
    {
        using ReactiveList<int> list = [];
        using var subscription = list.Stream.Subscribe(new FailingObserver<CacheNotify<int>>(failOnNext: true, failOnCompleted: false));

        await Assert.That(() => list.Add(1)).Throws<InvalidOperationException>();
    }

    /// <summary>A throwing versioned stream observer fails the mutation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VersionedStreamObserver_Throws_MutationRethrows()
    {
        using ReactiveList<int> list = [];
        using var subscription = list.VersionedStream.Subscribe(new FailingObserver<VersionedNotification<int>>(failOnNext: true, failOnCompleted: false));

        await Assert.That(() => list.Add(1)).Throws<InvalidOperationException>();
    }

    /// <summary>A throwing current-items observer fails the mutation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CurrentItemsObserver_Throws_MutationRethrows()
    {
        using ReactiveList<int> list = [];
        FailingObserver<IEnumerable<int>> observer = new(failOnNext: false, failOnCompleted: false);
        using var subscription = list.CurrentItems.Subscribe(observer);
        observer.FailOnNext = true;

        await Assert.That(() => list.Add(1)).Throws<InvalidOperationException>();
    }

    /// <summary>Observers that throw while completing make disposal rethrow after every stream was completed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_ObserversThrowOnCompleted_DisposeRethrows()
    {
        ReactiveList<int> list = [];
        using var stream = list.Stream.Subscribe(new FailingObserver<CacheNotify<int>>(failOnNext: false, failOnCompleted: true));
        using var versioned = list.VersionedStream.Subscribe(new FailingObserver<VersionedNotification<int>>(failOnNext: false, failOnCompleted: true));
        using var current = list.CurrentItems.Subscribe(new FailingObserver<IEnumerable<int>>(failOnNext: false, failOnCompleted: true));

        await Assert.That(list.Dispose).Throws<InvalidOperationException>();
        await Assert.That(list.IsDisposed).IsTrue();
    }

    /// <summary>Disposing from inside a mirror handler skips the later delivery stages.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_InsideMirrorHandler_SkipsLaterStages()
    {
        ReactiveList<int> list = [];
        var collectionChanged = 0;
        ((INotifyCollectionChanged)list.Items).CollectionChanged += (_, _) => list.Dispose();
        list.CollectionChanged += (_, _) => collectionChanged++;

        list.Add(1);

        await Assert.That(list.IsDisposed).IsTrue();
        await Assert.That(collectionChanged).IsEqualTo(0);
    }

    /// <summary>Disposing from inside a current-items observer skips the later delivery stages.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_InsideCurrentItemsObserver_SkipsLaterStages()
    {
        ReactiveList<int> list = [];
        var collectionChanged = 0;

        // The observable replays the current contents on subscription, so only a non-empty snapshot disposes the list.
        using var subscription = list.CurrentItems.Subscribe(items =>
        {
            if (items.Any())
            {
                list.Dispose();
            }
        });
        list.CollectionChanged += (_, _) => collectionChanged++;

        list.Add(1);

        await Assert.That(list.IsDisposed).IsTrue();
        await Assert.That(collectionChanged).IsEqualTo(0);
    }

    /// <summary>A current-items observable that nobody observes is marked stale by a mutation and refreshed on the next subscription.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CurrentItems_NoObservers_MutationMarksSnapshotStale()
    {
        using ReactiveList<int> list = [];
        using (list.CurrentItems.Subscribe(static _ => { }))
        {
            list.Add(1);
        }

        list.Add(1);
        IEnumerable<int> latest = [];
        using var subscription = list.CurrentItems.Subscribe(items => latest = items);

        await Assert.That(latest.Count()).IsEqualTo(1 + 1);
    }

    /// <summary>An observer that throws from the callbacks selected at construction.</summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="failOnNext">Whether <see cref="OnNext"/> throws.</param>
    /// <param name="failOnCompleted">Whether <see cref="OnCompleted"/> throws.</param>
    private sealed class FailingObserver<TValue>(bool failOnNext, bool failOnCompleted) : IObserver<TValue>
    {
        /// <summary>Gets or sets a value indicating whether <see cref="OnNext"/> throws.</summary>
        public bool FailOnNext { get; set; } = failOnNext;

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">Thrown when completion is configured to fail.</exception>
        public void OnCompleted()
        {
            if (failOnCompleted)
            {
                throw new InvalidOperationException();
            }
        }

        /// <inheritdoc/>
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">Thrown when values are configured to fail.</exception>
        public void OnNext(TValue value)
        {
            if (FailOnNext)
            {
                throw new InvalidOperationException();
            }
        }
    }
}
