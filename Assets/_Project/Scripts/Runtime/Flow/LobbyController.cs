using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Data;
using Vaultbreakers.Runtime.Input;

namespace Vaultbreakers.Runtime.Flow
{
    /// <summary>
    /// Lobby scene installer. Six seat slots: a human claims a seat by pressing any button on their controller;
    /// any empty seat can take a bot (Easy / Normal / Hard), and bots can be removed or re-levelled at any time.
    /// "Fill with bots" tops the table up to the preset's minimum (Rivalry: 3) or the preferred table size.
    /// Mutators: time limit (Collapse / Pursuers / Pursuers + sudden death) and decision timer preset.
    /// </summary>
    public sealed class LobbyController : MonoBehaviour
    {
        [System.Serializable]
        public sealed class SeatSlot
        {
            public TMP_Text title;          // "Player 2" / "Bot (Hard)" / "Press any button"
            public TMP_Text hunterLabel;
            public Button addBotButton;
            public Button difficultyButton; // cycles Easy → Normal → Hard
            public Button removeButton;
            public Button classButton;      // cycles the unlocked classes
            public Button gearButton;       // Level-Sync gear kit on/off
            public Button familiarButton;   // cycles: none → each owned familiar (with its cosmetic color)
        }

        [SerializeField] private SeatSlot[] slots = new SeatSlot[LobbyRules.MaxSeats];
        [SerializeField] private TMP_Text presetLabel;
        [SerializeField] private Button prevPreset, nextPreset;
        [SerializeField] private TMP_Text timeLimitLabel;
        [SerializeField] private Button timeLimitButton;
        [SerializeField] private TMP_Text timerLabel;
        [SerializeField] private Button timerButton;
        [SerializeField] private TMP_Text wavesLabel;
        [SerializeField] private Button wavesButton;
        [SerializeField] private TMP_Text equipmentLabel;
        [SerializeField] private Button equipmentButton;
        [SerializeField] private Button fillBotsButton;
        [SerializeField] private Button startButton;
        [SerializeField] private TMP_Text startWarning;
        [SerializeField] private BotDifficulty defaultBotDifficulty = BotDifficulty.Normal;
        [SerializeField] private int preferredTableSize = 4;

        private enum TimeLimitChoice { PursuersSuddenDeath, Pursuers, Collapse }
        private static readonly string[] TimerPresets = { "Off", "Relaxed", "Standard", "Blitz", "Chess" };

        private GameFlow _flow;
        private LocalPlayerRegistry _seats;
        private readonly List<RulesetDefinition> _presets = new List<RulesetDefinition>();
        private readonly List<ClassDefinition> _classes = new List<ClassDefinition>();
        private readonly string[] _seatClass = new string[LobbyRules.MaxSeats];
        private readonly bool[] _seatGear = new bool[LobbyRules.MaxSeats];
        private readonly int[] _seatFamiliar = { -1, -1, -1, -1, -1, -1 }; // index into Profile.Familiars
        private int _preset;
        private TimeLimitChoice _timeLimit = TimeLimitChoice.PursuersSuddenDeath;
        private int _timer;
        private bool _waves = true;
        private int _equipmentOverride = -1; // -1 = preset default (Rivalry: Cards & actives, co-op: Full)

        private void Awake()
        {
            _flow = SceneContext.Flow;
            _seats = _flow.Services.Players;
            GameDatabase db = _flow.Services.Database;
            _presets.AddRange(db.rulesets);
            foreach (ClassDefinition c in db.classes)
                if (_flow.Profile.UnlockedClassIds.Contains(c.Id)) _classes.Add(c);

            for (int i = 0; i < slots.Length; i++)
            {
                int seat = i;
                slots[i].addBotButton.onClick.AddListener(() => _seats.AddBot(seat, defaultBotDifficulty));
                slots[i].difficultyButton.onClick.AddListener(() => _seats.CycleBotDifficulty(seat));
                slots[i].removeButton.onClick.AddListener(() => _seats.RemoveSeat(seat));
                slots[i].classButton.onClick.AddListener(() => CycleClass(seat));
                if (slots[i].gearButton != null) slots[i].gearButton.onClick.AddListener(() => { _seatGear[seat] = !_seatGear[seat]; Refresh(); });
                if (slots[i].familiarButton != null) slots[i].familiarButton.onClick.AddListener(() => CycleFamiliar(seat));
            }
            prevPreset.onClick.AddListener(() => { _preset = (_preset + _presets.Count - 1) % _presets.Count; Refresh(); });
            nextPreset.onClick.AddListener(() => { _preset = (_preset + 1) % _presets.Count; Refresh(); });
            timeLimitButton.onClick.AddListener(() => { _timeLimit = (TimeLimitChoice)(((int)_timeLimit + 1) % 3); Refresh(); });
            timerButton.onClick.AddListener(() => { _timer = (_timer + 1) % TimerPresets.Length; Refresh(); });
            wavesButton.onClick.AddListener(() => { _waves = !_waves; Refresh(); });
            equipmentButton.onClick.AddListener(() => { _equipmentOverride = _equipmentOverride >= 2 ? -1 : _equipmentOverride + 1; Refresh(); });
            fillBotsButton.onClick.AddListener(FillBots);
            startButton.onClick.AddListener(StartMatch);

            _seats.SeatChanged += OnSeatChanged;
            _seats.BeginJoining();
            Refresh();
        }

        private void OnDestroy()
        {
            _seats.SeatChanged -= OnSeatChanged;
            _seats.EndJoining();
        }

        private void OnSeatChanged(LocalPlayerRegistry.Seat _) => Refresh();

        private RulesetDefinition Preset => _presets[_preset];

        private void FillBots()
        {
            int add = LobbyRules.BotsToFill(Preset.config.Family, _seats.OccupiedCount, Mathf.Max(preferredTableSize, Preset.minPlayers));
            _seats.FillWithBots(_seats.OccupiedCount + add, defaultBotDifficulty);
        }

        private void CycleClass(int seat)
        {
            if (_classes.Count == 0) return;
            int idx = _classes.FindIndex(c => c.Id == _seatClass[seat]);
            _seatClass[seat] = _classes[(idx + 1) % _classes.Count].Id;
            Refresh();
        }

        private void CycleFamiliar(int seat)
        {
            int owned = _flow.Profile.Familiars.Count;
            _seatFamiliar[seat] = owned == 0 ? -1 : (_seatFamiliar[seat] + 2) % (owned + 1) - 1; // -1 (none) → 0 → … → owned-1 → -1
            Refresh();
        }

        private string LoadoutText(int seat)
        {
            string text = _seatGear[seat] ? " · Gear" : "";
            int f = _seatFamiliar[seat];
            if (f >= 0 && f < _flow.Profile.Familiars.Count)
            {
                Core.Familiars.FamiliarInstance fam = _flow.Profile.Familiars[f];
                text += $" · {fam.FamiliarDefId} ({fam.ColorId})";
            }
            return text;
        }

        private void Refresh()
        {
            IReadOnlyList<LocalPlayerRegistry.Seat> seats = _seats.Seats;
            int humanNumber = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                LocalPlayerRegistry.Seat s = seats[i];
                SeatSlot ui = slots[i];
                if (s.Occupied && _seatClass[i] == null && _classes.Count > 0) _seatClass[i] = _classes[i % _classes.Count].Id;
                ui.title.SetText(!s.Occupied ? "Press any button to join" : s.IsBot ? $"Bot ({s.Difficulty})" : $"Player {++humanNumber}");
                if (!s.Occupied) { _seatGear[i] = false; _seatFamiliar[i] = -1; }
                ui.hunterLabel.SetText(s.Occupied ? (_seatClass[i] ?? "-") + LoadoutText(i) : "");
                if (ui.gearButton != null) ui.gearButton.gameObject.SetActive(s.Occupied);
                if (ui.familiarButton != null) ui.familiarButton.gameObject.SetActive(s.Occupied);
                ui.addBotButton.gameObject.SetActive(!s.Occupied);
                ui.difficultyButton.gameObject.SetActive(s.Occupied && s.IsBot);
                ui.removeButton.gameObject.SetActive(s.Occupied);
                ui.classButton.gameObject.SetActive(s.Occupied);
            }

            if (_presets.Count > 0) presetLabel.SetText($"{Preset.config.Family}: {Preset.DisplayName}");
            timeLimitLabel.SetText(_timeLimit == TimeLimitChoice.PursuersSuddenDeath ? "Time limit: Reclaimers + sudden death"
                : _timeLimit == TimeLimitChoice.Pursuers ? "Time limit: Reclaimers" : "Time limit: Vault collapse");
            timerLabel.SetText($"Decision timer: {TimerPresets[_timer]}");
            wavesLabel.SetText(_waves ? "Dread waves: On (monsters escalate)" : "Dread waves: Off");
            EquipmentRule eq = _equipmentOverride < 0 && _presets.Count > 0 ? Preset.config.Equipment : (EquipmentRule)Mathf.Max(0, _equipmentOverride);
            equipmentLabel.SetText(eq == EquipmentRule.Full ? "Gear & familiars: Full power"
                : eq == EquipmentRule.CardsAndActives ? "Gear & familiars: Cards & abilities only (fair)" : "Gear & familiars: Off (starter kits)");

            string reason = _presets.Count == 0 ? "No rulesets in the GameDatabase."
                : LobbyRules.CanStart(Preset.config.Family, _seats.OccupiedCount, _seats.HumanCount);
            if (reason == null && _seats.OccupiedCount < Preset.minPlayers) reason = $"{Preset.DisplayName} needs {Preset.minPlayers}+ hunters.";
            startButton.interactable = reason == null;
            startWarning.SetText(reason ?? "");
        }

        private void StartMatch()
        {
            RulesetConfig rules = Preset.CreateConfig();
            rules.TimeLimit = _timeLimit == TimeLimitChoice.Collapse ? TimeLimitRule.Collapse : TimeLimitRule.Pursuers;
            rules.OvertimeSuddenDeath = _timeLimit == TimeLimitChoice.PursuersSuddenDeath;
            rules.DreadWaves = _waves;
            if (_equipmentOverride >= 0) rules.Equipment = (EquipmentRule)_equipmentOverride;
            ApplyTimerPreset(rules.Timer, _timer);

            var ids = new List<string>(); var bots = new List<bool>(); var levels = new List<BotDifficulty>();
            var loadouts = new List<Core.Content.SeatLoadout>();
            IReadOnlyList<LocalPlayerRegistry.Seat> seats = _seats.Seats;
            for (int i = 0; i < seats.Count; i++)
            {
                if (!seats[i].Occupied) continue;
                ids.Add(_seatClass[i]);
                var loadout = new Core.Content.SeatLoadout { Gear = _seatGear[i] };
                int f = _seatFamiliar[i];
                if (f >= 0 && f < _flow.Profile.Familiars.Count)
                {
                    Core.Familiars.FamiliarInstance fam = _flow.Profile.Familiars[f];
                    loadout.FamiliarId = fam.FamiliarDefId; loadout.FamiliarLevel = fam.Level; loadout.FamiliarColor = fam.ColorId;
                }
                loadouts.Add(loadout);
                bots.Add(seats[i].IsBot);
                levels.Add(seats[i].Difficulty);
            }
            _flow.PendingMatch = new MatchRequest
            {
                Rules = rules, Seed = (ulong)System.DateTime.UtcNow.Ticks,
                SeatHunterIds = ids.ToArray(), SeatIsBot = bots.ToArray(), SeatBotDifficulty = levels.ToArray(),
                SeatLoadouts = loadouts.ToArray()
            };
            _flow.Go(FlowState.Match);
        }

        /// <summary>Presets from docs/03 §4.1.</summary>
        private static void ApplyTimerPreset(TimerConfig t, int preset)
        {
            switch (preset)
            {
                case 0: t.TurnSeconds = 0; t.ReactionSeconds = 0; break;
                case 1: t.TurnSeconds = 90; t.ReactionSeconds = 15; t.TurnPolicy = TimeoutPolicy.AutoPlay; break;
                case 2: t.TurnSeconds = 45; t.ReactionSeconds = 10; t.TurnPolicy = TimeoutPolicy.AutoPlay; break;
                case 3: t.TurnSeconds = 20; t.ReactionSeconds = 6; t.TurnPolicy = TimeoutPolicy.SkipTurn; break;
                case 4: t.TurnSeconds = 30; t.ReactionSeconds = 10; t.BankSeconds = 180; t.IncrementSeconds = 10; t.TurnPolicy = TimeoutPolicy.AutoPlay; break;
            }
            t.ReactionPolicy = TimeoutPolicy.SafeDefault;
        }
    }
}
