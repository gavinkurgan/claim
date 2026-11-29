using System;
using System.Collections.Generic;

namespace Vaultbreakers.Core.Cards
{
    /// <summary>
    /// Deck-building constraints. Five independent levers, each closing a specific degenerate strategy:
    ///  - Size window       → stops thin decks that always draw the best card.
    ///  - Point budget      → strong cards cost more; you cannot take only the best ones.
    ///  - Pip ceiling       → stops "all 6s" decks (high pips = better movement AND better actions).
    ///  - Type minimums     → every deck can still move, defend and react; no glass-cannon lockouts.
    ///  - Copy limits       → by rarity; Legendaries are singletons.
    /// Modes choose a preset: Sealed (starter decks only), Standard (these rules), Open (relaxed, co-op only).
    /// </summary>
    [Serializable]
    public sealed class DeckRules
    {
        public int MinSize = 24;
        public int MaxSize = 30;
        public int PointBudget = 40;
        public int MaxTotalPips = 100;   // avg ≈ 3.3–4.2 pips depending on size
        public int MinGuardOrCounter = 6;
        public int MinDash = 3;
        public int MinStrike = 6;
        public int MaxCopiesCommon = 3;
        public int MaxCopiesUncommon = 3;
        public int MaxCopiesRare = 2;
        public int MaxCopiesEpic = 1;
        public int MaxLegendaries = 1;
        public bool RequireSignature = true;

        public static DeckRules Standard() => new DeckRules();

        /// <summary>Budget grows with hunter level, capped so veterans gain options, not raw power.</summary>
        public static int BudgetForLevel(int level) => 30 + Math.Min(level, 20) / 2 * 2; // 30 → 50 at Lv20

        public int MaxCopiesFor(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Common: return MaxCopiesCommon;
                case CardRarity.Uncommon: return MaxCopiesUncommon;
                case CardRarity.Rare: return MaxCopiesRare;
                case CardRarity.Epic: return MaxCopiesEpic;
                default: return 1;
            }
        }
    }

    public enum DeckIssueCode
    {
        TooFewCards, TooManyCards, OverBudget, OverPipCeiling, TooFewDefensive, TooFewDash,
        TooFewStrike, TooManyCopies, TooManyLegendaries, MissingSignature, MultipleSignatures, WrongClass
    }

    public readonly struct DeckIssue
    {
        public readonly DeckIssueCode Code;
        public readonly string Detail;
        public DeckIssue(DeckIssueCode code, string detail) { Code = code; Detail = detail; }
        public override string ToString() => $"{Code}: {Detail}";
    }

    public static class DeckValidator
    {
        /// <summary>
        /// Validates the player-built part of a deck. Equipment and familiar cards are added on top at match
        /// start and are NOT counted here: gear is balanced by item level, decks by these rules.
        /// </summary>
        public static bool Validate(IReadOnlyList<CardDef> deck, string classTag, DeckRules rules, List<DeckIssue> issues)
        {
            issues.Clear();
            int points = 0, pips = 0, defensive = 0, dash = 0, strike = 0, legendaries = 0, signatures = 0;
            var copies = new Dictionary<string, int>();

            for (int i = 0; i < deck.Count; i++)
            {
                CardDef c = deck[i];
                points += c.DeckCost;
                pips += c.Pips;
                if (c.Type == CardType.Guard || c.Type == CardType.Counter) defensive++;
                if (c.Type == CardType.Dash) dash++;
                if (c.Type == CardType.Strike) strike++;
                if (c.Rarity == CardRarity.Legendary) legendaries++;
                if (c.IsSignature) signatures++;
                if (!c.IsNeutral && c.ClassTag != classTag)
                    issues.Add(new DeckIssue(DeckIssueCode.WrongClass, $"{c.Id} belongs to {c.ClassTag}"));
                copies.TryGetValue(c.Id, out int n);
                copies[c.Id] = n + 1;
            }

            if (deck.Count < rules.MinSize) issues.Add(new DeckIssue(DeckIssueCode.TooFewCards, $"{deck.Count}/{rules.MinSize}"));
            if (deck.Count > rules.MaxSize) issues.Add(new DeckIssue(DeckIssueCode.TooManyCards, $"{deck.Count}/{rules.MaxSize}"));
            if (points > rules.PointBudget) issues.Add(new DeckIssue(DeckIssueCode.OverBudget, $"{points}/{rules.PointBudget}"));
            if (pips > rules.MaxTotalPips) issues.Add(new DeckIssue(DeckIssueCode.OverPipCeiling, $"{pips}/{rules.MaxTotalPips}"));
            if (defensive < rules.MinGuardOrCounter) issues.Add(new DeckIssue(DeckIssueCode.TooFewDefensive, $"{defensive}/{rules.MinGuardOrCounter}"));
            if (dash < rules.MinDash) issues.Add(new DeckIssue(DeckIssueCode.TooFewDash, $"{dash}/{rules.MinDash}"));
            if (strike < rules.MinStrike) issues.Add(new DeckIssue(DeckIssueCode.TooFewStrike, $"{strike}/{rules.MinStrike}"));
            if (legendaries > rules.MaxLegendaries) issues.Add(new DeckIssue(DeckIssueCode.TooManyLegendaries, $"{legendaries}/{rules.MaxLegendaries}"));
            if (rules.RequireSignature && signatures == 0) issues.Add(new DeckIssue(DeckIssueCode.MissingSignature, "add your class signature card"));
            if (signatures > 1) issues.Add(new DeckIssue(DeckIssueCode.MultipleSignatures, $"{signatures}"));

            for (int i = 0; i < deck.Count; i++)
            {
                CardDef c = deck[i];
                if (!copies.TryGetValue(c.Id, out int count)) continue;
                int max = rules.MaxCopiesFor(c.Rarity);
                if (count > max) issues.Add(new DeckIssue(DeckIssueCode.TooManyCopies, $"{c.Id} x{count} (max {max})"));
                copies.Remove(c.Id); // report each id once
            }

            return issues.Count == 0;
        }

        /// <summary>
        /// A single 0–100 "Power Rating" shown in deck builder and lobby so groups can see (and handicap)
        /// mismatched decks at a glance. Weighted average pips, rarity, and reaction coverage.
        /// </summary>
        public static int PowerRating(IReadOnlyList<CardDef> deck)
        {
            if (deck.Count == 0) return 0;
            float pipAvg = 0f, rarity = 0f, reactions = 0f;
            for (int i = 0; i < deck.Count; i++)
            {
                pipAvg += deck[i].Pips;
                rarity += (int)deck[i].Rarity;
                if (deck[i].IsReaction) reactions++;
            }
            pipAvg /= deck.Count;
            rarity /= deck.Count;
            float reactionRatio = reactions / deck.Count;
            float score = (pipAvg / 6f) * 55f + (rarity / 4f) * 30f + Math.Min(reactionRatio / 0.4f, 1f) * 15f;
            return (int)Math.Round(Math.Min(100f, score));
        }
    }
}
