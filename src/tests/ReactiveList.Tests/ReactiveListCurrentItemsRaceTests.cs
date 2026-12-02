// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A <c>CurrentItems</c> subscriber must end up with the latest contents even when it attaches while a change is being delivered.</summary>
public sealed class ReactiveListCurrentItemsRaceTests
{
    /// <summary>The number of one-change-versus-one-subscribe rounds.</summary>
    private const int Rounds = 20_000;

    /// <summary>The number of threads that start each round together.</summary>
    private const int Participants = 2;

    /// <summary>A subscriber that attaches while the only change of the round is being delivered holds the contents after that change.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CurrentItems_SubscribeWhileAChangeIsDelivered_HoldsTheLatestContents()
    {
        using var list = new ReactiveList<int>();

        // The handler makes every change go through delivery even when CurrentItems has no observer.
        list.CollectionChanged += static (_, _) => { };
        list.CurrentItems.Subscribe(static _ => { }).Dispose();

        using var barrier = new Barrier(Participants);
        var misses = 0;
        var writer = Task.Run(() =>
        {
            for (var round = 0; round < Rounds; round++)
            {
                barrier.SignalAndWait();
                list.Add(round);
                barrier.SignalAndWait();
            }
        });
        var subscriber = Task.Run(() =>
        {
            for (var round = 0; round < Rounds; round++)
            {
                var recorder = new LiveQueryRecorder<IEnumerable<int>>();
                barrier.SignalAndWait();
                using var subscription = list.CurrentItems.Subscribe(recorder);
                barrier.SignalAndWait();
                if (recorder.Last?.Count() != list.Count)
                {
                    _ = Interlocked.Increment(ref misses);
                }
            }
        });

        await Task.WhenAll(writer, subscriber);

        await Assert.That(misses).IsEqualTo(0);
    }
}
