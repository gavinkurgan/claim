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
        /// <summary>The original two MVP classes (kept so earlier evaluations stay reproducible).</summary>
        public static readonly string[] Classes = { "vanguard", "delver" };
        /// <summary>The full launch roster.</summary>
        public static readonly string[] AllClasses = { "vanguard", "duelist", "ranger", "arcanist", "delver", "mender" };

        public static int DelverAgility = 1;        // tuned 2 → 1 (docs/08)
        public static int PickpocketCooldown = 4;
        public static int DelverHp = 30;            // tuned 26 → 30 under Dread waves (docs/10)

        /// <summary>Base stats per class (GDD §3). Balance experiments override entries here.</summary>
        public static readonly Dictionary<string, Stats> BaseStats = new Dictionary<string, Stats>
        {
            ["vanguard"] = new Stats { MaxHp = 28, Attack = 1, Defense = 1, Agility = 0, ActionPoints = 2, Carry = 3 }, // was 34/1/2 (docs/12)
            ["duelist"]  = new Stats { MaxHp = 26, Attack = 2, Defense = 1, Agility = 2, ActionPoints = 2, Carry = 3 },
            ["ranger"]   = new Stats { MaxHp = 30, Attack = 2, Defense = 1, Agility = 2, ActionPoints = 2, Carry = 3 }, // was 24/1/0
            ["arcanist"] = new Stats { MaxHp = 26, Attack = 2, Defense = 0, Agility = 1, ActionPoints = 2, Carry = 2 }, // was 22 HP
            ["delver"]   = new Stats { MaxHp = 30, Attack = 1, Defense = 1, Agility = 1, ActionPoints = 2, Carry = 5 },
            ["mender"]   = new Stats { MaxHp = 26, Attack = 0, Defense = 1, Agility = 1, ActionPoints = 2, Carry = 3 },
        };
        public static readonly Dictionary<string, Stats> InitialBaseStats = new Dictionary<string, Stats>(BaseStats);

        public static void ResetTuning()
        {
            BaseStats.Clear();
            foreach (var kv in InitialBaseStats) BaseStats[kv.Key] = kv.Value;
            DelverAgility = 1; DelverHp = 30; PickpocketCooldown = 4;
        }

        public static HunterSetup Hunter(string classId, bool bot = true)
        {
            var h = new HunterSetup { DefinitionId = classId, IsBot = bot, Stats = BaseStats[classId] };
            switch (classId)
            {
                case "vanguard":
                    h.PassiveId = PassiveIds.Bulwark;
                    h.Deck.AddRange(VanguardDeck());
                    h.Skills.Add(SkillLibrary.ShieldBashDef); h.Skills.Add(SkillLibrary.RallyDef);
                    break;
                case "delver":
                    h.Stats.MaxHp = DelverHp; h.Stats.Agility = DelverAgility;
                    h.PassiveId = PassiveIds.TreasureSense;
                    h.Deck.AddRange(DelverDeck());
                    h.Skills.Add(PickpocketCooldown == SkillLibrary.PickpocketDef.CooldownRounds ? SkillLibrary.PickpocketDef
                        : new SkillDef(SkillLibrary.Pickpocket, 1, PickpocketCooldown, SkillTarget.AdjacentHostileHunter, 1));
                    h.Skills.Add(SkillLibrary.SmokeBombDef);
                    break;
                case "duelist":
                    h.PassiveId = PassiveIds.Riposte;
                    h.Deck.AddRange(DuelistDeck());
                    h.Skills.Add(SkillLibrary.LungeDef); h.Skills.Add(SkillLibrary.FeintDef);
                    break;
                case "ranger":
                    h.AttackRange = 3;
                    h.PassiveId = PassiveIds.SteadyAim;
                    h.Deck.AddRange(RangerDeck());
                    h.Skills.Add(SkillLibrary.SnareShotDef); h.Skills.Add(SkillLibrary.HawkEyeDef);
                    break;
                case "arcanist":
                    h.AttackRange = 2;
                    h.PassiveId = PassiveIds.Conduit;
                    h.Deck.AddRange(ArcanistDeck());
                    h.Skills.Add(SkillLibrary.EmberBurstDef); h.Skills.Add(SkillLibrary.BlinkDef);
                    break;
                case "mender":
                    h.AttackRange = 2;
                    h.PassiveId = PassiveIds.Lifebond;
                    h.Deck.AddRange(MenderDeck());
                    h.Skills.Add(SkillLibrary.MendDef); h.Skills.Add(SkillLibrary.WardDef);
                    break;
                default: throw new ArgumentException("unknown class " + classId);
            }
            return h;
        }

        public static List<CardDef> StarterDeck(string classId)
        {
            switch (classId)
            {
                case "vanguard": return VanguardDeck();
                case "delver": return DelverDeck();
                case "duelist": return DuelistDeck();
                case "ranger": return RangerDeck();
                case "arcanist": return ArcanistDeck();
                default: return MenderDeck();
            }
        }

        /// <summary>26: 8 Strike, 7 Guard, 2 Counter, 3 Dash, 5 Trick (Scan, Snare), Signature *Unbreakable* (Guard 6, reflect 2 on perfect).</summary>
        public static List<CardDef> VanguardDeck()
        {
            var d = new List<CardDef>();
            Add(d, "strike_2", CardType.Strike, 2, 3); Add(d, "strike_3", CardType.Strike, 3, 3); Add(d, "strike_5", CardType.Strike, 5, 2, 2);
            Add(d, "guard_3", CardType.Guard, 3, 3); Add(d, "guard_4", CardType.Guard, 4, 2, 2); Add(d, "guard_5", CardType.Guard, 5, 2, 2);
            Add(d, "counter_4", CardType.Counter, 4, 2, 2);
            Add(d, "dash_3", CardType.Dash, 3, 3);
            Add(d, "trick_scan", CardType.Trick, 1, 2, 1, CardEffectIds.Scan); Add(d, "trick_snare", CardType.Trick, 2, 3, 1, CardEffectIds.Snare);
            d.Add(new CardDef("vanguard_signature", CardType.Guard, 6, CardRarity.Rare, 3, "vanguard", true, CardEffectIds.ReflectOnPerfect));
            return d;
        }

        /// <summary>26: 6 Strike, 4 Guard, 2 Counter, 7 Dash, 6 Trick (Scan, Loot Magnet), Signature *Lucky Find*.</summary>
        public static List<CardDef> DelverDeck()
        {
            var d = new List<CardDef>();
            Add(d, "strike_2", CardType.Strike, 2, 3); Add(d, "strike_4", CardType.Strike, 4, 3, 2);
            Add(d, "guard_2", CardType.Guard, 2, 2); Add(d, "guard_4", CardType.Guard, 4, 2, 2);
            Add(d, "counter_3", CardType.Counter, 3, 2);
            Add(d, "dash_3", CardType.Dash, 3, 3); Add(d, "dash_4", CardType.Dash, 4, 2, 2); Add(d, "dash_5", CardType.Dash, 5, 2, 2);
            Add(d, "trick_scan", CardType.Trick, 1, 3, 1, CardEffectIds.Scan); Add(d, "trick_lockpick", CardType.Trick, 2, 3, 1, CardEffectIds.LootMagnet);
            d.Add(new CardDef("delver_signature", CardType.Trick, 2, CardRarity.Rare, 3, "delver", true, CardEffectIds.LuckyFind));
            return d;
        }

        /// <summary>26: 8 Strike, 2 Guard, 6 Counter, 5 Dash, 4 Trick, Signature *Crossing Blades* (Counter 5).</summary>
        public static List<CardDef> DuelistDeck()
        {
            var d = new List<CardDef>();
            Add(d, "strike_2", CardType.Strike, 2, 3); Add(d, "strike_3", CardType.Strike, 3, 2); Add(d, "strike_4", CardType.Strike, 4, 3, 2);
            Add(d, "guard_2", CardType.Guard, 2, 2);
            Add(d, "counter_3", CardType.Counter, 3, 3); Add(d, "counter_4", CardType.Counter, 4, 3, 2);
            Add(d, "dash_2", CardType.Dash, 2, 1); Add(d, "dash_3", CardType.Dash, 3, 3); Add(d, "dash_4", CardType.Dash, 4, 1, 2);
            Add(d, "trick_scan", CardType.Trick, 1, 2, 1, CardEffectIds.Scan); Add(d, "trick_snare", CardType.Trick, 2, 2, 1, CardEffectIds.Snare);
            d.Add(new CardDef("duelist_signature", CardType.Counter, 5, CardRarity.Rare, 3, "duelist", true));
            return d;
        }

        /// <summary>26: 9 Strike (incl. signature), 4 Guard, 2 Counter, 6 Dash, 5 Trick, Signature *Pinning Shot* (Strike 4 + Root).</summary>
        public static List<CardDef> RangerDeck()
        {
            var d = new List<CardDef>();
            Add(d, "strike_2", CardType.Strike, 2, 3); Add(d, "strike_3", CardType.Strike, 3, 3); Add(d, "strike_4", CardType.Strike, 4, 2, 2);
            Add(d, "guard_2", CardType.Guard, 2, 3); Add(d, "guard_4", CardType.Guard, 4, 1, 2);
            Add(d, "counter_3", CardType.Counter, 3, 2);
            Add(d, "dash_2", CardType.Dash, 2, 1); Add(d, "dash_3", CardType.Dash, 3, 3); Add(d, "dash_4", CardType.Dash, 4, 2, 2);
            Add(d, "trick_snare", CardType.Trick, 2, 3, 1, CardEffectIds.Snare); Add(d, "trick_scan", CardType.Trick, 1, 2, 1, CardEffectIds.Scan);
            d.Add(new CardDef("ranger_signature", CardType.Strike, 4, CardRarity.Rare, 3, "ranger", true, CardEffectIds.Root));
            return d;
        }

        /// <summary>26: 8 Strike (3 Burn), 5 Guard, 1 Counter, 4 Dash, 7 Trick (Ember, Scan, Snare), Signature *Chain Spark* (Trick 5).</summary>
        public static List<CardDef> ArcanistDeck()
        {
            var d = new List<CardDef>();
            Add(d, "strike_2", CardType.Strike, 2, 3); Add(d, "ember_strike_3", CardType.Strike, 3, 3, 2, CardEffectIds.Burn); Add(d, "strike_4", CardType.Strike, 4, 2, 2);
            Add(d, "guard_2", CardType.Guard, 2, 3); Add(d, "guard_3", CardType.Guard, 3, 2);
            Add(d, "counter_3", CardType.Counter, 3, 1);
            Add(d, "dash_3", CardType.Dash, 3, 3); Add(d, "dash_4", CardType.Dash, 4, 1, 2);
            Add(d, "trick_ember", CardType.Trick, 2, 3, 2, CardEffectIds.Ember); Add(d, "trick_scan", CardType.Trick, 1, 2, 1, CardEffectIds.Scan);
            Add(d, "trick_snare", CardType.Trick, 2, 2, 1, CardEffectIds.Snare);
            d.Add(new CardDef("arcanist_signature", CardType.Trick, 5, CardRarity.Rare, 3, "arcanist", true, CardEffectIds.ChainSpark));
            return d;
        }

        /// <summary>26: 6 Strike, 7 Guard (incl. signature), 2 Counter, 4 Dash, 7 Trick (Mend, Scan, Snare), Signature *Second Wind*.</summary>
        public static List<CardDef> MenderDeck()
        {
            var d = new List<CardDef>();
            Add(d, "strike_2", CardType.Strike, 2, 3); Add(d, "strike_3", CardType.Strike, 3, 3);
            Add(d, "guard_2", CardType.Guard, 2, 1); Add(d, "guard_3", CardType.Guard, 3, 3); Add(d, "guard_4", CardType.Guard, 4, 2, 2);
            Add(d, "counter_3", CardType.Counter, 3, 2);
            Add(d, "dash_2", CardType.Dash, 2, 1); Add(d, "dash_3", CardType.Dash, 3, 3);
            Add(d, "trick_mend", CardType.Trick, 2, 3, 2, CardEffectIds.Mend); Add(d, "trick_scan", CardType.Trick, 1, 2, 1, CardEffectIds.Scan);
            Add(d, "trick_snare", CardType.Trick, 2, 2, 1, CardEffectIds.Snare);
            d.Add(new CardDef("mender_signature", CardType.Guard, 4, CardRarity.Rare, 3, "mender", true, CardEffectIds.HealOnPerfect));
            return d;
        }

        // ------------------------------------------------------------------ gear & familiars (Level Sync: iLvl 10 Rare, familiar Lv 5)

        /// <summary>Equal-budget Rare iLvl-10 loadout: weapon (+1 ATK, two flavoured cards) + armor (+1 DEF, +3 HP, one Guard).</summary>
        public static void EquipGear(HunterSetup h)
        {
            h.EquipmentStats = new Stats { Attack = 1, Defense = 1, MaxHp = 3 };
            switch (h.DefinitionId)
            {
                case "duelist": h.EquipmentCards.Add(new CardDef("gear_counter_4", CardType.Counter, 4)); break;
                case "ranger": h.EquipmentCards.Add(new CardDef("gear_mark_shot_3", CardType.Strike, 3, effectId: CardEffectIds.Mark)); break;
                case "arcanist": h.EquipmentCards.Add(new CardDef("gear_burn_3", CardType.Strike, 3, effectId: CardEffectIds.Burn)); break;
                case "delver": h.EquipmentCards.Add(new CardDef("gear_dash_4", CardType.Dash, 4)); break;
                case "mender": h.EquipmentCards.Add(new CardDef("gear_mend", CardType.Trick, 2, effectId: CardEffectIds.Mend)); break;
                default: h.EquipmentCards.Add(new CardDef("gear_strike_3", CardType.Strike, 3)); break;
            }
            h.EquipmentCards.Add(new CardDef("gear_strike_4", CardType.Strike, 4));
            h.EquipmentCards.Add(new CardDef("gear_guard_4", CardType.Guard, 4));
        }

        public static readonly string[] FamiliarIds = { "emberling", "pebblet", "glimmer", "brood" };

        /// <summary>The four designed familiars (GDD §6). Brood's active is Mire Grasp (decoy summon deferred).</summary>
        public static void EquipFamiliar(HunterSetup h, string familiarId, int level = 5)
        {
            var def = new Vaultbreakers.Core.Familiars.FamiliarDef(familiarId);
            switch (familiarId)
            {
                case "emberling":
                    def.PassiveBonus = new Stats { Attack = 1 }; h.FamiliarActive = SkillLibrary.CinderPuffDef;
                    h.FamiliarCards.Add(new CardDef("fam_strike_3_burn", CardType.Strike, 3, effectId: CardEffectIds.Burn));
                    h.FamiliarCards.Add(new CardDef("fam_dash_2", CardType.Dash, 2));
                    break;
                case "pebblet":
                    def.PassiveBonus = new Stats { Defense = 1 }; h.FamiliarActive = SkillLibrary.HardenDef;
                    h.FamiliarCards.Add(new CardDef("fam_guard_4", CardType.Guard, 4));
                    h.FamiliarCards.Add(new CardDef("fam_guard_2", CardType.Guard, 2));
                    break;
                case "glimmer":
                    def.PassiveBonus = new Stats { Carry = 1, MaxHp = 2 }; h.FamiliarActive = SkillLibrary.SeekDef;
                    h.FamiliarCards.Add(new CardDef("fam_scan", CardType.Trick, 1, effectId: CardEffectIds.Scan));
                    h.FamiliarCards.Add(new CardDef("fam_dash_3", CardType.Dash, 3));
                    break;
                default:
                    def.PassiveBonus = new Stats { MaxHp = 4 }; h.FamiliarActive = SkillLibrary.MireGraspDef;
                    h.FamiliarCards.Add(new CardDef("fam_counter_4", CardType.Counter, 4));
                    h.FamiliarCards.Add(new CardDef("fam_snare", CardType.Trick, 2, effectId: CardEffectIds.Snare));
                    break;
            }
            h.Familiar = def;
            h.FamiliarLevel = level;
        }

        public static float EggChance = 0.08f;

        /// <summary>Hidden caches: 8% egg (GDD §6), otherwise deep treasure.</summary>
        public static LootItem CacheLoot(Vaultbreakers.Core.Grid.GridPos p, Vaultbreakers.Core.Random.GameRandom rng) =>
            rng.Chance(EggChance) ? new LootItem { ItemId = "egg_wyrmling", Value = 0, IsEgg = true }
                                  : new LootItem { ItemId = "cache_treasure", Value = 45 };

        private static void Add(List<CardDef> d, string id, CardType t, int pips, int copies, int cost = 1, string effect = null)
        {
            var def = new CardDef(id, t, pips, CardRarity.Common, cost, effectId: effect);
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
