using System;
using System.Collections.Generic;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Content;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// Simulation harness over LaunchContent (Core/Content): builds bot matches and exposes tuning knobs so balance
    /// experiments never edit the shipped content. All class kits, decks, gear, familiars and loot live in LaunchContent.
    /// </summary>
    public static class SimulationKit
    {
        /// <summary>The original two MVP classes (kept so earlier evaluations stay reproducible).</summary>
        public static readonly string[] Classes = { "vanguard", "delver" };
        /// <summary>The full launch roster.</summary>
        public static readonly string[] AllClasses = LaunchContent.Classes;

        public static int DelverAgility = 1;        // tuned 2 → 1 (docs/08)
        public static int PickpocketCooldown = 4;
        public static int DelverHp = 30;            // tuned 26 → 30 under Dread waves (docs/10)

        /// <summary>Tunable COPY of LaunchContent.BaseStats (experiments edit this, never the game content).</summary>
        public static readonly Dictionary<string, Stats> BaseStats = new Dictionary<string, Stats>(
            new Dictionary<string, Stats>((IDictionary<string, Stats>)LaunchContent.BaseStats));
        public static readonly Dictionary<string, Stats> InitialBaseStats = new Dictionary<string, Stats>(BaseStats);

        public static void ResetTuning()
        {
            BaseStats.Clear();
            foreach (var kv in InitialBaseStats) BaseStats[kv.Key] = kv.Value;
            DelverAgility = 1; DelverHp = 30; PickpocketCooldown = 4;
        }

        /// <summary>LaunchContent kit + the experiment knobs (tuned stats, Delver HP/AGI, Pickpocket cooldown).</summary>
        public static HunterSetup Hunter(string classId, bool bot = true)
        {
            HunterSetup h = LaunchContent.Hunter(classId, bot);
            h.Stats = BaseStats[classId];
            if (classId == "delver")
            {
                h.Stats.MaxHp = DelverHp; h.Stats.Agility = DelverAgility;
                if (PickpocketCooldown != SkillLibrary.PickpocketDef.CooldownRounds)
                {
                    int i = h.Skills.FindIndex(k => k.Id == SkillLibrary.Pickpocket);
                    h.Skills[i] = new SkillDef(SkillLibrary.Pickpocket, 1, PickpocketCooldown, SkillTarget.AdjacentHostileHunter, 1);
                }
            }
            return h;
        }

        public static List<CardDef> StarterDeck(string classId) => LaunchContent.StarterDeck(classId);
        public static void EquipGear(HunterSetup h) => LaunchContent.EquipGear(h);
        public static string[] FamiliarIds => LaunchContent.FamiliarIds;
        public static void EquipFamiliar(HunterSetup h, string familiarId, int level = 5) => LaunchContent.EquipFamiliar(h, familiarId, level);
        public static float EggChance = LaunchContent.DefaultEggChance;
        public static LootItem CacheLoot(Vaultbreakers.Core.Grid.GridPos p, Vaultbreakers.Core.Random.GameRandom rng) => LaunchContent.CacheLoot(p, rng, EggChance);
        public static List<CardDef> WorldDeck() => LaunchContent.WorldDeck();
        public static MonsterSetup Monster(SpawnTier tier) => LaunchContent.Monster(tier);
        public static LootItem ChestLoot(ChestPoint c) => LaunchContent.ChestLoot(c);

        /// <summary>Optional per-match hook to equip gear/familiars before the match is built (experiments).</summary>
        public static Action<List<HunterSetup>, int> SetupHook;

        /// <summary>Classes rotate with the match index so class and seat effects aren't confounded.</summary>
        public static MatchController BuildBotMatch(RulesetConfig rules, int players, ulong seed, int matchIndex,
            BotDifficulty[] seatDifficulty = null, string[] seatClasses = null)
        {
            DungeonResult d = new DungeonGenerator().Generate(seed, DungeonSettings.ForPlayers(players));
            var hunters = new List<HunterSetup>();
            for (int p = 0; p < players; p++) hunters.Add(Hunter(seatClasses != null ? seatClasses[p] : Classes[(p + matchIndex) % Classes.Length]));
            SetupHook?.Invoke(hunters, matchIndex);
            MatchState s = MatchFactory.Build(d, rules, hunters, seed, Monster, WorldDeck(), ChestLoot, CacheLoot);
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
