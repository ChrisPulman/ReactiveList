// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the state streams: a first value on subscribe, no repeated values, the LINQ answer at quiescence and completion on dispose.</summary>
public class LiveQueryStateTests
{
    /// <summary>The tag the filtered streams keep.</summary>
    private const int KeptTag = TestData.TestValueTwo;

    /// <summary>The item the contains streams look for.</summary>
    private static readonly LiveQueryRow Probe = new(0, 0, 0);

    /// <summary>Count, Any and Contains over an ordered list agree with LINQ and behave like state streams.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_StateStreamsFollowLinq()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            var list = new ReactiveList<LiveQueryRow>();
            var nextId = 0;
            var count = new LiveQueryRecorder<int>();
            var countWhere = new LiveQueryRecorder<int>();
            var any = new LiveQueryRecorder<bool>();
            var anyWhere = new LiveQueryRecorder<bool>();
            var contains = new LiveQueryRecorder<bool>();
            var windowCount = new LiveQueryRecorder<int>();
            using MultipleDisposable subscriptions =
            [
                list.Live.Count().Subscribe(count),
                list.Live.Count(static r => r.Tag == KeptTag).Subscribe(countWhere),
                list.Live.Any().Subscribe(any),
                list.Live.Any(static r => r.Tag == KeptTag).Subscribe(anyWhere),
                list.Live.Contains(Probe).Subscribe(contains),
                list.Live.Where(static r => r.Tag != 0).OrderBy(static r => r.Rank).Count().Subscribe(windowCount),
            ];

            await Assert.That(count.Values.Length).IsGreaterThan(0);
            await Assert.That(count.Values[0]).IsEqualTo(0);
            foreach (var op in script)
            {
                LiveQueryOps.Apply(list, op, ref nextId);
            }

            await TestWaitHelpers.WaitUntilAsync(() => Agrees(list.ToArray(), count, countWhere, any, anyWhere, contains, windowCount));
            AssertNoRepeats(count, countWhere, any, anyWhere, contains, windowCount);

            list.Dispose();
            await TestWaitHelpers.WaitUntilAsync(() => count.Completed && contains.Completed && windowCount.Completed);
        }
    }

    /// <summary>Count, Any and Contains over a sharded list agree with LINQ and behave like state streams.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_StateStreamsFollowLinq()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            var list = new QuaternaryList<LiveQueryRow>();
            var nextId = 0;
            var count = new LiveQueryRecorder<int>();
            var countWhere = new LiveQueryRecorder<int>();
            var any = new LiveQueryRecorder<bool>();
            var anyWhere = new LiveQueryRecorder<bool>();
            var contains = new LiveQueryRecorder<bool>();
            var windowCount = new LiveQueryRecorder<int>();
            using MultipleDisposable subscriptions =
            [
                list.Live.Count().Subscribe(count),
                list.Live.Count(static r => r.Tag == KeptTag).Subscribe(countWhere),
                list.Live.Any().Subscribe(any),
                list.Live.Any(static r => r.Tag == KeptTag).Subscribe(anyWhere),
                list.Live.Contains(Probe).Subscribe(contains),
                list.Live.Where(static r => r.Tag != 0).OrderBy(static r => r.Rank).Count().Subscribe(windowCount),
            ];

            await Assert.That(count.Values.Length).IsGreaterThan(0);
            await Assert.That(count.Values[0]).IsEqualTo(0);
            foreach (var op in script)
            {
                LiveQueryOps.Apply(list, op, ref nextId);
            }

            await TestWaitHelpers.WaitUntilAsync(() => Agrees(list.ToArray(), count, countWhere, any, anyWhere, contains, windowCount));
            AssertNoRepeats(count, countWhere, any, anyWhere, contains, windowCount);

            list.Dispose();
            await TestWaitHelpers.WaitUntilAsync(() => count.Completed && contains.Completed && windowCount.Completed);
        }
    }

    /// <summary>Count, Any, Contains and ObserveValue over a dictionary agree with the dictionary and complete on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryDictionary_StateStreamsFollowTheDictionary()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            var dictionary = new QuaternaryDictionary<int, LiveQueryRow>();
            var nextId = 0;
            var count = new LiveQueryRecorder<int>();
            var any = new LiveQueryRecorder<bool>();
            var tagged = new LiveQueryRecorder<int>();
            var value = new LiveQueryRecorder<LiveValue<LiveQueryRow>>();
            var filtered = new LiveQueryRecorder<LiveValue<LiveQueryRow>>();
            using MultipleDisposable subscriptions =
            [
                dictionary.Live.Count().Subscribe(count),
                dictionary.Live.Any().Subscribe(any),
                dictionary.Live.Count(static kv => kv.Value.Tag == KeptTag).Subscribe(tagged),
                dictionary.Live.ObserveValue(1).Subscribe(value),
                dictionary.Live.Where(static kv => kv.Value.Tag == KeptTag).ObserveValue(1).Subscribe(filtered),
            ];

            await Assert.That(value.Values.Length).IsGreaterThan(0);
            await Assert.That(value.Values[0].Found).IsFalse();
            foreach (var op in script)
            {
                LiveQueryOps.Apply(dictionary, op, ref nextId);
            }

            await TestWaitHelpers.WaitUntilAsync(() => DictionaryAgrees(dictionary, count, any, tagged, value, filtered));
            AssertNoRepeats(count, tagged);
            await Assert.That(any.HasConsecutiveDuplicates()).IsFalse();
            await Assert.That(value.HasConsecutiveDuplicates()).IsFalse();
            await Assert.That(filtered.HasConsecutiveDuplicates()).IsFalse();

            dictionary.Dispose();
            await TestWaitHelpers.WaitUntilAsync(() => (count.Completed && value.Completed && filtered.Completed)
                || (count.Error ?? value.Error ?? filtered.Error) is not null);
            await Assert.That(count.Error ?? value.Error ?? filtered.Error).IsNull();
        }
    }

    /// <summary>A write that lands between subscribing to the source and the first count never makes a count negative or wrong.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_WriteDuringStart_FirstValueIsARealState()
    {
        using var inner = new QuaternaryList<LiveQueryRow>();
        LiveQueryRow[] rows = [new(0, KeptTag, 0), new(1, KeptTag, 0), new(TestData.TestValueTwo, KeptTag, 0), new(TestData.TestValueThree, KeptTag, 0), new(TestData.TestValueFour, KeptTag, 0)];
        inner.AddRange(rows);
        var source = new LiveQueryVersionedSource<LiveQueryRow>(inner);
        source.AfterNextSubscribe(() => inner.Remove(rows[0]));
        var recorder = new LiveQueryRecorder<int>();

        using var subscription = source.Live.Count(static r => r.Tag == KeptTag).Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Last == rows.Length - 1);
        await Assert.That(Array.TrueForAll(recorder.Values, static count => count is >= TestData.TestValueFour and <= TestData.TestValueFive)).IsTrue();
        await Assert.That(recorder.Values[0]).IsGreaterThanOrEqualTo(TestData.TestValueFour);
    }

    /// <summary>A write that lands between subscribing to the source and the first answer never makes Any report a false negative.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Any_WriteDuringStart_NeverReportsFalseWhileMatchesExist()
    {
        using var inner = new QuaternaryList<LiveQueryRow>();
        LiveQueryRow[] rows = [new(0, KeptTag, 0), new(1, KeptTag, 0)];
        inner.AddRange(rows);
        var source = new LiveQueryVersionedSource<LiveQueryRow>(inner);
        source.AfterNextSubscribe(() => inner.Remove(rows[0]));
        var recorder = new LiveQueryRecorder<bool>();

        using var subscription = source.Live.Any(static r => r.Tag == KeptTag).Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Values.Length > 0);
        await Assert.That(Array.TrueForAll(recorder.Values, static value => value)).IsTrue();
    }

    /// <summary>ObserveValue rejects a query that is not a plain filtered dictionary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObserveValue_AfterProjection_Throws()
    {
        using var dictionary = new QuaternaryDictionary<int, LiveQueryRow>();
        var projected = dictionary.Live.Select(static kv => new KeyValuePair<int, LiveQueryRow>(kv.Key, kv.Value));

        var act = () => projected.ObserveValue(1);

        await Assert.That(act).Throws<InvalidOperationException>();
    }

    /// <summary>A state stream that subscribes to a source that is already disposed completes straight away.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DisposedSource_StateStreamCompletes()
    {
        var list = new ReactiveList<LiveQueryRow>();
        list.Dispose();
        var recorder = new LiveQueryRecorder<int>();

        using var subscription = list.Live.Count().Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Completed);
    }

    /// <summary>A source disposed during a keyed read completes the state stream without an error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryDisposedDuringLookup_StateStreamCompletes()
    {
        using var dictionary = new QuaternaryDictionary<DisposingLookupKey, int>();
        var recorder = new LiveQueryRecorder<LiveValue<int>>();
        using var subscription = dictionary.Live.ObserveValue(new(dictionary.Dispose)).Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Completed || recorder.Error is not null);
        await Assert.That(recorder.Error).IsNull();
        await Assert.That(recorder.Values).IsEmpty();
    }

    /// <summary>Tells whether every list state stream shows the LINQ answer.</summary>
    /// <param name="items">The source items.</param>
    /// <param name="count">The count recorder.</param>
    /// <param name="countWhere">The filtered count recorder.</param>
    /// <param name="any">The any recorder.</param>
    /// <param name="anyWhere">The filtered any recorder.</param>
    /// <param name="contains">The contains recorder.</param>
    /// <param name="windowCount">The recorder of the count of a filtered, ordered query.</param>
    /// <returns><see langword="true"/> when all agree.</returns>
    private static bool Agrees(
        LiveQueryRow[] items,
        LiveQueryRecorder<int> count,
        LiveQueryRecorder<int> countWhere,
        LiveQueryRecorder<bool> any,
        LiveQueryRecorder<bool> anyWhere,
        LiveQueryRecorder<bool> contains,
        LiveQueryRecorder<int> windowCount) =>
        count.Last == items.Length
        && countWhere.Last == items.Count(static r => r.Tag == KeptTag)
        && any.Last == (items.Length > 0)
        && anyWhere.Last == Array.Exists(items, static r => r.Tag == KeptTag)
        && contains.Last == items.Contains(Probe)
        && windowCount.Last == items.Count(static r => r.Tag != 0);

    /// <summary>Tells whether the dictionary state streams show what the dictionary holds.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="count">The count recorder.</param>
    /// <param name="any">The any recorder.</param>
    /// <param name="tagged">The filtered count recorder.</param>
    /// <param name="value">The value recorder.</param>
    /// <param name="filtered">The filtered value recorder.</param>
    /// <returns><see langword="true"/> when all agree.</returns>
    private static bool DictionaryAgrees(
        QuaternaryDictionary<int, LiveQueryRow> dictionary,
        LiveQueryRecorder<int> count,
        LiveQueryRecorder<bool> any,
        LiveQueryRecorder<int> tagged,
        LiveQueryRecorder<LiveValue<LiveQueryRow>> value,
        LiveQueryRecorder<LiveValue<LiveQueryRow>> filtered)
    {
        var entries = dictionary.ToArray();
        var found = dictionary.TryGetValue(1, out var current);
        var expectedFiltered = found && current!.Tag == KeptTag;
        return count.Last == entries.Length
            && any.Last == (entries.Length > 0)
            && tagged.Last == entries.Count(static kv => kv.Value.Tag == KeptTag)
            && value.Last.Found == found
            && (!found || value.Last.Value == current)
            && filtered.Last.Found == expectedFiltered
            && (!expectedFiltered || filtered.Last.Value == current);
    }

    /// <summary>Asserts that no integer stream repeated a value.</summary>
    /// <param name="recorders">The recorders.</param>
    /// <exception cref="InvalidOperationException">Thrown when a stream repeated a value.</exception>
    private static void AssertNoRepeats(params LiveQueryRecorder<int>[] recorders)
    {
        foreach (var recorder in recorders)
        {
            if (recorder.HasConsecutiveDuplicates())
            {
                throw new InvalidOperationException($"A stream repeated a value: {string.Join(", ", recorder.Values)}");
            }
        }
    }

    /// <summary>Asserts that no stream repeated a value.</summary>
    /// <param name="count">The count recorder.</param>
    /// <param name="countWhere">The filtered count recorder.</param>
    /// <param name="any">The any recorder.</param>
    /// <param name="anyWhere">The filtered any recorder.</param>
    /// <param name="contains">The contains recorder.</param>
    /// <param name="windowCount">The recorder of the count of a filtered, ordered query.</param>
    /// <exception cref="InvalidOperationException">Thrown when a stream repeated a value.</exception>
    private static void AssertNoRepeats(
        LiveQueryRecorder<int> count,
        LiveQueryRecorder<int> countWhere,
        LiveQueryRecorder<bool> any,
        LiveQueryRecorder<bool> anyWhere,
        LiveQueryRecorder<bool> contains,
        LiveQueryRecorder<int> windowCount)
    {
        AssertNoRepeats(count, countWhere, windowCount);
        if (any.HasConsecutiveDuplicates() || anyWhere.HasConsecutiveDuplicates() || contains.HasConsecutiveDuplicates())
        {
            throw new InvalidOperationException("A boolean stream repeated a value.");
        }
    }

    /// <summary>Disposes the source after the query's disposal check and before the lookup takes a shard lock.</summary>
    /// <param name="DisposeSource">Disposes the dictionary being read.</param>
    private sealed record DisposingLookupKey(Action DisposeSource)
    {
        /// <inheritdoc/>
        public override int GetHashCode()
        {
            DisposeSource();
            return 0;
        }
    }
}
