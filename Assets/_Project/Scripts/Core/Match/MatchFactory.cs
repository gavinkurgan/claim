using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Random;
using Vaultbreakers.Core.Skills;
using Vaultbreakers.Core.Familiars;
using Vaultbreakers.Core.Grid;

namespace Vaultbreakers.Core.Match
{
    public sealed class HunterSetup
    {
        public string DefinitionId;
        public Stats Stats;
        public int AttackRange = 1;
        public bool IsBot;
        public readonly List<CardDef> Deck = new List<CardDef>();
        public readonly List<CardDef> EquipmentCards = new List<CardDef>(); // added on top of the validated deck
        public readonly List<CardDef> FamiliarCards = new List<CardDef>();
        public readonly List<SkillDef> Skills = new List<SkillDef>(3);
        public string PassiveId;
        /// <summary>Summed stat bonuses of equipped gear (Level Sync caps item level before this is built).</summary>
        public Stats EquipmentStats;
        /// <summary>Equipped familiar: passive stats (scaled by level) + its 0-AP active; its cards go in FamiliarCards.</summary>
        public FamiliarDef Familiar;
        public int FamiliarLevel = 1;
        public SkillDef FamiliarActive;
        public string FamiliarColor;  // cosmetic only
    }

    public sealed class MonsterSetup
    {
        public string DefinitionId;
        public Stats Stats;
        public int Move = 3;
        public int AttackRange = 1;
        public int GuardPips;
        public string BrainId;
        public UnitKind Kind = UnitKind.Monster;
        public int AttacksPerWorldPhase = 1;
    }

    /// <summary>Turns a generated dungeon + lobby choices into a ready-to-start MatchState. Pure, deterministic.</summary>
    public static class MatchFactory
    {
        public static MatchState Build(DungeonResult dungeon, RulesetConfig rules, IReadOnlyList<HunterSetup> hunters,
            ulong matchSeed, Func<SpawnTier, MonsterSetup> monsterFor, IReadOnlyList<CardDef> worldDeck,
            Func<ChestPoint, LootItem> chestLoot = null, Func<GridPos, GameRandom, LootItem> cacheLoot = null)
        {
            if (hunters.Count > dungeon.Starts.Count) throw new ArgumentException("More hunters than start positions.");
            var s = new MatchState { Map = dungeon.Map, Rules = rules, Rng = new GameRandom(matchSeed) };
            int nextId = 1;

            for (int i = 0; i < hunters.Count; i++)
            {
                HunterSetup h = hunters[i];
                var cards = new List<Card>(h.Deck.Count + h.EquipmentCards.Count + h.FamiliarCards.Count);
                foreach (CardDef d in h.Deck) cards.Add(new Card(s.NextCardInstanceId++, d, CardOrigin.Base));
                if (rules.Equipment != EquipmentRule.Off)
                {
                    foreach (CardDef d in h.EquipmentCards) cards.Add(new Card(s.NextCardInstanceId++, d, CardOrigin.Equipment));
                    foreach (CardDef d in h.FamiliarCards) cards.Add(new Card(s.NextCardInstanceId++, d, CardOrigin.Familiar));
                }

                EquipmentRule eq = rules.Equipment;
                Stats stats = eq == EquipmentRule.Full ? h.Stats + h.EquipmentStats : h.Stats;
                if (h.Familiar != null && eq == EquipmentRule.Full)
                    stats = stats + new FamiliarInstance { FamiliarDefId = h.Familiar.Id, Level = h.FamiliarLevel }.EffectivePassive(h.Familiar);
                var u = new Unit
                {
                    Id = nextId++, DefinitionId = h.DefinitionId, Kind = UnitKind.Hunter, PlayerIndex = i,
                    TeamId = rules.Family == ModeFamily.Rivalry ? 10 + i : 1,
                    IsBot = h.IsBot, Position = dungeon.Starts[i], SpawnPosition = dungeon.Starts[i],
                    Stats = stats, Hp = stats.MaxHp, AttackRange = h.AttackRange,
                    PassiveId = h.PassiveId, FamiliarId = h.Familiar?.Id, FamiliarColor = h.FamiliarColor,
                    Deck = new Deck(cards, s.Rng.Fork(1000UL + (ulong)i))
                };
                u.Skills.AddRange(h.Skills);
                if (h.FamiliarActive != null && rules.Equipment != EquipmentRule.Off) u.Skills.Add(h.FamiliarActive);
                s.Units.Add(u);
                s.SeatOrder.Add(u.Id);
            }

            // One shared world deck for all monsters keeps monster damage swingy-but-countable (players can track it).
            var worldCards = new List<Card>(worldDeck.Count);
            foreach (CardDef d in worldDeck) worldCards.Add(new Card(s.NextCardInstanceId++, d));
            var sharedWorldDeck = new Deck(worldCards, s.Rng.Fork(2000UL)) { HandLimit = 99 };

            foreach (SpawnPoint sp in dungeon.Spawns)
            {
                MonsterSetup m = monsterFor(sp.Tier);
                s.Units.Add(new Unit
                {
                    Id = nextId++, DefinitionId = m.DefinitionId, Kind = m.Kind, TeamId = 0,
                    Position = sp.Position, SpawnPosition = sp.Position, Stats = m.Stats, Hp = m.Stats.MaxHp,
                    MonsterMove = m.Move, AttackRange = m.AttackRange, MonsterGuardPips = m.GuardPips,
                    BrainId = m.BrainId, AttacksPerWorldPhase = m.AttacksPerWorldPhase, Deck = sharedWorldDeck
                });
            }

            foreach (var relic in dungeon.Relics)
                s.GroundLoot[relic] = new List<LootItem> { new LootItem { ItemId = "relic", Value = 100, IsRelic = true } };
            s.RelicsOnMap = dungeon.Relics.Count;

            if (chestLoot != null)
                foreach (ChestPoint c in dungeon.Chests)
                    s.GroundLoot[c.Position] = new List<LootItem> { chestLoot(c) };

            // Hidden caches roll with their own stream so adding/removing them never shifts other randomness.
            if (cacheLoot != null)
            {
                GameRandom cacheRng = s.Rng.Fork(3000UL);
                foreach (GridPos p in dungeon.HiddenCaches)
                    if (!s.GroundLoot.ContainsKey(p)) s.HiddenCaches[p] = new List<LootItem> { cacheLoot(p, cacheRng) };
            }

            s.Phase = MatchPhase.NotStarted;
            return s;
        }
    }
}
