using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.Random;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Core.Match
{
    [Serializable]
    public struct LootItem
    {
        public string ItemId;
        public int Value;
        public bool IsRelic;
        public bool IsEgg;
    }

    public enum UnitKind : byte { Hunter, Monster, Boss }

    public sealed class Unit
    {
        public int Id;
        public string DefinitionId;
        public UnitKind Kind;
        public int PlayerIndex = -1;  // seat for hunters, -1 for monsters
        public int TeamId;            // 0 = monsters; Rivalry: each hunter own team; co-op: all hunters team 1
        public bool IsBot;
        public GridPos Position;
        public GridPos SpawnPosition;
        public Stats Stats;
        public int Hp;
        public int ApRemaining;
        public int AttackRange = 1;
        public int MonsterMove = 3;
        public int MonsterGuardPips;          // monsters auto-guard with this value (0 = never)
        public int AttacksPerWorldPhase = 1;
        public string BrainId;        // utility AI profile for monsters
        public bool IsDown;
        public bool IsExtracted;
        public int ConsecutiveTimeouts;
        public int HoldWitnessMask;   // Grab & Hold: seats that have started a turn since this hunter began holding
        public bool IsPursuer;        // overtime Reclaimer: chases the relic leader, reclaims relics on KO
        public bool IsElite;
        public string PassiveId;      // class passive (PassiveIds)
        public bool MovedThisTurn;    // Ranger Steady Aim
        public string FamiliarId;     // equipped familiar (its active is in Skills)
        public string FamiliarColor;  // cosmetic color variant (HUD / board tint only)
        public int RelicTurnsHeld;    // Σ relics carried at each of this hunter's turn starts (final collapse tie-break)
        public readonly StatusContainer Statuses = new StatusContainer();
        public readonly List<LootItem> Carried = new List<LootItem>(4);
        public readonly List<SkillDef> Skills = new List<SkillDef>(3);
        public readonly CooldownTracker Cooldowns = new CooldownTracker();
        public Deck Deck; // hunters: personal deck; monsters: shared world deck reference

        public bool IsActive => !IsDown && !IsExtracted && Hp > 0;
        public bool IsHunter => Kind == UnitKind.Hunter;
        public int CarriedValue { get { int v = 0; for (int i = 0; i < Carried.Count; i++) v += Carried[i].Value; return v; } }
        public int CarriedRelics { get { int n = 0; for (int i = 0; i < Carried.Count; i++) if (Carried[i].IsRelic) n++; return n; } }

        public SkillDef FindSkill(string id)
        {
            for (int i = 0; i < Skills.Count; i++) if (Skills[i].Id == id) return Skills[i];
            return null;
        }

        /// <summary>Deep copy for AI look-ahead. Shared decks (the monster world deck) map to one clone via <paramref name="decks"/>.</summary>
        internal Unit Clone(Dictionary<Deck, Deck> decks)
        {
            var fresh = new Unit();
            fresh.CopyScalarsFrom(this);
            fresh.Statuses.CopyFrom(Statuses);
            fresh.Carried.AddRange(Carried);
            fresh.Skills.AddRange(Skills);
            fresh.Cooldowns.CopyFrom(Cooldowns);
            if (Deck != null)
            {
                if (!decks.TryGetValue(Deck, out Deck d)) decks[Deck] = d = Deck.Clone();
                fresh.Deck = d;
            }
            return fresh;
        }

        private void CopyScalarsFrom(Unit o)
        {
            Id = o.Id; DefinitionId = o.DefinitionId; Kind = o.Kind; PlayerIndex = o.PlayerIndex; TeamId = o.TeamId; IsBot = o.IsBot;
            Position = o.Position; SpawnPosition = o.SpawnPosition; Stats = o.Stats; Hp = o.Hp; ApRemaining = o.ApRemaining;
            AttackRange = o.AttackRange; MonsterMove = o.MonsterMove; MonsterGuardPips = o.MonsterGuardPips;
            AttacksPerWorldPhase = o.AttacksPerWorldPhase; BrainId = o.BrainId; IsDown = o.IsDown; IsExtracted = o.IsExtracted;
            ConsecutiveTimeouts = o.ConsecutiveTimeouts; HoldWitnessMask = o.HoldWitnessMask; IsPursuer = o.IsPursuer; IsElite = o.IsElite;
            PassiveId = o.PassiveId; MovedThisTurn = o.MovedThisTurn; FamiliarId = o.FamiliarId; FamiliarColor = o.FamiliarColor;
            RelicTurnsHeld = o.RelicTurnsHeld;
        }
    }

    public sealed class PendingAttack
    {
        public int AttackerId;
        public int DefenderId;
        public int StrikePips;
        public int StrikeCardInstanceId; // -1 for monster world-deck strikes
        public string StrikeEffectId;    // on-hit card effect (CardEffects)
    }

    public enum MatchPhase : byte { NotStarted, HunterTurn, AwaitingReaction, WorldPhase, Ended }

    /// <summary>The complete simulation state. Everything needed to save, load and replay a match lives here.</summary>
    public sealed class MatchState
    {
        public GridMap Map;
        public RulesetConfig Rules;
        public GameRandom Rng;
        public readonly List<Unit> Units = new List<Unit>(32);
        public readonly Dictionary<GridPos, List<LootItem>> GroundLoot = new Dictionary<GridPos, List<LootItem>>();
        /// <summary>Hidden caches: invisible until revealed (Scan, Hawk Eye, Seek, Delver's Treasure Sense). Eggs live here.</summary>
        public readonly Dictionary<GridPos, List<LootItem>> HiddenCaches = new Dictionary<GridPos, List<LootItem>>();
        public readonly List<int> SeatOrder = new List<int>(6); // hunter unit ids by seat
        public int[] BankedValue = new int[6];
        public int[] BankedRelics = new int[6];
        public int TeamBankedRelics;
        public int RelicsOnMap;
        public int Round;
        public int Dread;
        public int StartSeatOffset;
        public int TurnIndexInRound;
        public MatchPhase Phase;
        public PendingAttack Pending;
        public int WorldCursor;
        public int WorldAttacksLeft;  // remaining attacks of the monster at WorldCursor (resumes after a reaction)
        public int WorldTargetId = -1;
        public bool WorldActing;      // the monster at WorldCursor has already moved/decided this phase
        public int NextCardInstanceId = 1;
        public bool PursuersReleased;
        public int PursuersReleasedRound;
        public int PursuersSpawned;
        public int WavesSpawned;
        public int InitialMonsters = -1;
        public int WaveMonstersSpawned;

        /// <summary>
        /// Deep copy for AI look-ahead ("what if I did X?"). The map and rules are shared (treated as read-only);
        /// units, decks, statuses, loot, RNG and counters are copied, so commands applied to the clone never touch
        /// the real match. The look-ahead only simulates the bot's OWN actions, never opponents' hidden hands.
        /// </summary>
        public MatchState Clone()
        {
            var c = new MatchState
            {
                Map = Map, Rules = Rules, Rng = new GameRandom(Rng.GetState()),
                BankedValue = (int[])BankedValue.Clone(), BankedRelics = (int[])BankedRelics.Clone(),
                TeamBankedRelics = TeamBankedRelics, RelicsOnMap = RelicsOnMap, Round = Round, Dread = Dread,
                StartSeatOffset = StartSeatOffset, TurnIndexInRound = TurnIndexInRound, Phase = Phase,
                WorldCursor = WorldCursor, WorldAttacksLeft = WorldAttacksLeft, WorldTargetId = WorldTargetId, WorldActing = WorldActing,
                NextCardInstanceId = NextCardInstanceId, PursuersReleased = PursuersReleased, PursuersReleasedRound = PursuersReleasedRound,
                PursuersSpawned = PursuersSpawned, WavesSpawned = WavesSpawned, InitialMonsters = InitialMonsters,
                WaveMonstersSpawned = WaveMonstersSpawned
            };
            if (Pending != null)
                c.Pending = new PendingAttack { AttackerId = Pending.AttackerId, DefenderId = Pending.DefenderId, StrikePips = Pending.StrikePips,
                    StrikeCardInstanceId = Pending.StrikeCardInstanceId, StrikeEffectId = Pending.StrikeEffectId };
            var decks = new Dictionary<Deck, Deck>();
            foreach (Unit u in Units) c.Units.Add(u.Clone(decks));
            foreach (var kv in GroundLoot) c.GroundLoot[kv.Key] = new List<LootItem>(kv.Value);
            foreach (var kv in HiddenCaches) c.HiddenCaches[kv.Key] = new List<LootItem>(kv.Value);
            c.SeatOrder.AddRange(SeatOrder);
            return c;
        }

        /// <summary>The relic target right now: the ruleset's, or 1 during sudden-death overtime.</summary>
        public int RelicTarget => Rules.TimeLimit == TimeLimitRule.Pursuers && PursuersReleased && Rules.OvertimeSuddenDeath
            ? 1 : Rules.RelicTarget;

        public Unit Find(int id)
        {
            for (int i = 0; i < Units.Count; i++) if (Units[i].Id == id) return Units[i];
            return null;
        }

        public Unit UnitAt(GridPos p)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                Unit u = Units[i];
                if (u.IsActive && u.Position == p) return u;
            }
            return null;
        }

        public bool AreHostile(Unit a, Unit b)
        {
            if (a.TeamId != b.TeamId) return a.Kind != UnitKind.Hunter || b.Kind != UnitKind.Hunter || Rules.PvpAttacks;
            return Rules.FriendlyFire && a.Id != b.Id;
        }
    }
}
