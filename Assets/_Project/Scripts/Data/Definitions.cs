using System;
using System.Collections.Generic;
using UnityEngine;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Familiars;
using Vaultbreakers.Core.Loot;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Data
{
    /// <summary>
    /// Base for every designer-authored asset. The string Id (not the asset name, not a GUID) is what saves,
    /// command logs and loot tables reference — renaming a file never breaks a save.
    /// </summary>
    public abstract class DefinitionAsset : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField, TextArea] private string description;

        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;

        /// <summary>Used by CatalogDatabaseBuilder / the asset generator to stamp identity onto generated definitions.</summary>
        public void Initialize(string newId, string newDisplayName, string newDescription = null)
        {
            id = newId;
            displayName = newDisplayName;
            description = newDescription;
            name = newDisplayName;
        }

#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(id)) id = name.ToLowerInvariant().Replace(' ', '_');
        }
#endif
    }

    [CreateAssetMenu(menuName = "Vaultbreakers/Card", fileName = "Card_")]
    public sealed class CardDefinition : DefinitionAsset
    {
        public CardType type;
        [Range(1, 6)] public int pips = 3;
        public CardRarity rarity;
        [Min(0)] public int deckCost = 1;
        [Tooltip("Empty = neutral card any class may use")] public string classTag;
        public bool isSignature;
        [Tooltip("Optional extra effect key resolved by the effect registry (e.g. 'apply_poison_2')")] public string effectId;
        public Sprite icon; // tiny UI sprite: lives in the UI atlas, so a direct reference is fine

        [NonSerialized] private CardDef _runtime;
        /// <summary>Immutable runtime twin. Built once; the simulation never touches ScriptableObjects.</summary>
        public CardDef Runtime => _runtime ??= new CardDef(Id, type, pips, rarity, deckCost, classTag, isSignature, effectId);
    }

    [CreateAssetMenu(menuName = "Vaultbreakers/Skill", fileName = "Skill_")]
    public sealed class SkillDefinition : DefinitionAsset
    {
        [Range(0, 2)] public int apCost = 1;
        [Range(1, 6)] public int cooldownRounds = 3;
        public SkillTarget targeting;
        [Range(0, 6)] public int range = 1;
        [Tooltip("Effect-specific number: damage for Shield Bash, shield for Rally…")] public int magnitude;
        public int unlockLevel = 1;
        public Sprite icon;

        [NonSerialized] private SkillDef _runtime;
        /// <summary>The asset Id must match a key in Core.Skills.SkillEffects (validated by the editor tool).</summary>
        public SkillDef Runtime => _runtime ??= new SkillDef(Id, apCost, cooldownRounds, targeting, range, magnitude);
    }

    [CreateAssetMenu(menuName = "Vaultbreakers/Hunter Class", fileName = "Class_")]
    public sealed class ClassDefinition : DefinitionAsset
    {
        public Stats baseStats = new Stats { MaxHp = 28, Attack = 1, Defense = 1, Agility = 1, ActionPoints = 2, Carry = 3 };
        [Range(1, 4)] public int attackRange = 1;
        public Color classColor = Color.white;
        public CardDefinition signatureCard;
        public List<CardDefinition> starterDeck = new List<CardDefinition>();
        public List<SkillDefinition> skills = new List<SkillDefinition>();
        public string passiveId;
        [Tooltip("Addressable key of the hunter prefab (loaded on demand, never hard-referenced)")]
        public string prefabAddress;
    }

    public enum EquipSlot { Weapon, Armor, Trinket, Familiar }

    [CreateAssetMenu(menuName = "Vaultbreakers/Item", fileName = "Item_")]
    public sealed class ItemDefinition : DefinitionAsset
    {
        public EquipSlot slot;
        public ItemRarity rarity;
        [Range(1, 30)] public int itemLevel = 1;
        public Stats statBonus;
        [Tooltip("Cards this item shuffles into your deck while equipped (weapons: 2–3, armor: 1–2, trinkets: 0–1)")]
        public List<CardDefinition> grantedCards = new List<CardDefinition>();
        public int sellValue = 10;
        public bool isRelic;
        public bool isCursed;
        public Sprite icon;
    }

    [CreateAssetMenu(menuName = "Vaultbreakers/Enemy", fileName = "Enemy_")]
    public sealed class EnemyDefinition : DefinitionAsset
    {
        public Stats stats = new Stats { MaxHp = 6 };
        [Range(0, 6)] public int move = 3;
        [Range(1, 4)] public int attackRange = 1;
        [Range(0, 6)] public int guardPips;
        public string brainId = "default";
        public int spawnCost = 1;
        public LootTableDefinition dropTable;
        public string prefabAddress;
    }

    [CreateAssetMenu(menuName = "Vaultbreakers/Familiar", fileName = "Familiar_")]
    public sealed class FamiliarDefinition : DefinitionAsset
    {
        public Element element;
        public Stats passiveBonus;
        public SkillDefinition activeAbility;
        public List<CardDefinition> grantedCards = new List<CardDefinition>(2);
        public FamiliarDefinition evolvesInto;
        public string prefabAddress;

        /// <summary>Cosmetic color variants: a palette texture swap per FamiliarColors id ("natural", "dusk", … "gilded").</summary>
        [Serializable]
        public struct ColorVariant
        {
            public string colorId;
            public Texture2D palette;      // replaces the shared palette on this familiar's material only
            public GameObject extraVfx;    // optional: sparkle trail for Epic/Legendary
        }
        public List<ColorVariant> colorVariants = new List<ColorVariant>();

        [NonSerialized] private FamiliarDef _runtime;
        public FamiliarDef Runtime
        {
            get
            {
                if (_runtime != null) return _runtime;
                _runtime = new FamiliarDef(Id)
                {
                    PassiveBonus = passiveBonus, Element = element,
                    ActiveAbilityId = activeAbility ? activeAbility.Id : null,
                    ActiveCooldownRounds = activeAbility ? activeAbility.cooldownRounds : 3,
                    EvolvesInto = evolvesInto ? evolvesInto.Id : null
                };
                foreach (CardDefinition c in grantedCards) if (c) _runtime.GrantedCardIds.Add(c.Id);
                return _runtime;
            }
        }
    }

    [CreateAssetMenu(menuName = "Vaultbreakers/Egg", fileName = "Egg_")]
    public sealed class EggDefinition : DefinitionAsset
    {
        [Serializable]
        public struct Outcome
        {
            public FamiliarDefinition familiar;
            public Element affinity;
            [Min(1)] public int baseWeight;
        }

        [Min(1)] public int stepsToHatch = 3;
        public List<Outcome> outcomes = new List<Outcome>();

        public EggDef ToRuntime()
        {
            var def = new EggDef(Id, stepsToHatch);
            foreach (Outcome o in outcomes)
                if (o.familiar) def.Outcomes.Add(new HatchOutcome { FamiliarId = o.familiar.Id, Affinity = o.affinity, BaseWeight = o.baseWeight });
            return def;
        }
    }

    [CreateAssetMenu(menuName = "Vaultbreakers/Loot Table", fileName = "Loot_")]
    public sealed class LootTableDefinition : DefinitionAsset
    {
        [Serializable]
        public struct Entry
        {
            public LootEntryKind kind;
            public ItemDefinition item;
            public LootTableDefinition table;
            [Min(0)] public int weight;
            [Min(0)] public int minCount;
            [Min(0)] public int maxCount;
            [Min(0)] public int minDepth;
            public string pityKey;
        }

        [Min(1)] public int rolls = 1;
        public List<Entry> entries = new List<Entry>();

        public LootTable ToRuntime() => Build(new Dictionary<LootTableDefinition, LootTable>());

        private LootTable Build(Dictionary<LootTableDefinition, LootTable> built)
        {
            if (built.TryGetValue(this, out LootTable existing)) return existing; // shared + cycle-safe
            var t = new LootTable(Id, rolls);
            built[this] = t;
            foreach (Entry e in entries)
            {
                t.Add(new LootEntry
                {
                    Kind = e.kind, ItemId = e.item ? e.item.Id : null, Rarity = e.item ? e.item.rarity : ItemRarity.Common,
                    Table = e.table ? e.table.Build(built) : null, Weight = e.weight,
                    MinCount = Mathf.Max(1, e.minCount), MaxCount = Mathf.Max(e.minCount, e.maxCount),
                    MinDepth = e.minDepth, PityKey = string.IsNullOrEmpty(e.pityKey) ? null : e.pityKey
                });
            }
            return t;
        }
    }

    /// <summary>A preset shown on the mode-select screen. Family drives colour, icon, music and lobby copy.</summary>
    [CreateAssetMenu(menuName = "Vaultbreakers/Ruleset Preset", fileName = "Ruleset_")]
    public sealed class RulesetDefinition : DefinitionAsset
    {
        public Sprite icon;
        public Color accent = Color.white;
        [Tooltip("Rivalry presets: 3 (bots count). Co-op: 1.")]
        [Range(1, 6)] public int minPlayers = 3;
        [Range(1, 6)] public int maxPlayers = 6;
        public string[] lobbyTags = { "Competitive", "PvP" };
        public RulesetConfig config = new RulesetConfig();

        /// <summary>Copy so lobby mutator tweaks never write back into the asset.</summary>
        public RulesetConfig CreateConfig() => JsonUtility.FromJson<RulesetConfig>(JsonUtility.ToJson(config));
    }
}
