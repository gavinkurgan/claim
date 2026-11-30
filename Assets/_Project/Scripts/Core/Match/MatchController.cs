using System;
using System.Collections.Generic;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Core.Match
{
    public enum InputKind : byte { None, Turn, Reaction }

    /// <summary>Who the game is waiting on. The presentation layer reads this to run the timer and route controllers.</summary>
    public readonly struct AwaitingInput
    {
        public readonly InputKind Kind;
        public readonly int UnitId;
        public readonly int PlayerIndex;
        public readonly bool IsBot;
        public AwaitingInput(InputKind kind, int unitId, int playerIndex, bool isBot)
        { Kind = kind; UnitId = unitId; PlayerIndex = playerIndex; IsBot = isBot; }
    }

    /// <summary>
    /// Round structure (simple, readable on a shared screen, fair for competitive play):
    ///   Round N: every hunter takes one turn in seat order (first seat rotates each round)
    ///            → World Phase: monsters act, hazards tick, Dread clock advances
    /// A hunter turn: status tick → draw up to hand size → spend AP (move/attack/interact) → end (brace).
    /// The controller is engine-free and single-threaded; Unity only calls Submit() and reads state/events.
    /// </summary>
    public sealed class MatchController
    {
        public const int MaxBrace = 3;
        public const int MaxCommandsPerBotTurn = 12;

        public readonly MatchState State;
        public readonly EventBus Bus;
        public readonly List<GameCommand> History = new List<GameCommand>(512);
        public IAutoPlayer AutoPlayer { get; set; }
        public IMonsterBrain MonsterBrain { get; set; }

        /// <summary>Stats for overtime Pursuers (content can override; defaults are deliberately brutal).</summary>
        public Func<MonsterSetup> PursuerFactory { get; set; } = DefaultPursuer;

        public static MonsterSetup DefaultPursuer() => new MonsterSetup
        {
            DefinitionId = "pursuer", Kind = UnitKind.Boss, BrainId = AI.MonsterBrain.PursuerBrainId,
            Stats = new Stats { MaxHp = 30, Attack = 4, Defense = 1 }, Move = 6, AttackRange = 1, GuardPips = 2, AttacksPerWorldPhase = 2
        };

        /// <summary>Monsters for Dread waves, by tier (MatchRunner maps tiers to EnemyDefinitions; sims use SimulationKit).</summary>
        public Func<SpawnTier, MonsterSetup> WaveMonsterFactory { get; set; } = DefaultWaveMonster;

        public static MonsterSetup DefaultWaveMonster(SpawnTier tier) => new MonsterSetup
        {
            DefinitionId = "wave_t" + (int)tier, Stats = new Stats { MaxHp = 6 * (int)tier, Attack = (int)tier / 2 },
            Move = tier == SpawnTier.Brute ? 2 : 3, GuardPips = tier == SpawnTier.Brute ? 2 : 0
        };

        /// <summary>Optional Saga/quest objective hook: return true = team won, false = team lost, null = keep playing.</summary>
        public Func<MatchState, bool?> StoryObjective { get; set; }

        private readonly DistanceField _moveField = new DistanceField();
        private readonly Func<int, bool> _isOccupied;

        public MatchController(MatchState state, EventBus bus)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
            Bus = bus ?? new EventBus();
            _isOccupied = IsOccupiedIndex; // cached delegate: no per-query allocation
        }

        // ------------------------------------------------------------------ flow

        public void Start()
        {
            if (State.Phase != MatchPhase.NotStarted) throw new InvalidOperationException("Match already started.");
            State.Round = 1;
            State.InitialMonsters = 0;
            foreach (Unit u in State.Units) if (!u.IsHunter) State.InitialMonsters++;
            BeginRound();
        }

        public Unit CurrentHunter
        {
            get
            {
                if (State.SeatOrder.Count == 0) return null;
                int seat = (State.StartSeatOffset + State.TurnIndexInRound) % State.SeatOrder.Count;
                return State.Find(State.SeatOrder[seat]);
            }
        }

        public AwaitingInput Awaiting
        {
            get
            {
                if (State.Phase == MatchPhase.HunterTurn)
                {
                    Unit u = CurrentHunter;
                    return new AwaitingInput(InputKind.Turn, u.Id, u.PlayerIndex, u.IsBot);
                }
                if (State.Phase == MatchPhase.AwaitingReaction)
                {
                    Unit d = State.Find(State.Pending.DefenderId);
                    return new AwaitingInput(InputKind.Reaction, d.Id, d.PlayerIndex, d.IsBot);
                }
                return default;
            }
        }

        public CommandResult Submit(GameCommand command)
        {
            if (State.Phase == MatchPhase.Ended) return CommandResult.Fail("match ended");
            CommandResult r = command.Apply(this);
            if (r.Ok) History.Add(command);
            return r;
        }

        /// <summary>Runs a bot's whole turn (or reaction). Also used by the AutoPlay timeout policy.</summary>
        public void RunAutoPlay()
        {
            if (AutoPlayer == null) throw new InvalidOperationException("No AutoPlayer assigned.");
            AwaitingInput a = Awaiting;
            if (a.Kind == InputKind.Reaction)
            {
                Unit d = State.Find(a.UnitId);
                Submit(new RespondCommand(d.Id, AutoPlayer.ChooseResponse(State, d, State.Pending)));
                return;
            }
            if (a.Kind != InputKind.Turn) return;
            int guard = 0;
            int unitId = a.UnitId;
            while (State.Phase == MatchPhase.HunterTurn && CurrentHunter.Id == unitId && guard++ < MaxCommandsPerBotTurn)
            {
                GameCommand cmd = AutoPlayer.ChooseTurnAction(State, CurrentHunter);
                if (!Submit(cmd).Ok) break;
                if (State.Phase == MatchPhase.AwaitingReaction) return; // a human must react to the bot's attack
            }
            if (State.Phase == MatchPhase.HunterTurn && CurrentHunter.Id == unitId)
                Submit(new EndTurnCommand(unitId));
        }

        private void BeginRound()
        {
            State.TurnIndexInRound = 0;
            Bus.Publish(new RoundStarted { Round = State.Round, Dread = State.Dread });
            BeginHunterTurn();
        }

        private void BeginHunterTurn()
        {
            while (State.TurnIndexInRound < State.SeatOrder.Count)
            {
                Unit u = CurrentHunter;
                WitnessHolds(u);
                bool ready = PrepareHunterTurn(u);
                if (State.Phase == MatchPhase.Ended) return;
                if (ready)
                {
                    State.Phase = MatchPhase.HunterTurn;
                    Bus.Publish(new TurnStarted { UnitId = u.Id, PlayerIndex = u.PlayerIndex, Round = State.Round });
                    return;
                }
                State.TurnIndexInRound++;
            }
            StartWorldPhase();
        }

        /// <summary>Returns false if this hunter's turn is skipped.</summary>
        private bool PrepareHunterTurn(Unit u)
        {
            if (u.IsExtracted) return false;
            if (u.IsDown)
            {
                if (State.Rules.Knockout != KnockoutRule.DropLootAndRespawn) return false;
                Respawn(u);
                return false; // respawning costs your turn
            }

            StatusTickResult tick = u.Statuses.TickTurnStart();
            if (tick.Healing > 0) u.Hp = Math.Min(u.Stats.MaxHp, u.Hp + tick.Healing);
            if (tick.Damage > 0 && ApplyDamage(u, tick.Damage, -1)) return false;

            // Grab & Hold: every rival has had a turn since you started holding, and you still hold → win before acting.
            // (Seat rotation can put you first right after going last, so "next turn" alone would skip rivals.)
            if (State.Rules.Victory == VictoryCondition.RelicHold && u.CarriedRelics >= State.RelicTarget
                && (u.HoldWitnessMask | (1 << u.PlayerIndex)) == AllSeatsMask)
            {
                End(u.PlayerIndex, false, "relic target reached");
                return false;
            }

            u.Cooldowns.Tick();
            u.MovedThisTurn = false;
            if (u.PassiveId == PassiveIds.TreasureSense) RevealCaches(u.Position, 4, u.Id);
            u.RelicTurnsHeld += u.CarriedRelics;
            u.ApRemaining = u.Statuses.Has(StatusType.Stun) ? 0 : u.Stats.ActionPoints + (u.Statuses.Has(StatusType.Haste) ? 1 : 0);
            if (u.Statuses.Has(StatusType.Daze)) u.ApRemaining = Math.Max(0, u.ApRemaining - 1);
            u.Deck?.DrawUpTo(State.Rules.HandSize);
            return true;
        }

        private int AllSeatsMask => (1 << State.SeatOrder.Count) - 1;

        /// <summary>Records that <paramref name="seat"/>'s turn came up (even if skipped) for every current holder.</summary>
        private void WitnessHolds(Unit seat)
        {
            if (State.Rules.Victory != VictoryCondition.RelicHold) return;
            foreach (int id in State.SeatOrder)
            {
                Unit h = State.Find(id);
                if (h != seat && h.CarriedRelics >= State.RelicTarget) h.HoldWitnessMask |= 1 << seat.PlayerIndex;
            }
        }

        private void Respawn(Unit u)
        {
            u.IsDown = false;
            u.Hp = Math.Max(1, u.Stats.MaxHp / 2);
            u.Position = FindFreeNear(u.SpawnPosition);
        }

        private GridPos FindFreeNear(GridPos origin)
        {
            if (State.UnitAt(origin) == null) return origin;
            _moveField.Compute(State.Map, origin, 8);
            for (int r = 1; r <= 8; r++)
                for (int i = 0; i < State.Map.CellCount; i++)
                {
                    GridPos p = State.Map.FromIndex(i);
                    if (_moveField.DistanceTo(p) == r && State.UnitAt(p) == null) return p;
                }
            return origin;
        }

        private void FinishHunterTurn(Unit u, bool timedOut)
        {
            int brace = Math.Min(MaxBrace, Math.Max(0, u.ApRemaining));
            if (brace > 0) u.Statuses.Apply(StatusType.Shield, brace, 0); // until your next turn
            u.ApRemaining = 0;
            u.Deck?.TrimToLimitAuto();
            u.ConsecutiveTimeouts = timedOut ? u.ConsecutiveTimeouts + 1 : 0;
            Bus.Publish(new TurnEnded { UnitId = u.Id, BraceGained = brace, TimedOut = timedOut });
            if (CheckVictory()) return;
            State.TurnIndexInRound++;
            BeginHunterTurn();
        }

        private void StartWorldPhase()
        {
            State.Phase = MatchPhase.WorldPhase;
            State.WorldCursor = 0;
            State.WorldAttacksLeft = 0;
            State.WorldActing = false;
            Bus.Publish(new WorldPhaseStarted { Round = State.Round });
            ContinueWorldPhase();
        }

        /// <summary>
        /// Resumable world phase: each monster decides, moves, then makes up to AttacksPerWorldPhase attacks. When an
        /// attack needs a human reaction we return and resume from (WorldCursor, WorldAttacksLeft) after the response.
        /// </summary>
        private void ContinueWorldPhase()
        {
            while (State.WorldCursor < State.Units.Count)
            {
                Unit m = State.Units[State.WorldCursor];
                if (!State.WorldActing) // a monster that paused for a reaction resumes here; never restart it
                {
                    if (!StartMonsterAction(m)) { State.WorldCursor++; continue; }
                    State.WorldActing = true;
                }
                while (State.WorldAttacksLeft > 0)
                {
                    State.WorldAttacksLeft--;
                    Unit target = PickWorldTarget(m);
                    if (target == null) { State.WorldAttacksLeft = 0; break; }
                    int pips = DrawWorldStrike(m);
                    if (DeclareAttack(m, target, pips, -1)) return; // wait for the defender's reaction
                    if (State.Phase == MatchPhase.Ended) return;
                    if (!m.IsActive) { State.WorldAttacksLeft = 0; break; } // died to a counter
                }
                State.WorldActing = false;
                State.WorldCursor++;
            }
            EndWorldPhase();
        }

        /// <summary>Tick, decide and move one monster. Returns false if it does nothing more this phase.</summary>
        private bool StartMonsterAction(Unit m)
        {
            if (m.IsHunter || !m.IsActive) return false;
            StatusTickResult tick = m.Statuses.TickTurnStart();
            if (tick.Damage > 0 && ApplyDamage(m, tick.Damage, -1)) return false;
            if (m.Statuses.Has(StatusType.Stun) || MonsterBrain == null) return false;

            MonsterDecision d = MonsterBrain.Decide(State, m);
            if (d.MoveTo.HasValue && !m.Statuses.Has(StatusType.Root) && !m.Statuses.Has(StatusType.Daze))
            {
                GridPos from = m.Position;
                m.Position = d.MoveTo.Value;
                Bus.Publish(new UnitMoved { UnitId = m.Id, From = from, To = m.Position, Cost = from.Manhattan(m.Position) });
            }
            if (d.AttackTargetId < 0) return false;
            State.WorldTargetId = d.AttackTargetId;
            State.WorldAttacksLeft = Math.Max(1, m.AttacksPerWorldPhase);
            return true;
        }

        /// <summary>The chosen target if still valid; otherwise (follow-up attacks) the best adjacent hunter, relic holders first.</summary>
        private Unit PickWorldTarget(Unit m)
        {
            Unit t = State.Find(State.WorldTargetId);
            if (t != null && t.IsActive && t.Position.Manhattan(m.Position) <= m.AttackRange) return t;
            Unit best = null;
            foreach (Unit o in State.Units)
            {
                if (!o.IsHunter || !o.IsActive || o.Position.Manhattan(m.Position) > m.AttackRange) continue;
                if (best == null || o.CarriedRelics > best.CarriedRelics) best = o;
            }
            if (best != null) State.WorldTargetId = best.Id;
            return best;
        }

        private int DrawWorldStrike(Unit monster)
        {
            if (monster.Deck == null) return State.Rng.Range(1, 7);
            if (monster.Deck.Draw(1) == 0) return State.Rng.Range(1, 7);
            Card c = monster.Deck.Hand[monster.Deck.Hand.Count - 1];
            monster.Deck.Play(c.InstanceId);
            return c.Def.Pips;
        }

        private void EndWorldPhase()
        {
            if (State.Rules.DreadClock)
            {
                State.Dread++;
                bool wave = State.Rules.DreadWaveEvery > 0 && State.Dread % State.Rules.DreadWaveEvery == 0;
                Bus.Publish(new DreadAdvanced { Dread = State.Dread, Max = State.Rules.DreadMax, WaveTriggered = wave });
                if (wave && State.Rules.DreadWaves && State.Dread < State.Rules.DreadMax) SpawnDreadWave();
                if (State.Rules.TimeLimit == TimeLimitRule.Pursuers)
                {
                    if (State.Dread == State.Rules.DreadMax - 1)
                    {
                        Unit predicted = RelicLeader();
                        Bus.Publish(new PursuersIncoming { PredictedTargetId = predicted != null ? predicted.Id : -1, Count = PursuerDropCount() });
                    }
                    if (State.Dread >= State.Rules.DreadMax) RunOvertime();
                }
            }
            if (CheckVictory()) return;
            State.Round++;
            if (State.SeatOrder.Count > 0) State.StartSeatOffset = (State.StartSeatOffset + 1) % State.SeatOrder.Count;
            BeginRound();
        }

        // ------------------------------------------------------------------ overtime pursuers

        /// <summary>True when the match's time limit has fully expired (collapse, or the end of overtime).</summary>
        public bool TimeExpired
        {
            get
            {
                RulesetConfig r = State.Rules;
                if (!r.DreadClock || State.Dread < r.DreadMax) return false;
                if (r.TimeLimit == TimeLimitRule.Collapse) return true;
                return State.PursuersReleased && State.Round - State.PursuersReleasedRound >= r.PursuerHardCapRounds;
            }
        }

        private void RunOvertime()
        {
            RulesetConfig r = State.Rules;
            int alive = 0;
            foreach (Unit u in State.Units) if (u.IsPursuer && u.IsActive) alive++;

            if (!State.PursuersReleased)
            {
                State.PursuersReleased = true;
                State.PursuersReleasedRound = State.Round;
                int count = PursuerDropCount();
                int spawned = 0;
                for (int i = 0; i < count; i++) if (SpawnPursuer()) spawned++;
                Bus.Publish(new PursuersReleased { Count = spawned, Round = State.Round });
                return;
            }
            int since = State.Round - State.PursuersReleasedRound;
            if (r.PursuerReinforceEvery > 0 && since > 0 && since % r.PursuerReinforceEvery == 0 && alive < r.PursuerMax && SpawnPursuer())
                Bus.Publish(new PursuersReleased { Count = 1, Round = State.Round, Reinforcement = true });
        }

        private int PursuerDropCount()
        {
            RulesetConfig r = State.Rules;
            return Math.Min(r.PursuerCount > 0 ? r.PursuerCount : 1 + State.SeatOrder.Count / 3, r.PursuerMax);
        }

        // ------------------------------------------------------------------ Dread waves

        /// <summary>
        /// Escalation: the vault REFILLS and slowly grows rather than piling up monsters. Each wave tops the live
        /// population up toward (starting monsters + WaveGrowth × wave index), spending a small budget on monsters
        /// spawned 6–12 path tiles from the nearest hunter (out of reach, close enough to matter); then one monster
        /// is promoted to Elite. Tuned with OvertimeEvaluation.WavesImpact (docs/10).
        /// </summary>
        private void SpawnDreadWave()
        {
            RulesetConfig r = State.Rules;
            State.WavesSpawned++;
            int alive = 0;
            foreach (Unit u in State.Units) if (!u.IsHunter && u.IsActive) alive++;
            int budget = r.WaveBudgetBase + State.WavesSpawned;
            int populationCap = Math.Min(r.MaxMonsters, Math.Max(0, State.InitialMonsters) + r.WaveGrowth * State.WavesSpawned);

            var sources = new List<GridPos>();
            foreach (int id in State.SeatOrder) { Unit h = State.Find(id); if (h.IsActive) sources.Add(h.Position); }
            var candidates = new List<GridPos>();
            if (sources.Count > 0)
            {
                _moveField.Compute(State.Map, sources);
                for (int i = 0; i < State.Map.CellCount; i++)
                {
                    GridPos p = State.Map.FromIndex(i);
                    int d = _moveField.DistanceTo(p);
                    if (d < 6 || d > 12 || State.Map.Get(i) != TileType.Floor || State.UnitAt(p) != null || State.GroundLoot.ContainsKey(p)) continue;
                    candidates.Add(p);
                }
            }

            int spawned = 0;
            while (budget > 0 && candidates.Count > 0 && alive < populationCap)
            {
                SpawnTier tier = budget >= 3 && State.Rng.Chance(0.3f) ? SpawnTier.Brute : SpawnTier.Grunt;
                int pick = State.Rng.Range(0, candidates.Count);
                GridPos at = candidates[pick];
                candidates.RemoveAll(c => c == at);
                AddMonster(WaveMonsterFactory(tier), at);
                budget -= (int)tier;
                alive++;
                spawned++;
            }
            State.WaveMonstersSpawned += spawned;

            // Elite promotion: a random regular monster becomes tougher, faster and nastier.
            var promotable = new List<Unit>();
            foreach (Unit u in State.Units) if (!u.IsHunter && !u.IsPursuer && !u.IsElite && u.IsActive) promotable.Add(u);
            int promotedId = -1;
            if (promotable.Count > 0)
            {
                Unit e = promotable[State.Rng.Range(0, promotable.Count)];
                e.IsElite = true;
                e.Stats.MaxHp += e.Stats.MaxHp / 2;
                e.Hp = e.Stats.MaxHp;
                e.Stats.Attack += 1;
                e.MonsterMove += 1;
                promotedId = e.Id;
            }
            Bus.Publish(new DreadWave { Index = State.WavesSpawned, Spawned = spawned, PromotedId = promotedId });
        }

        private Unit AddMonster(MonsterSetup m, GridPos at)
        {
            Deck worldDeck = null;
            int nextId = 0;
            foreach (Unit u in State.Units)
            {
                nextId = Math.Max(nextId, u.Id);
                if (!u.IsHunter && u.Deck != null) worldDeck = u.Deck;
            }
            var unit = new Unit
            {
                Id = nextId + 1, DefinitionId = m.DefinitionId, Kind = m.Kind, TeamId = 0,
                Position = at, SpawnPosition = at, Stats = m.Stats, Hp = m.Stats.MaxHp,
                MonsterMove = m.Move, AttackRange = m.AttackRange, MonsterGuardPips = m.GuardPips, BrainId = m.BrainId,
                AttacksPerWorldPhase = m.AttacksPerWorldPhase, Deck = worldDeck
            };
            State.Units.Add(unit);
            return unit;
        }

        /// <summary>Drops a pursuer 5–9 path tiles from the relic leader: in striking range next world phase, with one turn to react.</summary>
        private bool SpawnPursuer()
        {
            Unit leader = RelicLeader();
            GridPos? spot = null;
            if (leader != null)
            {
                _moveField.Compute(State.Map, leader.Position, 10);
                var candidates = new List<GridPos>();
                for (int i = 0; i < State.Map.CellCount; i++)
                {
                    GridPos p = State.Map.FromIndex(i);
                    int d = _moveField.DistanceTo(p);
                    if (d >= 5 && d <= 9 && State.UnitAt(p) == null) candidates.Add(p);
                }
                if (candidates.Count > 0) spot = candidates[State.Rng.Range(0, candidates.Count)];
            }
            if (!spot.HasValue)
            {
                for (int i = 0; i < State.Map.CellCount && !spot.HasValue; i++)
                    if (State.Map.Get(i) == TileType.Exit) spot = FindFreeNear(State.Map.FromIndex(i));
            }
            if (!spot.HasValue) return false;

            AddMonster(PursuerFactory(), spot.Value).IsPursuer = true;
            State.PursuersSpawned++;
            return true;
        }

        /// <summary>Random pick among the 5 empty floor tiles farthest (by path) from every active hunter.</summary>
        private GridPos FarthestFromHunters()
        {
            var sources = new List<GridPos>();
            foreach (int id in State.SeatOrder) { Unit h = State.Find(id); if (h.IsActive) sources.Add(h.Position); }
            _moveField.Compute(State.Map, sources);
            var best = new List<KeyValuePair<int, GridPos>>();
            for (int i = 0; i < State.Map.CellCount; i++)
            {
                GridPos p = State.Map.FromIndex(i);
                int d = _moveField.DistanceTo(p);
                if (d == DistanceField.Unreached || State.Map.Get(i) != TileType.Floor || State.UnitAt(p) != null || State.GroundLoot.ContainsKey(p)) continue;
                best.Add(new KeyValuePair<int, GridPos>(d, p));
            }
            if (best.Count == 0) return State.Find(State.SeatOrder[0]).SpawnPosition;
            best.Sort((a, b) => b.Key != a.Key ? b.Key.CompareTo(a.Key) : a.Value.GetHashCode().CompareTo(b.Value.GetHashCode()));
            return best[State.Rng.Range(0, Math.Min(5, best.Count))].Value;
        }

        /// <summary>Hunter holding the most relics (ties → most carried value); null if nobody holds one.</summary>
        public Unit RelicLeader()
        {
            Unit best = null;
            foreach (int id in State.SeatOrder)
            {
                Unit h = State.Find(id);
                if (!h.IsActive || h.CarriedRelics == 0) continue;
                if (best == null || h.CarriedRelics > best.CarriedRelics ||
                    (h.CarriedRelics == best.CarriedRelics && h.CarriedValue > best.CarriedValue)) best = h;
            }
            if (best != null) return best;
            foreach (int id in State.SeatOrder) { Unit h = State.Find(id); if (h.IsActive) return h; }
            return null;
        }

        // ------------------------------------------------------------------ command handlers

        private CommandResult ValidateActor(GameCommand c, out Unit u, int apCost)
        {
            u = null;
            if (State.Phase != MatchPhase.HunterTurn) return CommandResult.Fail("not a hunter turn");
            u = CurrentHunter;
            if (u.Id != c.ActorId) return CommandResult.Fail("not your turn");
            if (u.ApRemaining < apCost) return CommandResult.Fail("not enough AP");
            return CommandResult.Success;
        }

        public int MovementAllowance(Unit u, Card card)
        {
            int pips = card.Def.Pips;
            if (u.Statuses.Has(StatusType.Slow)) pips = Math.Max(1, pips - 2);
            return pips;
        }

        /// <summary>Fills <paramref name="results"/> with tiles reachable by playing <paramref name="card"/> for movement.</summary>
        public void GetReachable(Unit u, Card card, List<GridPos> results)
        {
            _moveField.Compute(State.Map, u.Position, MovementAllowance(u, card), _isOccupied);
            _moveField.CollectReachable(results);
        }

        internal CommandResult HandleMove(MoveCommand c)
        {
            CommandResult v = ValidateActor(c, out Unit u, 1);
            if (!v.Ok) return v;
            if (u.Statuses.Has(StatusType.Root)) return CommandResult.Fail("rooted");
            Card card = u.Deck.FindInHand(c.CardInstanceId);
            if (card == null) return CommandResult.Fail("card not in hand");
            _moveField.Compute(State.Map, u.Position, MovementAllowance(u, card), _isOccupied);
            int cost = _moveField.DistanceTo(c.Destination);
            if (cost == DistanceField.Unreached || cost == 0) return CommandResult.Fail("destination unreachable");

            u.Deck.Play(card.InstanceId);
            u.ApRemaining--;
            GridPos from = u.Position;
            u.Position = c.Destination;
            u.MovedThisTurn = true;
            Bus.Publish(new CardPlayed { UnitId = u.Id, CardInstanceId = card.InstanceId, AsMovement = true });
            Bus.Publish(new UnitMoved { UnitId = u.Id, From = from, To = u.Position, Cost = cost });

            int bleed = u.Statuses.StacksOf(StatusType.Bleed);
            if (bleed > 0) ApplyDamage(u, Math.Min(bleed, cost), -1);
            if (u.IsActive && State.Map.Get(u.Position) == TileType.Lava) u.Statuses.Apply(StatusType.Burn, 1, 2);
            return CommandResult.Success;
        }

        internal CommandResult HandleAttack(AttackCommand c)
        {
            CommandResult v = ValidateActor(c, out Unit u, 1);
            if (!v.Ok) return v;
            Card card = u.Deck.FindInHand(c.CardInstanceId);
            if (card == null || card.Def.Type != CardType.Strike) return CommandResult.Fail("need a Strike card");
            Unit target = State.Find(c.TargetId);
            if (target == null || !target.IsActive) return CommandResult.Fail("invalid target");
            if (!State.AreHostile(u, target)) return CommandResult.Fail("target not hostile under these rules");
            if (u.Position.Manhattan(target.Position) > u.AttackRange) return CommandResult.Fail("out of range");

            u.Deck.Play(card.InstanceId);
            u.ApRemaining--;
            Bus.Publish(new CardPlayed { UnitId = u.Id, CardInstanceId = card.InstanceId, AsMovement = false });
            DeclareAttack(u, target, card.Def.Pips, card.InstanceId, card.Def.EffectId);
            // A bot defender may have countered and knocked the attacker out mid-turn.
            if (State.Phase == MatchPhase.HunterTurn && !u.IsActive) FinishHunterTurn(u, false);
            return CommandResult.Success;
        }

        /// <summary>Returns true if the match is now waiting for a human reaction.</summary>
        private bool DeclareAttack(Unit attacker, Unit defender, int pips, int cardId, string effectId = null)
        {
            bool needsHumanResponse = defender.IsHunter && defender.Deck != null && !defender.IsBot && !defender.Statuses.Has(StatusType.Stun);
            State.Pending = new PendingAttack { AttackerId = attacker.Id, DefenderId = defender.Id, StrikePips = pips, StrikeCardInstanceId = cardId, StrikeEffectId = effectId };
            bool hidden = State.Rules.HiddenCommit && defender.IsHunter;
            Bus.Publish(new AttackDeclared { AttackerId = attacker.Id, DefenderId = defender.Id, StrikePips = hidden ? 0 : pips,
                AwaitingResponse = needsHumanResponse, Hidden = hidden });

            if (needsHumanResponse)
            {
                State.Phase = MatchPhase.AwaitingReaction;
                return true;
            }

            ResponseKind kind = ResponseKind.None;
            int responsePips = 0;
            CardDef responseDef = null;
            if (!defender.IsHunter && defender.MonsterGuardPips > 0)
            {
                kind = ResponseKind.Guard;
                responsePips = defender.MonsterGuardPips;
            }
            else if (defender.IsHunter && defender.IsBot && AutoPlayer != null && !defender.Statuses.Has(StatusType.Stun))
            {
                int cardIdResp = AutoPlayer.ChooseResponse(State, defender, State.Pending);
                Card rc = cardIdResp >= 0 ? defender.Deck.FindInHand(cardIdResp) : null;
                if (rc != null && rc.Def.IsReaction)
                {
                    defender.Deck.Play(rc.InstanceId);
                    kind = CombatResolver.ResponseFor(rc.Def.Type);
                    responsePips = rc.Def.Pips;
                    responseDef = rc.Def;
                }
            }
            ResolvePending(kind, responsePips, responseDef);
            return false;
        }

        internal CommandResult HandleRespond(RespondCommand c)
        {
            if (State.Phase != MatchPhase.AwaitingReaction) return CommandResult.Fail("no pending attack");
            if (State.Pending.DefenderId != c.ActorId) return CommandResult.Fail("not the defender");
            Unit d = State.Find(c.ActorId);

            ResponseKind kind = ResponseKind.None;
            int pips = 0;
            CardDef responseDef = null;
            if (c.CardInstanceId >= 0)
            {
                Card card = d.Deck.FindInHand(c.CardInstanceId);
                if (card == null || !card.Def.IsReaction) return CommandResult.Fail("need a Guard/Counter/Dash card");
                d.Deck.Play(card.InstanceId);
                kind = CombatResolver.ResponseFor(card.Def.Type);
                pips = card.Def.Pips;
                responseDef = card.Def;
            }
            d.ConsecutiveTimeouts = c.TimedOut ? d.ConsecutiveTimeouts + 1 : 0;

            bool wasWorldPhase = State.Find(State.Pending.AttackerId).Kind != UnitKind.Hunter;
            ResolvePending(kind, pips, responseDef);
            if (State.Phase == MatchPhase.Ended) return CommandResult.Success;

            if (wasWorldPhase)
            {
                State.Phase = MatchPhase.WorldPhase;
                ContinueWorldPhase();
            }
            else
            {
                State.Phase = MatchPhase.HunterTurn;
                Unit current = CurrentHunter;
                if (!current.IsActive) FinishHunterTurn(current, false); // attacker died to a counter
            }
            return CommandResult.Success;
        }

        public AttackContext BuildContext(Unit attacker, Unit defender, int strikePips, ResponseKind response, int responsePips)
        {
            return new AttackContext
            {
                Attacker = attacker.Stats,
                Defender = defender.Stats,
                StrikePips = AdjustedStrikePips(attacker, defender, strikePips),
                Response = response,
                ResponsePips = AdjustedResponsePips(defender, response, responsePips),
                AttackerOnHighGround = State.Map.Get(attacker.Position) == TileType.HighGround && State.Map.Get(defender.Position) != TileType.HighGround,
                Flanking = CountHostilesAdjacent(defender, attacker) > 0,
                DefenderMarked = defender.Statuses.Has(StatusType.Marked),
                AttackerBlind = attacker.Statuses.Has(StatusType.Blind),
                DefenderBurning = defender.Statuses.Has(StatusType.Burn),
                DefenderGreedy = defender.Statuses.Has(StatusType.Greed)
            };
        }

        private int CountHostilesAdjacent(Unit defender, Unit excluding)
        {
            int n = 0;
            for (int i = 0; i < State.Units.Count; i++)
            {
                Unit o = State.Units[i];
                if (o == excluding || o == defender || !o.IsActive) continue;
                if (o.Position.Manhattan(defender.Position) == 1 && State.AreHostile(o, defender)) n++;
            }
            return n;
        }

        private void ResolvePending(ResponseKind kind, int responsePips, CardDef responseDef = null)
        {
            PendingAttack p = State.Pending;
            State.Pending = null;
            Unit a = State.Find(p.AttackerId);
            Unit d = State.Find(p.DefenderId);
            AttackOutcome o = CombatResolver.Resolve(BuildContext(a, d, p.StrikePips, kind, responsePips));
            Bus.Publish(new ExchangeRevealed { AttackerId = a.Id, DefenderId = d.Id, StrikePips = p.StrikePips,
                Response = kind, ResponsePips = responsePips });
            Bus.Publish(new AttackResolved { AttackerId = a.Id, DefenderId = d.Id, Outcome = o });
            if (o.DamageToDefender > 0) ApplyDamage(d, o.DamageToDefender, a.Id);
            if (o.DamageToAttacker > 0) ApplyDamage(a, o.DamageToAttacker, d.Id);

            // Card effects and passives that trigger off the exchange.
            bool hit = o.DamageToDefender > 0 && !o.Evaded;
            if (hit && d.IsActive && p.StrikeEffectId != null) CardEffects.OnStrikeHit(this, a, d, p.StrikeEffectId);
            if (responseDef?.EffectId != null && d.IsActive) CardEffects.OnReaction(this, d, a, responseDef, o);
            if (o.Countered && d.IsActive && d.PassiveId == PassiveIds.Riposte) d.Deck?.Draw(1);
        }

        /// <summary>Response pips after passives/statuses (Bulwark +1 Guard, Focus +2 Counter). Used by resolution AND previews.</summary>
        public static int AdjustedResponsePips(Unit defender, ResponseKind kind, int pips)
        {
            if (kind == ResponseKind.Guard && defender.PassiveId == PassiveIds.Bulwark) pips += 1;
            if (kind == ResponseKind.Counter && defender.Statuses.Has(StatusType.Focus)) pips += 2;
            return pips;
        }

        /// <summary>Strike pips after passives (Ranger Steady Aim +1 if stationary; −1 point-blank).</summary>
        public static int AdjustedStrikePips(Unit attacker, Unit defender, int pips)
        {
            if (attacker.PassiveId == PassiveIds.SteadyAim)
            {
                if (!attacker.MovedThisTurn) pips += 1;
                if (attacker.Position.Manhattan(defender.Position) == 1) pips = Math.Max(1, pips - 1);
            }
            return pips;
        }

        // ------------------------------------------------------------------ shared helpers for effects

        /// <summary>Heal with Mender Lifebond (+1 to the healer when healing someone else).</summary>
        internal void Heal(Unit healer, Unit target, int amount)
        {
            if (target == null || !target.IsActive || amount <= 0) return;
            int before = target.Hp;
            target.Hp = Math.Min(target.Stats.MaxHp, target.Hp + amount);
            Bus.Publish(new UnitHealed { UnitId = target.Id, Amount = target.Hp - before, HpAfter = target.Hp });
            if (healer != null && healer != target && healer.PassiveId == PassiveIds.Lifebond && healer.IsActive)
                healer.Hp = Math.Min(healer.Stats.MaxHp, healer.Hp + 1);
        }

        /// <summary>Moves hidden caches within <paramref name="radius"/> onto the board as ground loot.</summary>
        internal int RevealCaches(GridPos center, int radius, int revealerId)
        {
            int n = 0;
            List<GridPos> keys = null;
            foreach (GridPos p in State.HiddenCaches.Keys)
                if (p.Manhattan(center) <= radius) (keys ??= new List<GridPos>()).Add(p);
            if (keys == null) return 0;
            foreach (GridPos p in keys)
            {
                List<LootItem> items = State.HiddenCaches[p];
                State.HiddenCaches.Remove(p);
                if (!State.GroundLoot.TryGetValue(p, out List<LootItem> pile)) State.GroundLoot[p] = pile = new List<LootItem>();
                pile.AddRange(items);
                Bus.Publish(new CacheRevealed { Position = p, RevealerId = revealerId, ContainsEgg = items.Exists(i => i.IsEgg) });
                n++;
            }
            return n;
        }

        internal CommandResult HandleTrick(PlayTrickCommand c)
        {
            CommandResult v = ValidateActor(c, out Unit u, 1);
            if (!v.Ok) return v;
            Card card = u.Deck.FindInHand(c.CardInstanceId);
            if (card == null || card.Def.Type != CardType.Trick) return CommandResult.Fail("need a Trick card");
            if (string.IsNullOrEmpty(card.Def.EffectId)) return CommandResult.Fail("this Trick has no effect (play it for movement)");
            CommandResult r = CardEffects.PlayTrick(this, u, card, c);
            if (!r.Ok) return r;
            u.Deck.Play(card.InstanceId);
            u.ApRemaining--;
            Bus.Publish(new CardPlayed { UnitId = u.Id, CardInstanceId = card.InstanceId, AsMovement = false });
            Bus.Publish(new TrickPlayed { UnitId = u.Id, EffectId = card.Def.EffectId, TargetId = c.TargetId });
            if (CheckVictory()) return CommandResult.Success;
            if (State.Phase == MatchPhase.HunterTurn && !u.IsActive) FinishHunterTurn(u, false);
            return CommandResult.Success;
        }

        /// <summary>Returns true if the unit was knocked out.</summary>
        private bool ApplyDamage(Unit u, int amount, int sourceId)
        {
            int through = u.Statuses.AbsorbWithShield(amount);
            u.Hp = Math.Max(0, u.Hp - through);
            Bus.Publish(new UnitDamaged { UnitId = u.Id, Amount = through, HpAfter = u.Hp });
            if (u.Hp > 0) return false;
            KnockOut(u, sourceId);
            return true;
        }

        private void KnockOut(Unit u, int sourceId = -1)
        {
            // A pursuer that knocks out a hunter CAPTURES their relics and the vault re-hides them as far from every
            // hunter as possible: the leader is punished, but relics never leave the game (no stalemates).
            Unit killer = sourceId >= 0 ? State.Find(sourceId) : null;
            if (killer != null && killer.IsPursuer && killer.IsActive && u.IsHunter && u.CarriedRelics > 0)
            {
                int captured = 0;
                for (int i = u.Carried.Count - 1; i >= 0; i--)
                {
                    if (!u.Carried[i].IsRelic) continue;
                    LootItem relic = u.Carried[i];
                    u.Carried.RemoveAt(i);
                    GridPos spot = FarthestFromHunters();
                    if (!State.GroundLoot.TryGetValue(spot, out List<LootItem> hidePile))
                        State.GroundLoot[spot] = hidePile = new List<LootItem>();
                    hidePile.Add(relic);
                    Bus.Publish(new RelicReburied { Position = spot });
                    captured++;
                }
                Bus.Publish(new RelicsCaptured { PursuerId = killer.Id, VictimId = u.Id, Count = captured });
            }
            int dropped = u.Carried.Count;
            if (dropped > 0)
            {
                if (!State.GroundLoot.TryGetValue(u.Position, out List<LootItem> pile))
                    State.GroundLoot[u.Position] = pile = new List<LootItem>();
                pile.AddRange(u.Carried);
                u.Carried.Clear();
            }
            u.IsDown = true;
            Bus.Publish(new UnitKnockedOut { UnitId = u.Id, LootDropped = dropped });
            CheckVictory();
        }

        internal CommandResult HandleInteract(InteractCommand c)
        {
            CommandResult v = ValidateActor(c, out Unit u, 1);
            if (!v.Ok) return v;

            // 1) Heist extraction / bank at exit
            if (State.Rules.Victory == VictoryCondition.RelicHeist && State.Map.Get(u.Position) == TileType.Exit
                && u.CarriedRelics >= State.RelicTarget)
            {
                u.ApRemaining--;
                Bank(u);
                End(u.PlayerIndex, false, "relic target reached");
                return CommandResult.Success;
            }
            int bankable = State.Rules.Victory == VictoryCondition.RelicHeist ? u.Carried.Count - u.CarriedRelics : u.Carried.Count;
            if (State.Map.Get(u.Position) == TileType.Exit && bankable > 0)
            {
                Bank(u);
                u.ApRemaining--;
                CheckVictory();
                return CommandResult.Success;
            }
            // 2) Extract (co-op): standing on the exit with nothing left to bank
            if (State.Map.Get(u.Position) == TileType.Exit && State.Rules.Victory == VictoryCondition.ClearAndEscape)
            {
                u.ApRemaining = 0;
                u.IsExtracted = true;
                if (!CheckVictory()) FinishHunterTurn(u, false);
                return CommandResult.Success;
            }
            // 3) Pick up loot. Relics come first, and a relic swaps out your least valuable non-relic item if your
            //    bag is full — a bag of trinkets must never lock a hunter out of the objective.
            if (State.GroundLoot.TryGetValue(u.Position, out List<LootItem> pile) && pile.Count > 0)
            {
                int pick = pile.Count - 1;
                for (int i = 0; i < pile.Count; i++) if (pile[i].IsRelic) { pick = i; break; }
                LootItem item = pile[pick];

                if (u.Carried.Count >= u.Stats.Carry)
                {
                    int drop = -1;
                    if (item.IsRelic)
                        for (int i = 0; i < u.Carried.Count; i++)
                            if (!u.Carried[i].IsRelic && (drop < 0 || u.Carried[i].Value < u.Carried[drop].Value)) drop = i;
                    if (drop < 0) return CommandResult.Fail("bag full");
                    pile.Add(u.Carried[drop]);
                    u.Carried.RemoveAt(drop);
                }

                pile.Remove(item);
                if (pile.Count == 0) State.GroundLoot.Remove(u.Position);
                u.Carried.Add(item);
                u.ApRemaining--;
                Bus.Publish(new LootPickedUp { UnitId = u.Id, ItemId = item.ItemId, IsRelic = item.IsRelic, IsEgg = item.IsEgg });
                CheckVictory();
                return CommandResult.Success;
            }
            // 4) Revive an adjacent downed ally
            if (State.Rules.Knockout == KnockoutRule.TeammateRevive)
            {
                for (int i = 0; i < State.Units.Count; i++)
                {
                    Unit o = State.Units[i];
                    if (!o.IsHunter || !o.IsDown || o.TeamId != u.TeamId) continue;
                    if (o.Position.Manhattan(u.Position) > 1) continue;
                    o.IsDown = false;
                    o.Hp = Math.Max(1, o.Stats.MaxHp / 3);
                    u.ApRemaining--;
                    return CommandResult.Success;
                }
            }
            return CommandResult.Fail("nothing to interact with");
        }

        private void Bank(Unit u)
        {
            // Heist: relics only leave your bag by winning (extraction); everything else banks normally.
            bool keepRelics = State.Rules.Victory == VictoryCondition.RelicHeist && u.CarriedRelics < State.RelicTarget;
            int value = 0, relics = 0;
            for (int i = u.Carried.Count - 1; i >= 0; i--)
            {
                if (keepRelics && u.Carried[i].IsRelic) continue;
                value += u.Carried[i].Value;
                if (u.Carried[i].IsRelic) relics++;
                u.Carried.RemoveAt(i);
            }
            int seat = Math.Max(0, u.PlayerIndex);
            State.BankedValue[seat] += value;
            State.BankedRelics[seat] += relics;
            State.TeamBankedRelics += relics;
            Bus.Publish(new LootBanked { UnitId = u.Id, PlayerIndex = u.PlayerIndex, Value = value, Relics = relics });
        }

        internal CommandResult HandleSkill(UseSkillCommand c)
        {
            if (State.Phase == MatchPhase.HunterTurn && CurrentHunter.Id == c.ActorId)
            {
                SkillDef pre = CurrentHunter.FindSkill(c.SkillId);
                if (pre == null) return CommandResult.Fail("unknown skill");
                CommandResult v = ValidateActor(c, out Unit u, pre.ApCost);
                if (!v.Ok) return v;
                if (!u.Cooldowns.IsReady(pre.Id)) return CommandResult.Fail("on cooldown");
                if (!SkillEffects.TryGet(pre.Id, out SkillEffect effect)) return CommandResult.Fail("skill has no effect registered");

                CommandResult r = effect(this, u, pre, c);
                if (!r.Ok) return r;
                u.ApRemaining -= pre.ApCost;
                u.Cooldowns.Trigger(pre.Id, pre.CooldownRounds);
                Bus.Publish(new SkillUsed { UnitId = u.Id, SkillId = pre.Id, TargetId = c.TargetId });
                if (CheckVictory()) return CommandResult.Success;
                if (State.Phase == MatchPhase.HunterTurn && !u.IsActive) FinishHunterTurn(u, false);
                return CommandResult.Success;
            }
            return CommandResult.Fail("not your turn");
        }

        /// <summary>For skill effects: damage that respects Shield and knock-out rules.</summary>
        internal bool DealDamage(Unit u, int amount, int sourceId) => ApplyDamage(u, amount, sourceId);

        /// <summary>True if <paramref name="unit"/> can reach <paramref name="tile"/> within <paramref name="maxCost"/> (occupied tiles block).</summary>
        public bool IsReachableWithin(Unit unit, GridPos tile, int maxCost)
        {
            _moveField.Compute(State.Map, unit.Position, maxCost, _isOccupied);
            int d = _moveField.DistanceTo(tile);
            return d != DistanceField.Unreached && d > 0;
        }

        internal CommandResult HandleEndTurn(EndTurnCommand c)
        {
            CommandResult v = ValidateActor(c, out Unit u, 0);
            if (!v.Ok) return v;
            FinishHunterTurn(u, c.TimedOut);
            return CommandResult.Success;
        }

        // ------------------------------------------------------------------ victory

        private bool CheckVictory()
        {
            if (State.Phase == MatchPhase.Ended) return true;
            RulesetConfig r = State.Rules;
            bool dreadOver = TimeExpired;

            if (r.Victory == VictoryCondition.RelicHeist || r.Victory == VictoryCondition.RelicHold)
                foreach (int id in State.SeatOrder)
                {
                    Unit h = State.Find(id);
                    if (h.IsActive && h.CarriedRelics >= State.RelicTarget)
                    {
                        if (!h.Statuses.Has(StatusType.Marked)) h.HoldWitnessMask = 0; // a new hold starts now
                        h.Statuses.Apply(StatusType.Marked, 1, 99);
                    }
                    else if (h.Statuses.Has(StatusType.Marked))
                    {
                        h.Statuses.Remove(StatusType.Marked);
                        h.HoldWitnessMask = 0;
                    }
                }

            switch (r.Victory)
            {
                case VictoryCondition.RelicEscape:
                    for (int s = 0; s < State.SeatOrder.Count; s++)
                        if (State.BankedRelics[s] >= State.RelicTarget) return End(s, false, "relic target reached");
                    if (dreadOver) return End(HighestBankedSeat(), false, "vault collapsed: most loot wins");
                    break;

                case VictoryCondition.RelicGrab:
                    for (int s = 0; s < State.SeatOrder.Count; s++)
                        if (State.Find(State.SeatOrder[s]).CarriedRelics >= State.RelicTarget) return End(s, false, "relic target reached");
                    if (dreadOver) return End(HighestBankedSeat(), false, "vault collapsed: most loot wins");
                    break;

                case VictoryCondition.RelicHeist:
                case VictoryCondition.RelicHold:
                    if (dreadOver) return End(HighestBankedSeat(), false, "vault collapsed: most loot wins");
                    break;

                case VictoryCondition.HighestBankedValue:
                    if (dreadOver) return End(HighestBankedSeat(), false, "vault collapsed");
                    break;

                case VictoryCondition.ClearAndEscape:
                {
                    bool anyUp = false, allOut = true;
                    foreach (int id in State.SeatOrder)
                    {
                        Unit h = State.Find(id);
                        if (!h.IsDown || h.IsExtracted) anyUp = true;
                        if (!h.IsExtracted && !h.IsDown) allOut = false;
                    }
                    if (!anyUp) return End(-1, false, "party wiped");
                    if (allOut && State.TeamBankedRelics >= State.RelicsOnMap) return End(-1, true, "all relics recovered");
                    if (allOut) return End(-1, false, "escaped without every relic");
                    if (dreadOver) return End(-1, false, "vault collapsed");
                    break;
                }

                case VictoryCondition.StoryObjective:
                {
                    bool? result = StoryObjective?.Invoke(State);
                    if (result.HasValue) return End(-1, result.Value, result.Value ? "objective complete" : "objective failed");
                    if (dreadOver) return End(-1, false, "vault collapsed");
                    break;
                }
            }
            return false;
        }

        /// <summary>Most banked value; ties broken by value still carried; a full tie is a draw (-1). Never favours a seat.</summary>
        private int HighestBankedSeat()
        {
            int best = -1;
            bool tied = false;
            for (int s = 0; s < State.SeatOrder.Count; s++)
            {
                if (best < 0) { best = s; continue; }
                int cmp = CompareSeats(s, best);
                if (cmp > 0) { best = s; tied = false; }
                else if (cmp == 0) tied = true;
            }
            return tied ? -1 : best;
        }

        private int CompareSeats(int a, int b)
        {
            if (State.Rules.Victory == VictoryCondition.RelicGrab || State.Rules.Victory == VictoryCondition.RelicHeist
                || State.Rules.Victory == VictoryCondition.RelicHold)
            {
                // Grab: relics held decide first; then everything you're holding or banked.
                Unit ua = State.Find(State.SeatOrder[a]), ub = State.Find(State.SeatOrder[b]);
                int byRelics = ua.CarriedRelics.CompareTo(ub.CarriedRelics);
                if (byRelics != 0) return byRelics;
                int byLoot = (State.BankedValue[a] + ua.CarriedValue).CompareTo(State.BankedValue[b] + ub.CarriedValue);
                if (byLoot != 0) return byLoot;
                return ua.RelicTurnsHeld.CompareTo(ub.RelicTurnsHeld); // who controlled relics longest
            }
            int c = State.BankedValue[a].CompareTo(State.BankedValue[b]);
            if (c != 0) return c;
            return State.Find(State.SeatOrder[a]).CarriedValue.CompareTo(State.Find(State.SeatOrder[b]).CarriedValue);
        }

        private bool End(int winningSeat, bool teamWon, string reason)
        {
            State.Phase = MatchPhase.Ended;
            Bus.Publish(new MatchEnded { WinningPlayer = winningSeat, TeamWon = teamWon, Reason = reason });
            return true;
        }

        private bool IsOccupiedIndex(int index)
        {
            GridPos p = State.Map.FromIndex(index);
            return State.UnitAt(p) != null;
        }
    }
}
