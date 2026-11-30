using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Random;

namespace Vaultbreakers.Core.Familiars
{
    public enum Element : byte { Ember, Tide, Gale, Stone, Spark, Umbra }

    /// <summary>A possible hatch result. Affinity decides which outcome is favoured.</summary>
    [Serializable]
    public sealed class HatchOutcome
    {
        public string FamiliarId;
        public Element Affinity;
        public int BaseWeight = 100;
    }

    /// <summary>Egg family definition (built from EggDefinition ScriptableObject).</summary>
    public sealed class EggDef
    {
        public readonly string Id;
        public readonly int StepsToHatch;   // progress from carrying/expeditions
        public readonly List<HatchOutcome> Outcomes = new List<HatchOutcome>();
        public EggDef(string id, int stepsToHatch) { Id = id; StepsToHatch = stepsToHatch; }
    }

    /// <summary>
    /// A specific egg the player owns. Eggs are found as rare loot, carried out of the vault (they take a bag
    /// slot and can be dropped/stolen — a risk/reward decision), then incubated in the hub Hatchery.
    /// Players steer the outcome by feeding elemental materials, so two eggs of the same family can hatch differently.
    /// </summary>
    [Serializable]
    public sealed class EggInstance
    {
        public string EggDefId;
        public ulong Seed;           // fixed at discovery: hatching is deterministic, no save-scumming
        public int Progress;
        public int[] Affinity = new int[6];

        public void Feed(Element e, int amount) => Affinity[(int)e] += amount;
    }

    public sealed class FamiliarDef
    {
        public readonly string Id;
        public Stats PassiveBonus;           // e.g. +1 DEF, +1 Carry
        public string ActiveAbilityId;       // e.g. "scout_reveal", "ember_breath"
        public int ActiveCooldownRounds = 3;
        public readonly List<string> GrantedCardIds = new List<string>(2); // familiar adds 2 cards to your deck
        public string EvolvesInto;           // at bond level 3
        public Element Element;
        public FamiliarDef(string id) { Id = id; }
    }

    /// <summary>Cosmetic color rarity. Never affects stats, abilities or cards.</summary>
    public enum ColorTier : byte { Common, Uncommon, Rare, Epic, Legendary }

    /// <summary>
    /// Hatch-time color variants. Purely cosmetic: rendered as a palette-texture swap (docs/07), shown in the hub,
    /// match HUD and results screen. Rare tiers also unlock cosmetic extras (sparkle trail, name frame, hub perch) — no stats.
    /// </summary>
    public static class FamiliarColors
    {
        public struct Variant
        {
            public string Id;
            public ColorTier Tier;
            public int Weight;
            public Variant(string id, ColorTier tier, int weight) { Id = id; Tier = tier; Weight = weight; }
        }

        /// <summary>Tier odds: Common 70% · Uncommon 22% · Rare 6.5% · Epic 1.3% · Legendary 0.2% (weights split across variants).</summary>
        public static readonly Variant[] Table =
        {
            new Variant("natural", ColorTier.Common, 7000),
            new Variant("dusk", ColorTier.Uncommon, 734), new Variant("frost", ColorTier.Uncommon, 733), new Variant("moss", ColorTier.Uncommon, 733),
            new Variant("twilight", ColorTier.Rare, 325), new Variant("coral", ColorTier.Rare, 325),
            new Variant("prismatic", ColorTier.Epic, 130),
            new Variant("gilded", ColorTier.Legendary, 20),
        };

        /// <summary>
        /// Rolls a color from a dedicated stream of the egg seed (the species roll is unaffected; fixed at discovery).
        /// <paramref name="colorLuck"/> (0–3, a cosmetic Hatchery upgrade) multiplies Rare+ weights by (1 + 0.5 × luck).
        /// </summary>
        public static Variant Roll(ulong eggSeed, int colorLuck = 0)
        {
            var weights = new List<int>(Table.Length);
            float mult = 1f + 0.5f * Math.Max(0, Math.Min(3, colorLuck));
            foreach (Variant v in Table) weights.Add(v.Tier >= ColorTier.Rare ? (int)(v.Weight * mult) : v.Weight);
            var rng = new GameRandom(eggSeed ^ 0xC0105EEDUL, 0xC0102UL);
            return Table[rng.WeightedIndex(weights)];
        }
    }

    [Serializable]
    public sealed class FamiliarInstance
    {
        public string FamiliarDefId;
        public string ColorId = "natural";     // cosmetic only
        public ColorTier ColorTier = ColorTier.Common;
        public int Level = 1;
        public int Xp;
        public int Bond;          // grows by finishing runs together; unlocks evolution & second passive
        public int CooldownLeft;

        public const int MaxLevel = 10;
        public static int XpForLevel(int level) => 40 + level * level * 15;

        public bool AddXp(int amount)
        {
            if (Level >= MaxLevel) return false;
            Xp += amount;
            bool leveled = false;
            while (Level < MaxLevel && Xp >= XpForLevel(Level))
            {
                Xp -= XpForLevel(Level);
                Level++;
                leveled = true;
            }
            return leveled;
        }

        /// <summary>Passive scales gently: full value at level 1, +1 to the primary stat at level 5 and 10.</summary>
        public Stats EffectivePassive(FamiliarDef def)
        {
            Stats s = def.PassiveBonus;
            int extra = (Level >= 5 ? 1 : 0) + (Level >= 10 ? 1 : 0);
            if (s.Defense > 0) s.Defense += extra;
            else if (s.Attack > 0) s.Attack += extra;
            else if (s.Agility > 0) s.Agility += Math.Min(1, extra);
            else if (s.MaxHp > 0) s.MaxHp += extra * 3;
            return s;
        }
    }

    public static class Hatchery
    {
        /// <summary>Affinity bonus: each point fed adds this much weight to outcomes of that element.</summary>
        public const int WeightPerAffinity = 25;

        public static bool IsReady(EggInstance egg, EggDef def) => egg.Progress >= def.StepsToHatch;

        public static FamiliarInstance Hatch(EggInstance egg, EggDef def, int colorLuck = 0)
        {
            if (!IsReady(egg, def)) throw new InvalidOperationException("Egg not ready.");
            var weights = new List<int>(def.Outcomes.Count);
            for (int i = 0; i < def.Outcomes.Count; i++)
            {
                HatchOutcome o = def.Outcomes[i];
                weights.Add(o.BaseWeight + egg.Affinity[(int)o.Affinity] * WeightPerAffinity);
            }
            var rng = new GameRandom(egg.Seed);
            int idx = rng.WeightedIndex(weights);
            FamiliarColors.Variant color = FamiliarColors.Roll(egg.Seed, colorLuck);
            return new FamiliarInstance { FamiliarDefId = def.Outcomes[idx].FamiliarId, ColorId = color.Id, ColorTier = color.Tier };
        }
    }
}
