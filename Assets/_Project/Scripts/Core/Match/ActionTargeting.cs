using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Core.Match
{
    /// <summary>
    /// Which targets a skill or Trick can legally take RIGHT NOW — computed by dry-running each candidate command on a
    /// cloned match, so UI highlights can never disagree with the rules (no duplicated range/target logic to drift).
    /// Used by the human targeting UI; cost is a few ms per selection (≤ ~60 candidates × a clone).
    /// </summary>
    public static class ActionTargeting
    {
        public enum Kind : byte
        {
            None,  // no target: play immediately (Scan, Lucky Find, Loot Magnet, Feint, Rally, familiar Harden/Seek…)
            Unit,  // pick a unit (hostile or friendly, as the rules allow)
            Tile   // pick a tile (Blink, Smoke Bomb, Ember Burst)
        }

        public readonly struct Target
        {
            public readonly int UnitId;   // -1 for tile targets
            public readonly GridPos Tile;
            public Target(int unitId, GridPos tile) { UnitId = unitId; Tile = tile; }
        }

        /// <summary>Untargeted Trick effects (played instantly). Mend defaults to self but may target an ally.</summary>
        public static bool TrickNeedsTarget(CardDef card) =>
            card.EffectId != CardEffectIds.Scan && card.EffectId != CardEffectIds.LuckyFind && card.EffectId != CardEffectIds.LootMagnet;

        /// <summary>Tile skills pick a tile; Mend/Ward pick self-or-ally; other Self skills fire instantly; the rest pick a unit.</summary>
        public static Kind KindForSkill(SkillDef skill)
        {
            if (skill.Target == SkillTarget.Tile) return Kind.Tile;
            if (skill.Id == SkillLibrary.MendSkill || skill.Id == SkillLibrary.Ward) return Kind.Unit;
            return skill.Target == SkillTarget.Self ? Kind.None : Kind.Unit;
        }

        /// <summary>Legal targets for a skill. For Kind.None the list holds one entry if the skill can be used at all.</summary>
        public static Kind SkillTargets(MatchState s, Unit actor, SkillDef skill, List<Target> results)
        {
            results.Clear();
            Kind kind = KindForSkill(skill);
            int range = Math.Max(1, skill.Range);
            switch (kind)
            {
                case Kind.None:
                    if (Accepts(s, new UseSkillCommand(actor.Id, skill.Id))) results.Add(new Target(actor.Id, actor.Position));
                    break;
                case Kind.Unit:
                    foreach (Unit o in s.Units)
                        if (o.IsActive && o.Position.Manhattan(actor.Position) <= range && Accepts(s, new UseSkillCommand(actor.Id, skill.Id, o.Id)))
                            results.Add(new Target(o.Id, o.Position));
                    break;
                case Kind.Tile:
                    foreach (GridPos p in Within(actor.Position, range))
                        if (s.Map.InBounds(p) && Accepts(s, new UseSkillCommand(actor.Id, skill.Id, -1, p)))
                            results.Add(new Target(-1, p));
                    break;
            }
            return kind;
        }

        /// <summary>Legal targets for a Trick card in hand.</summary>
        public static Kind TrickTargets(MatchState s, Unit actor, Card card, List<Target> results)
        {
            results.Clear();
            if (!TrickNeedsTarget(card.Def))
            {
                if (Accepts(s, new PlayTrickCommand(actor.Id, card.InstanceId))) results.Add(new Target(actor.Id, actor.Position));
                return Kind.None;
            }
            foreach (Unit o in s.Units)
                if (o.IsActive && o.Position.Manhattan(actor.Position) <= 3 && Accepts(s, new PlayTrickCommand(actor.Id, card.InstanceId, o.Id)))
                    results.Add(new Target(o.Id, o.Position));
            return Kind.Unit;
        }

        /// <summary>True if the command would succeed. Runs on a throwaway clone: the real match is never touched.</summary>
        public static bool Accepts(MatchState s, GameCommand command)
        {
            MatchState clone = s.Clone();
            foreach (Unit h in clone.Units) if (h.IsHunter) h.IsBot = true; // never block on a human reaction inside the probe
            var m = new MatchController(clone, new EventBus());
            return m.Submit(command).Ok;
        }

        private static IEnumerable<GridPos> Within(GridPos c, int r)
        {
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                    if (Math.Abs(dx) + Math.Abs(dy) <= r && (dx != 0 || dy != 0)) yield return new GridPos(c.X + dx, c.Y + dy);
        }
    }

    /// <summary>What a secret commit locks in when its timer runs out (hidden-commit exchanges).</summary>
    public static class ExchangeDefaults
    {
        /// <summary>Attacker timeout: their highest Strike (they chose to attack; the clock picks the obvious card).</summary>
        public static int AttackerTimeoutCard(Unit attacker)
        {
            Card best = null;
            foreach (Card c in attacker.Deck.Hand) if (c.Def.Type == CardType.Strike && (best == null || c.Def.Pips > best.Def.Pips)) best = c;
            return best?.InstanceId ?? -1;
        }

        /// <summary>Defender timeout: SkipTurn → take it; otherwise the best Guard (SafeDefault), never a gamble.</summary>
        public static int DefenderTimeoutCard(Unit defender, Modes.TimeoutPolicy policy) =>
            policy == Modes.TimeoutPolicy.SkipTurn ? -1 : AI.HunterBot.BestGuard(defender);
    }
}
