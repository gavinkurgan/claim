using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using Vaultbreakers.Core.AI;

namespace Vaultbreakers.Runtime.Input
{
    /// <summary>
    /// Same-screen multiplayer for up to 6 seats. Each seat is bound to exactly one device
    /// (keyboard+mouse, a gamepad, or a single sideways Joy-Con on Switch).
    ///
    /// Why manual joining instead of PlayerInputManager's auto-join:
    ///  - turn-based: only the active seat (or the defender during a reaction) should be listened to;
    ///  - seats must survive controller disconnects (Switch Joy-Con detaching) and re-pair to the SAME seat;
    ///  - a seat can be a bot, or a human sharing a device with another human (pass-the-pad mode).
    /// Input routing rule: gameplay actions are only accepted from the device(s) bound to the seat the
    /// match is Awaiting. Menu actions are accepted from any bound device.
    /// </summary>
    public sealed class LocalPlayerRegistry : MonoBehaviour
    {
        public const int MaxSeats = 6;

        [Serializable]
        public sealed class Seat
        {
            public int Index;
            public bool Occupied;
            public bool IsBot;
            public BotDifficulty Difficulty = BotDifficulty.Normal;
            public bool SharedDevice;     // pass-the-pad: several seats on one device
            public InputDevice Device;
            public string HunterId;
        }

        private readonly Seat[] _seats = new Seat[MaxSeats];
        private IDisposable _anyButtonListener;
        private bool _joining;

        public event Action<Seat> SeatJoined;
        public event Action<Seat> SeatLost;
        public event Action<Seat> SeatRestored;

        public IReadOnlyList<Seat> Seats => _seats;

        private void Awake()
        {
            for (int i = 0; i < MaxSeats; i++) _seats[i] = new Seat { Index = i };
            InputSystem.onDeviceChange += OnDeviceChange;
        }

        private void OnDestroy()
        {
            InputSystem.onDeviceChange -= OnDeviceChange;
            _anyButtonListener?.Dispose();
        }

        /// <summary>Lobby: the next button press on an unbound device claims the next free seat.</summary>
        public void BeginJoining()
        {
            if (_joining) return;
            _joining = true;
            _anyButtonListener = InputSystem.onAnyButtonPress.Call(OnAnyButton);
        }

        public void EndJoining()
        {
            _joining = false;
            _anyButtonListener?.Dispose();
            _anyButtonListener = null;
        }

        private void OnAnyButton(InputControl control)
        {
            InputDevice device = control.device;
            if (device is Mouse) device = Keyboard.current; // mouse clicks join as the keyboard seat
            if (device == null || SeatOf(device) != null) return;
            for (int i = 0; i < MaxSeats; i++)
            {
                if (_seats[i].Occupied) continue;
                _seats[i].Occupied = true;
                _seats[i].IsBot = false;
                _seats[i].Device = device;
                SeatJoined?.Invoke(_seats[i]);
                SeatChanged?.Invoke(_seats[i]);
                return;
            }
        }

        public event Action<Seat> SeatChanged;

        public int OccupiedCount { get { int n = 0; foreach (Seat s in _seats) if (s.Occupied) n++; return n; } }
        public int HumanCount { get { int n = 0; foreach (Seat s in _seats) if (s.Occupied && !s.IsBot) n++; return n; } }

        public void AddBot(int seat, BotDifficulty difficulty = BotDifficulty.Normal)
        {
            Seat s = _seats[seat];
            if (s.Occupied && !s.IsBot) return; // never replace a human
            s.Occupied = true;
            s.IsBot = true;
            s.Difficulty = difficulty;
            s.Device = null;
            SeatChanged?.Invoke(s);
        }

        /// <summary>Easy → Normal → Hard → Easy.</summary>
        public void CycleBotDifficulty(int seat)
        {
            Seat s = _seats[seat];
            if (!s.IsBot) return;
            s.Difficulty = (BotDifficulty)(((int)s.Difficulty + 1) % 3);
            SeatChanged?.Invoke(s);
        }

        /// <summary>Frees a seat (bot or human). A removed human can rejoin with any button.</summary>
        public void RemoveSeat(int seat)
        {
            Seat s = _seats[seat];
            s.Occupied = false; s.IsBot = false; s.SharedDevice = false; s.Device = null; s.HunterId = null;
            SeatChanged?.Invoke(s);
        }

        /// <summary>Adds bots to empty seats until <paramref name="target"/> seats are filled.</summary>
        public void FillWithBots(int target, BotDifficulty difficulty)
        {
            for (int i = 0; i < MaxSeats && OccupiedCount < target; i++)
                if (!_seats[i].Occupied) AddBot(i, difficulty);
        }

        /// <summary>Pass-the-pad: a new seat that reuses an already bound device (hidden-hand curtain is shown between turns).</summary>
        public void AddSharedSeat(int seat, InputDevice device)
        {
            _seats[seat].Occupied = true;
            _seats[seat].SharedDevice = true;
            _seats[seat].Device = device;
        }

        public Seat SeatOf(InputDevice device)
        {
            for (int i = 0; i < MaxSeats; i++)
                if (_seats[i].Occupied && !_seats[i].SharedDevice && _seats[i].Device == device) return _seats[i];
            return null;
        }

        /// <summary>True if this device may control <paramref name="seatIndex"/> right now.</summary>
        public bool DeviceControlsSeat(InputDevice device, int seatIndex)
        {
            if (seatIndex < 0 || seatIndex >= MaxSeats) return false;
            Seat s = _seats[seatIndex];
            if (device is Mouse) device = Keyboard.current;
            return s.Occupied && !s.IsBot && s.Device == device;
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            for (int i = 0; i < MaxSeats; i++)
            {
                Seat s = _seats[i];
                if (!s.Occupied || s.Device != device) continue;
                if (change == InputDeviceChange.Disconnected) SeatLost?.Invoke(s);       // match pauses that seat's timer
                else if (change == InputDeviceChange.Reconnected) SeatRestored?.Invoke(s);
            }
        }
    }
}
