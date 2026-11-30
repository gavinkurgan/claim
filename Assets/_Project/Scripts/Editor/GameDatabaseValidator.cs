using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Skills;
using Vaultbreakers.Data;

namespace Vaultbreakers.EditorTools
{
    /// <summary>
    /// Content linting from the menu (and from CI via -executeMethod). Catches the data bugs that otherwise
    /// surface as "the game softlocked on turn 14": duplicate ids, illegal starter decks, empty loot tables.
    /// </summary>
    public static class GameDatabaseValidator
    {
        [MenuItem("Vaultbreakers/Validate Game Database")]
        public static void ValidateFromMenu()
        {
            int errors = Validate();
            if (errors == 0) Debug.Log("Game database OK.");
            else Debug.LogError($"Game database has {errors} problem(s). See console.");
        }

        /// <summary>CI entry point: Unity -batchmode -executeMethod Vaultbreakers.EditorTools.GameDatabaseValidator.ValidateForCI</summary>
        public static void ValidateForCI() => EditorApplication.Exit(Validate() == 0 ? 0 : 1);

        private static int Validate()
        {
            int errors = 0;
            string[] guids = AssetDatabase.FindAssets("t:GameDatabase");
            if (guids.Length != 1) { Debug.LogError($"Expected exactly one GameDatabase asset, found {guids.Length}."); return 1; }
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(AssetDatabase.GUIDToAssetPath(guids[0]));

            var seen = new HashSet<string>();
            foreach (DefinitionAsset a in db.All())
                if (!seen.Add(a.Id)) { Debug.LogError($"Duplicate id {a.Id}", a); errors++; }

            var issues = new List<DeckIssue>();
            foreach (ClassDefinition cls in db.classes)
            {
                var deck = new List<CardDef>();
                foreach (CardDefinition c in cls.starterDeck) if (c) deck.Add(c.Runtime);
                if (!DeckValidator.Validate(deck, cls.Id, DeckRules.Standard(), issues))
                {
                    foreach (DeckIssue i in issues) Debug.LogError($"[{cls.Id}] starter deck: {i}", cls);
                    errors += issues.Count;
                }
                foreach (SkillDefinition sk in cls.skills)
                    if (sk && !SkillEffects.TryGet(sk.Id, out _)) { Debug.LogError($"[{cls.Id}] skill '{sk.Id}' has no registered effect", sk); errors++; }
                if (string.IsNullOrEmpty(cls.prefabAddress)) { Debug.LogWarning($"[{cls.Id}] has no prefab address", cls); }
            }

            foreach (LootTableDefinition t in db.lootTables)
                if (t.entries.Count == 0) { Debug.LogError($"Loot table {t.Id} is empty", t); errors++; }

            return errors;
        }
    }
}
