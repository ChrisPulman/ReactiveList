// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies the batch reset limit and change event accessors every view type exposes.</summary>
public sealed class ViewFacadeAccessorTests
{
    /// <summary>The name of the secondary index the indexed views read.</summary>
    private const string IndexName = "parity";

    /// <summary>A limit assigned and read back.</summary>
    private const int AssignedLimit = 5;

    /// <summary>The divisor of the secondary index.</summary>
    private const int IndexKeyCount = 2;

    /// <summary>Which view type is built.</summary>
    public enum FacadeKind
    {
        /// <summary>A view with a fixed filter.</summary>
        Filtered = 0,

        /// <summary>A view with a sort order.</summary>
        Sorted = 1,

        /// <summary>A grouped view.</summary>
        Grouped = 2,

        /// <summary>A view over a list with a changing filter.</summary>
        Dynamic = 3,

        /// <summary>A view whose filter predicate changes.</summary>
        DynamicFiltered = 4,

        /// <summary>A view of one secondary index key of a dictionary.</summary>
        SecondaryIndex = 5,

        /// <summary>A view of changing secondary index keys of a list.</summary>
        DynamicSecondaryIndex = 6,

        /// <summary>A view of changing secondary index keys of a dictionary.</summary>
        DynamicSecondaryIndexDictionary = 7,

        /// <summary>A view over a source.</summary>
        SourceView = 8,
    }

    /// <summary>Verifies the limit defaults to unlimited, accepts a value and rejects a negative one.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FacadeKind.Filtered)]
    [Arguments(FacadeKind.Sorted)]
    [Arguments(FacadeKind.Grouped)]
    [Arguments(FacadeKind.Dynamic)]
    [Arguments(FacadeKind.DynamicFiltered)]
    [Arguments(FacadeKind.SecondaryIndex)]
    [Arguments(FacadeKind.DynamicSecondaryIndex)]
    [Arguments(FacadeKind.DynamicSecondaryIndexDictionary)]
    [Arguments(FacadeKind.SourceView)]
    public async Task BatchResetLimit_GetAndSet_RoundTripsAndRejectsNegative(FacadeKind kind)
    {
        using var facade = Create(kind);

        await Assert.That(facade.GetLimit()).IsEqualTo(int.MaxValue);
        facade.SetLimit(AssignedLimit);
        await Assert.That(facade.GetLimit()).IsEqualTo(AssignedLimit);
        await Assert.That(() => facade.SetLimit(-1)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies handlers can be added to and removed from both change events.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FacadeKind.Filtered)]
    [Arguments(FacadeKind.Sorted)]
    [Arguments(FacadeKind.Grouped)]
    [Arguments(FacadeKind.Dynamic)]
    [Arguments(FacadeKind.DynamicFiltered)]
    [Arguments(FacadeKind.SecondaryIndex)]
    [Arguments(FacadeKind.DynamicSecondaryIndex)]
    [Arguments(FacadeKind.DynamicSecondaryIndexDictionary)]
    [Arguments(FacadeKind.SourceView)]
    public async Task ChangeEvents_AddAndRemoveHandlers_DoNotThrow(FacadeKind kind)
    {
        using var facade = Create(kind);
        NotifyCollectionChangedEventHandler collectionHandler = static (_, _) => { };
        PropertyChangedEventHandler propertyHandler = static (_, _) => { };

        if (facade.Changes is { } changes)
        {
            changes.CollectionChanged += collectionHandler;
            changes.CollectionChanged -= collectionHandler;
        }

        facade.Properties.PropertyChanged += propertyHandler;
        facade.Properties.PropertyChanged -= propertyHandler;

        await Assert.That(facade.GetLimit()).IsEqualTo(int.MaxValue);
    }

    /// <summary>Builds a view of a kind over an empty source.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>The accessors of the view.</returns>
    private static FacadeAccessors Create(FacadeKind kind)
    {
        if (kind is FacadeKind.SecondaryIndex or FacadeKind.DynamicSecondaryIndex or FacadeKind.DynamicSecondaryIndexDictionary)
        {
            return CreateIndexed(kind);
        }

        switch (kind)
        {
            case FacadeKind.Filtered:
            {
                var list = new ReactiveList<int>();
                var view = new FilteredReactiveView<int>(list, static _ => true, Sequencer.Immediate, TimeSpan.Zero);
                return new(new DisposeGroup(view, list), view, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }

            case FacadeKind.Sorted:
            {
                var list = new ReactiveList<int>();
                var view = new SortedReactiveView<int>(list, Comparer<int>.Default, Sequencer.Immediate, TimeSpan.Zero);
                return new(new DisposeGroup(view, list), view, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }

            case FacadeKind.Grouped:
            {
                var list = new ReactiveList<int>();
                var view = new GroupedReactiveView<int, int>(list, static value => value % IndexKeyCount, Sequencer.Immediate, TimeSpan.Zero);
                return new(new DisposeGroup(view, list), view, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }

            case FacadeKind.Dynamic:
            {
                var list = new ReactiveList<int>();
                var filters = new BehaviorSignal<Func<int, bool>>(static _ => true);
                var view = new DynamicReactiveView<int>(list, filters, TimeSpan.Zero, Sequencer.Immediate);
                return new(new DisposeGroup(view, list), null, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }

            case FacadeKind.DynamicFiltered:
            {
                var list = new ReactiveList<int>();
                var filters = new BehaviorSignal<Func<int, bool>>(static _ => true);
                var view = new DynamicFilteredReactiveView<int>(list, filters, Sequencer.Immediate, TimeSpan.Zero);
                return new(new DisposeGroup(view, list), view, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }

            default:
            {
                var list = new ReactiveList<int>();
                var view = new ReactiveView<int>(list, static _ => true, TimeSpan.Zero, Sequencer.Immediate);
                return new(new DisposeGroup(view, list), null, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }
        }
    }

    /// <summary>Builds a view of a kind over an empty secondary index source.</summary>
    /// <param name="kind">The view kind.</param>
    /// <returns>The accessors of the view.</returns>
    private static FacadeAccessors CreateIndexed(FacadeKind kind)
    {
        switch (kind)
        {
            case FacadeKind.SecondaryIndex:
            {
                var dictionary = new QuaternaryDictionary<int, int>();
                dictionary.AddValueIndex(IndexName, static value => value % IndexKeyCount);
                var view = SecondaryIndexReactiveView<int, int>.Create(dictionary, IndexName, 0, Sequencer.Immediate, TimeSpan.Zero);
                return new(new DisposeGroup(view, dictionary), view, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }

            case FacadeKind.DynamicSecondaryIndex:
            {
                var list = new QuaternaryList<int>();
                list.AddIndex(IndexName, static value => value % IndexKeyCount);
                var keys = new BehaviorSignal<int[]>([0]);
                var view = new DynamicSecondaryIndexReactiveView<int, int>(list, IndexName, keys, Sequencer.Immediate, TimeSpan.Zero);
                return new(new DisposeGroup(view, list), view, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }

            default:
            {
                var dictionary = new QuaternaryDictionary<int, int>();
                dictionary.AddValueIndex(IndexName, static value => value % IndexKeyCount);
                var keys = new BehaviorSignal<int[]>([0]);
                var view = DynamicSecondaryIndexDictionaryReactiveView<int, int>.Create(dictionary, IndexName, keys, Sequencer.Immediate, TimeSpan.Zero);
                return new(new DisposeGroup(view, dictionary), view, view, () => view.BatchResetLimit, limit => view.BatchResetLimit = limit);
            }
        }
    }

    /// <summary>Gives a test the pieces of a view it exercises.</summary>
    /// <param name="Owner">Disposes the view and its source.</param>
    /// <param name="Changes">The collection change event of the view, or <see langword="null"/> when the view has none.</param>
    /// <param name="Properties">The property change event of the view.</param>
    /// <param name="GetLimit">Reads the batch reset limit.</param>
    /// <param name="SetLimit">Assigns the batch reset limit.</param>
    private sealed record FacadeAccessors(
        IDisposable Owner,
        INotifyCollectionChanged? Changes,
        INotifyPropertyChanged Properties,
        Func<int> GetLimit,
        Action<int> SetLimit) : IDisposable
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Owner.Dispose();
    }

    /// <summary>Disposes a view and then its source.</summary>
    /// <param name="View">The view.</param>
    /// <param name="Source">The source.</param>
    private sealed record DisposeGroup(IDisposable View, IDisposable Source) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose()
        {
            View.Dispose();
            Source.Dispose();
        }
    }
}
