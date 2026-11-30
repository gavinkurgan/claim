using System.Collections.Generic;
using UnityEngine;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Content;
using Vaultbreakers.Core.Familiars;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Data
{
    /// <summary>
    /// Builds a complete GameDatabase from Core.Content.LaunchContent — the same tables the simulations use.
    ///  - Prototype: GameBootstrap calls Build() when no database asset is assigned → zero hand-authored assets.
    ///  - Editor: "Vaultbreakers → Generate Content Assets" calls Build() and saves every definition as an asset.
    /// </summary>
    public static class CatalogDatabaseBuilder
    {
        private static readonly Dictionary<string, Color> ClassColors = new Dictionary<string, Color>
        {
            ["vanguard"] = new Color(0.35f, 0.55f, 0.85f), ["duelist"] = new Color(0.85f, 0.30f, 0.30f),
            ["ranger"] = new Color(0.35f, 0.70f, 0.35f), ["arcanist"] = new Color(0.65f, 0.40f, 0.85f),
            ["delver"] = new Color(0.90f, 0.70f, 0.25f), ["mender"] = new Color(0.95f, 0.95f, 0.85f),
        };

        public static GameDatabase Build()
        {
            var db = ScriptableObject.CreateInstance<GameDatabase>();
            db.name = "GameDatabase (LaunchContent)";

            // Cards
            var cards = new Dictionary<string, CardDefinition>();
            foreach (CardDef c in LaunchContent.AllCards()) db.cards.Add(cards[c.Id] = MakeCard(c));
            CardDefinition CardFor(CardDef c) => cards.TryGetValue(c.Id, out CardDefinition d) ? d : (cards[c.Id] = MakeCard(c));

            // Skills (class skills + familiar actives)
            var skills = new Dictionary<string, SkillDefinition>();
            foreach (SkillDef s in LaunchContent.AllSkills()) skills[s.Id] = MakeSkill(s);

            // Classes
            foreach (string cls in LaunchContent.Classes)
            {
                HunterSetup h = LaunchContent.Hunter(cls);
                var def = ScriptableObject.CreateInstance<ClassDefinition>();
                def.Initialize(cls, LaunchContent.DisplayNames[cls]);
                def.baseStats = h.Stats;
                def.attackRange = h.AttackRange;
                def.passiveId = h.PassiveId;
                def.classColor = ClassColors[cls];
                foreach (CardDef c in h.Deck)
                {
                    CardDefinition cd = CardFor(c);
                    def.starterDeck.Add(cd);
                    if (c.IsSignature) def.signatureCard = cd;
                }
                for (int i = 0; i < h.Skills.Count; i++)
                {
                    SkillDefinition sd = skills[h.Skills[i].Id];
                    sd.unlockLevel = i == 0 ? 1 : 5;
                    def.skills.Add(sd);
                }
                def.prefabAddress = "hunter_" + cls;
                db.classes.Add(def);
            }

            // Enemies: the three spawn tiers + the overtime Reclaimer
            foreach (var tier in new[] { Core.ProcGen.SpawnTier.Grunt, Core.ProcGen.SpawnTier.Brute, Core.ProcGen.SpawnTier.Elite })
            {
                MonsterSetup m = LaunchContent.Monster(tier);
                var e = ScriptableObject.CreateInstance<EnemyDefinition>();
                e.Initialize(m.DefinitionId, tier.ToString());
                e.stats = m.Stats; e.move = m.Move; e.attackRange = m.AttackRange; e.guardPips = m.GuardPips; e.spawnCost = (int)tier;
                e.prefabAddress = "enemy_" + tier.ToString().ToLowerInvariant();
                db.enemies.Add(e);
            }
            MonsterSetup r = MatchController.DefaultPursuer();
            var reclaimer = ScriptableObject.CreateInstance<EnemyDefinition>();
            reclaimer.Initialize("pursuer", "Reclaimer", "Overtime hunter-killer: reclaims relics from knocked-out hunters.");
            reclaimer.stats = r.Stats; reclaimer.move = r.Move; reclaimer.guardPips = r.GuardPips; reclaimer.brainId = r.BrainId;
            reclaimer.spawnCost = 0; reclaimer.prefabAddress = "enemy_reclaimer";
            db.enemies.Add(reclaimer);

            // Familiars (+ cosmetic color variants) and their eggs
            var familiars = new Dictionary<string, FamiliarDefinition>();
            foreach (string famId in LaunchContent.FamiliarIds)
            {
                var h = new HunterSetup();
                LaunchContent.EquipFamiliar(h, famId);
                var f = ScriptableObject.CreateInstance<FamiliarDefinition>();
                f.Initialize(famId, char.ToUpperInvariant(famId[0]) + famId.Substring(1));
                f.passiveBonus = h.Familiar.PassiveBonus;
                f.activeAbility = h.FamiliarActive != null ? skills[h.FamiliarActive.Id] : null;
                foreach (CardDef c in h.FamiliarCards) f.grantedCards.Add(CardFor(c));
                foreach (FamiliarColors.Variant v in FamiliarColors.Table)
                    f.colorVariants.Add(new FamiliarDefinition.ColorVariant { colorId = v.Id });
                f.prefabAddress = "familiar_" + famId;
                familiars[famId] = f;
                db.familiars.Add(f);
            }
            foreach (string eggId in LaunchContent.EggIds)
            {
                var egg = ScriptableObject.CreateInstance<EggDefinition>();
                egg.Initialize(eggId, eggId.Replace("egg_", "").ToUpperInvariant() + " egg");
                egg.stepsToHatch = 3;
                egg.outcomes.Add(new EggDefinition.Outcome { familiar = familiars[LaunchContent.FamiliarForEgg(eggId)], baseWeight = 100 });
                db.eggs.Add(egg);
            }

            // Ruleset presets shown on mode select / lobby
            db.rulesets.Add(Ruleset("Relic Race", RulesetConfig.RelicRace(), new Color(0.80f, 0.20f, 0.25f), 3, "Competitive", "Grab & Hold"));
            db.rulesets.Add(Ruleset("Bounty", RulesetConfig.Bounty(), new Color(0.80f, 0.20f, 0.25f), 3, "Competitive", "Most loot"));
            db.rulesets.Add(Ruleset("Grab & Escape", RulesetConfig.GrabAndEscape(), new Color(0.80f, 0.20f, 0.25f), 3, "Competitive", "Bank at exit"));
            db.rulesets.Add(Ruleset("Heist", RulesetConfig.RelicHeist(), new Color(0.80f, 0.20f, 0.25f), 3, "Competitive", "Experimental"));
            db.rulesets.Add(Ruleset("Expedition", RulesetConfig.Expedition(), new Color(0.20f, 0.65f, 0.65f), 1, "Co-op", "Shared loot"));
            db.rulesets.Add(Ruleset("Saga: Chapter 1", RulesetConfig.Saga(1), new Color(0.85f, 0.70f, 0.25f), 1, "Co-op", "Story"));

            db.BuildIndex();
            return db;
        }

        private static CardDefinition MakeCard(CardDef c)
        {
            var d = ScriptableObject.CreateInstance<CardDefinition>();
            d.Initialize(c.Id, Pretty(c.Id));
            d.type = c.Type; d.pips = c.Pips; d.rarity = c.Rarity; d.deckCost = c.DeckCost;
            d.classTag = c.ClassTag; d.isSignature = c.IsSignature; d.effectId = c.EffectId;
            return d;
        }

        private static SkillDefinition MakeSkill(SkillDef s)
        {
            var d = ScriptableObject.CreateInstance<SkillDefinition>();
            d.Initialize(s.Id, Pretty(s.Id));
            d.apCost = s.ApCost; d.cooldownRounds = s.CooldownRounds; d.targeting = s.Target; d.range = s.Range; d.magnitude = s.Magnitude;
            return d;
        }

        private static RulesetDefinition Ruleset(string name, RulesetConfig config, Color accent, int minPlayers, params string[] tags)
        {
            var d = ScriptableObject.CreateInstance<RulesetDefinition>();
            d.Initialize(config.Id, name);
            d.config = config; d.accent = accent; d.minPlayers = minPlayers; d.lobbyTags = tags;
            return d;
        }

        private static string Pretty(string id)
        {
            var words = id.Replace("fam_", "").Replace("gear_", "").Split('_');
            for (int i = 0; i < words.Length; i++) if (words[i].Length > 0) words[i] = char.ToUpperInvariant(words[i][0]) + words[i].Substring(1);
            return string.Join(" ", words);
        }
    }
}
