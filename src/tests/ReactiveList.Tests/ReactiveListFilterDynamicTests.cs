// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Tests the lifecycle and filtering rules of <c>FilterDynamic</c>.</summary>
public class ReactiveListFilterDynamicTests
{
    /// <summary>The divisor of the even filter and the expected size of two-element results.</summary>
    private const int Pair = 2;

    /// <summary>A value that the even filter rejects.</summary>
    private const int Odd = 3;

    /// <summary>A value that the even filter accepts.</summary>
    private const int Even = 4;

    /// <summary>Another value that the even filter accepts.</summary>
    private const int OtherEven = 6;

    /// <summary>The number of notifications emitted by the concurrency test.</summary>
    private const int EmitCount = 2000;

    /// <summary>The number of filter switches performed by the concurrency test.</summary>
    private const int SwitchCount = 500;

    /// <summary>The default filter includes everything until the first predicate arrives.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DefaultFilter_IncludesEverythingUntilFirstPredicate()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        var received = new List<CacheNotify<int>>();
        using var subscription = stream.FilterDynamic(filters).Subscribe(received.Add);

        stream.OnNext(new(CacheAction.Added, Odd));
        filters.OnNext(static value => value % Pair == 0);
        stream.OnNext(new(CacheAction.Added, Odd));
        stream.OnNext(new(CacheAction.Added, Even));

        await Assert.That(received.Count).IsEqualTo(Pair);
        await Assert.That(received[0].Item).IsEqualTo(Odd);
        await Assert.That(received[1].Item).IsEqualTo(Even);
    }

    /// <summary>A new predicate replaces the old one for later notifications.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NewPredicate_ReplacesOldOne()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        var received = new List<CacheNotify<int>>();
        using var subscription = stream.FilterDynamic(filters).Subscribe(received.Add);

        filters.OnNext(static value => value % Pair == 0);
        stream.OnNext(new(CacheAction.Added, Odd));
        filters.OnNext(static value => value % Pair != 0);
        stream.OnNext(new(CacheAction.Added, Odd));
        stream.OnNext(new(CacheAction.Added, Even));

        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].Item).IsEqualTo(Odd);
    }

    /// <summary>Removals and clears always pass so downstream collections can drop items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemovedAndCleared_AlwaysPass()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        var received = new List<CacheNotify<int>>();
        using var subscription = stream.FilterDynamic(filters).Subscribe(received.Add);

        filters.OnNext(static value => value % Pair == 0);
        stream.OnNext(new(CacheAction.Removed, Odd));
        stream.OnNext(new(CacheAction.Cleared, default));

        await Assert.That(received.Count).IsEqualTo(Pair);
    }

    /// <summary>An update becomes an update, an addition, a removal or nothing depending on which sides match.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Update_IsTranslatedByWhichSidesMatch()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        var received = new List<CacheNotify<int>>();
        using var subscription = stream.FilterDynamic(filters).Subscribe(received.Add);
        filters.OnNext(static value => value % Pair == 0);

        stream.OnNext(new(CacheAction.Updated, OtherEven, null, 0, 0, Even));
        stream.OnNext(new(CacheAction.Updated, OtherEven, null, 0, 0, Odd));
        stream.OnNext(new(CacheAction.Updated, Odd, null, 0, 0, Even));
        stream.OnNext(new(CacheAction.Updated, Odd, null, 0, 0, Odd));

        await Assert.That(received.Count).IsEqualTo(Pair + 1);
        await Assert.That(received[0].Action).IsEqualTo(CacheAction.Updated);
        await Assert.That(received[1].Action).IsEqualTo(CacheAction.Added);
        await Assert.That(received[1].Item).IsEqualTo(OtherEven);
        await Assert.That(received[2].Action).IsEqualTo(CacheAction.Removed);
        await Assert.That(received[2].Item).IsEqualTo(Even);
    }

    /// <summary>Batches are narrowed to the matching items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Batch_IsNarrowedToMatchingItems()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        var received = new List<int[]>();
        using var subscription = stream.FilterDynamic(filters).Subscribe(notification =>
        {
            received.Add(notification.Batch!.Items.AsSpan(0, notification.Batch.Count).ToArray());
        });
        filters.OnNext(static value => value % Pair == 0);

        int[] items = [Odd, Even, OtherEven];
        stream.OnNext(new(CacheAction.BatchAdded, default, new PooledBatch<int>(items, items.Length, ReturnToPool: false)));

        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0]).IsEquivalentTo([Even, OtherEven], CollectionOrdering.Matching);
    }

    /// <summary>When the filter source completes the last predicate stays in force.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilterCompletion_KeepsLastPredicate()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        var received = new List<CacheNotify<int>>();
        var completed = false;
        using var subscription = stream.FilterDynamic(filters).Subscribe(received.Add, static _ => { }, () => completed = true);

        filters.OnNext(static value => value % Pair == 0);
        filters.OnCompleted();
        stream.OnNext(new(CacheAction.Added, Odd));
        stream.OnNext(new(CacheAction.Added, Even));

        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(completed).IsFalse();

        stream.OnCompleted();
        await Assert.That(completed).IsTrue();
    }

    /// <summary>A filter error reaches the observer and releases the stream subscription.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilterError_IsForwardedAndReleasesStream()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        Exception? error = null;
        using var subscription = stream.FilterDynamic(filters).Subscribe(static _ => { }, ex => error = ex, static () => { });
        var failure = new InvalidOperationException("filter failed");

        filters.OnError(failure);

        await Assert.That(error).IsSameReferenceAs(failure);
        await Assert.That(stream.HasObservers).IsFalse();
        await Assert.That(filters.HasObservers).IsFalse();
    }

    /// <summary>A stream error reaches the observer and releases the filter subscription.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamError_IsForwardedAndReleasesFilter()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        Exception? error = null;
        using var subscription = stream.FilterDynamic(filters).Subscribe(static _ => { }, ex => error = ex, static () => { });
        var failure = new InvalidOperationException("stream failed");

        stream.OnError(failure);

        await Assert.That(error).IsSameReferenceAs(failure);
        await Assert.That(filters.HasObservers).IsFalse();
    }

    /// <summary>Disposing the subscription releases both inputs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_ReleasesBothInputs()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        var subscription = stream.FilterDynamic(filters).Subscribe(static _ => { });
        filters.OnNext(static _ => true);

        subscription.Dispose();

        await Assert.That(stream.HasObservers).IsFalse();
        await Assert.That(filters.HasObservers).IsFalse();
    }

    /// <summary>Switching between two accept-all predicates while notifications flow loses nothing and never overlaps deliveries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConcurrentSwitching_LosesNoNotifications()
    {
        using var stream = new Signal<CacheNotify<int>>();
        using var filters = new Signal<Func<int, bool>>();
        var received = 0;
        var inside = 0;
        var overlaps = 0;
        using var subscription = stream.FilterDynamic(filters).Subscribe(ignored =>
        {
            if (Interlocked.Increment(ref inside) != 1)
            {
                _ = Interlocked.Increment(ref overlaps);
            }

            _ = Interlocked.Increment(ref received);
            _ = Interlocked.Decrement(ref inside);
        });

        var emitter = Task.Run(() =>
        {
            for (var i = 0; i < EmitCount; i++)
            {
                stream.OnNext(new(CacheAction.Added, i));
            }
        });
        var switcher = Task.Run(() =>
        {
            for (var i = 0; i < SwitchCount; i++)
            {
                filters.OnNext(static _ => true);
            }
        });

        await Task.WhenAll(emitter, switcher);
        await Assert.That(overlaps).IsEqualTo(0);
        await Assert.That(received).IsEqualTo(EmitCount);
    }
}
