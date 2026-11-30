using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Grid;

namespace Vaultbreakers.Core.Match
{
    /// <summary>Class passive ids (ClassDefinition.passiveId). Hooks live where the rule applies (see MatchController).</summary>
    public static class PassiveIds
    {
        public const string Bulwark = "bulwark";              // Vanguard: Guard cards +1 pip
        public const string Riposte = "riposte";              // Duelist: winning a Counter draws a card
        public const string SteadyAim = "steady_aim";         // Ranger: +1 Strike if you haven't moved this turn; −1 point-blank
        public const string Conduit = "conduit";              // Arcanist: your Burns last +1 turn; Chain Spark +1 jump
        public const string TreasureSense = "treasure_sense"; // Delver: hidden caches within 4 reveal at your turn start
        public const string Lifebond = "lifebond";            // Mender: healing someone else heals you 1
    }

    /// <summary>Card effect ids (CardDefinition.effectId).</summary>
    public static class CardEffectIds
    {
        // Strike on-hit
        public const string Burn = "burn", Root = "root", Poison = "poison", Mark = "mark";
        // Reactions
        public const string ReflectOnPerfect = "reflect2_on_perfect", HealOnPerfect = "heal3_on_perfect";
        // Tricks
        public const string Scan = "scan", Snare = "snare", Ember = "ember", ChainSpark = "chain_spark",
            Mend = "mend", LuckyFind = "lucky_find", LootMagnet = "loot_magnet";
    }

    /// <summary>
    /// Resolves card effects. Pure rules functions keyed by effect id: numbers live on the cards (pips), logic lives here.
    /// Trick range/target rules are documented per effect; invalid targets fail the command without spending the card.
    /// </summary>
    public static class CardEffects
    {
        public static int BurnTurns(Unit source) => source != null && source.PassiveId == PassiveIds.Conduit ? 3 : 2;

        public static void OnStrikeHit(MatchController m, Unit attacker, Unit defender, string effectId)
        {
            switch (effectId)
            {
                case CardEffectIds.Burn: defender.Statuses.Apply(StatusType.Burn, 1, BurnTurns(attacker)); break;
                case CardEffectIds.Root: defender.Statuses.Apply(StatusType.Root, 1, 1); break;
                case CardEffectIds.Poison: defender.Statuses.Apply(StatusType.Poison, 2, 2); break;
                case CardEffectIds.Mark: defender.Statuses.Apply(StatusType.Marked, 1, 2); break;
            }
        }

        public static void OnReaction(MatchController m, Unit defender, Unit attacker, CardDef card, AttackOutcome o)
        {
            switch (card.EffectId)
            {
                case CardEffectIds.ReflectOnPerfect: if (o.PerfectGuard && attacker.IsActive) m.DealDamage(attacker, 2, defender.Id); break;
                case CardEffectIds.HealOnPerfect: if (o.PerfectGuard) m.Heal(defender, defender, 3); break;
            }
        }

        public static CommandResult PlayTrick(MatchController m, Unit u, Card card, PlayTrickCommand c)
        {
            MatchState s = m.State;
            Unit target = c.TargetId >= 0 ? s.Find(c.TargetId) : null;
            switch (card.Def.EffectId)
            {
                case CardEffectIds.Scan: // reveal hidden caches within 5, draw 1
                    m.RevealCaches(u.Position, 5, u.Id);
                    u.Deck.Draw(1);
                    return CommandResult.Success;

                case CardEffectIds.Snare: // Root a hostile within 3 for one turn
                    if (!HostileInRange(s, u, target, 3)) return CommandResult.Fail("needs a hostile within 3");
                    target.Statuses.Apply(StatusType.Root, 1, 1);
                    return CommandResult.Success;

                case CardEffectIds.Ember: // Burn + 1 damage on a hostile within 2
                    if (!HostileInRange(s, u, target, 2)) return CommandResult.Fail("needs a hostile within 2");
                    target.Statuses.Apply(StatusType.Burn, 1, BurnTurns(u));
                    m.DealDamage(target, 1, u.Id);
                    return CommandResult.Success;

                case CardEffectIds.ChainSpark: // pips + ATK − DEF to a hostile within 2, then jumps for (pips − 2)
                {
                    if (!HostileInRange(s, u, target, 2)) return CommandResult.Fail("needs a hostile within 2");
                    int pips = card.Def.Pips;
                    int jumps = 2 + (s.Map.Get(target.Position) == TileType.Water ? 1 : 0) + (u.PassiveId == PassiveIds.Conduit ? 1 : 0);
                    GridPos origin = target.Position;
                    m.DealDamage(target, Math.Max(1, pips + u.Stats.Attack - target.Stats.Defense), u.Id);
                    var hits = new List<Unit>();
                    foreach (Unit o in s.Units)
                        if (o != target && o != u && o.IsActive && s.AreHostile(u, o) && o.Position.Manhattan(origin) == 1) hits.Add(o);
                    for (int i = 0; i < hits.Count && i < jumps; i++)
                        m.DealDamage(hits[i], Math.Max(1, pips - 2 + u.Stats.Attack - hits[i].Stats.Defense), u.Id);
                    return CommandResult.Success;
                }

                case CardEffectIds.Mend: // heal 5 to self or an ally within 2
                    if (target == null) target = u;
                    if (target != u && (target.TeamId != u.TeamId || target.Position.Manhattan(u.Position) > 2 || !target.IsActive))
                        return CommandResult.Fail("needs yourself or an ally within 2");
                    m.Heal(u, target, 5);
                    return CommandResult.Success;

                case CardEffectIds.LuckyFind: // draw 2; if either is a Dash, +1 AP
                {
                    int before = u.Deck.Hand.Count;
                    int drawn = u.Deck.Draw(2);
                    for (int i = before; i < before + drawn; i++)
                        if (u.Deck.Hand[i].Def.Type == CardType.Dash) { u.ApRemaining++; break; }
                    return CommandResult.Success;
                }

                case CardEffectIds.LootMagnet: // pull one non-relic item from a pile within 2 into your bag
                {
                    if (u.Carried.Count >= u.Stats.Carry) return CommandResult.Fail("bag full");
                    foreach (KeyValuePair<GridPos, List<LootItem>> pile in s.GroundLoot)
                    {
                        if (pile.Key.Manhattan(u.Position) > 2) continue;
                        int idx = pile.Value.FindIndex(i => !i.IsRelic);
                        if (idx < 0) continue;
                        LootItem item = pile.Value[idx];
                        pile.Value.RemoveAt(idx);
                        if (pile.Value.Count == 0) s.GroundLoot.Remove(pile.Key);
                        u.Carried.Add(item);
                        m.Bus.Publish(new LootPickedUp { UnitId = u.Id, ItemId = item.ItemId, IsEgg = item.IsEgg });
                        return CommandResult.Success;
                    }
                    return CommandResult.Fail("no treasure within 2");
                }
            }
            return CommandResult.Fail("unknown trick effect");
        }

        private static bool HostileInRange(MatchState s, Unit u, Unit t, int range) =>
            t != null && t.IsActive && s.AreHostile(u, t) && t.Position.Manhattan(u.Position) <= range;
    }
}
