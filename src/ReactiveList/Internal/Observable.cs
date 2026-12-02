// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif
/// <summary>Minimal observable factories used by ReactiveList internals.</summary>
internal static class Observable
{
    /// <summary>Creates an observable sequence using a deferred factory.</summary>
    /// <typeparam name="T">The observable element type.</typeparam>
    /// <param name="factory">The factory to create the deferred observable.</param>
    /// <returns>An observable sequence that defers invocation to subscription.</returns>
    internal static IObservable<T> Defer<T>(Func<IObservable<T>> factory)
    {
        ArgumentExceptionHelper.ThrowIfNull(factory);

        return Signal.Create<T>(observer =>
        {
            IObservable<T> source;
            try
            {
                source = factory();
            }
            catch (Exception ex)
            {
                observer.OnError(ex);
                return Scope.Empty;
            }

            return source.Subscribe(observer);
        });
    }

    /// <summary>Creates an observable sequence from an event pattern.</summary>
    /// <typeparam name="TEventHandler">The delegate type for the event handler.</typeparam>
    /// <typeparam name="TEventArgs">The event argument type.</typeparam>
    /// <param name="addHandler">Adds the event handler.</param>
    /// <param name="removeHandler">Removes the event handler.</param>
    /// <returns>An observable sequence of event pattern values.</returns>
    internal static IObservable<EventPattern<TEventArgs>> FromEventPattern<TEventHandler, TEventArgs>(
        Action<TEventHandler> addHandler,
        Action<TEventHandler> removeHandler)
        where TEventHandler : Delegate
        where TEventArgs : EventArgs
    {
        ArgumentExceptionHelper.ThrowIfNull(addHandler);
        ArgumentExceptionHelper.ThrowIfNull(removeHandler);

        return Signal.Create<EventPattern<TEventArgs>>(observer =>
        {
            TEventHandler handler;
            if (typeof(TEventHandler) == typeof(PropertyChangedEventHandler))
            {
                PropertyChangedEventHandler typed = (sender, args) =>
                    observer.OnNext(new(sender, (TEventArgs)(EventArgs)args));
                handler = (TEventHandler)(object)typed;
            }
            else if (typeof(TEventHandler) == typeof(EventHandler<TEventArgs>))
            {
                EventHandler<TEventArgs> typed = (sender, args) =>
                    observer.OnNext(new(sender, args));
                handler = (TEventHandler)(object)typed;
            }
            else
            {
                throw new NotSupportedException($"Event handler type '{typeof(TEventHandler)}' is not supported.");
            }

            addHandler(handler);
            return Scope.Create(
                (removeHandler, handler),
                static state => state.removeHandler(state.handler));
        });
    }
}
