// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that every change-set operator releases its source on dispose and passes completion and errors through.</summary>
public class ReactiveListOperatorLifecycleTests
{
    /// <summary>Subscribes to an operator's output, ignoring values.</summary>
    /// <param name="source">The operator input.</param>
    /// <param name="onError">Called with the error.</param>
    /// <param name="onCompleted">Called on completion.</param>
    /// <returns>The subscription.</returns>
    private delegate IDisposable OperatorSubscriber(IObservable<ChangeSet<int>> source, Action<Exception> onError, Action onCompleted);

    /// <summary>Gets the operators under test.</summary>
    private static (string Name, OperatorSubscriber Subscribe)[] Operators =>
    [
        ("WhereChanges", static (source, onError, onCompleted) => source.WhereChanges(static _ => true).Subscribe(static _ => { }, onError, onCompleted)),
        ("WhereReason", static (source, onError, onCompleted) => source.WhereReason(ChangeReason.Add).Subscribe(static _ => { }, onError, onCompleted)),
        ("SelectChanges", static (source, onError, onCompleted) => source.SelectChanges((Func<int, int>)Increment).Subscribe(static _ => { }, onError, onCompleted)),
        ("SelectChangesProjection", static (source, onError, onCompleted) => source.SelectChanges((Func<Change<int>, int>)CurrentOf).Subscribe(static _ => { }, onError, onCompleted)),
        ("OnAdd", static (source, onError, onCompleted) => source.OnAdd().Subscribe(static _ => { }, onError, onCompleted)),
        ("OnRemove", static (source, onError, onCompleted) => source.OnRemove().Subscribe(static _ => { }, onError, onCompleted)),
        ("OnUpdate", static (source, onError, onCompleted) => source.OnUpdate().Subscribe(static _ => { }, onError, onCompleted)),
        ("OnMove", static (source, onError, onCompleted) => source.OnMove().Subscribe(static _ => { }, onError, onCompleted)),
        ("GroupByChanges", static (source, onError, onCompleted) => source.GroupByChanges(static value => value).Subscribe(static _ => { }, onError, onCompleted)),
        ("GroupingByChanges", static (source, onError, onCompleted) => source.GroupingByChanges(static value => value).Subscribe(static _ => { }, onError, onCompleted)),
        ("SortBy", static (source, onError, onCompleted) => source.SortBy(static value => value).Subscribe(static _ => { }, onError, onCompleted)),
    ];

    /// <summary>Disposing the subscription releases the source subscription of every operator.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_ReleasesSource()
    {
        foreach (var (name, subscribe) in Operators)
        {
            using var source = new Signal<ChangeSet<int>>();
            var subscription = subscribe(source, static _ => { }, static () => { });
            await Assert.That(source.HasObservers).IsTrue().Because(name);

            subscription.Dispose();
            await Assert.That(source.HasObservers).IsFalse().Because(name);
        }
    }

    /// <summary>Source completion reaches the observer of every operator.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SourceCompletion_Completes()
    {
        foreach (var (name, subscribe) in Operators)
        {
            using var source = new Signal<ChangeSet<int>>();
            var completed = false;
            using var subscription = subscribe(source, static _ => { }, () => completed = true);

            source.OnCompleted();
            await Assert.That(completed).IsTrue().Because(name);
        }
    }

    /// <summary>A source error reaches the observer of every operator.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SourceError_IsForwarded()
    {
        var failure = new InvalidOperationException("source failed");
        foreach (var (name, subscribe) in Operators)
        {
            using var source = new Signal<ChangeSet<int>>();
            Exception? received = null;
            using var subscription = subscribe(source, error => received = error, static () => { });

            source.OnError(failure);
            await Assert.That(received).IsSameReferenceAs(failure).Because(name);
        }
    }

    /// <summary>Adds one to a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The incremented value.</returns>
    private static int Increment(int value) => value + 1;

    /// <summary>Gets the current item of a change.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The current item.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CurrentOf(Change<int> change) => change.Current;
}
