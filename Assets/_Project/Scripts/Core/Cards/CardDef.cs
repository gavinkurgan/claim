using System;

namespace Vaultbreakers.Core.Cards
{
    /// <summary>
    /// Every card is dual-use: play it for its ACTION, or play it face-down for MOVEMENT equal to its pips.
    /// That single dilemma ("do I spend my 6-Strike to reach the relic?") is the board-game heart of the design.
    /// </summary>
    public enum CardType : byte
    {
        Strike = 0,   // attack
        Guard = 1,    // reaction: reduce damage
        Counter = 2,  // reaction: beat the attack's pips to reflect damage, lose to take extra
        Dash = 3,     // reaction: evade; or proactive: move + ignore zone of control
        Trick = 4     // utility: traps, scans, steals, buffs (effect resolved by EffectId)
    }

    public enum CardRarity : byte { Common = 0, Uncommon = 1, Rare = 2, Epic = 3, Legendary = 4 }

    /// <summary>Where a card in a deck came from. Drives UI frames and what gets removed when gear is unequipped.</summary>
    public enum CardOrigin : byte { Base = 0, Equipment = 1, Familiar = 2, Drafted = 3, Curse = 4 }

    /// <summary>Immutable runtime card definition (built from a CardDefinition ScriptableObject).</summary>
    public sealed class CardDef
    {
        public readonly string Id;
        public readonly CardType Type;
        public readonly int Pips;          // 1..6
        public readonly CardRarity Rarity;
        public readonly int DeckCost;      // deck-building budget weight
        public readonly string ClassTag;   // null/empty = neutral (usable by every class)
        public readonly bool IsSignature;
        public readonly string EffectId;   // optional extra effect resolved by an effect registry

        public CardDef(string id, CardType type, int pips, CardRarity rarity = CardRarity.Common,
            int deckCost = 1, string classTag = null, bool isSignature = false, string effectId = null)
        {
            if (pips < 0 || pips > 9) throw new ArgumentOutOfRangeException(nameof(pips));
            Id = id;
            Type = type;
            Pips = pips;
            Rarity = rarity;
            DeckCost = deckCost;
            ClassTag = classTag;
            IsSignature = isSignature;
            EffectId = effectId;
        }

        public bool IsNeutral => string.IsNullOrEmpty(ClassTag);
        public bool IsReaction => Type == CardType.Guard || Type == CardType.Counter || Type == CardType.Dash;
        public override string ToString() => $"{Id}[{Type} {Pips}]";
    }

    /// <summary>A physical copy of a card inside a match. InstanceId is unique per match.</summary>
    public sealed class Card
    {
        public readonly int InstanceId;
        public readonly CardDef Def;
        public readonly CardOrigin Origin;

        public Card(int instanceId, CardDef def, CardOrigin origin = CardOrigin.Base)
        {
            InstanceId = instanceId;
            Def = def;
            Origin = origin;
        }

        public override string ToString() => $"#{InstanceId}:{Def}";
    }
}
