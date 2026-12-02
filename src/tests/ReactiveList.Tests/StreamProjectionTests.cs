// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies the start, failure, disposal and repair paths of <see cref="StreamProjection{TSource, T}"/>.</summary>
public sealed class StreamProjectionTests
{
    /// <summary>The name of a property that is neither of the two the projection caches.</summary>
    private const string CustomProperty = "Custom";

    /// <summary>The name of the property the projection caches for counts.</summary>
    private const string CountProperty = "Count";

    /// <summary>The text the string source starts with.</summary>
    private const string FirstText = "first";

    /// <summary>A replacement text that names no previous value.</summary>
    private const string SecondText = "second";

    /// <summary>An item that is never in the source.</summary>
    private const int AbsentItem = 99;

    /// <summary>The limit above which the largest values are filtered out.</summary>
    private const int FilterLimit = 50;

    /// <summary>The items the source starts with.</summary>
    private static readonly int[] _initialItems = [1, 2, 3];

    /// <summary>Verifies a custom property name is the one that is published.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Drain_CustomChangedProperty_PublishesThatName()
    {
        using var source = CreateSource();
        using var projection = Create(source, static _ => true, CustomProperty);
        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);
        string? published = null;
        using var subscription = projection.PropertyChanges.Subscribe(args => published = args.PropertyName);

        source.Notifications.Emit(new(CacheAction.Added, AbsentItem));

        await Assert.That(published).IsEqualTo(CustomProperty);
    }

    /// <summary>Verifies a failure without a handler is rethrown and a failure with a handler reaches it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_WithAndWithoutHandler_RethrowsOrForwards()
    {
        using var source = CreateSource();
        using var projection = Create(source, static _ => true, CountProperty);
        await Assert.That(() => projection.OnError(new InvalidOperationException())).Throws<InvalidOperationException>();

        Exception? received = null;
        var completed = 0;
        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate, onError: error => received = error, onCompleted: () => completed++);

        projection.OnError(new ArgumentException());
        projection.OnCompleted();

        await Assert.That(received).IsTypeOf<ArgumentException>();
        await Assert.That(completed).IsEqualTo(1);
    }

    /// <summary>Verifies a projection disposed before it started releases the subscription and exposes a disposed property stream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StartFromSource_AfterDispose_ReleasesTheSubscription()
    {
        using var source = CreateSource();
        var projection = Create(source, static _ => true, CountProperty);
        projection.Dispose();

        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);

        await Assert.That(source.Notifications.HasObserver).IsFalse();
        await Assert.That(projection.Target.Count).IsEqualTo(0);
        await Assert.That(() => projection.PropertyChanges.Subscribe(static _ => { })).Throws<ObjectDisposedException>();
    }

    /// <summary>Verifies a rebuild with rules that have no snapshot leaves the projection alone.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Refresh_RulesWithoutSnapshot_LeavesTheProjectionAlone()
    {
        using var projection = new StreamProjection<int, int>(null, static item => item, new(static _ => true, null, null), CountProperty);

        projection.Refresh();

        await Assert.That(projection.ResyncCount).IsEqualTo(0);
    }

    /// <summary>Verifies an update that does not name the replaced item forces a rebuild from the source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_UpdateWithoutPrevious_RebuildsFromTheSource()
    {
        // Only a reference item can lack a previous value.
        using var source = new ScriptedViewSource<string>();
        source.Add(FirstText);
        using var projection = new StreamProjection<string, string>(source, static item => item, ViewSourceRules.Create(source, static _ => true), CountProperty);
        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);
        var copiesBefore = projection.ResyncCount;

        projection.OnNext(new CacheNotify<string>(CacheAction.Updated, SecondText));

        await Assert.That(projection.ResyncCount).IsGreaterThan(copiesBefore);
        await Assert.That(projection.Target).IsEquivalentTo([FirstText], CollectionOrdering.Matching);
    }

    /// <summary>Verifies a notification that the last copy of the source already includes is dropped instead of applied twice.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StartFromSource_NotificationCoveredByTheCopy_IsNotAppliedTwice()
    {
        using var source = CreateSource();
        using var projection = Create(source, static _ => true, CountProperty);

        // The change lands while the first copy is being read, so the copy already includes it.
        source.OnCopy = () =>
        {
            source.Add(AbsentItem);
            source.Notifications.Emit(new(CacheAction.Added, AbsentItem));
        };

        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);

        await Assert.That(projection.Target).IsEquivalentTo([.. _initialItems, AbsentItem], CollectionOrdering.Matching);
    }

    /// <summary>Verifies a large batch removal of an item the projection lacks leaves the projection matching the source, whether or not the item belongs in it.</summary>
    /// <param name="filterLimit">The exclusive upper bound the rules accept.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(int.MaxValue)]
    [Arguments(FilterLimit)]
    public async Task OnNext_BatchRemovalOfMissingItem_KeepsTheProjectionInStep(int filterLimit)
    {
        using var source = CreateSource();
        using var projection = Create(source, item => item < filterLimit, CountProperty);
        projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate);
        projection.Target.ResetLimit = 0;
        int[] removed = [AbsentItem];

        projection.OnNext(new CacheNotify<int>(CacheAction.BatchRemoved, default, new PooledBatch<int>(removed, removed.Length, ReturnToPool: false)));

        await Assert.That(projection.Target).IsEquivalentTo(_initialItems, CollectionOrdering.Matching);
    }

    /// <summary>Creates a source that holds the initial items.</summary>
    /// <returns>The source.</returns>
    private static ScriptedViewSource<int> CreateSource()
    {
        var source = new ScriptedViewSource<int>();
        foreach (var item in _initialItems)
        {
            source.Add(item);
        }

        return source;
    }

    /// <summary>Creates a projection of every source item that the filter accepts.</summary>
    /// <param name="source">The source.</param>
    /// <param name="filter">The membership predicate.</param>
    /// <param name="changedProperty">The property the projection publishes.</param>
    /// <returns>The projection.</returns>
    private static StreamProjection<int, int> Create(ScriptedViewSource<int> source, Func<int, bool> filter, string changedProperty) =>
        new(source, static item => item, ViewSourceRules.Create(source, filter), changedProperty);
}
