// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks <see cref="QuaternaryList{T}"/> against a plain list model using generated operation sequences.</summary>
public sealed class QuaternaryListFuzzTests
{
    /// <summary>Verifies int items against the model, with many duplicates.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task IntItems_FollowListModel()
    {
        var run = new ListModelRun<int>(
            static i => i,
            static i => i % ListModelRun<int>.FirstModulus,
            static i => i % ListModelRun<int>.SecondModulus);
        Check.Sample(FuzzSupport.Operations(), run.Execute, iter: FuzzSupport.DefaultIterations, print: FuzzSupport.Describe);
        return Task.CompletedTask;
    }

    /// <summary>Verifies string items against the model.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task StringItems_FollowListModel()
    {
        var run = new ListModelRun<string>(
            static i => $"s{i}",
            static s => s.Length,
            static s => s[^1] % ListModelRun<string>.SecondModulus);
        Check.Sample(FuzzSupport.Operations(), run.Execute, iter: FuzzSupport.DefaultIterations, print: FuzzSupport.Describe);
        return Task.CompletedTask;
    }

    /// <summary>Verifies items with heavily colliding hash codes against the model.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CollidingItems_FollowListModel()
    {
        var run = new ListModelRun<CollidingItem>(
            static i => new CollidingItem(i, i % ListModelRun<CollidingItem>.FirstModulus),
            static c => c.Group,
            static c => c.Id % ListModelRun<CollidingItem>.SecondModulus);
        Check.Sample(FuzzSupport.Operations(), run.Execute, iter: FuzzSupport.DefaultIterations, print: FuzzSupport.Describe);
        return Task.CompletedTask;
    }
}
