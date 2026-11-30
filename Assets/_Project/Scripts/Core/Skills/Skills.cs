using System;
using System.Collections.Generic;
using System.Linq;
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

        public void CopyFrom(CooldownTracker other)
        {
            _remaining.Clear();
            foreach (var kv in other._remaining) _remaining[kv.Key] = kv.Value;
        }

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

        // Duelist
        public const string Lunge = "lunge";
        public const string Feint = "feint";
        public static readonly SkillDef LungeDef = new SkillDef(Lunge, 1, 2, SkillTarget.AdjacentHostile, 3, magnitude: 2);
        public static readonly SkillDef FeintDef = new SkillDef(Feint, 0, 3, SkillTarget.Self);
        // Ranger
        public const string SnareShot = "snare_shot";
        public const string HawkEye = "hawk_eye";
        public static readonly SkillDef SnareShotDef = new SkillDef(SnareShot, 1, 3, SkillTarget.AdjacentHostile, 3, magnitude: 1);
        public static readonly SkillDef HawkEyeDef = new SkillDef(HawkEye, 1, 4, SkillTarget.AdjacentHostile, 6);
        // Arcanist
        public const string EmberBurst = "ember_burst";
        public const string Blink = "blink";
        public static readonly SkillDef EmberBurstDef = new SkillDef(EmberBurst, 1, 3, SkillTarget.Tile, 3, magnitude: 1);
        public static readonly SkillDef BlinkDef = new SkillDef(Blink, 1, 4, SkillTarget.Tile, 4);
        // Mender
        public const string MendSkill = "mend_skill";
        public const string Ward = "ward";
        public static readonly SkillDef MendDef = new SkillDef(MendSkill, 1, 2, SkillTarget.Self, 2, magnitude: 6);
        public static readonly SkillDef WardDef = new SkillDef(Ward, 1, 3, SkillTarget.Self, 2, magnitude: 3);

        // Familiar actives (0 AP; granted by the equipped familiar)
        public const string CinderPuff = "fam_cinder_puff";
        public const string Harden = "fam_harden";
        public const string Seek = "fam_seek";
        public const string MireGrasp = "fam_mire_grasp";
        public static readonly SkillDef CinderPuffDef = new SkillDef(CinderPuff, 0, 3, SkillTarget.Self, 1);
        public static readonly SkillDef HardenDef = new SkillDef(Harden, 0, 4, SkillTarget.Self, 0, magnitude: 3);
        public static readonly SkillDef SeekDef = new SkillDef(Seek, 0, 4, SkillTarget.Self, 5);
        public static readonly SkillDef MireGraspDef = new SkillDef(MireGrasp, 0, 5, SkillTarget.AdjacentHostile, 1);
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
            [SkillLibrary.Lunge] = LungeFn,
            [SkillLibrary.Feint] = (m, u, s, c) => { u.Statuses.Apply(StatusType.Focus, 1, 0); return CommandResult.Success; },
            [SkillLibrary.SnareShot] = SnareShotFn,
            [SkillLibrary.HawkEye] = HawkEyeFn,
            [SkillLibrary.EmberBurst] = EmberBurstFn,
            [SkillLibrary.Blink] = BlinkFn,
            [SkillLibrary.MendSkill] = MendFn,
            [SkillLibrary.Ward] = WardFn,
            [SkillLibrary.CinderPuff] = CinderPuffFn,
            [SkillLibrary.Harden] = (m, u, s, c) => { u.Statuses.Apply(StatusType.Shield, s.Magnitude, 0); return CommandResult.Success; },
            [SkillLibrary.Seek] = (m, u, s, c) => { m.RevealCaches(u.Position, s.Range, u.Id); u.Deck?.Draw(1); return CommandResult.Success; }, // +draw: buffed (docs/12)
            [SkillLibrary.MireGrasp] = MireGraspFn,
        };

        private static Unit HostileWithin(MatchController m, Unit u, int targetId, int range)
        {
            Unit t = m.State.Find(targetId);
            return t != null && t.IsActive && m.State.AreHostile(u, t) && t.Position.Manhattan(u.Position) <= range ? t : null;
        }

        /// <summary>Duelist: close up to 2 tiles to a hostile within 3 and hit it for (magnitude + ATK − DEF), unblockable.</summary>
        private static CommandResult LungeFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            Unit t = HostileWithin(m, u, c.TargetId, s.Range);
            if (t == null) return CommandResult.Fail("needs a hostile within 3");
            if (u.Position.Manhattan(t.Position) > 1)
            {
                if (u.Statuses.Has(StatusType.Root)) return CommandResult.Fail("rooted");
                GridPos? landing = null;
                for (int d = 0; d < 4 && landing == null; d++)
                {
                    GridPos adj = t.Position + GridPos.Directions4[d];
                    if (m.IsReachableWithin(u, adj, 2)) landing = adj;
                }
                if (landing == null) return CommandResult.Fail("can't reach them");
                GridPos from = u.Position;
                u.Position = landing.Value;
                u.MovedThisTurn = true;
                m.Bus.Publish(new UnitMoved { UnitId = u.Id, From = from, To = u.Position, Cost = from.Manhattan(u.Position) });
            }
            m.DealDamage(t, Math.Max(1, s.Magnitude + u.Stats.Attack - t.Stats.Defense), u.Id);
            return CommandResult.Success;
        }

        /// <summary>Ranger: Root 1 + magnitude damage on a hostile within 3.</summary>
        private static CommandResult SnareShotFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            Unit t = HostileWithin(m, u, c.TargetId, s.Range);
            if (t == null) return CommandResult.Fail("needs a hostile within 3");
            t.Statuses.Apply(StatusType.Root, 1, 1);
            m.DealDamage(t, s.Magnitude, u.Id);
            return CommandResult.Success;
        }

        /// <summary>Ranger: Mark a hostile within 6 for 2 turns (+1 to every Strike against it) and reveal caches within 6.</summary>
        private static CommandResult HawkEyeFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            Unit t = HostileWithin(m, u, c.TargetId, s.Range);
            if (t == null) return CommandResult.Fail("needs a hostile within 6");
            t.Statuses.Apply(StatusType.Marked, 1, 2);
            m.RevealCaches(u.Position, 6, u.Id);
            return CommandResult.Success;
        }

        /// <summary>Arcanist: Burn every hostile on or adjacent to a tile within 3, + magnitude damage.</summary>
        private static CommandResult EmberBurstFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            if (c.Tile.Manhattan(u.Position) > s.Range) return CommandResult.Fail("too far");
            int hit = 0;
            foreach (Unit o in m.State.Units.ToArray())
            {
                if (!o.IsActive || !m.State.AreHostile(u, o) || o.Position.Manhattan(c.Tile) > 1) continue;
                o.Statuses.Apply(StatusType.Burn, 1, Match.CardEffects.BurnTurns(u));
                m.DealDamage(o, s.Magnitude, u.Id);
                hit++;
            }
            return hit > 0 ? CommandResult.Success : CommandResult.Fail("no hostiles there");
        }

        /// <summary>Arcanist: teleport to any empty walkable tile within 4 (ignores walls, units and terrain cost).</summary>
        private static CommandResult BlinkFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            if (c.Tile.Manhattan(u.Position) > s.Range || c.Tile == u.Position) return CommandResult.Fail("too far");
            if (!m.State.Map.IsWalkable(c.Tile) || m.State.UnitAt(c.Tile) != null) return CommandResult.Fail("blocked");
            GridPos from = u.Position;
            u.Position = c.Tile;
            u.MovedThisTurn = true;
            m.Bus.Publish(new UnitMoved { UnitId = u.Id, From = from, To = c.Tile, Cost = from.Manhattan(c.Tile) });
            return CommandResult.Success;
        }

        private static Unit FriendlyOrSelf(MatchController m, Unit u, int targetId, int range)
        {
            Unit t = targetId >= 0 ? m.State.Find(targetId) : u;
            if (t == null || !t.IsActive) return null;
            return t == u || (t.TeamId == u.TeamId && t.Position.Manhattan(u.Position) <= range) ? t : null;
        }

        /// <summary>Mender: heal magnitude to self or an ally within 2 (Lifebond applies).</summary>
        private static CommandResult MendFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            Unit t = FriendlyOrSelf(m, u, c.TargetId, s.Range);
            if (t == null) return CommandResult.Fail("needs yourself or an ally within 2");
            m.Heal(u, t, s.Magnitude);
            return CommandResult.Success;
        }

        /// <summary>Mender: cleanse harmful statuses and Shield (magnitude) until their next turn.</summary>
        private static CommandResult WardFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            Unit t = FriendlyOrSelf(m, u, c.TargetId, s.Range);
            if (t == null) return CommandResult.Fail("needs yourself or an ally within 2");
            t.Statuses.Cleanse();
            t.Statuses.Apply(StatusType.Shield, s.Magnitude, 0);
            return CommandResult.Success;
        }

        /// <summary>Emberling familiar: Burn every adjacent hostile.</summary>
        private static CommandResult CinderPuffFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            int hit = 0;
            foreach (Unit o in m.State.Units)
                if (o.IsActive && m.State.AreHostile(u, o) && o.Position.Manhattan(u.Position) == 1) { o.Statuses.Apply(StatusType.Burn, 1, 2); hit++; }
            return hit > 0 ? CommandResult.Success : CommandResult.Fail("nothing adjacent");
        }

        /// <summary>Brood familiar: Root 1 + Slow 2 on an adjacent hostile.</summary>
        private static CommandResult MireGraspFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            Unit t = HostileWithin(m, u, c.TargetId, 1);
            if (t == null) return CommandResult.Fail("needs an adjacent hostile");
            t.Statuses.Apply(StatusType.Root, 1, 1);
            t.Statuses.Apply(StatusType.Slow, 1, 2);
            return CommandResult.Success;
        }

        public static bool TryGet(string id, out SkillEffect effect) => Registry.TryGetValue(id, out effect);
        public static void Register(string id, SkillEffect effect) => Registry[id] = effect;

        /// <summary>Unblockable bash: (magnitude + ATK − DEF, min 1) damage + Daze 1 (−1 AP next turn; monsters can't move).</summary>
        private static CommandResult ShieldBashFn(MatchController m, Unit u, SkillDef s, UseSkillCommand c)
        {
            Unit t = m.State.Find(c.TargetId);
            if (t == null || !t.IsActive || t.Position.Manhattan(u.Position) != 1 || !m.State.AreHostile(u, t))
                return CommandResult.Fail("needs an adjacent hostile");
            t.Statuses.Apply(StatusType.Daze, 1, 1); // was Stun: losing a whole turn was too strong and unfun (docs/12)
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
                o.Statuses.Apply(StatusType.Shield, s.Magnitude, 0); // until their next turn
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
            u.MovedThisTurn = true;
            m.Bus.Publish(new UnitMoved { UnitId = u.Id, From = from, To = c.Tile, Cost = from.Manhattan(c.Tile) });
            return CommandResult.Success;
        }
    }
}
