using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Familiars;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Random;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Core.Content
{
    /// <summary>
    /// THE single source of truth for launch content: six class kits (stats, passives, skills, 26-card decks), gear and
    /// familiar kits, monster tiers, the world deck, and chest/cache loot rules.
    ///  - Simulations use it through SimulationKit (which only adds tuning knobs).
    ///  - The game builds its GameDatabase from it at runtime (prototype: zero hand-authored assets).
    ///  - "Vaultbreakers → Generate Content Assets" writes real ScriptableObjects from it for designers.
    /// Change numbers HERE, re-run the evaluations, and the game picks them up — sim and game can never drift.
    /// </summary>
    public static class LaunchContent
    {
        public static readonly string[] Classes = { "vanguard", "duelist", "ranger", "arcanist", "delver", "mender" };

        public static readonly IReadOnlyDictionary<string, string> DisplayNames = new Dictionary<string, string>
        {
            ["vanguard"] = "Vanguard", ["duelist"] = "Duelist", ["ranger"] = "Ranger",
            ["arcanist"] = "Arcanist", ["delver"] = "Delver", ["mender"] = "Mender"
        };

        /// <summary>Base stats per class (GDD §3). Simulations copy this and tune the copy (SimulationKit).</summary>
        public static readonly IReadOnlyDictionary<string, Stats> BaseStats = new Dictionary<string, Stats>
        {
            ["vanguard"] = new Stats { MaxHp = 28, Attack = 1, Defense = 1, Agility = 0, ActionPoints = 2, Carry = 3 }, // was 34/1/2 (docs/12)
            ["duelist"]  = new Stats { MaxHp = 26, Attack = 2, Defense = 1, Agility = 2, ActionPoints = 2, Carry = 3 },
            ["ranger"]   = new Stats { MaxHp = 30, Attack = 2, Defense = 1, Agility = 2, ActionPoints = 2, Carry = 3 }, // was 24/1/0
            ["arcanist"] = new Stats { MaxHp = 26, Attack = 2, Defense = 0, Agility = 1, ActionPoints = 2, Carry = 2 }, // was 22 HP
            ["delver"]   = new Stats { MaxHp = 30, Attack = 1, Defense = 1, Agility = 1, ActionPoints = 2, Carry = 5 },
            ["mender"]   = new Stats { MaxHp = 26, Attack = 0, Defense = 1, Agility = 1, ActionPoints = 2, Carry = 3 },
        };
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
                    h.PassiveId = PassiveIds.TreasureSense;
                    h.Deck.AddRange(DelverDeck());
                    h.Skills.Add(SkillLibrary.PickpocketDef);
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
            var def = new FamiliarDef(familiarId);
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

        public const float DefaultEggChance = 0.08f;
        public static readonly string[] EggIds = { "egg_wyrmling", "egg_mossback", "egg_lanternmoth", "egg_mire" };

        /// <summary>
        /// Hidden caches: 8% egg (GDD §6), otherwise deep treasure. The egg family comes from the cache position (no extra
        /// RNG draw, so simulations stay byte-identical when families are added).
        /// </summary>
        public static LootItem CacheLoot(GridPos p, GameRandom rng, float eggChance = DefaultEggChance) =>
            rng.Chance(eggChance) ? new LootItem { ItemId = EggIds[((p.X * 31 + p.Y) % EggIds.Length + EggIds.Length) % EggIds.Length], Value = 0, IsEgg = true }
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

        /// <summary>Every distinct card in the launch content (starter decks, signatures, gear, familiars), by id.</summary>
        public static List<CardDef> AllCards()
        {
            var byId = new Dictionary<string, CardDef>();
            void Take(IEnumerable<CardDef> cards) { foreach (CardDef c in cards) if (!byId.ContainsKey(c.Id)) byId[c.Id] = c; }
            foreach (string cls in Classes)
            {
                HunterSetup h = Hunter(cls);
                Take(h.Deck);
                EquipGear(h);
                Take(h.EquipmentCards);
            }
            foreach (string fam in FamiliarIds)
            {
                var h = new HunterSetup();
                EquipFamiliar(h, fam);
                Take(h.FamiliarCards);
            }
            return new List<CardDef>(byId.Values);
        }

        /// <summary>Skills of every class plus familiar actives.</summary>
        public static List<SkillDef> AllSkills()
        {
            var list = new List<SkillDef>();
            foreach (string cls in Classes) foreach (SkillDef s in Hunter(cls).Skills) if (!list.Exists(x => x.Id == s.Id)) list.Add(s);
            foreach (string fam in FamiliarIds)
            {
                var h = new HunterSetup();
                EquipFamiliar(h, fam);
                if (h.FamiliarActive != null && !list.Exists(x => x.Id == h.FamiliarActive.Id)) list.Add(h.FamiliarActive);
            }
            return list;
        }

        /// <summary>Which familiar each egg family hatches into (one species per family at launch; colors vary).</summary>
        public static string FamiliarForEgg(string eggId)
        {
            int i = Array.IndexOf(EggIds, eggId);
            return i >= 0 ? FamiliarIds[i] : FamiliarIds[0];
        }
    }
}
