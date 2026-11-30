using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Runtime.Board;

namespace Vaultbreakers.Runtime.UI
{
    /// <summary>
    /// Defender's reaction window. Lists every Guard/Counter/Dash in hand with an exact outcome preview computed by the
    /// same CombatResolver the simulation uses ("Guard 4 → take 1", "Counter 5 → reflect 4", "Dash 3 → fails, take 6"),
    /// plus "Take it" (keep your cards). Teaching the math in the UI is how "easy to learn, hard to master" happens.
    /// </summary>
    public sealed class ReactionPanel : MonoBehaviour
    {
        [System.Serializable]
        public sealed class Option
        {
            public GameObject root;
            public Button button;
            public TMP_Text label;
        }

        [SerializeField] private GameObject content;              // toggled; this component stays enabled
        [SerializeField] private MatchRunner runner;
        [SerializeField] private TMP_Text header;
        [SerializeField] private Option[] options = new Option[7];
        [SerializeField] private Button takeItButton;
        [SerializeField] private TMP_Text takeItLabel;

        private readonly List<int> _cardIds = new List<int>(7);

        private void Awake()
        {
            runner.DecisionChanged += OnDecision;
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                options[i].button.onClick.AddListener(() => Respond(_cardIds[index]));
            }
            takeItButton.onClick.AddListener(() => Respond(-1));
            content.SetActive(false);
        }

        private void OnDestroy() => runner.DecisionChanged -= OnDecision;

        private void OnDecision(AwaitingInput a)
        {
            // Hidden-commit rulesets use ExchangeController + SecretCommitPanel instead (no open previews of the strike).
            bool show = a.Kind == InputKind.Reaction && !a.IsBot && !runner.Match.State.Rules.HiddenCommit;
            content.SetActive(show);
            if (!show) return;

            MatchController m = runner.Match;
            PendingAttack p = m.State.Pending;
            Unit attacker = m.State.Find(p.AttackerId), defender = m.State.Find(p.DefenderId);
            header.SetText($"Player {defender.PlayerIndex + 1}: {attacker.DefinitionId} strikes for {p.StrikePips}!");

            AttackOutcome none = CombatResolver.Resolve(m.BuildContext(attacker, defender, p.StrikePips, ResponseKind.None, 0));
            takeItLabel.SetText($"Take it — {none.DamageToDefender} damage, keep your cards");

            _cardIds.Clear();
            IReadOnlyList<Card> hand = defender.Deck.Hand;
            int slot = 0;
            for (int i = 0; i < hand.Count && slot < options.Length; i++)
            {
                Card c = hand[i];
                if (!c.Def.IsReaction) continue;
                ResponseKind kind = CombatResolver.ResponseFor(c.Def.Type);
                AttackOutcome o = CombatResolver.Resolve(m.BuildContext(attacker, defender, p.StrikePips, kind, c.Def.Pips));
                options[slot].root.SetActive(true);
                options[slot].label.SetText($"{c.Def.Type} {c.Def.Pips} → {Describe(o)}");
                _cardIds.Add(c.InstanceId);
                slot++;
            }
            for (; slot < options.Length; slot++) options[slot].root.SetActive(false);
        }

        private static string Describe(AttackOutcome o)
        {
            if (o.Evaded) return "evade!";
            if (o.Countered) return $"reflect {o.DamageToAttacker}";
            if (o.PerfectGuard) return "perfect guard";
            if (o.CounterFailed) return $"fails, take {o.DamageToDefender}";
            return o.DamageToAttacker > 0 ? $"trade {o.DamageToDefender} for {o.DamageToAttacker}" : $"take {o.DamageToDefender}";
        }

        private void Respond(int cardInstanceId)
        {
            AwaitingInput a = runner.Match.Awaiting;
            if (a.Kind != InputKind.Reaction) return;
            // Routing by device happens in the Reaction action map; UI clicks come from the seat's own cursor.
            runner.TrySubmit(new RespondCommand(a.UnitId, cardInstanceId), out _);
            content.SetActive(false);
        }
    }
}
