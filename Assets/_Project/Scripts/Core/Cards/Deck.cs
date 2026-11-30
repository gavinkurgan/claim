using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Random;

namespace Vaultbreakers.Core.Cards
{
    /// <summary>
    /// A hunter's deck during a match: draw pile, hand, discard, and exhaust (removed for the run).
    /// Each deck owns a forked RNG stream so one player's shuffle never perturbs another's.
    /// </summary>
    public sealed class Deck
    {
        private readonly List<Card> _draw = new List<Card>(40);
        private readonly List<Card> _hand = new List<Card>(10);
        private readonly List<Card> _discard = new List<Card>(40);
        private readonly List<Card> _exhaust = new List<Card>(8);
        private readonly GameRandom _rng;

        public int HandLimit { get; set; } = 7;
        public int ReshuffleCount { get; private set; }

        public IReadOnlyList<Card> Hand => _hand;
        public int DrawCount => _draw.Count;
        public int DiscardCount => _discard.Count;
        public int ExhaustCount => _exhaust.Count;

        /// <summary>Raised when the discard is shuffled back in. Rules can hook this (e.g. add Fatigue).</summary>
        public event Action<Deck> Reshuffled;

        public Deck(IEnumerable<Card> cards, GameRandom rng)
        {
            _rng = rng ?? throw new ArgumentNullException(nameof(rng));
            _draw.AddRange(cards);
            _rng.Shuffle(_draw);
        }

        /// <summary>Draws until the hand holds <paramref name="targetHandSize"/> (capped by HandLimit). Returns cards drawn.</summary>
        public int DrawUpTo(int targetHandSize)
        {
            int target = Math.Min(targetHandSize, HandLimit);
            int drawn = 0;
            while (_hand.Count < target && TryDrawOne()) drawn++;
            return drawn;
        }

        public int Draw(int count)
        {
            int drawn = 0;
            for (int i = 0; i < count && _hand.Count < HandLimit; i++)
            {
                if (!TryDrawOne()) break;
                drawn++;
            }
            return drawn;
        }

        private bool TryDrawOne()
        {
            if (_draw.Count == 0)
            {
                if (_discard.Count == 0) return false;
                _draw.AddRange(_discard);
                _discard.Clear();
                _rng.Shuffle(_draw);
                ReshuffleCount++;
                Reshuffled?.Invoke(this);
            }
            int last = _draw.Count - 1;
            _hand.Add(_draw[last]); // draw from the end: O(1) removal
            _draw.RemoveAt(last);
            return true;
        }

        public Card FindInHand(int instanceId)
        {
            for (int i = 0; i < _hand.Count; i++)
                if (_hand[i].InstanceId == instanceId) return _hand[i];
            return null;
        }

        /// <summary>Moves a card from hand to discard (normal play). Returns false if not in hand.</summary>
        public bool Play(int instanceId)
        {
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_hand[i].InstanceId != instanceId) continue;
                Card c = _hand[i];
                _hand.RemoveAt(i);
                if (c.Origin == CardOrigin.Curse) _exhaust.Add(c); // curses leave once played
                else _discard.Add(c);
                return true;
            }
            return false;
        }

        public bool Exhaust(int instanceId)
        {
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_hand[i].InstanceId != instanceId) continue;
                _exhaust.Add(_hand[i]);
                _hand.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// <summary>Shuffles a card into the draw pile (e.g. a monster's Curse, or a card drafted mid-run).</summary>
        public void ShuffleIn(Card card)
        {
            int at = _rng.Range(0, _draw.Count + 1);
            _draw.Insert(at, card);
        }

        public void DiscardHand()
        {
            _discard.AddRange(_hand);
            _hand.Clear();
        }

        /// <summary>Discards down to the hand limit, keeping the highest-value cards (used by auto-play).</summary>
        public void TrimToLimitAuto()
        {
            while (_hand.Count > HandLimit)
            {
                int worst = 0;
                for (int i = 1; i < _hand.Count; i++)
                    if (_hand[i].Def.Pips < _hand[worst].Def.Pips) worst = i;
                _discard.Add(_hand[worst]);
                _hand.RemoveAt(worst);
            }
        }

        public int TotalCards => _draw.Count + _hand.Count + _discard.Count + _exhaust.Count;

        private Deck(GameRandom rng) { _rng = rng; }

        /// <summary>
        /// Pip histogram of cards of <paramref name="type"/> an opponent cannot rule out: everything not yet seen in the
        /// discard/exhaust piles (draw pile + hand). This is public information by card counting, NOT the hidden hand.
        /// </summary>
        public int UnseenPips(CardType type, int[] histogram)
        {
            Array.Clear(histogram, 0, histogram.Length);
            int n = 0;
            for (int i = 0; i < _draw.Count; i++) n += Count(_draw[i], type, histogram);
            for (int i = 0; i < _hand.Count; i++) n += Count(_hand[i], type, histogram);
            return n;
        }

        private static int Count(Card c, CardType type, int[] h)
        {
            if (c.Def.Type != type || c.Def.Pips >= h.Length) return 0;
            h[c.Def.Pips]++;
            return 1;
        }

        /// <summary>Deep copy (cards are immutable and shared). Used by AI look-ahead.</summary>
        public Deck Clone()
        {
            var d = new Deck(new GameRandom(_rng.GetState())) { HandLimit = HandLimit, ReshuffleCount = ReshuffleCount };
            d._draw.AddRange(_draw); d._hand.AddRange(_hand); d._discard.AddRange(_discard); d._exhaust.AddRange(_exhaust);
            return d;
        }
    }
}
