using System;
using System.Collections.Generic;

namespace Vaultbreakers.Core.Events
{
    /// <summary>Marker for simulation events. Events are structs so publishing never allocates.</summary>
    public interface IGameEvent { }

    /// <summary>
    /// Synchronous, typed event bus owned by a match (not a static singleton) so that tests,
    /// AI look-ahead simulations and multiple matches never leak listeners into each other.
    /// The simulation publishes; the presentation layer (views, audio, VFX) subscribes.
    /// </summary>
    public sealed class EventBus
    {
        private readonly Dictionary<Type, Delegate> _handlers = new Dictionary<Type, Delegate>();

        public void Subscribe<T>(Action<T> handler) where T : struct, IGameEvent
        {
            if (_handlers.TryGetValue(typeof(T), out Delegate existing))
                _handlers[typeof(T)] = Delegate.Combine(existing, handler);
            else
                _handlers[typeof(T)] = handler;
        }

        public void Unsubscribe<T>(Action<T> handler) where T : struct, IGameEvent
        {
            if (!_handlers.TryGetValue(typeof(T), out Delegate existing)) return;
            Delegate remaining = Delegate.Remove(existing, handler);
            if (remaining == null) _handlers.Remove(typeof(T));
            else _handlers[typeof(T)] = remaining;
        }

        public void Publish<T>(T evt) where T : struct, IGameEvent
        {
            if (_handlers.TryGetValue(typeof(T), out Delegate d))
                ((Action<T>)d).Invoke(evt);
        }

        public void Clear() => _handlers.Clear();
    }
}
