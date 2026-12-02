// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how <see cref="DynamicFilterRelay{T}"/> treats failures and completion.</summary>
public sealed class DynamicFilterRelayTests
{
    /// <summary>Verifies the first filter is recorded while probing and a probe failure or completion changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_FirstFilter_IsRecordedWhileProbing()
    {
        using var source = new ScriptedViewSource<int>();
        var relay = new DynamicFilterRelay<int>(source);

        relay.OnNext(static _ => true);
        relay.OnError(new InvalidOperationException());
        relay.OnCompleted();

        await Assert.That(relay.HasInitial).IsTrue();
    }

    /// <summary>Verifies a failure while probing is ignored, and a failure after attaching is rethrown.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_FailureIsRethrownOnlyWhenAttached()
    {
        using var source = new ScriptedViewSource<int>();
        var relay = new DynamicFilterRelay<int>(source);
        relay.OnError(new InvalidOperationException());
        relay.OnCompleted();

        await Assert.That(relay.HasInitial).IsFalse();

        using var projection = new StreamProjection<int, int>(source, static item => item, ViewSourceRules.Create(source, static _ => true), "Count");
        relay.Attach(projection);

        await Assert.That(() => relay.OnError(new InvalidOperationException())).Throws<InvalidOperationException>();
    }
}
