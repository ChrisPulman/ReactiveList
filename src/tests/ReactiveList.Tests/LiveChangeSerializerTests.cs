// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that the serializer never loses a change and rebuilds when one cannot be applied.</summary>
public class LiveChangeSerializerTests
{
    /// <summary>The change every test hands to the serializer.</summary>
    private static readonly NotifyCollectionChangedEventArgs Change = new(NotifyCollectionChangedAction.Reset);

    /// <summary>A change that arrives while another is being applied is covered by one rebuild once the first finishes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Handle_WhileAnotherChangeIsApplied_RebuildsOnceAfterwards()
    {
        var rebuilds = 0;
        var applied = 0;
        LiveChangeSerializer? serializer = null;
        serializer = new(
            _ =>
            {
                applied++;
                if (applied == 1)
                {
                    serializer!.Handle(Change);
                }

                return true;
            },
            () => rebuilds++,
            static () => false);

        serializer.Handle(Change);

        await Assert.That(applied).IsEqualTo(1);
        await Assert.That(rebuilds).IsEqualTo(1);
    }

    /// <summary>A rebuild that was requested but not run is run by the next change instead of applying that change.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Handle_AfterAnUnservedRebuildRequest_RebuildsInsteadOfApplying()
    {
        var rebuilds = 0;
        var applied = 0;
        var stopped = true;
        var serializer = new LiveChangeSerializer(
            _ =>
            {
                applied++;
                return true;
            },
            () => rebuilds++,
            () => stopped);

        // While stopped the request is recorded but no rebuild runs.
        serializer.Rebuild();
        stopped = false;
        serializer.Handle(Change);

        await Assert.That(rebuilds).IsEqualTo(1);
        await Assert.That(applied).IsEqualTo(0);
    }

    /// <summary>A change that cannot be applied exactly is replaced by a rebuild.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Handle_ChangeThatCannotBeApplied_Rebuilds()
    {
        var rebuilds = 0;
        var serializer = new LiveChangeSerializer(static _ => false, () => rebuilds++, static () => false);

        serializer.Handle(Change);

        await Assert.That(rebuilds).IsEqualTo(1);
    }

    /// <summary>Nothing is applied or rebuilt once the owner stopped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Handle_Stopped_DoesNothing()
    {
        var calls = 0;
        var serializer = new LiveChangeSerializer(
            _ =>
            {
                calls++;
                return true;
            },
            () => calls++,
            static () => true);

        serializer.Handle(Change);
        serializer.Rebuild();

        await Assert.That(calls).IsEqualTo(0);
    }
}
