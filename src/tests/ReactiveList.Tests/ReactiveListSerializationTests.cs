// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Serialization;
using static ReactiveList.Tests.TestData;

namespace ReactiveList.Tests;

/// <summary>Tests for ReactiveList serialization.</summary>
public class ReactiveListSerializationTests
{
    /// <summary>The number of writer threads in the lock test.</summary>
    private const int WriterCount = 4;

    /// <summary>The number of items added by each writer.</summary>
    private const int ItemsPerWriter = 200;

    /// <summary>The number of indexer reads that earns a snapshot.</summary>
    private const int SnapshotReads = 5;

    /// <summary>ReactiveList should be serializable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReactiveList_ShouldBeSerializable()
    {
        var list = new ReactiveList<string>();
        list.AddRange(["one", "two", "three"]);

        var deserialized = RoundTrip(list);

        await Assert.That(deserialized.Count).IsEqualTo(TestValueThree);
        await Assert.That(deserialized[0]).IsEqualTo("one");
        await Assert.That(deserialized[1]).IsEqualTo("two");
        await Assert.That(deserialized[TestValueTwo]).IsEqualTo("three");
    }

    /// <summary>Deserialized ReactiveList should work normally.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeserializedReactiveList_ShouldWorkNormally()
    {
        var list = new ReactiveList<int>();
        list.AddRange([1, TestValueTwo, TestValueThree]);

        var deserialized = RoundTrip(list);

        // Test that we can add items
        deserialized.Add(TestValueFour);
        await Assert.That(deserialized.Count).IsEqualTo(TestValueFour);

        // Test that Items property works
        await Assert.That(deserialized.Items).IsEquivalentTo([1, TestValueTwo, TestValueThree, TestValueFour]);

        // Test that observables work
        var addedItems = Array.Empty<int>();
        using var subscription = deserialized.Added.Subscribe(items => addedItems = [.. items]);

        deserialized.Add(TestValueFive);
        await Assert.That(addedItems).IsEquivalentTo([TestValueFive]);
    }

    /// <summary>Deserialized ReactiveList should support remove operations.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeserializedReactiveList_ShouldSupportRemoveOperations()
    {
        var list = new ReactiveList<string>();
        list.AddRange(["a", "b", "c"]);

        var deserialized = RoundTrip(list);

        _ = deserialized.Remove("b");
        await Assert.That(deserialized.Count).IsEqualTo(TestValueTwo);
        await Assert.That(deserialized.Items).IsEquivalentTo(["a", "c"]);
    }

    /// <summary>Deserialized ReactiveList should support clear operations.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeserializedReactiveList_ShouldSupportClearOperations()
    {
        var list = new ReactiveList<int>();
        list.AddRange([1, TestValueTwo, TestValueThree, TestValueFour, TestValueFive]);

        var deserialized = RoundTrip(list);

        deserialized.Clear();
        await Assert.That(deserialized.Count).IsEqualTo(0);
        await Assert.That(deserialized.Items).IsEmpty();
    }

    /// <summary>Empty ReactiveList should be serializable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyReactiveList_ShouldBeSerializable()
    {
        var list = new ReactiveList<string>();

        var deserialized = RoundTrip(list);

        await Assert.That(deserialized.Count).IsEqualTo(0);
        await Assert.That(deserialized.Items).IsEmpty();
    }

    /// <summary>ReactiveList with complex types should be serializable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReactiveListWithComplexTypes_ShouldBeSerializable()
    {
        var list = new ReactiveList<TestData> { new("Alice", TestValueThirty), new("Bob", TestValueTwentyFive) };

        var deserialized = RoundTrip(list);

        await Assert.That(deserialized.Count).IsEqualTo(TestValueTwo);
        await Assert.That(deserialized[0].Name).IsEqualTo("Alice");
        await Assert.That(deserialized[0].Age).IsEqualTo(TestValueThirty);
        await Assert.That(deserialized[1].Name).IsEqualTo("Bob");
        await Assert.That(deserialized[1].Age).IsEqualTo(TestValueTwentyFive);
    }

    /// <summary>A deserialized list has a working lock, so concurrent writers lose no items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeserializedReactiveList_LockSerializesConcurrentWriters()
    {
        var deserialized = RoundTrip(CreateSource(TestValueThree));

        var tasks = new Task[WriterCount];
        for (var writer = 0; writer < tasks.Length; writer++)
        {
            tasks[writer] = Task.Run(() =>
            {
                for (var i = 0; i < ItemsPerWriter; i++)
                {
                    deserialized.Add(i);
                }
            });
        }

        await Task.WhenAll(tasks);

        await Assert.That(deserialized.Count).IsEqualTo(TestValueThree + (WriterCount * ItemsPerWriter));
        await Assert.That(deserialized.ToArray().Length).IsEqualTo(deserialized.Count);
    }

    /// <summary>A deserialized list is not disposed, even when the source list was disposed before serialization.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeserializedReactiveList_IsNotDisposed()
    {
        var source = CreateSource(TestValueThree);
        source.Dispose();

        var deserialized = RoundTrip(source);

        await Assert.That(deserialized.IsDisposed).IsFalse();
        deserialized.Add(TestValueFour);
        await Assert.That(deserialized.Count).IsEqualTo(TestValueFour);
        deserialized.Dispose();
        _ = Assert.Throws<ObjectDisposedException>(() => deserialized.Add(TestValueFive));
    }

    /// <summary>The lazily created mirror collections of a deserialized list are built from its contents and follow later changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeserializedReactiveList_MirrorsReflectContentsAndFollowChanges()
    {
        var source = CreateSource(TestValueThree);
        _ = source.Items;

        var deserialized = RoundTrip(source);

        await Assert.That(deserialized.Items).IsEquivalentTo([1, TestValueTwo, TestValueThree], CollectionOrdering.Matching);
        deserialized.Add(TestValueFour);
        await Assert.That(deserialized.Items).IsEquivalentTo([1, TestValueTwo, TestValueThree, TestValueFour], CollectionOrdering.Matching);
        await Assert.That(deserialized.Added).IsNotNull();
        await Assert.That(deserialized.CurrentItems).IsNotNull();
    }

    /// <summary>The snapshot used by lock-free reads of a deserialized list is valid and is replaced after each mutation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeserializedReactiveList_SnapshotIsValidAndRefreshes()
    {
        var deserialized = RoundTrip(CreateSource(TestValueThree));

        // Repeated reads build the snapshot that lock-free reads use.
        for (var i = 0; i < SnapshotReads; i++)
        {
            await Assert.That(deserialized[0]).IsEqualTo(1);
        }

        var before = deserialized.AsMemory();
        await Assert.That(before.ToArray()).IsEquivalentTo([1, TestValueTwo, TestValueThree], CollectionOrdering.Matching);
        await Assert.That(deserialized.ToArray()).IsEquivalentTo([1, TestValueTwo, TestValueThree], CollectionOrdering.Matching);

        deserialized.Add(TestValueFour);

        await Assert.That(before.ToArray()).IsEquivalentTo([1, TestValueTwo, TestValueThree], CollectionOrdering.Matching);
        await Assert.That(deserialized.AsMemory().ToArray()).IsEquivalentTo([1, TestValueTwo, TestValueThree, TestValueFour], CollectionOrdering.Matching);
        await Assert.That(deserialized.Count).IsEqualTo(TestValueFour);
    }

    /// <summary>Creates a list of the first <paramref name="count"/> positive integers.</summary>
    /// <param name="count">The number of items.</param>
    /// <returns>The list.</returns>
    private static ReactiveList<int> CreateSource(int count)
    {
        var list = new ReactiveList<int>();
        for (var i = 1; i <= count; i++)
        {
            list.Add(i);
        }

        return list;
    }

    /// <summary>Round-trips a value through the .NET Framework serializer.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value to round-trip.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="InvalidOperationException">Thrown when deserialization does not return an instance of <typeparamref name="T"/>.</exception>
    private static T RoundTrip<T>(T value)
    {
        var serializer = new DataContractSerializer(typeof(T));
        using var stream = new MemoryStream();
        serializer.WriteObject(stream, value);
        stream.Position = 0;

        var deserialized = serializer.ReadObject(stream);
        if (deserialized is T typed)
        {
            return typed;
        }

        throw new InvalidOperationException($"Expected a deserialized {typeof(T).FullName} instance.");
    }
}
