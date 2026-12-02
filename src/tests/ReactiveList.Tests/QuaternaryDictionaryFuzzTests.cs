// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks <see cref="QuaternaryDictionary{TKey, TValue}"/> against a plain dictionary model using generated operation sequences.</summary>
public sealed class QuaternaryDictionaryFuzzTests
{
    /// <summary>Verifies int keys against the model.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task IntKeys_FollowDictionaryModel()
    {
        var run = new DictionaryModelRun<int>(static i => i);
        Check.Sample(FuzzSupport.Operations(), run.Execute, iter: FuzzSupport.DefaultIterations, print: FuzzSupport.Describe);
        return Task.CompletedTask;
    }

    /// <summary>Verifies string keys against the model.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task StringKeys_FollowDictionaryModel()
    {
        var run = new DictionaryModelRun<string>(static i => $"k{i}");
        Check.Sample(FuzzSupport.Operations(), run.Execute, iter: FuzzSupport.DefaultIterations, print: FuzzSupport.Describe);
        return Task.CompletedTask;
    }

    /// <summary>Verifies keys with heavily colliding hash codes against the model.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CollidingKeys_FollowDictionaryModel()
    {
        var run = new DictionaryModelRun<CollidingItem>(static i => new CollidingItem(i, i % DictionaryModelRun<CollidingItem>.FirstModulus));
        Check.Sample(FuzzSupport.Operations(), run.Execute, iter: FuzzSupport.DefaultIterations, print: FuzzSupport.Describe);
        return Task.CompletedTask;
    }
}
