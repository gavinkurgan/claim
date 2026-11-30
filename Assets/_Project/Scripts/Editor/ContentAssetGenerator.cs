using System.IO;
using UnityEditor;
using UnityEngine;
using Vaultbreakers.Data;

namespace Vaultbreakers.EditorTools
{
    /// <summary>
    /// "Vaultbreakers → Generate Content Assets": writes every definition built from Core.Content.LaunchContent as a real
    /// ScriptableObject under Assets/_Project/Data/Generated (overwriting the previous generation), plus GameDatabase.asset.
    /// Designers can then tweak assets in the Inspector; re-running regenerates from code (the source of truth).
    /// </summary>
    public static class ContentAssetGenerator
    {
        public const string Root = "Assets/_Project/Data/Generated";

        [MenuItem("Vaultbreakers/Generate Content Assets")]
        public static void GenerateFromMenu()
        {
            GameDatabase db = Generate();
            Selection.activeObject = db;
            Debug.Log($"Generated {db.cards.Count} cards, {db.classes.Count} classes, {db.familiars.Count} familiars, " +
                      $"{db.eggs.Count} eggs, {db.enemies.Count} enemies, {db.rulesets.Count} rulesets → {Root}");
        }

        public static GameDatabase Generate()
        {
            if (AssetDatabase.IsValidFolder(Root)) AssetDatabase.DeleteAsset(Root);
            EnsureFolder(Root);
            foreach (string sub in new[] { "Cards", "Skills", "Classes", "Enemies", "Familiars", "Eggs", "Rulesets" }) EnsureFolder($"{Root}/{sub}");

            GameDatabase db = CatalogDatabaseBuilder.Build();
            foreach (CardDefinition c in db.cards) Save(c, "Cards");
            foreach (ClassDefinition c in db.classes)
            {
                foreach (SkillDefinition s in c.skills) if (!AssetDatabase.Contains(s)) Save(s, "Skills");
                foreach (CardDefinition card in c.starterDeck) if (!AssetDatabase.Contains(card)) Save(card, "Cards");
                Save(c, "Classes");
            }
            foreach (EnemyDefinition e in db.enemies) Save(e, "Enemies");
            foreach (FamiliarDefinition f in db.familiars)
            {
                if (f.activeAbility != null && !AssetDatabase.Contains(f.activeAbility)) Save(f.activeAbility, "Skills");
                foreach (CardDefinition card in f.grantedCards) if (!AssetDatabase.Contains(card)) Save(card, "Cards");
                Save(f, "Familiars");
            }
            foreach (EggDefinition e in db.eggs) Save(e, "Eggs");
            foreach (RulesetDefinition r in db.rulesets) Save(r, "Rulesets");
            AssetDatabase.CreateAsset(db, $"{Root}/GameDatabase.asset");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return AssetDatabase.LoadAssetAtPath<GameDatabase>($"{Root}/GameDatabase.asset");
        }

        private static void Save(DefinitionAsset asset, string folder)
        {
            string file = string.Join("_", asset.Id.Split(Path.GetInvalidFileNameChars()));
            AssetDatabase.CreateAsset(asset, $"{Root}/{folder}/{file}.asset");
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
