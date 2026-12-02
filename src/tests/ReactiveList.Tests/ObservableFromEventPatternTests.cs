// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
using InternalObservable = ReactiveList.Reactive.Internal.Observable;
#else
using InternalObservable = ReactiveList.Internal.Observable;
#endif

namespace ReactiveList.Tests;

/// <summary>Checks that the internal <c>FromEventPattern</c> adapts a property-changed event.</summary>
public class ObservableFromEventPatternTests
{
    /// <summary>A property-changed event is delivered with its sender and arguments, and unsubscribing detaches the handler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromEventPattern_PropertyChanged_DeliversEventsUntilDisposed()
    {
        PropertySource source = new();
        List<string> names = [];
        var subscription = InternalObservable
            .FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                handler => source.PropertyChanged += handler,
                handler => source.PropertyChanged -= handler)
            .Subscribe(pattern => names.Add(pattern.EventArgs.PropertyName!));

        source.Raise("First");
        subscription.Dispose();
        source.Raise("Second");

        await Assert.That(names).IsEquivalentTo(["First"], CollectionOrdering.Matching);
    }

    /// <summary>A source that raises property-changed events.</summary>
    private sealed class PropertySource : INotifyPropertyChanged
    {
        /// <inheritdoc/>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Raises the event.</summary>
        /// <param name="name">The property name.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Raise(string name) => PropertyChanged?.Invoke(this, new(name));
    }
}
