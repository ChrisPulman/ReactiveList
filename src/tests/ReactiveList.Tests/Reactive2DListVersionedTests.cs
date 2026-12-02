// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary><see cref="Reactive2DList{T}"/> exposes the versioned snapshot and stream of its rows so views can start without missing a change.</summary>
public sealed class Reactive2DListVersionedTests
{
    /// <summary>The number of rows each writer thread adds.</summary>
    private const int RowsPerWriter = 500;

    /// <summary>The number of threads adding rows.</summary>
    private const int Writers = 4;

    /// <summary>The list is a versioned snapshot source of its rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reactive2DList_IsAVersionedSnapshotSourceOfRows()
    {
        using var list = new Reactive2DList<int>();

        await Assert.That(list is IVersionedSnapshotSource<ReactiveList<int>>).IsTrue();
    }

    /// <summary>The copy holds the current rows and its version matches the list version.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyVersioned_ReturnsCurrentRowsAndVersion()
    {
        using var list = new Reactive2DList<int>([[1], [TestData.TestValueTwo]]);

        var copy = list.CopyVersioned(out var version);

        await Assert.That(copy.Length).IsEqualTo(TestData.TestValueTwo);
        await Assert.That(version).IsEqualTo(list.Version);
    }

    /// <summary>A change to the rows reaches the versioned stream with a version above the copy.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VersionedStream_AfterACopy_CarriesLaterRowChanges()
    {
        using var list = new Reactive2DList<int>();
        LiveQueryRecorder<VersionedNotification<ReactiveList<int>>> recorder = new();
        using var subscription = list.VersionedStream.Subscribe(recorder);
        _ = list.CopyVersioned(out var copyVersion);

        list.Add(new([1]));

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Values.Length > 0);
        await Assert.That(recorder.Values[0].Version).IsGreaterThan(copyVersion);
    }

    /// <summary>A view over the list holds every row added by several threads at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task View_UnderConcurrentRowAdds_ConvergesOnEveryRow()
    {
        using var list = new Reactive2DList<int>();
        using var view = list.CreateView(static _ => true, Sequencer.Immediate);
        var writers = new Task[Writers];
        for (var writer = 0; writer < Writers; writer++)
        {
            writers[writer] = Task.Run(() =>
            {
                for (var row = 0; row < RowsPerWriter; row++)
                {
                    list.Add(new([row]));
                }
            });
        }

        await Task.WhenAll(writers);

        await TestWaitHelpers.WaitUntilAsync(() => view.Count == Writers * RowsPerWriter);
        await Assert.That(view.Count).IsEqualTo(list.Count);
    }
}
