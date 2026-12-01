// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Subscribing to any stream of a disposed collection must complete the observer immediately, without throwing.</summary>
public sealed class DisposedCollectionSubscriptionTests
{
    /// <summary>The number of subscribe-versus-dispose races per run.</summary>
    private const int RaceIterations = 400;

    /// <summary>The number of threads that start a race together.</summary>
    private const int RaceParticipants = 2;

    /// <summary>Every stream of a disposed <see cref="ReactiveList{T}"/> completes a new subscriber, whether or not the stream was used before disposal.</summary>
    /// <param name="usedBeforeDispose">Whether the streams were subscribed to before the list was disposed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReactiveList_SubscribeAfterDispose_CompletesEveryStream(bool usedBeforeDispose)
    {
        var list = new ReactiveList<int>([1]);
        if (usedBeforeDispose)
        {
            UseEveryStream(list);
        }

        list.Dispose();

        var probes = new List<Probe>();
        Action subscribeAll = () => SubscribeEveryStream(list, probes);

        await Assert.That(subscribeAll).ThrowsNothing();
        foreach (var probe in probes)
        {
            await Assert.That(probe.Completed()).IsTrue();
            await Assert.That(probe.Error()).IsNull();
        }
    }

    /// <summary>Every stream of a disposed <see cref="QuaternaryList{T}"/> completes a new subscriber.</summary>
    /// <param name="usedBeforeDispose">Whether the streams were subscribed to before the list was disposed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task QuaternaryList_SubscribeAfterDispose_CompletesEveryStream(bool usedBeforeDispose)
    {
        var list = new QuaternaryList<int>();
        if (usedBeforeDispose)
        {
            using var warmUp = list.Stream.Subscribe(static _ => { });
            using var versionedWarmUp = list.VersionedStream.Subscribe(static _ => { });
        }

        list.Dispose();

        var stream = new LiveQueryRecorder<CacheNotify<int>>();
        var versioned = new LiveQueryRecorder<VersionedNotification<int>>();
        Action subscribeAll = () =>
        {
            using var first = list.Stream.Subscribe(stream);
            using var second = list.VersionedStream.Subscribe(versioned);
            list.CollectionChanged += static (_, _) => { };
        };

        await Assert.That(subscribeAll).ThrowsNothing();
        await Assert.That(stream.Completed).IsTrue();
        await Assert.That(versioned.Completed).IsTrue();
    }

    /// <summary>Every stream of a disposed <see cref="QuaternaryDictionary{TKey, TValue}"/> completes a new subscriber.</summary>
    /// <param name="usedBeforeDispose">Whether the streams were subscribed to before the dictionary was disposed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task QuaternaryDictionary_SubscribeAfterDispose_CompletesEveryStream(bool usedBeforeDispose)
    {
        var dictionary = new QuaternaryDictionary<int, int>();
        if (usedBeforeDispose)
        {
            using var warmUp = dictionary.Stream.Subscribe(static _ => { });
            using var versionedWarmUp = dictionary.VersionedStream.Subscribe(static _ => { });
        }

        dictionary.Dispose();

        var stream = new LiveQueryRecorder<CacheNotify<KeyValuePair<int, int>>>();
        var versioned = new LiveQueryRecorder<VersionedNotification<KeyValuePair<int, int>>>();
        Action subscribeAll = () =>
        {
            using var first = dictionary.Stream.Subscribe(stream);
            using var second = dictionary.VersionedStream.Subscribe(versioned);
            dictionary.CollectionChanged += static (_, _) => { };
        };

        await Assert.That(subscribeAll).ThrowsNothing();
        await Assert.That(stream.Completed).IsTrue();
        await Assert.That(versioned.Completed).IsTrue();
    }

    /// <summary>Creating a view over a disposed list does not throw, because reads keep working after disposal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateView_OverDisposedList_DoesNotThrow()
    {
        var list = new ReactiveList<int>([1]);
        list.Dispose();

        Action create = () => list.CreateView(static _ => true, Sequencer.Immediate).Dispose();

        await Assert.That(create).ThrowsNothing();
    }

    /// <summary>A subscription that races disposal either receives the completion or is completed on the spot, and never throws.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReactiveList_SubscribeRacingDispose_NeverThrowsAndAlwaysCompletes()
    {
        for (var i = 0; i < RaceIterations; i++)
        {
            var list = new ReactiveList<int>([1]);
            using var start = new Barrier(RaceParticipants);
            var probes = new List<Probe>();
            var subscribing = Task.Run(() =>
            {
                start.SignalAndWait();
                SubscribeEveryStream(list, probes);
            });
            var disposing = Task.Run(() =>
            {
                start.SignalAndWait();
                list.Dispose();
            });

            await Task.WhenAll(subscribing, disposing);
            await TestWaitHelpers.WaitUntilAsync(() => probes.TrueForAll(static probe => probe.Completed()));
        }
    }

    /// <summary>A subscription that races disposal of a sharded list never throws and always completes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_SubscribeRacingDispose_NeverThrowsAndAlwaysCompletes()
    {
        for (var i = 0; i < RaceIterations; i++)
        {
            var list = new QuaternaryList<int> { 1 };
            using var start = new Barrier(RaceParticipants);
            var stream = new LiveQueryRecorder<CacheNotify<int>>();
            var versioned = new LiveQueryRecorder<VersionedNotification<int>>();
            var subscribing = Task.Run(() =>
            {
                start.SignalAndWait();
                _ = list.Stream.Subscribe(stream);
                _ = list.VersionedStream.Subscribe(versioned);
            });
            var disposing = Task.Run(() =>
            {
                start.SignalAndWait();
                list.Dispose();
            });

            await Task.WhenAll(subscribing, disposing);
            await TestWaitHelpers.WaitUntilAsync(() => stream.Completed && versioned.Completed);
        }
    }

    /// <summary>Subscribes to every stream of a list once so its lazily created state exists.</summary>
    /// <param name="list">The list.</param>
    private static void UseEveryStream(ReactiveList<int> list)
    {
        using var stream = list.Stream.Subscribe(static _ => { });
        using var added = list.Added.Subscribe(static _ => { });
        using var removed = list.Removed.Subscribe(static _ => { });
        using var changed = list.Changed.Subscribe(static _ => { });
        using var current = list.CurrentItems.Subscribe(static _ => { });
        using var versioned = list.VersionedStream.Subscribe(static _ => { });
    }

    /// <summary>Subscribes a recorder to every stream of a list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="probes">Receives a probe for each subscription.</param>
    private static void SubscribeEveryStream(ReactiveList<int> list, List<Probe> probes)
    {
        probes.Add(Track(list.Stream));
        probes.Add(Track(list.Added));
        probes.Add(Track(list.Removed));
        probes.Add(Track(list.Changed));
        probes.Add(Track(list.CurrentItems));
        probes.Add(Track(list.VersionedStream));
        var direct = new LiveQueryRecorder<IEnumerable<int>>();
        _ = list.Subscribe(direct);
        probes.Add(new(() => direct.Completed, () => direct.Error));
    }

    /// <summary>Subscribes a new recorder to a stream.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="stream">The stream.</param>
    /// <returns>A probe for the subscription.</returns>
    private static Probe Track<T>(IObservable<T> stream)
    {
        var recorder = new LiveQueryRecorder<T>();
        _ = stream.Subscribe(recorder);
        return new(() => recorder.Completed, () => recorder.Error);
    }

    /// <summary>Reads what one subscription saw.</summary>
    /// <param name="Completed">Reports whether completion was delivered.</param>
    /// <param name="Error">Reports the delivered error, if any.</param>
    private readonly record struct Probe(Func<bool> Completed, Func<Exception?> Error);
}
