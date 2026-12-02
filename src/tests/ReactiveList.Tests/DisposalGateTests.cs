// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies the open and closed states of <see cref="DisposalGate"/>.</summary>
public sealed class DisposalGateTests
{
    /// <summary>Verifies the gate reports closed only after it was closed and then refuses work.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Close_OpenGate_ReportsClosedAndRefusesWork()
    {
        var gate = new DisposalGate();

        await Assert.That(gate.IsClosed).IsFalse();
        await Assert.That(gate.TryEnter()).IsTrue();
        gate.Exit();

        gate.Close();

        await Assert.That(gate.IsClosed).IsTrue();
        await Assert.That(gate.TryEnter()).IsFalse();
        await Assert.That(gate.IsIdle).IsTrue();
    }
}
