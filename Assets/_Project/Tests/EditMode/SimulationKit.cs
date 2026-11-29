using System;
using System.Collections.Generic;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// Shared content for headless simulations: the two MVP classes (stats, legal starter decks, skills),
    /// the world deck, monsters and chest loot. Mirrors the numbers in docs/01 so sims test the real design.
    /// </summary>
    public static class SimulationKit
    {
        public static readonly string[] Classes = { "vanguard", "delver" };
        public static int DelverAgility = 1;        // tuned 2 → 1 (docs/08)
        public static int PickpocketCooldown = 4;
        public static int DelverHp = 30;            // tuned 26 → 30 under Dread waves (docs/10)   // tuning knob for balance experiments

        public static HunterSetup Hunter(string classId, bool bot = true)
        {
            var h = new HunterSetup { DefinitionId = classId, IsBot = bot };
            if (classId == "vanguard")
            {
                h.Stats = new Stats { MaxHp = 34, Attack = 1, Defense = 2, Agility = 0, ActionPoints = 2, Carry = 3 };
                h.Deck.AddRange(VanguardDeck());
                h.Skills.Add(SkillLibrary.ShieldBashDef);
                h.Skills.Add(SkillLibrary.RallyDef);
            }
            else
            {
                h.Stats = new Stats { MaxHp = DelverHp, Attack = 1, Defense = 1, Agility = DelverAgility, ActionPoints = 2, Carry = 5 };
                h.Deck.AddRange(DelverDeck());
                h.Skills.Add(PickpocketCooldown == SkillLibrary.PickpocketDef.CooldownRounds ? SkillLibrary.PickpocketDef
                    : new SkillDef(SkillLibrary.Pickpocket, 1, PickpocketCooldown, SkillTarget.AdjacentHostileHunter, 1));
                h.Skills.Add(SkillLibrary.SmokeBombDef);
            }
            return h;
        }

        /// <summary>26 cards: Guard-heavy, few Dashes (8 Strike, 7 Guard, 2 Counter, 3 Dash, 5 Trick, 1 Signature).</summary>
        public static List<CardDef> VanguardDeck()
        {
            var d = new List<CardDef>();
            Add(d, "strike_2", CardType.Strike, 2, 3); Add(d, "strike_3", CardType.Strike, 3, 3); Add(d, "strike_5", CardType.Strike, 5, 2, 2);
            Add(d, "guard_3", CardType.Guard, 3, 3); Add(d, "guard_4", CardType.Guard, 4, 2, 2); Add(d, "guard_5", CardType.Guard, 5, 2, 2);
            Add(d, "counter_4", CardType.Counter, 4, 2, 2);
            Add(d, "dash_3", CardType.Dash, 3, 3);
            Add(d, "trick_scan", CardType.Trick, 1, 2); Add(d, "trick_trap", CardType.Trick, 2, 3);
            d.Add(new CardDef("vanguard_signature", CardType.Guard, 6, CardRarity.Rare, 3, "vanguard", isSignature: true));
            return d;
        }

        /// <summary>26 cards: Dash-heavy movers (6 Strike, 4 Guard, 2 Counter, 7 Dash, 6 Trick, 1 Signature).</summary>
        public static List<CardDef> DelverDeck()
        {
            var d = new List<CardDef>();
            Add(d, "strike_2", CardType.Strike, 2, 3); Add(d, "strike_4", CardType.Strike, 4, 3, 2);
            Add(d, "guard_2", CardType.Guard, 2, 2); Add(d, "guard_4", CardType.Guard, 4, 2, 2);
            Add(d, "counter_3", CardType.Counter, 3, 2);
            Add(d, "dash_3", CardType.Dash, 3, 3); Add(d, "dash_4", CardType.Dash, 4, 2, 2); Add(d, "dash_5", CardType.Dash, 5, 2, 2);
            Add(d, "trick_scan", CardType.Trick, 1, 3); Add(d, "trick_lockpick", CardType.Trick, 2, 3);
            d.Add(new CardDef("delver_signature", CardType.Trick, 2, CardRarity.Rare, 3, "delver", isSignature: true));
            return d;
        }

        private static void Add(List<CardDef> d, string id, CardType t, int pips, int copies, int cost = 1)
        {
            var def = new CardDef(id, t, pips, CardRarity.Common, cost);
            for (int i = 0; i < copies; i++) d.Add(def);
        }

        public static List<CardDef> WorldDeck()
        {
            var w = new List<CardDef>();
            for (int pip = 1; pip <= 6; pip++) for (int c = 0; c < 2; c++) w.Add(new CardDef("world_" + pip, CardType.Strike, pip));
            return w;
        }

        public static MonsterSetup Monster(SpawnTier tier) => new MonsterSetup
        {
            DefinitionId = "monster_t" + (int)tier,
            Stats = new Stats { MaxHp = 6 * (int)tier, Attack = (int)tier / 2, Defense = tier == SpawnTier.Brute ? 1 : 0 },
            Move = tier == SpawnTier.Brute ? 2 : 3,
            GuardPips = tier == SpawnTier.Brute ? 2 : 0
        };

        public static LootItem ChestLoot(ChestPoint c) => new LootItem { ItemId = "treasure_t" + c.Tier, Value = 15 * c.Tier };

        /// <summary>Classes rotate with the match index so class and seat effects aren't confounded.</summary>
        public static MatchController BuildBotMatch(RulesetConfig rules, int players, ulong seed, int matchIndex,
            BotDifficulty[] seatDifficulty = null, string[] seatClasses = null)
        {
            DungeonResult d = new DungeonGenerator().Generate(seed, DungeonSettings.ForPlayers(players));
            var hunters = new List<HunterSetup>();
            for (int p = 0; p < players; p++) hunters.Add(Hunter(seatClasses != null ? seatClasses[p] : Classes[(p + matchIndex) % Classes.Length]));
            MatchState s = MatchFactory.Build(d, rules, hunters, seed, Monster, WorldDeck(), ChestLoot);
            var bots = new SeatAutoPlayer(players, new HunterBot());
            for (int p = 0; p < players; p++)
                bots.Set(p, new HunterBot(seatDifficulty != null ? seatDifficulty[p] : BotDifficulty.Normal, seed * 31UL + (ulong)p));
            return new MatchController(s, new EventBus()) { AutoPlayer = bots, MonsterBrain = new MonsterBrain(), WaveMonsterFactory = Monster };
        }

        public static void RunToEnd(MatchController m, int safety = 6000)
        {
            m.Start();
            int i = 0;
            while (m.State.Phase != MatchPhase.Ended && i++ < safety) m.RunAutoPlay();
            if (m.State.Phase != MatchPhase.Ended) throw new InvalidOperationException("Bot match did not finish (possible softlock).");
        }
    }

    /// <summary>Per-match metrics gathered from simulation events (no hooks inside the rules).</summary>
    public sealed class MatchMetrics
    {
        public int Winner = -1;
        public string Reason = "";
        public int FirstRelicSeat = -1;
        public int LeadChanges;
        public int PvpAttacks;
        public int RelicCarrierKOs;
        public int RelicSteals;
        public int SkillUses;
        public int Rounds;
        public int FirstRelicRound = -1;
        public int MonsterAttacksByHunters;
        public int RelicsBanked;
        public int PursuerReleaseRound = -1;
        public int RelicsCaptured;
        public int PursuerKOs;
        public int HunterKOsByPursuers;
        public bool DecidedInOvertime;
        public int WaveMonsters;
        public int Elites;
        public int MaxLiveMonsters;
        public int HunterKOs;

        private readonly MatchState _s;
        private int _leader = -1;
        private int _lastAttacker = -1;

        public MatchMetrics(MatchController m)
        {
            _s = m.State;
            m.Bus.Subscribe<MatchEnded>(e =>
            {
                Winner = e.WinningPlayer; Reason = e.Reason; Rounds = _s.Round;
                DecidedInOvertime = PursuerReleaseRound > 0 && e.Reason == "relic target reached";
            });
            m.Bus.Subscribe<PursuersReleased>(e => { if (!e.Reinforcement) PursuerReleaseRound = e.Round; TrackLive(); });
            m.Bus.Subscribe<DreadWave>(e => { WaveMonsters += e.Spawned; if (e.PromotedId >= 0) Elites++; TrackLive(); });
            m.Bus.Subscribe<RelicsCaptured>(e => { RelicsCaptured += e.Count; UpdateLeader(); });
            m.Bus.Subscribe<AttackResolved>(e => _lastAttacker = e.AttackerId);
            m.Bus.Subscribe<LootPickedUp>(e =>
            {
                if (!e.IsRelic) return;
                if (FirstRelicSeat < 0) { FirstRelicSeat = _s.Find(e.UnitId).PlayerIndex; FirstRelicRound = _s.Round; }
                UpdateLeader();
            });
            m.Bus.Subscribe<LootStolen>(e => { if (e.IsRelic) { RelicSteals++; UpdateLeader(); } });
            m.Bus.Subscribe<LootBanked>(e => { RelicsBanked += e.Relics; UpdateLeader(); });
            m.Bus.Subscribe<SkillUsed>(e => SkillUses++);
            m.Bus.Subscribe<AttackDeclared>(e =>
            {
                if (_s.Find(e.AttackerId).IsHunter && _s.Find(e.DefenderId).IsHunter) PvpAttacks++;
                else if (_s.Find(e.AttackerId).IsHunter) MonsterAttacksByHunters++;
            });
            m.Bus.Subscribe<UnitKnockedOut>(e =>
            {
                Unit u = _s.Find(e.UnitId);
                if (u.IsPursuer) PursuerKOs++;
                if (u.IsHunter) HunterKOs++;
                if (u.IsHunter && _lastAttacker >= 0 && _s.Find(_lastAttacker) is Unit k && k.IsPursuer) HunterKOsByPursuers++;
                if (!u.IsHunter || e.LootDropped == 0) return;
                if (_s.GroundLoot.TryGetValue(u.Position, out List<LootItem> pile) && pile.Exists(i => i.IsRelic)) RelicCarrierKOs++;
                UpdateLeader();
            });
        }

        private void TrackLive()
        {
            int live = 0;
            foreach (Unit u in _s.Units) if (!u.IsHunter && u.IsActive) live++;
            if (live > MaxLiveMonsters) MaxLiveMonsters = live;
        }

        /// <summary>Leader = unique seat with the most relics (held + banked). Counts changes between distinct leaders.</summary>
        private void UpdateLeader()
        {
            int best = -1, bestScore = 0;
            bool tie = false;
            for (int seat = 0; seat < _s.SeatOrder.Count; seat++)
            {
                int score = _s.Find(_s.SeatOrder[seat]).CarriedRelics + _s.BankedRelics[seat];
                if (score > bestScore) { bestScore = score; best = seat; tie = false; }
                else if (score == bestScore && score > 0) tie = true;
            }
            if (tie || best < 0) return;
            if (_leader >= 0 && best != _leader) LeadChanges++;
            _leader = best;
        }
    }
}
