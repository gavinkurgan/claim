using System;
using System.Collections.Generic;

namespace Vaultbreakers.Core.Combat
{
    public enum StatusType : byte
    {
        Poison,   // 1 dmg/stack at turn start, stacks (max 5), duration refresh
        Burn,     // 2 dmg at turn start, -1 Guard pips; refresh
        Bleed,    // 1 dmg per tile moved; stacks
        Stun,     // lose next turn's AP (cannot react); does not stack; grants Stun immunity 1 round after
        Root,     // cannot move; can act
        Slow,     // movement pips -2 (min 1)
        Blind,    // Strike pips -2 (min 1)
        Marked,   // incoming Strikes +1; revealed through fog
        Shield,   // absorbs N damage; stacks additively
        Haste,    // +1 AP
        Regen,    // heal 2 at turn start
        Greed,    // risk/reward: +1 loot roll per chest, +1 damage taken per hit
        Focus,    // Duelist Feint: Counter cards +2 pips until your next turn
        Daze      // −1 AP on your next turn (monsters: can't move). Shield Bash's effect — replaces Stun in PvP (docs/12)
    }

    public enum StackRule : byte { Refresh, Stack, Ignore }

    [Serializable]
    public struct StatusInstance
    {
        public StatusType Type;
        public int Stacks;
        public int RemainingTurns; // -1 = until removed
    }

    public readonly struct StatusTickResult
    {
        public readonly int Damage;
        public readonly int Healing;
        public StatusTickResult(int damage, int healing) { Damage = damage; Healing = healing; }
    }

    /// <summary>Per-unit status container. Rules are a static table so balance tweaks are one-line edits.</summary>
    public sealed class StatusContainer
    {
        private static readonly StackRule[] Rules =
        {
            StackRule.Stack,   // Poison
            StackRule.Refresh, // Burn
            StackRule.Stack,   // Bleed
            StackRule.Ignore,  // Stun
            StackRule.Refresh, // Root
            StackRule.Refresh, // Slow
            StackRule.Refresh, // Blind
            StackRule.Refresh, // Marked
            StackRule.Stack,   // Shield
            StackRule.Refresh, // Haste
            StackRule.Refresh, // Regen
            StackRule.Refresh, // Greed
            StackRule.Refresh, // Focus
            StackRule.Refresh  // Daze
        };

        private const int MaxStacks = 5;
        private readonly List<StatusInstance> _list = new List<StatusInstance>(6);
        private int _stunImmunityTurns;

        public IReadOnlyList<StatusInstance> All => _list;

        public bool Apply(StatusType type, int stacks, int turns)
        {
            if (type == StatusType.Stun && _stunImmunityTurns > 0) return false;
            int i = IndexOf(type);
            if (i < 0)
            {
                _list.Add(new StatusInstance { Type = type, Stacks = Math.Min(stacks, type == StatusType.Shield ? 99 : MaxStacks), RemainingTurns = turns });
                return true;
            }
            StatusInstance s = _list[i];
            switch (Rules[(int)type])
            {
                case StackRule.Ignore: return false;
                case StackRule.Refresh:
                    s.RemainingTurns = Math.Max(s.RemainingTurns, turns);
                    s.Stacks = Math.Max(s.Stacks, stacks);
                    break;
                case StackRule.Stack:
                    s.Stacks = type == StatusType.Shield ? s.Stacks + stacks : Math.Min(MaxStacks, s.Stacks + stacks);
                    s.RemainingTurns = Math.Max(s.RemainingTurns, turns);
                    break;
            }
            _list[i] = s;
            return true;
        }

        public bool Has(StatusType type) => IndexOf(type) >= 0;

        public void CopyFrom(StatusContainer other)
        {
            _list.Clear();
            _list.AddRange(other._list);
            _stunImmunityTurns = other._stunImmunityTurns;
        }
        public int StacksOf(StatusType type) { int i = IndexOf(type); return i < 0 ? 0 : _list[i].Stacks; }
        public void Remove(StatusType type) { int i = IndexOf(type); if (i >= 0) _list.RemoveAt(i); }

        /// <summary>Cleanse removes harmful effects only.</summary>
        public void Cleanse()
        {
            for (int i = _list.Count - 1; i >= 0; i--)
                if (IsHarmful(_list[i].Type)) _list.RemoveAt(i);
        }

        public static bool IsHarmful(StatusType t) =>
            t != StatusType.Shield && t != StatusType.Haste && t != StatusType.Regen && t != StatusType.Greed && t != StatusType.Focus;

        /// <summary>Called at the start of the owner's turn. Applies DoT/HoT and decrements durations.</summary>
        public StatusTickResult TickTurnStart()
        {
            int dmg = 0, heal = 0;
            if (_stunImmunityTurns > 0) _stunImmunityTurns--;
            for (int i = _list.Count - 1; i >= 0; i--)
            {
                StatusInstance s = _list[i];
                if (s.Type == StatusType.Poison) dmg += s.Stacks;
                else if (s.Type == StatusType.Burn) dmg += 2;
                else if (s.Type == StatusType.Regen) heal += 2;

                // Duration = how many of the owner's turn starts the status survives INTO.
                //   0 → "until your next turn" (Brace, Rally, Feint): removed at that turn start.
                //   1 → affects exactly one of your turns (Stun 1 = lose one turn, Root 1 = one rooted turn).
                //  -1 → permanent until removed.
                // (Fixed: previously 1-turn debuffs expired at the very turn start they were meant to affect.)
                if (s.RemainingTurns == 0)
                {
                    if (s.Type == StatusType.Stun) _stunImmunityTurns = 2;
                    _list.RemoveAt(i);
                    continue;
                }
                if (s.RemainingTurns > 0) s.RemainingTurns--;
                _list[i] = s;
            }
            return new StatusTickResult(dmg, heal);
        }

        /// <summary>Shield absorbs first. Returns damage that gets through to HP.</summary>
        public int AbsorbWithShield(int damage)
        {
            int i = IndexOf(StatusType.Shield);
            if (i < 0 || damage <= 0) return damage;
            StatusInstance s = _list[i];
            int absorbed = Math.Min(s.Stacks, damage);
            s.Stacks -= absorbed;
            if (s.Stacks <= 0) _list.RemoveAt(i); else _list[i] = s;
            return damage - absorbed;
        }

        private int IndexOf(StatusType type)
        {
            for (int i = 0; i < _list.Count; i++) if (_list[i].Type == type) return i;
            return -1;
        }
    }
}
