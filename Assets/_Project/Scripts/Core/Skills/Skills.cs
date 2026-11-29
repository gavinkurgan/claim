using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;

namespace Vaultbreakers.Core.Skills
{
    public enum SkillTarget : byte
    {
        Self,
        AdjacentHostile,        // any hostile unit at distance 1
        AdjacentHostileHunter,  // PvP-only skills (Pickpocket)
        Tile                    // a destination tile within Range
    }

    /// <summary>Immutable runtime skill (built from a SkillDefinition ScriptableObject in the game; from SkillLibrary in tests).</summary>
    public sealed class SkillDef
    {
        public readonly string Id;
        public readonly int ApCost;
        public readonly int CooldownRounds;
        public readonly SkillTarget Target;
        public readonly int Range;
        public readonly int Magnitude;

        public SkillDef(string id, int apCost, int cooldownRounds, SkillTarget target, int range = 1, int magnitude = 0)
        {
            Id = id; ApCost = apCost; CooldownRounds = cooldownRounds; Target = target; Range = range; Magnitude = magnitude;
        }
    }

    /// <summary>Per-unit cooldowns in rounds; ticked at the owner's turn start. Allocation-free after warm-up.</summary>
    public sealed class CooldownTracker
    {
        private readonly Dictionary<string, int> _remaining = new Dictionary<string, int>(4);
        private readonly List<string> _keys = new List<string>(4);

        public bool IsReady(string skillId) => !_remaining.TryGetValue(skillId, out int r) || r <= 0;
        public int Remaining(string skillId) => _remaining.TryGetValue(skillId, out int r) ? r : 0;
        public void Trigger(string skillId, int rounds) => _remaining[skillId] = rounds;

        public void Tick()
        {
            _keys.Clear();
            _keys.AddRange(_remaining.Keys); // can't mutate a Dictionary while enumerating it
            for (int i = 0; i < _keys.Count; i++) _remaining[_keys[i]] = Math.Max(0, _remaining[_keys[i]] - 1);
        }
    }

    /// <summary>Use a class skill. TargetId for unit-targeted skills, Tile for tile-targeted ones.</summary>
    [Serializable]
    public sealed class UseSkillCommand : GameCommand
    {
        public string SkillId;
        public int TargetId = -1;
        public GridPos Tile;

        public UseSkillCommand(int actorId, string skillId, int targetId = -1, GridPos tile = default)
        { ActorId = actorId; SkillId = skillId; TargetId = targetId; Tile = tile; }

        internal override CommandResult Apply(MatchController match) => match.HandleSkill(this);
    }

    /// <summary>Launch skill numbers. In the game these come from SkillDefinition assets; tests/sims use this library.</summary>
    public static class SkillLibrary
    {
        public const string ShieldBash = "shield_bash";
        public const string Rally = "rally";
        public const string Pickpocket = "pickpocket";
        public const string SmokeBomb = "smoke_bomb";

        public static readonly SkillDef ShieldBashDef = new SkillDef(ShieldBash, 1, 4, SkillTarget.AdjacentHostile, 1, magnitude: 2);
        public static readonly SkillDef RallyDef = new SkillDef(Rally, 1, 4, SkillTarget.Self, 2, magnitude: 2);
        public static readonly SkillDef PickpocketDef = new SkillDef(Pickpocket, 1, 4, SkillTarget.AdjacentHostileHunter, 1);
        public static readonly SkillDef SmokeBombDef = new SkillDef(SmokeBomb, 1, 5, SkillTarget.Tile, 4);
    }

    public delegate CommandResult SkillEffect(MatchController m, Unit user, SkillDef skill, UseSkillCommand cmd);

    /// <summary>
    /// Skill id → pure effect function. Effects are logic (code, testable); numbers and ids are data.
    /// Validation of AP/cooldown/turn happens in MatchController before an effect runs; effects validate targets.
    /// Adding a skill = one entry here + one SkillDefinition asset.
    /// </summary>
    public static class SkillEffects
    {
        private static readonly Dictionary<string, SkillEffect> Registry = new Dictionary<string, SkillEffect>
        {
            [SkillLibrary.ShieldBash] = ShieldBashFn,
            [SkillLibrary.Rally] = RallyFn,
            [SkillLibrary.Pickpocket] = PickpocketFn,
            [SkillLibrary.SmokeBomb] = SmokeBombFn,
        };

        public static bool TryGet(string id, out SkillEffect effect) => Registry.TryGetValue(id, out effect);
        public static void Register(string id, SkillEffect effect) => Registry[id] = effect;

        /// <summary>Unblockable bash: (magnitude + ATK − DEF, min 1) damage + Stun 1 (stun immunity still applies).</summary>
        private static CommandResult ShieldBashFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            Unit t = m.State.Find(c.TargetId);
            if (t == null || !t.IsActive || t.Position.Manhattan(u.Position) != 1 || !m.State.AreHostile(u, t))
                return CommandResult.Fail("needs an adjacent hostile");
            t.Statuses.Apply(StatusType.Stun, 1, 1);
            m.DealDamage(t, Math.Max(1, s.Magnitude + u.Stats.Attack - t.Stats.Defense), u.Id);
            return CommandResult.Success;
        }

        /// <summary>Shield (magnitude) on self and allies within range, until their next turn.</summary>
        private static CommandResult RallyFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            foreach (Unit o in m.State.Units)
            {
                if (!o.IsActive || o.Position.Manhattan(u.Position) > s.Range) continue;
                if (o != u && (o.TeamId != u.TeamId)) continue;
                o.Statuses.Apply(StatusType.Shield, s.Magnitude, 1);
            }
            return CommandResult.Success;
        }

        /// <summary>Steal one random carried item from an adjacent rival hunter (Rivalry only). Relics included.</summary>
        private static CommandResult PickpocketFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            if (!m.State.Rules.AllowSteal) return CommandResult.Fail("stealing is off in this mode");
            Unit t = m.State.Find(c.TargetId);
            if (t == null || !t.IsActive || !t.IsHunter || t.Position.Manhattan(u.Position) != 1 || !m.State.AreHostile(u, t))
                return CommandResult.Fail("needs an adjacent rival hunter");
            if (u.Carried.Count >= u.Stats.Carry) return CommandResult.Fail("bag full");
            bool relicsOk = m.State.Rules.StealRelics;
            int eligible = 0;
            for (int i = 0; i < t.Carried.Count; i++) if (relicsOk || !t.Carried[i].IsRelic) eligible++;
            if (eligible == 0) return CommandResult.Fail("nothing they carry can be stolen");
            int pick = m.State.Rng.Range(0, eligible), idx = -1;
            for (int i = 0; i < t.Carried.Count && idx < 0; i++)
                if ((relicsOk || !t.Carried[i].IsRelic) && pick-- == 0) idx = i;
            LootItem item = t.Carried[idx];
            t.Carried.RemoveAt(idx);
            u.Carried.Add(item);
            m.Bus.Publish(new LootStolen { ThiefId = u.Id, VictimId = t.Id, ItemId = item.ItemId, IsRelic = item.IsRelic });
            return CommandResult.Success;
        }

        /// <summary>Vanish to a tile within range (terrain costs apply, ignores zone of control); Blind adjacent hostiles left behind.</summary>
        private static CommandResult SmokeBombFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            if (u.Statuses.Has(StatusType.Root)) return CommandResult.Fail("rooted");
            if (!m.IsReachableWithin(u, c.Tile, s.Range)) return CommandResult.Fail("destination unreachable");
            GridPos from = u.Position;
            foreach (Unit o in m.State.Units)
                if (o.IsActive && o.Position.Manhattan(from) == 1 && m.State.AreHostile(u, o))
                    o.Statuses.Apply(StatusType.Blind, 1, 1);
            u.Position = c.Tile;
            m.Bus.Publish(new UnitMoved { UnitId = u.Id, From = from, To = c.Tile, Cost = from.Manhattan(c.Tile) });
            return CommandResult.Success;
        }
    }
}
