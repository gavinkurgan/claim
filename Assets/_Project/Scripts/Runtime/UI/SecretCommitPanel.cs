using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Runtime.Input;

namespace Vaultbreakers.Runtime.UI
{
    /// <summary>
    /// One player's secret choice in a hidden-commit exchange, readable only by that player on a shared screen.
    ///  - Cards are shown face-DOWN with no button glyphs, so onlookers see nothing.
    ///  - While the owner HOLDS Peek on their own controller, cards flip face-up and each shows the physical button
    ///    it is bound to this exchange. The binding is reshuffled every exchange (Core.Match.ButtonMap), so watching
    ///    which button was pressed reveals nothing about which card was chosen.
    ///  - Any mapped button locks in. Every lock-in looks and sounds identical ("LOCKED ✓"). The choice is kept as a
    ///    salted Commitment and verified at reveal.
    /// Lives in the owner's screen corner (seat colour frame); up to two panels are open at once (attacker + defender).
    /// </summary>
    public sealed class SecretCommitPanel : MonoBehaviour
    {
        [Serializable]
        public sealed class SlotView
        {
            public GameObject root;
            public GameObject back;      // shown to everyone
            public GameObject face;      // only while the owner peeks
            public TMP_Text pips;
            public TMP_Text type;
            public Image buttonGlyph;    // the shuffled button for this card (owner-only; optional sprite)
            public TMP_Text buttonLabel; // text fallback: "A · 1", "B · 2" … (prototype)
        }

        [SerializeField] private GameObject content;
        [SerializeField] private TMP_Text header;
        [SerializeField] private GameObject lockedBadge;
        [SerializeField] private SlotView[] slots = new SlotView[6];
        [Tooltip("Physical buttons in ButtonMap order: South, East, West, North, LeftShoulder, RightShoulder (keyboard: 1–6).")]
        [SerializeField] private InputActionReference[] buttons = new InputActionReference[6];
        [SerializeField] private InputActionReference peek;
        [SerializeField] private Sprite[] glyphsForButton = new Sprite[6]; // per platform glyph set swapped at runtime
        [SerializeField] private string[] buttonNames = { "A · 1", "B · 2", "X · 3", "Y · 4", "L · 5", "R · 6" };
        [SerializeField] private Sprite[] typeFrames = new Sprite[5]; // generated card frames (Strike, Guard, Counter, Dash, Trick)
        [SerializeField] private Sprite cardBack;

        private LocalPlayerRegistry _seats;
        private int _seat = -1;
        private readonly List<int> _choices = new List<int>(6); // card instance ids; -1 = "take it"
        private ButtonMap _map;
        private bool _locked;
        private bool _peeking;
        private Action<int, Commitment> _onLocked;

        public bool IsOpen => content.activeSelf;
        public bool Locked => _locked;

        private void Awake()
        {
            for (int b = 0; b < buttons.Length; b++)
            {
                int index = b;
                if (buttons[b] == null) continue;
                buttons[b].action.performed += ctx => OnButton(ctx, index);
                buttons[b].action.Enable();
            }
            if (peek != null)
            {
                peek.action.performed += ctx => SetPeek(ctx, true);
                peek.action.canceled += ctx => SetPeek(ctx, false);
                peek.action.Enable();
            }
            content.SetActive(false);
        }

        /// <param name="choices">Eligible cards in hand (Strikes for the attacker; Guard/Counter/Dash for the defender).</param>
        /// <param name="includeTakeIt">Defender option to keep their cards (bound to a button like any card).</param>
        public void Begin(LocalPlayerRegistry seats, int seat, string title, IReadOnlyList<Card> choices, bool includeTakeIt,
            Action<int, Commitment> onLocked)
        {
            _seats = seats;
            _seat = seat;
            _onLocked = onLocked;
            _locked = false;
            _peeking = false;
            _choices.Clear();
            foreach (Card c in choices) if (_choices.Count < slots.Length - (includeTakeIt ? 1 : 0)) _choices.Add(c.InstanceId);
            if (includeTakeIt) _choices.Add(-1);

            // Presentation-only randomness (never the simulation RNG).
            _map = ButtonMap.Create(buttons.Length, _choices.Count, (ulong)UnityEngine.Random.Range(1, int.MaxValue));

            _title = title;
            _lastShownSecond = -1;
            header.SetText(title);
            lockedBadge.SetActive(false);
            for (int i = 0; i < slots.Length; i++)
            {
                bool used = i < _choices.Count;
                slots[i].root.SetActive(used);
                if (!used) continue;
                Card c = FindCard(choices, _choices[i]);
                if (cardBack != null && slots[i].back.TryGetComponent(out Image backImage)) { backImage.sprite = cardBack; backImage.color = Color.white; }
                if (slots[i].face.TryGetComponent(out Image faceImage))
                {
                    Sprite frame = c != null && typeFrames != null && (int)c.Def.Type < typeFrames.Length ? typeFrames[(int)c.Def.Type] : null;
                    faceImage.sprite = frame;
                    faceImage.color = frame != null ? Color.white : new Color(0.75f, 0.73f, 0.68f); // "take it" stays plain
                }
                slots[i].pips.SetText(c != null ? c.Def.Pips.ToString() : "—");
                slots[i].type.SetText(c != null ? c.Def.Type.ToString().ToUpperInvariant() : "TAKE IT");
                int button = _map.ButtonForSlot(i);
                if (slots[i].buttonGlyph != null)
                    slots[i].buttonGlyph.sprite = button >= 0 && button < glyphsForButton.Length ? glyphsForButton[button] : null;
                if (slots[i].buttonLabel != null) slots[i].buttonLabel.SetText(button >= 0 && button < buttonNames.Length ? buttonNames[button] : "");
            }
            ShowFaces(false);
            content.SetActive(true);
        }

        public void Close() => content.SetActive(false);

        private string _title;
        private int _lastShownSecond = -1;

        /// <summary>Shows the remaining decision time in the header (0 or less hides it).</summary>
        public void SetCountdown(float seconds)
        {
            int s = Mathf.CeilToInt(seconds);
            if (s == _lastShownSecond) return;
            _lastShownSecond = s;
            header.SetText(s > 0 ? $"{_title}   ⏱ {s}" : _title);
        }

        /// <summary>Timer expiry: lock a default choice with exactly the same visuals as a manual lock-in.</summary>
        public void ForceLock(int cardId)
        {
            if (!IsOpen || _locked) return;
            _locked = true;
            ShowFaces(false);
            lockedBadge.SetActive(true);
            _onLocked?.Invoke(cardId, Commitment.Create(cardId, Guid.NewGuid().ToString("N")));
        }

        private void SetPeek(InputAction.CallbackContext ctx, bool down)
        {
            if (!IsOpen || _locked || !_seats.DeviceControlsSeat(ctx.control.device, _seat)) return;
            _peeking = down;
            ShowFaces(down);
        }

        private void OnButton(InputAction.CallbackContext ctx, int button)
        {
            if (!IsOpen || _locked || !_seats.DeviceControlsSeat(ctx.control.device, _seat)) return;
            int slot = _map.SlotForButton[button];
            if (slot < 0) return; // unused button: no feedback at all, so nothing leaks
            _locked = true;
            ShowFaces(false);
            lockedBadge.SetActive(true); // identical for every choice
            int cardId = _choices[slot];
            Commitment commit = Commitment.Create(cardId, Guid.NewGuid().ToString("N"));
            _onLocked?.Invoke(cardId, commit);
        }

        private void ShowFaces(bool faces)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].back.SetActive(!faces);
                slots[i].face.SetActive(faces);
            }
        }

        private static Card FindCard(IReadOnlyList<Card> list, int id)
        {
            foreach (Card c in list) if (c.InstanceId == id) return c;
            return null;
        }
    }
}
