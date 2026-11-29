using System;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;

namespace Vaultbreakers.Core.Turn
{
    /// <summary>
    /// Pure decision clock. Unity ticks it with unscaled delta time; the simulation never reads wall-clock time,
    /// so timers cannot desync replays. On expiry it produces a COMMAND via <see cref="TimeoutResolver"/>,
    /// identical to what a human could have entered.
    ///
    /// Supports: per-decision limit, chess-clock bank + increment, limited pause tokens, warning threshold.
    /// </summary>
    public sealed class TurnTimer
    {
        private readonly TimerConfig _config;
        private readonly float[] _bank;
        private readonly int[] _pausesLeft;
        private float _remaining;
        private float _pauseRemaining;
        private bool _usingBank;

        public bool Running { get; private set; }
        public bool Paused => _pauseRemaining > 0f;
        public int Seat { get; private set; } = -1;
        public InputKind Kind { get; private set; }
        public float Remaining => _usingBank ? _bank[Seat] : _remaining;
        public bool InBankTime => _usingBank;
        public float WarningThreshold = 5f;

        public event Action<int, InputKind> Expired;
        public event Action<int> Warning;
        private bool _warned;

        public TurnTimer(TimerConfig config, int seats)
        {
            _config = config;
            _bank = new float[seats];
            _pausesLeft = new int[seats];
            for (int i = 0; i < seats; i++) { _bank[i] = config.BankSeconds; _pausesLeft[i] = config.PausesPerPlayer; }
        }

        public void Begin(int seat, InputKind kind)
        {
            Seat = seat;
            Kind = kind;
            _usingBank = false;
            _warned = false;
            _pauseRemaining = 0f;
            int limit = kind == InputKind.Reaction ? _config.ReactionSeconds : _config.TurnSeconds;
            Running = limit > 0 && seat >= 0;
            _remaining = limit;
            if (Running && kind == InputKind.Turn && _config.IncrementSeconds > 0)
                _bank[seat] += _config.IncrementSeconds;
        }

        public void Stop() => Running = false;

        public bool TryUsePause(float seconds = 30f)
        {
            if (!Running || Seat < 0 || _pausesLeft[Seat] <= 0 || Paused) return false;
            _pausesLeft[Seat]--;
            _pauseRemaining = seconds;
            return true;
        }

        public int PausesLeft(int seat) => _pausesLeft[seat];

        public void Tick(float deltaSeconds)
        {
            if (!Running) return;
            if (_pauseRemaining > 0f) { _pauseRemaining -= deltaSeconds; return; }

            if (!_usingBank)
            {
                _remaining -= deltaSeconds;
                if (_remaining > 0f) { CheckWarning(_remaining); return; }
                // reactions never draw from the bank: they must stay snappy
                if (Kind == InputKind.Turn && _bank[Seat] > 0f)
                {
                    _usingBank = true;
                    _bank[Seat] += _remaining; // carry overshoot
                    _warned = false;
                    return;
                }
            }
            else
            {
                _bank[Seat] -= deltaSeconds;
                if (_bank[Seat] > 0f) { CheckWarning(_bank[Seat]); return; }
                _bank[Seat] = 0f;
            }

            Running = false;
            Expired?.Invoke(Seat, Kind);
        }

        private void CheckWarning(float left)
        {
            if (_warned || left > WarningThreshold) return;
            _warned = true;
            Warning?.Invoke(Seat);
        }
    }

    /// <summary>Converts a timeout into a legal command according to the mode's policy.</summary>
    public static class TimeoutResolver
    {
        public static void Resolve(MatchController match, TimeoutPolicy policy)
        {
            AwaitingInput a = match.Awaiting;
            if (a.Kind == InputKind.None) return;
            Unit u = match.State.Find(a.UnitId);

            if (a.Kind == InputKind.Reaction)
            {
                int card = -1;
                if (policy == TimeoutPolicy.AutoPlay && match.AutoPlayer != null)
                    card = match.AutoPlayer.ChooseResponse(match.State, u, match.State.Pending);
                else if (policy == TimeoutPolicy.SafeDefault)
                    card = AI.HunterBot.BestGuard(u);
                match.Submit(new RespondCommand(u.Id, card, timedOut: true));
                return;
            }

            if (policy == TimeoutPolicy.AutoPlay && match.AutoPlayer != null)
            {
                match.RunAutoPlay();
                u.ConsecutiveTimeouts++;
            }
            else
            {
                match.Submit(new EndTurnCommand(u.Id, timedOut: true)); // SkipTurn and SafeDefault both brace
            }

            if (match.State.Rules.Timer.AutoPilotAfterTimeouts > 0 && u.ConsecutiveTimeouts >= match.State.Rules.Timer.AutoPilotAfterTimeouts)
                u.IsBot = true; // presentation shows "AUTOPILOT — press any button to take over"
        }
    }
}
