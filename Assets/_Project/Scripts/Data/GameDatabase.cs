using System.Collections.Generic;
using UnityEngine;

namespace Vaultbreakers.Data
{
    /// <summary>
    /// Single registry of all definitions, id → asset. Small text-only data (cards, items, rules) is loaded up
    /// front (a few hundred KB); heavy assets (meshes, textures, audio) are referenced by Addressable key only.
    /// That split keeps Switch memory predictable and boot fast.
    /// </summary>
    [CreateAssetMenu(menuName = "Vaultbreakers/Game Database", fileName = "GameDatabase")]
    public sealed class GameDatabase : ScriptableObject
    {
        public List<CardDefinition> cards = new List<CardDefinition>();
        public List<ClassDefinition> classes = new List<ClassDefinition>();
        public List<ItemDefinition> items = new List<ItemDefinition>();
        public List<EnemyDefinition> enemies = new List<EnemyDefinition>();
        public List<FamiliarDefinition> familiars = new List<FamiliarDefinition>();
        public List<EggDefinition> eggs = new List<EggDefinition>();
        public List<LootTableDefinition> lootTables = new List<LootTableDefinition>();
        public List<RulesetDefinition> rulesets = new List<RulesetDefinition>();

        private Dictionary<string, DefinitionAsset> _byId;

        public T Get<T>(string id) where T : DefinitionAsset
        {
            if (_byId == null) BuildIndex();
            return id != null && _byId.TryGetValue(id, out DefinitionAsset a) ? a as T : null;
        }

        public void BuildIndex()
        {
            _byId = new Dictionary<string, DefinitionAsset>(512);
            AddAll(cards); AddAll(classes); AddAll(items); AddAll(enemies);
            AddAll(familiars); AddAll(eggs); AddAll(lootTables); AddAll(rulesets);
        }

        private void AddAll<T>(List<T> list) where T : DefinitionAsset
        {
            foreach (T a in list)
            {
                if (!a) continue;
                if (_byId.ContainsKey(a.Id)) Debug.LogError($"Duplicate definition id '{a.Id}' ({a.name})", a);
                else _byId.Add(a.Id, a);
            }
        }

        public IEnumerable<DefinitionAsset> All()
        {
            if (_byId == null) BuildIndex();
            return _byId.Values;
        }
    }
}
