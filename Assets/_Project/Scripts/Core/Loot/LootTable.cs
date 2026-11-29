using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Random;

namespace Vaultbreakers.Core.Loot
{
    public enum LootEntryKind : byte { Nothing, Item, Gold, Table }

    public enum ItemRarity : byte { Common, Uncommon, Rare, Epic, Legendary }

    [Serializable]
    public sealed class LootEntry
    {
        public LootEntryKind Kind;
        public string ItemId;          // Item
        public ItemRarity Rarity;      // Item: used by luck scaling
        public LootTable Table;        // Table: nested roll
        public int Weight = 100;
        public int MinCount = 1;
        public int MaxCount = 1;
        public int MinDepth;           // entry only exists from this floor tier on
        public string PityKey;         // optional: guaranteed-eventually drops (eggs)
    }

    public struct LootContext
    {
        public int Depth;         // floor tier 1..N
        public float Luck;        // 0 = normal; +0.25 per Luck point; Greed status adds 0.5
        public int PlayerCount;
    }

    public struct LootDrop
    {
        public string ItemId;     // null for gold
        public int Gold;
        public ItemRarity Rarity;
    }

    /// <summary>
    /// Weighted, nestable loot table.
    /// Luck shifts weight toward rarer entries: weight × (1 + luck × rarityIndex × 0.5), so luck never creates
    /// items out of nothing — it reshapes the existing distribution (easy to reason about when balancing).
    /// Nested tables let one "Chest_T2" table reference "Weapons_T2", "Eggs", "Gold_T2"... without duplication.
    /// </summary>
    [Serializable]
    public sealed class LootTable
    {
        public string Id;
        public int Rolls = 1;
        public readonly List<LootEntry> Entries = new List<LootEntry>();
        private readonly List<int> _weights = new List<int>(16); // scratch, avoids GC per roll

        public LootTable(string id, int rolls = 1) { Id = id; Rolls = rolls; }

        public LootTable Add(LootEntry e) { Entries.Add(e); return this; }

        public void Roll(GameRandom rng, LootContext ctx, PityTracker pity, List<LootDrop> results, int recursion = 0)
        {
            if (recursion > 4) return; // guard against accidental cycles in authored data
            for (int r = 0; r < Rolls; r++) RollOnce(rng, ctx, pity, results, recursion);
        }

        private void RollOnce(GameRandom rng, LootContext ctx, PityTracker pity, List<LootDrop> results, int recursion)
        {
            _weights.Clear();
            for (int i = 0; i < Entries.Count; i++)
            {
                LootEntry e = Entries[i];
                if (ctx.Depth < e.MinDepth) { _weights.Add(0); continue; }
                float w = e.Weight;
                if (e.Kind == LootEntryKind.Item) w *= 1f + ctx.Luck * (int)e.Rarity * 0.5f;
                if (e.PityKey != null && pity != null) w *= pity.WeightMultiplier(e.PityKey);
                _weights.Add((int)Math.Round(w));
            }

            int idx = rng.WeightedIndex(_weights);
            if (idx < 0) return;
            LootEntry chosen = Entries[idx];

            // Pity bookkeeping: entries with a key that were NOT chosen get closer to guaranteed.
            if (pity != null)
                for (int i = 0; i < Entries.Count; i++)
                {
                    string key = Entries[i].PityKey;
                    if (key == null || _weights[i] == 0) continue;
                    if (i == idx) pity.Reset(key); else pity.Fail(key);
                }

            int count = rng.Range(chosen.MinCount, chosen.MaxCount + 1);
            switch (chosen.Kind)
            {
                case LootEntryKind.Item:
                    for (int c = 0; c < count; c++) results.Add(new LootDrop { ItemId = chosen.ItemId, Rarity = chosen.Rarity });
                    break;
                case LootEntryKind.Gold:
                    int gold = (int)Math.Round(count * (1f + 0.35f * (ctx.Depth - 1)));
                    results.Add(new LootDrop { Gold = gold });
                    break;
                case LootEntryKind.Table:
                    for (int c = 0; c < count; c++) chosen.Table?.Roll(rng, ctx, pity, results, recursion + 1);
                    break;
            }
        }
    }

    /// <summary>
    /// Bad-luck protection for exciting-but-rare drops (eggs, legendaries). Each miss multiplies the weight;
    /// after <see cref="HardPity"/> misses the weight becomes overwhelming. Persisted in the profile save.
    /// </summary>
    [Serializable]
    public sealed class PityTracker
    {
        public float StepMultiplier = 0.25f; // +25% weight per miss
        public int HardPity = 25;
        private readonly Dictionary<string, int> _misses = new Dictionary<string, int>();

        public float WeightMultiplier(string key)
        {
            _misses.TryGetValue(key, out int m);
            return m >= HardPity ? 1000f : 1f + m * StepMultiplier;
        }

        public void Fail(string key) { _misses.TryGetValue(key, out int m); _misses[key] = m + 1; }
        public void Reset(string key) => _misses[key] = 0;
        public int Misses(string key) { _misses.TryGetValue(key, out int m); return m; }
        public Dictionary<string, int> Snapshot() => new Dictionary<string, int>(_misses);
        public void Restore(Dictionary<string, int> data) { _misses.Clear(); foreach (var kv in data) _misses[kv.Key] = kv.Value; }
    }
}
