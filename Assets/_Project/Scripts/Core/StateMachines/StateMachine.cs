using System;
using System.Collections.Generic;

namespace Vaultbreakers.Core.StateMachines
{
    public interface IState
    {
        void Enter();
        void Exit();
        void Tick(float deltaTime);
    }

    /// <summary>Convenience base so states only override what they need.</summary>
    public abstract class StateBase : IState
    {
        public virtual void Enter() { }
        public virtual void Exit() { }
        public virtual void Tick(float deltaTime) { }
    }

    /// <summary>
    /// Small keyed state machine. Used for game flow (Boot → Menu → ModeSelect → Run → Results)
    /// and nested inside states where needed (a hierarchical FSM by composition, not inheritance).
    /// Deliberately not using the Animator as a logic FSM: it is not testable, not deterministic
    /// and couples gameplay to presentation.
    /// </summary>
    public sealed class StateMachine<TKey>
    {
        private readonly Dictionary<TKey, IState> _states = new Dictionary<TKey, IState>();
        private bool _transitioning;

        public TKey CurrentKey { get; private set; }
        public IState Current { get; private set; }
        public event Action<TKey, TKey> Changed;

        public StateMachine<TKey> Add(TKey key, IState state)
        {
            _states.Add(key, state);
            return this;
        }

        public void ChangeState(TKey key)
        {
            if (_transitioning)
                throw new InvalidOperationException("ChangeState called re-entrantly from Enter/Exit; queue the transition instead.");
            if (!_states.TryGetValue(key, out IState next))
                throw new KeyNotFoundException($"State '{key}' is not registered.");

            _transitioning = true;
            try
            {
                TKey previous = CurrentKey;
                Current?.Exit();
                Current = next;
                CurrentKey = key;
                Current.Enter();
                Changed?.Invoke(previous, key);
            }
            finally
            {
                _transitioning = false;
            }
        }

        public void Tick(float deltaTime) => Current?.Tick(deltaTime);
    }
}
