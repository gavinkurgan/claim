using System.Collections.Generic;
using UnityEngine;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Runtime.UI;

namespace Vaultbreakers.Runtime.Board
{
    /// <summary>
    /// Runs hidden-commit exchanges on a shared screen:
    ///   Hunter vs hunter: attacker picks a TARGET publicly, then attacker and defender each lock a card secretly in their
    ///   own SecretCommitPanel (any order, simultaneously). When both are locked the Strike and the reaction are submitted
    ///   back-to-back and both flip at the same moment (ExchangeRevealed → BoardView reveal).
    ///   Monster / bot attacks on a human: only the defender commits (the strike value stays hidden until the flip).
    ///   Bot defenders commit instantly inside the rules (they reason over countable cards, never the real hand).
    /// Open-exchange rulesets (HiddenCommit = false) keep the classic ReactionPanel flow.
    /// </summary>
    public sealed class ExchangeController : MonoBehaviour
    {
        [SerializeField] private MatchRunner runner;
        [SerializeField] private SecretCommitPanel attackerPanel;
        [SerializeField] private SecretCommitPanel defenderPanel;

        private int _attackerId = -1, _defenderId = -1, _targetId = -1;
        private int _attackerCard = int.MinValue, _defenderCard = int.MinValue;
        private Commitment _attackerCommit, _defenderCommit;
        private bool _defenderCommitsHere;
        private float _deadline = -1f; // unscaled time when unlocked commits are forced (−1 = untimed)

        public bool Busy => _attackerId >= 0 || defenderPanel.IsOpen;

        private void Awake() => runner.DecisionChanged += OnDecision;
        private void OnDestroy() => runner.DecisionChanged -= OnDecision;

        private MatchController Match => runner.Match;

        /// <summary>Called by BoardController after the attacker chooses a target (no card is ever shown on screen).</summary>
        public void BeginAttack(Unit attacker, Unit target)
        {
            if (Busy) return;
            var strikes = new List<Card>();
            foreach (Card c in attacker.Deck.Hand) if (c.Def.Type == CardType.Strike) strikes.Add(c);
            if (strikes.Count == 0) return;

            _attackerId = attacker.Id;
            _targetId = target.Id;
            _attackerCard = _defenderCard = int.MinValue;
            attackerPanel.Begin(runner.Players, attacker.PlayerIndex, "Choose your Strike — hold Peek", strikes, false, OnAttackerLocked);
            StartClock();

            // A human hunter defender commits at the same time, from their own controller.
            _defenderCommitsHere = target.IsHunter && !target.IsBot && target.Deck != null;
            if (_defenderCommitsHere) OpenDefender(target, attacker);
        }

        private void OpenDefender(Unit defender, Unit attacker)
        {
            _defenderId = defender.Id;
            var reactions = new List<Card>();
            foreach (Card c in defender.Deck.Hand) if (c.Def.IsReaction) reactions.Add(c);
            defenderPanel.Begin(runner.Players, defender.PlayerIndex, $"{attacker.DefinitionId} attacks! React — hold Peek",
                reactions, true, OnDefenderLocked);
            StartClock();
        }

        /// <summary>Secret commits use the ruleset's reaction timer (Off = untimed, the couch default).</summary>
        private void StartClock()
        {
            int seconds = Match.State.Rules.Timer.ReactionSeconds;
            _deadline = seconds > 0 ? Time.unscaledTime + seconds : -1f;
        }

        private void Update()
        {
            if (_deadline < 0f || Match == null) return;
            float left = _deadline - Time.unscaledTime;
            if (attackerPanel.IsOpen && !attackerPanel.Locked) attackerPanel.SetCountdown(left);
            if (defenderPanel.IsOpen && !defenderPanel.Locked) defenderPanel.SetCountdown(left);
            if (left > 0f) return;

            _deadline = -1f;
            // Timeout: lock the safe default for whoever is still deciding (same visuals as a manual lock).
            if (attackerPanel.IsOpen && !attackerPanel.Locked && _attackerId >= 0)
                attackerPanel.ForceLock(ExchangeDefaults.AttackerTimeoutCard(Match.State.Find(_attackerId)));
            if (defenderPanel.IsOpen && !defenderPanel.Locked && _defenderId >= 0)
                defenderPanel.ForceLock(ExchangeDefaults.DefenderTimeoutCard(Match.State.Find(_defenderId), Match.State.Rules.Timer.ReactionPolicy));
        }

        private void OnAttackerLocked(int cardId, Commitment commit) { _attackerCard = cardId; _attackerCommit = commit; TryResolve(); }
        private void OnDefenderLocked(int cardId, Commitment commit) { _defenderCard = cardId; _defenderCommit = commit; TryResolve(); }

        private void TryResolve()
        {
            bool attackerReady = _attackerId < 0 || _attackerCard != int.MinValue;
            bool defenderReady = !_defenderCommitsHere || _defenderCard != int.MinValue;
            if (!attackerReady || !defenderReady) return;

            if (_attackerId >= 0)
            {
                Debug.Assert(_attackerCommit.Verify(_attackerCard), "attacker commitment mismatch");
                runner.TrySubmit(new AttackCommand(_attackerId, _attackerCard, _targetId), out _);
            }
            if (_defenderCommitsHere && Match.State.Phase == MatchPhase.AwaitingReaction && Match.State.Pending.DefenderId == _defenderId)
            {
                Debug.Assert(_defenderCommit.Verify(_defenderCard), "defender commitment mismatch");
                runner.TrySubmit(new RespondCommand(_defenderId, _defenderCard), out _);
            }
            attackerPanel.Close();
            defenderPanel.Close();
            _deadline = -1f;
            _attackerId = _defenderId = _targetId = -1;
            _defenderCommitsHere = false;
        }

        /// <summary>Monster / bot attacks on a human defender in hidden mode: defender-only secret commit.</summary>
        private void OnDecision(AwaitingInput a)
        {
            if (!Match.State.Rules.HiddenCommit) return;
            if (a.Kind != InputKind.Reaction || a.IsBot) { if (_attackerId < 0) defenderPanel.Close(); return; }
            if (_attackerId >= 0) return; // part of a hunter-vs-hunter exchange already running
            Unit defender = Match.State.Find(a.UnitId);
            Unit attacker = Match.State.Find(Match.State.Pending.AttackerId);
            _defenderCommitsHere = true;
            OpenDefender(defender, attacker);
        }
    }
}
