using System.Collections.Generic;
using UnityEngine;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Content;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Turn;
using Vaultbreakers.Data;
using Vaultbreakers.Runtime.Flow;
using Vaultbreakers.Runtime.UI;

namespace Vaultbreakers.Runtime.Board
{
    /// <summary>
    /// Match scene installer + driver. Owns the pure MatchController and bridges it to Unity:
    ///  - builds the dungeon + match from the lobby's MatchRequest
    ///  - forwards simulation events to views (BoardView animates them via a presentation queue)
    ///  - only hands control to the next human/bot/timer when the presentation queue is idle,
    ///    so the sim can resolve instantly while the player still sees every step in order.
    /// </summary>
    public sealed class MatchRunner : MonoBehaviour
    {
        [SerializeField] private BoardView board;
        [SerializeField] private TurnTimerView timerView;
        [SerializeField] private float botThinkDelay = 0.6f;

        private GameFlow _flow;
        private MatchController _match;
        private TurnTimer _timer;
        private float _botDelay;
        private AwaitingInput _lastAwaiting;

        public MatchController Match => _match;
        public BoardView Board => board;
        public Vaultbreakers.Runtime.Input.LocalPlayerRegistry Players => _flow.Services.Players;

        /// <summary>Raised when the game starts waiting on a different seat/decision (hand & reaction UIs rebuild on this).</summary>
        public event System.Action<AwaitingInput> DecisionChanged;
        /// <summary>Raised after every accepted command (hand contents/AP may have changed).</summary>
        public event System.Action StateChanged;

        private void Awake()
        {
            _flow = SceneContext.Flow;
            if (_flow?.PendingMatch == null) { Debug.LogError("Match scene opened without a MatchRequest."); enabled = false; return; }
            Build(_flow.PendingMatch);
        }

        private void Build(MatchRequest req)
        {
            GameDatabase db = _flow.Services.Database;
            int seats = req.SeatHunterIds.Length;
            DungeonResult dungeon = new DungeonGenerator().Generate(req.Seed, DungeonSettings.ForPlayers(seats, req.Depth));

            var hunters = new List<HunterSetup>(seats);
            for (int i = 0; i < seats; i++)
            {
                // MVP: class starter decks. Later: the hunter save's custom deck + equipment/familiar cards.
                ClassDefinition cls = db.Get<ClassDefinition>(req.SeatHunterIds[i]) ?? db.classes[0];
                var h = new HunterSetup { DefinitionId = cls.Id, Stats = cls.baseStats, AttackRange = cls.attackRange, IsBot = req.SeatIsBot[i],
                    PassiveId = cls.passiveId };
                foreach (CardDefinition c in cls.starterDeck) h.Deck.Add(c.Runtime);
                foreach (SkillDefinition sk in cls.skills) if (sk && sk.unlockLevel <= 10) h.Skills.Add(sk.Runtime); // Level Sync = 10
                if (req.SeatLoadouts != null && i < req.SeatLoadouts.Length) Loadouts.Apply(h, req.SeatLoadouts[i], req.Rules.LevelSync);
                hunters.Add(h);
            }

            // Same world deck and loot rules as the simulations (Core.Content.LaunchContent).
            MatchState state = MatchFactory.Build(dungeon, req.Rules, hunters, req.Seed ^ 0x5EEDUL, tier => MonsterFor(db, tier),
                LaunchContent.WorldDeck(), LaunchContent.ChestLoot, (p, rng) => LaunchContent.CacheLoot(p, rng));
            // One bot brain per seat: bot seats play at their lobby difficulty; human seats get a Normal bot that only
            // acts for AutoPlay timeouts and autopilot.
            var bots = new SeatAutoPlayer(seats, new HunterBot());
            for (int i = 0; i < seats; i++)
            {
                BotDifficulty level = req.SeatIsBot[i] && req.SeatBotDifficulty != null ? req.SeatBotDifficulty[i] : BotDifficulty.Normal;
                bots.Set(i, new HunterBot(level, req.Seed * 31UL + (ulong)i));
            }
            _match = new MatchController(state, new EventBus())
            {
                AutoPlayer = bots, MonsterBrain = new MonsterBrain(), WaveMonsterFactory = tier => MonsterFor(db, tier)
            };

            // Content can override the overtime Pursuer with an EnemyDefinition whose id is "pursuer".
            EnemyDefinition pursuer = db.Get<EnemyDefinition>("pursuer");
            if (pursuer != null)
                _match.PursuerFactory = () => new MonsterSetup
                {
                    DefinitionId = pursuer.Id, Kind = UnitKind.Boss, BrainId = MonsterBrain.PursuerBrainId, Stats = pursuer.stats,
                    Move = pursuer.move, AttackRange = pursuer.attackRange, GuardPips = pursuer.guardPips, AttacksPerWorldPhase = 2
                };
            _timer = new TurnTimer(req.Rules.Timer, seats);
            _timer.Expired += OnTimerExpired;

            board.Construct(_match, _flow.Services.Assets);
            board.BuildDungeon(dungeon);
            timerView.Construct(_timer);
            _match.Bus.Subscribe<MatchEnded>(OnMatchEnded);
            _match.Start();
        }

        private static MonsterSetup MonsterFor(GameDatabase db, SpawnTier tier)
        {
            EnemyDefinition best = null;
            foreach (EnemyDefinition e in db.enemies)
                if (e.spawnCost == (int)tier) { best = e; break; }
            if (best == null) return new MonsterSetup { DefinitionId = "placeholder", Stats = new Stats { MaxHp = 6 * (int)tier, Attack = (int)tier / 2 } };
            return new MonsterSetup { DefinitionId = best.Id, Stats = best.stats, Move = best.move, AttackRange = best.attackRange, GuardPips = best.guardPips, BrainId = best.brainId };
        }

        private void Update()
        {
            if (_match == null || _match.State.Phase == MatchPhase.Ended) return;
            if (!board.IsIdle) return; // let the player see what just happened

            AwaitingInput a = _match.Awaiting;
            if (a.Kind != _lastAwaiting.Kind || a.UnitId != _lastAwaiting.UnitId)
            {
                _lastAwaiting = a;
                _botDelay = botThinkDelay;
                DecisionChanged?.Invoke(a);
                if (a.IsBot) _timer.Stop(); else _timer.Begin(a.PlayerIndex, a.Kind);
            }

            if (a.IsBot)
            {
                _botDelay -= Time.deltaTime;
                if (_botDelay <= 0f) { _match.RunAutoPlay(); _lastAwaiting = default; }
                return;
            }
            _timer.Tick(Time.unscaledDeltaTime);
        }

        /// <summary>Called by input/UI. Returns false (with a reason for the toast) if the command was illegal.</summary>
        public bool TrySubmit(GameCommand command, out string error)
        {
            CommandResult r = _match.Submit(command);
            error = r.Error;
            if (r.Ok) StateChanged?.Invoke();
            // The clock is per decision-owner, not per command: acting does NOT refill your time.
            return r.Ok;
        }

        private void OnTimerExpired(int seat, InputKind kind)
        {
            var policy = kind == InputKind.Reaction ? _match.State.Rules.Timer.ReactionPolicy : _match.State.Rules.Timer.TurnPolicy;
            TimeoutResolver.Resolve(_match, policy);
            _lastAwaiting = default;
        }

        private void OnMatchEnded(MatchEnded e)
        {
            _timer.Stop();
            _flow.LastResult = e.WinningPlayer >= 0 ? $"Player {e.WinningPlayer + 1} wins — {e.Reason}"
                : e.TeamWon ? $"The party wins — {e.Reason}" : $"No winner — {e.Reason}";
            // Hand results to the flow; the Results scene reads them for rewards, XP and saga continuity.
            _flow.Go(FlowState.Results);
        }

        private void OnDestroy()
        {
            if (_timer != null) _timer.Expired -= OnTimerExpired;
            _match?.Bus.Clear();
        }
    }
}
