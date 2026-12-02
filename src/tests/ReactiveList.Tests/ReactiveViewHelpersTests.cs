// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how <see cref="ReactiveViewHelpers.PublishChange"/> delivers a change while a view is being disposed.</summary>
public sealed class ReactiveViewHelpersTests
{
    /// <summary>The change every test publishes.</summary>
    private static readonly PropertyChangedEventArgs _changeArgs = new("Count");

    /// <summary>Verifies a slot that another thread already filled keeps its signal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateSignal_SlotAlreadyFilled_ReturnsTheExistingSignal()
    {
        Signal<PropertyChangedEventArgs>? slot = new();
        var existing = slot;
        var disposed = 0;

        var result = ReactiveViewHelpers.CreateSignal(ref slot, ref disposed);

        await Assert.That(result).IsSameReferenceAs(existing);
        existing.Dispose();
    }

    /// <summary>Verifies a signal created for a disposed view rejects subscribers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateSignal_ViewDisposed_ReturnsADisposedSignal()
    {
        Signal<PropertyChangedEventArgs>? slot = null;
        var disposed = 1;

        var result = ReactiveViewHelpers.CreateSignal(ref slot, ref disposed);

        await Assert.That(() => result.Subscribe(static _ => { })).Throws<ObjectDisposedException>();
    }

    /// <summary>Verifies an open gate delivers the change and leaves the gate idle.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PublishChange_OpenGate_DeliversTheChange()
    {
        using var signal = new Signal<PropertyChangedEventArgs>();
        var gate = new DisposalGate();
        var received = 0;
        using var subscription = signal.Subscribe(_ => received++);
        var disposed = 0;

        ReactiveViewHelpers.PublishChange(signal, gate, _changeArgs, ref disposed);

        await Assert.That(received).IsEqualTo(1);
        await Assert.That(gate.IsIdle).IsTrue();
    }

    /// <summary>Verifies a closed gate delivers nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PublishChange_ClosedGate_DeliversNothing()
    {
        using var signal = new Signal<PropertyChangedEventArgs>();
        var gate = new DisposalGate();
        var received = 0;
        using var subscription = signal.Subscribe(_ => received++);
        var disposed = 0;
        gate.Close();

        ReactiveViewHelpers.PublishChange(signal, gate, _changeArgs, ref disposed);

        await Assert.That(received).IsEqualTo(0);
    }

    /// <summary>Verifies an observer that finds the view disposed does not fail the publication.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PublishChange_ObserverFindsViewDisposed_IsTolerated()
    {
        using var signal = new Signal<PropertyChangedEventArgs>();
        var gate = new DisposalGate();
        using var subscription = signal.Subscribe(static _ => throw new ObjectDisposedException("view"));
        var disposed = 1;

        ReactiveViewHelpers.PublishChange(signal, gate, _changeArgs, ref disposed);

        await Assert.That(gate.IsIdle).IsTrue();
    }

    /// <summary>Verifies the same failure is surfaced when the view was not disposed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PublishChange_ObserverFailsWhileViewIsLive_Surfaces()
    {
        using var signal = new Signal<PropertyChangedEventArgs>();
        var gate = new DisposalGate();
        using var subscription = signal.Subscribe(static _ => throw new ObjectDisposedException("other"));

        await Assert.That(() =>
        {
            var disposed = 0;
            ReactiveViewHelpers.PublishChange(signal, gate, _changeArgs, ref disposed);
        }).Throws<ObjectDisposedException>();

        await Assert.That(gate.IsIdle).IsTrue();
    }
}
