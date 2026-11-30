using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Runtime.Board;

namespace Vaultbreakers.Runtime.UI
{
    /// <summary>
    /// The awaited seat's hand along the bottom of the screen. Each card has two buttons: its ACTION (card face) and
    /// MOVE (the pip badge) — the dual-use choice is always one click away.
    /// Rivalry hides the hand face-down until the seat holds Peek (honour-system hidden hands, docs/03 §5.2).
    /// Lives on its own Canvas so card animations never rebuild the static HUD canvas (Switch perf).
    /// </summary>
    public sealed class HandView : MonoBehaviour
    {
        [System.Serializable]
        public sealed class CardSlot
        {
            public GameObject root;
            public Button actionButton;
            public Button moveButton;
            public Image frame;
            public TMP_Text pips;
            public TMP_Text typeLabel;
            public GameObject faceDown;
        }

        [SerializeField] private GameObject content;              // toggled; this component stays enabled
        [SerializeField] private MatchRunner runner;
        [SerializeField] private BoardController board;
        [SerializeField] private CardSlot[] slots = new CardSlot[7]; // hand limit 7: pre-built, never instantiated
        [SerializeField] private TMP_Text apLabel;
        [SerializeField] private InputActionReference peek; // hold to see your own face-down hand (Rivalry)
        [Tooltip("Generated card frames by CardType order: Strike, Guard, Counter, Dash, Trick")]
        [SerializeField] private Sprite[] typeFrames = new Sprite[5];
        [SerializeField] private Sprite cardBack;
        [SerializeField] private Color strike = new Color(0.86f, 0.27f, 0.25f), guard = new Color(0.30f, 0.70f, 0.38f),
            counter = new Color(0.58f, 0.35f, 0.80f), dash = new Color(0.25f, 0.55f, 0.90f), trick = new Color(0.90f, 0.72f, 0.25f);

        private bool _peeking;

        private void Awake()
        {
            runner.DecisionChanged += OnDecision;
            runner.StateChanged += Rebuild;
            if (peek != null)
            {
                peek.action.performed += ctx => OnPeek(ctx, true);
                peek.action.canceled += ctx => OnPeek(ctx, false);
                peek.action.Enable();
            }
            for (int i = 0; i < slots.Length; i++)
            {
                int index = i;
                slots[i].actionButton.onClick.AddListener(() => OnCard(index, asMovement: false));
                slots[i].moveButton.onClick.AddListener(() => OnCard(index, asMovement: true));
            }
        }

        private void OnDestroy()
        {
            runner.DecisionChanged -= OnDecision;
            runner.StateChanged -= Rebuild;
        }

        private void OnDecision(AwaitingInput _) => Rebuild();

        private void OnPeek(InputAction.CallbackContext ctx, bool down)
        {
            AwaitingInput a = runner.Match != null ? runner.Match.Awaiting : default;
            if (a.Kind == InputKind.Turn && runner.Players.DeviceControlsSeat(ctx.control.device, a.PlayerIndex)) SetPeeking(down);
        }

        /// <summary>Hooked to the Peek action (hold): only meaningful in Rivalry.</summary>
        public void SetPeeking(bool peeking) { _peeking = peeking; Rebuild(); }

        private void OnCard(int index, bool asMovement)
        {
            Unit u = runner.Match?.CurrentHunter;
            if (u?.Deck == null || index >= u.Deck.Hand.Count) return;
            Card c = u.Deck.Hand[index];
            if (!asMovement && c.Def.Type == CardType.Trick) board.SelectTrick(c); // play the Trick for its effect
            else board.SelectCard(c, asMovement);
        }

        private void Rebuild()
        {
            MatchController m = runner.Match;
            AwaitingInput a = m != null ? m.Awaiting : default;
            bool show = a.Kind == InputKind.Turn && !a.IsBot;
            content.SetActive(show);
            if (!show) return;

            Unit u = m.State.Find(a.UnitId);
            IReadOnlyList<Card> hand = u.Deck.Hand;
            bool hidden = m.State.Rules.Family == ModeFamily.Rivalry && !_peeking;
            for (int i = 0; i < slots.Length; i++)
            {
                CardSlot s = slots[i];
                bool has = i < hand.Count;
                s.root.SetActive(has);
                if (!has) continue;
                Card c = hand[i];
                s.faceDown.SetActive(hidden);
                s.pips.SetText("{0}", c.Def.Pips);
                s.typeLabel.SetText(c.Def.Type.ToString().ToUpperInvariant());
                Sprite frameSprite = typeFrames != null && (int)c.Def.Type < typeFrames.Length ? typeFrames[(int)c.Def.Type] : null;
                s.frame.sprite = frameSprite;
                s.frame.color = frameSprite != null ? Color.white : ColorFor(c.Def.Type);
                if (cardBack != null && s.faceDown.TryGetComponent(out Image back)) { back.sprite = cardBack; back.color = Color.white; }
                // Hidden-commit: Strikes are chosen secretly in the exchange, never by highlighting a card in the shared hand.
                bool hiddenStrike = m.State.Rules.HiddenCommit && c.Def.Type == CardType.Strike;
                bool usableTrick = c.Def.Type == CardType.Trick && !string.IsNullOrEmpty(c.Def.EffectId);
                s.actionButton.gameObject.SetActive(!hiddenStrike && (c.Def.Type == CardType.Strike || usableTrick));
                s.actionButton.interactable = u.ApRemaining > 0;
                s.moveButton.interactable = u.ApRemaining > 0;
            }
            apLabel.SetText("AP {0}", u.ApRemaining);
        }

        private Color ColorFor(CardType t)
        {
            switch (t)
            {
                case CardType.Strike: return strike;
                case CardType.Guard: return guard;
                case CardType.Counter: return counter;
                case CardType.Dash: return dash;
                default: return trick;
            }
        }
    }
}
