// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies that using a disposed collection always names the collection type.</summary>
public sealed class QuaternaryDisposalNameTests
{
    /// <summary>Verifies the list names its own type, with and without an observer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_UseAfterDispose_NamesTheListType()
    {
        var unobserved = new QuaternaryList<int>();
        unobserved.Dispose();
        var observed = new QuaternaryList<int>();
        observed.CollectionChanged += static (_, _) => { };
        observed.Dispose();

        await Assert.That(NameOf(() => unobserved.Add(1))).IsEqualTo(nameof(QuaternaryList<>));
        await Assert.That(NameOf(() => observed.Add(1))).IsEqualTo(nameof(QuaternaryList<>));
    }

    /// <summary>Verifies the dictionary names its own type, with and without an observer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_UseAfterDispose_NamesTheDictionaryType()
    {
        var unobserved = new QuaternaryDictionary<int, int>();
        unobserved.Dispose();
        var observed = new QuaternaryDictionary<int, int>();
        observed.CollectionChanged += static (_, _) => { };
        observed.Dispose();

        await Assert.That(NameOf(() => unobserved.Add(1, 1))).IsEqualTo(nameof(QuaternaryDictionary<,>));
        await Assert.That(NameOf(() => observed.Add(1, 1))).IsEqualTo(nameof(QuaternaryDictionary<,>));
    }

    /// <summary>Runs an action that must throw <see cref="ObjectDisposedException"/> and returns the reported object name.</summary>
    /// <param name="action">The action to run.</param>
    /// <returns>The object name, or <see langword="null"/> when nothing was thrown.</returns>
    private static string? NameOf(Action action)
    {
        try
        {
            action();
        }
        catch (ObjectDisposedException ex)
        {
            return ex.ObjectName;
        }

        return null;
    }
}
