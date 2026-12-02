// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how <see cref="FirstValueRelay{TValue}"/> treats failures and completion.</summary>
public sealed class FirstValueRelayTests
{
    /// <summary>The first value a relay records.</summary>
    private const int FirstValue = 7;

    /// <summary>Verifies the first value is recorded and later values reach the view, skipping the replay of the first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_AfterAttach_ForwardsLaterValuesAndSkipsTheReplay()
    {
        var relay = new FirstValueRelay<int>();
        List<int> applied = [];

        relay.OnNext(FirstValue);
        relay.OnNext(FirstValue + 1);
        relay.Attach(applied.Add);
        relay.OnNext(FirstValue);
        relay.OnNext(FirstValue + 1);

        await Assert.That(relay.Initial).IsEqualTo(FirstValue);
        await Assert.That(applied).IsEquivalentTo([FirstValue + 1], CollectionOrdering.Matching);
    }

    /// <summary>Verifies a failure while probing is ignored, and a failure after attaching is rethrown.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_FailureIsRethrownOnlyWhenAttached()
    {
        var relay = new FirstValueRelay<int>();
        relay.OnNext(FirstValue);
        relay.OnError(new InvalidOperationException());
        relay.OnCompleted();

        await Assert.That(relay.HasInitial).IsTrue();
        await Assert.That(relay.Initial).IsEqualTo(FirstValue);

        relay.Attach(static _ => { });

        await Assert.That(() => relay.OnError(new InvalidOperationException())).Throws<InvalidOperationException>();
    }
}
