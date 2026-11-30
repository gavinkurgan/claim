using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.Random;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Core.AI
{
    public struct MonsterDecision
    {
        public GridPos? MoveTo;
        public int AttackTargetId; // -1 = none
        public static MonsterDecision Idle => new MonsterDecision { AttackTargetId = -1 };
    }

    public interface IMonsterBrain
    {
        MonsterDecision Decide(MatchState state, Unit monster);
    }

    /// <summary>Plays turns and reactions for bots, AutoPlay timeouts and autopilot seats.</summary>
    public interface IAutoPlayer
    {
        GameCommand ChooseTurnAction(MatchState state, Unit hunter);
        /// <returns>Card instance id to respond with, or -1 to take the hit.</returns>
        int ChooseResponse(MatchState state, Unit defender, PendingAttack attack);
    }

    /// <summary>
    /// Monster brain: score "attack X" and "approach X" for every hunter, pick the best.
    /// Archetype personality = weights (Brute: high attack weight; Thief: loves loot carriers; Skirmisher: avoids high-HP).
    /// </summary>
    public sealed class MonsterBrain : IMonsterBrain
    {
        public sealed class Profile
        {
            public float AttackWeight = 1.0f;
            public float ApproachWeight = 0.6f;
            public float LootGreed = 0.3f;        // prefers hunters carrying loot (thief archetype → 1.0)
            public float FinisherInstinct = 0.5f; // prefers wounded targets
            public int AggroRange = 8;
            public float RelicFocus = 0f;         // extra desirability per relic carried (pursuers: hunt the leader)
        }

        public const string PursuerBrainId = "pursuer";

        private readonly Dictionary<string, Profile> _profiles = new Dictionary<string, Profile>();
        private readonly Profile _default = new Profile();
        private readonly DistanceField _field = new DistanceField();
        private readonly List<GridPos> _path = new List<GridPos>(32);
        private MatchState _state;
        private readonly Func<int, bool> _blocked;

        public MonsterBrain()
        {
            _blocked = IsBlocked;
            Register(PursuerBrainId, new Profile
            {
                AttackWeight = 2.0f, ApproachWeight = 1.5f, LootGreed = 0.5f, FinisherInstinct = 0.4f,
                AggroRange = 999, RelicFocus = 2.0f
            });
        }

        public void Register(string brainId, Profile profile) => _profiles[brainId] = profile;

        public MonsterDecision Decide(MatchState state, Unit m)
        {
            _state = state;
            Profile p = m.BrainId != null && _profiles.TryGetValue(m.BrainId, out Profile found) ? found : _default;
            _field.Compute(state.Map, m.Position, int.MaxValue - 8, _blocked);

            float bestScore = 0f;
            MonsterDecision best = MonsterDecision.Idle;

            for (int i = 0; i < state.Units.Count; i++)
            {
                Unit h = state.Units[i];
                if (!h.IsHunter || !h.IsActive) continue;

                float hpFactor = 1f - (float)h.Hp / Math.Max(1, h.Stats.MaxHp);
                float lootFactor = Math.Min(1f, h.Carried.Count / 3f);
                float desirability = 0.4f + hpFactor * p.FinisherInstinct + lootFactor * p.LootGreed + h.CarriedRelics * p.RelicFocus;

                int dist = h.Position.Manhattan(m.Position);
                if (dist <= m.AttackRange)
                {
                    float s = p.AttackWeight * desirability;
                    if (s > bestScore) { bestScore = s; best = new MonsterDecision { AttackTargetId = h.Id }; }
                    continue;
                }
                if (dist > p.AggroRange) continue;

                // Approach: move along the path toward the tile next to the hunter, up to MonsterMove.
                GridPos? stop = ApproachTile(h, m);
                if (!stop.HasValue) continue;
                int after = stop.Value.Manhattan(h.Position);
                float closeness = UtilityCurves.Inverse(after, 1f, p.AggroRange);
                float sApproach = p.ApproachWeight * desirability * (0.5f + 0.5f * closeness);
                if (after <= m.AttackRange) sApproach += p.AttackWeight * desirability * 0.5f; // move-then-hit
                if (sApproach > bestScore)
                {
                    bestScore = sApproach;
                    best = new MonsterDecision { MoveTo = stop, AttackTargetId = after <= m.AttackRange ? h.Id : -1 };
                }
            }
            return best;
        }

        private GridPos? ApproachTile(Unit target, Unit m)
        {
            GridPos? bestTile = null;
            int bestDist = DistanceField.Unreached;
            for (int d = 0; d < 4; d++)
            {
                GridPos adj = target.Position + GridPos.Directions4[d];
                int dist = _field.DistanceTo(adj);
                if (dist < bestDist) { bestDist = dist; bestTile = adj; }
            }
            if (!bestTile.HasValue || !_field.TryGetPath(bestTile.Value, _path) || _path.Count < 2) return null;

            // Walk the path as far as the monster's movement allows.
            GridPos stop = _path[0];
            for (int i = 1; i < _path.Count; i++)
            {
                if (_field.DistanceTo(_path[i]) > m.MonsterMove) break;
                stop = _path[i];
            }
            return stop == m.Position ? (GridPos?)null : stop;
        }

        private bool IsBlocked(int index) => _state.UnitAt(_state.Map.FromIndex(index)) != null;
    }

    public enum BotDifficulty : byte
    {
        Easy,    // wanders 50% of turns, skips skills 60%, random reactions 60%
        Normal,  // greedy objective play
        Hard     // one-turn look-ahead (LookaheadPlanner) over moves, attacks, skills and Tricks; greedy fallback rules otherwise
    }

    /// <summary>Routes each seat to its own bot so a lobby can mix Easy/Normal/Hard bots (and autopilot seats).</summary>
    public sealed class SeatAutoPlayer : IAutoPlayer
    {
        private readonly IAutoPlayer[] _bySeat;
        private readonly IAutoPlayer _fallback;

        public SeatAutoPlayer(int seats, IAutoPlayer fallback)
        {
            _bySeat = new IAutoPlayer[seats];
            _fallback = fallback;
        }

        public void Set(int seat, IAutoPlayer player) => _bySeat[seat] = player;
        private IAutoPlayer For(Unit u) => u.PlayerIndex >= 0 && u.PlayerIndex < _bySeat.Length && _bySeat[u.PlayerIndex] != null ? _bySeat[u.PlayerIndex] : _fallback;

        public GameCommand ChooseTurnAction(MatchState state, Unit hunter) => For(hunter).ChooseTurnAction(state, hunter);
        public int ChooseResponse(MatchState state, Unit defender, PendingAttack attack) => For(defender).ChooseResponse(state, defender, attack);
    }

    /// <summary>
    /// Greedy hunter bot (no look-ahead: fast enough for Switch, good enough for seats, timeouts and autopilot).
    /// Mode-aware: in "Grab & Escape" a relic carrier runs for the exit; in "Grab" it keeps hunting relics or flees.
    /// Priorities: bank → pick up → skills → strike → move toward goals (cheapest card that makes the best progress) → end.
    /// </summary>
    public sealed class HunterBot : IAutoPlayer
    {
        public int OpportunisticLootRadius = 6;
        public int FleeTriggerDistance = 6;

        private readonly DistanceField _toGoal = new DistanceField();
        private readonly DistanceField _fromSelf = new DistanceField();
        private readonly List<GridPos> _goals = new List<GridPos>(16);
        private readonly List<GridPos> _reach = new List<GridPos>(64);
        private MatchState _state;
        private readonly Func<int, bool> _blocked;

        private readonly BotDifficulty _difficulty;
        private readonly GameRandom _rng;

        /// <param name="seed">Bots have their own RNG stream so Easy-bot "mistakes" stay deterministic and replayable.</param>
        public HunterBot(BotDifficulty difficulty = BotDifficulty.Normal, ulong seed = 1)
        {
            _blocked = IsBlocked;
            _difficulty = difficulty;
            _rng = new GameRandom(seed, 77);
        }

        public BotDifficulty Difficulty => _difficulty;

        /// <summary>Hard bots plan with a one-turn look-ahead (LookaheadPlanner); null for Easy/Normal.</summary>
        private LookaheadPlanner _planner;
        public LookaheadPlanner Planner => _planner;
        public bool UseLookahead = true;

        public GameCommand ChooseTurnAction(MatchState s, Unit u)
        {
            _state = s;
            if (u.ApRemaining <= 0 || u.Deck == null) return new EndTurnCommand(u.Id);
            if (_difficulty == BotDifficulty.Hard && UseLookahead)
                return (_planner ??= new LookaheadPlanner()).Choose(s, u);
            if (_difficulty == BotDifficulty.Easy && _rng.Chance(0.5f))
            {
                GameCommand blunder = RandomMove(s, u);   // Easy: wander 50% of the time
                if (blunder != null) return blunder;
            }
            VictoryCondition v = s.Rules.Victory;
            bool heist = v == VictoryCondition.RelicHeist;
            bool mustBank = v == VictoryCondition.RelicEscape || v == VictoryCondition.RelicHeist
                            || v == VictoryCondition.HighestBankedValue || v == VictoryCondition.ClearAndEscape; // exit matters
            bool hasRelic = u.CarriedRelics > 0;
            bool canWinNow = heist && u.CarriedRelics >= s.RelicTarget;

            TileType here = s.Map.Get(u.Position);
            if (here == TileType.Exit && (canWinNow || (mustBank && u.Carried.Count > (heist ? u.CarriedRelics : 0))))
                return new InteractCommand(u.Id);
            if (s.GroundLoot.TryGetValue(u.Position, out List<LootItem> herePile)
                && (u.Carried.Count < u.Stats.Carry || (PileHasRelic(herePile) && u.Carried.Count > u.CarriedRelics)))
                return new InteractCommand(u.Id);

            GameCommand skill = _difficulty == BotDifficulty.Easy && _rng.Chance(0.6f) ? null : TrySkill(s, u, mustBank, hasRelic);
            if (skill != null) return skill;

            // Grab & Hold: holding the target means surviving one round — run from rivals, brace with the rest.
            if (v == VictoryCondition.RelicHold && u.CarriedRelics >= s.RelicTarget)
                return BestFleeMove(s, u) ?? (GameCommand)new EndTurnCommand(u.Id);

            // 1) Hit a relic carrier in reach — the only fight always worth taking.
            GameCommand strike = TryStrike(s, u, hasRelic, relicCarriersOnly: true);
            if (strike != null) return strike;

            // 2) Make progress toward the objective (fighting guardians/brawling over trinkets wastes the Dread clock).
            if (!u.Statuses.Has(StatusType.Root))
            {
                bool hasGoals = BuildGoals(s, u, mustBank, hasRelic);
                GameCommand move = hasGoals ? BestGoalMove(s, u)
                    : hasRelic && NearestThreatDistance(s, u, u.Position) <= FleeTriggerDistance ? BestFleeMove(s, u) : null;
                if (move != null) return move;
            }

            // 3) Blocked (monster in the corridor, rival in the way) or nothing to do: fight what's adjacent.
            SkillDef bash = Ready(u, SkillLibrary.ShieldBash);
            // When blocked even a relic carrier fights monsters in its way (it still ignores empty-handed hunters).
            Unit blocker = BestStrikeTarget(s, u, 1, false, relicCarriersOnly: false);
            if (bash != null && blocker != null) return new UseSkillCommand(u.Id, bash.Id, blocker.Id);
            return TryStrike(s, u, false, relicCarriersOnly: false) ?? new EndTurnCommand(u.Id);
        }

        // ------------------------------------------------------------------ skills

        private GameCommand TrySkill(MatchState s, Unit u, bool mustBank, bool hasRelic)
        {
            SkillDef pick = Ready(u, SkillLibrary.Pickpocket);
            if (pick != null && s.Rules.AllowSteal && u.Carried.Count < u.Stats.Carry)
            {
                Unit victim = null;
                foreach (Unit o in s.Units)
                {
                    if (!o.IsActive || !o.IsHunter || o.Position.Manhattan(u.Position) != 1 || !s.AreHostile(u, o)) continue;
                    if (s.Rules.StealRelics ? o.Carried.Count == 0 : o.Carried.Count == o.CarriedRelics) continue;
                    if (victim == null || o.CarriedRelics > victim.CarriedRelics) victim = o;
                }
                if (victim != null) return new UseSkillCommand(u.Id, pick.Id, victim.Id);
            }

            SkillDef smoke = Ready(u, SkillLibrary.SmokeBomb);
            if (smoke != null && hasRelic && NearestThreatDistance(s, u, u.Position) <= 1)
            {
                GridPos? dest;
                if (WantsExit(s, u)) { BuildExitGoals(s); _toGoal.Compute(s.Map, _goals); dest = BestTileWithin(s, u, smoke.Range, flee: false); }
                else dest = BestTileWithin(s, u, smoke.Range, flee: true);
                if (dest.HasValue) return new UseSkillCommand(u.Id, smoke.Id, -1, dest.Value);
            }

            SkillDef bash = Ready(u, SkillLibrary.ShieldBash);
            if (bash != null)
            {
                Unit t = BestStrikeTarget(s, u, 1, hasRelic, relicCarriersOnly: true);
                if (t != null) return new UseSkillCommand(u.Id, bash.Id, t.Id);
            }

            SkillDef rally = Ready(u, SkillLibrary.Rally);
            if (rally != null && u.ApRemaining == 1 && !u.Statuses.Has(StatusType.Shield) && NearestHostileDistance(s, u) <= 2)
                return new UseSkillCommand(u.Id, rally.Id);

            return TryClassSkill(s, u, hasRelic) ?? TryFamiliar(s, u) ?? TryTrick(s, u, hasRelic);
        }

        /// <summary>The single most valuable rival to disrupt: the Marked/relic-holding hunter (or relic-carrying pursuer).</summary>
        private static Unit PriorityTarget(MatchState s, Unit u, int range)
        {
            Unit best = null;
            foreach (Unit o in s.Units)
            {
                if (!o.IsActive || !s.AreHostile(u, o) || o.CarriedRelics == 0 || o.Position.Manhattan(u.Position) > range) continue;
                if (best == null || o.CarriedRelics > best.CarriedRelics) best = o;
            }
            return best;
        }

        private static Unit AnyHostileWithin(MatchState s, Unit u, int range)
        {
            Unit best = null;
            foreach (Unit o in s.Units)
                if (o.IsActive && s.AreHostile(u, o) && o.Position.Manhattan(u.Position) <= range && (best == null || o.Hp < best.Hp)) best = o;
            return best;
        }

        private GameCommand TryClassSkill(MatchState s, Unit u, bool hasRelic)
        {
            bool hurt = u.Hp * 10 < u.Stats.MaxHp * 6;

            SkillDef mend = Ready(u, SkillLibrary.MendSkill);
            if (mend != null && hurt) return new UseSkillCommand(u.Id, mend.Id);

            SkillDef ward = Ready(u, SkillLibrary.Ward);
            if (ward != null && (HasHarmful(u) || (hasRelic && NearestThreatDistance(s, u, u.Position) <= 2))) return new UseSkillCommand(u.Id, ward.Id);

            SkillDef feint = Ready(u, SkillLibrary.Feint);
            if (feint != null && !u.Statuses.Has(StatusType.Focus) && NearestThreatDistance(s, u, u.Position) <= 4 && HasCard(u, CardType.Counter))
                return new UseSkillCommand(u.Id, feint.Id);

            SkillDef lunge = Ready(u, SkillLibrary.Lunge);
            if (lunge != null)
            {
                Unit t = PriorityTarget(s, u, lunge.Range);
                if (t != null) return new UseSkillCommand(u.Id, lunge.Id, t.Id);
            }

            SkillDef snare = Ready(u, SkillLibrary.SnareShot);
            if (snare != null)
            {
                Unit t = PriorityTarget(s, u, snare.Range);
                if (t != null && !t.Statuses.Has(StatusType.Root)) return new UseSkillCommand(u.Id, snare.Id, t.Id);
            }

            SkillDef hawk = Ready(u, SkillLibrary.HawkEye);
            if (hawk != null)
            {
                Unit t = PriorityTarget(s, u, hawk.Range);
                if (t != null && !t.Statuses.Has(StatusType.Marked)) return new UseSkillCommand(u.Id, hawk.Id, t.Id);
            }

            SkillDef ember = Ready(u, SkillLibrary.EmberBurst);
            if (ember != null)
            {
                Unit t = PriorityTarget(s, u, ember.Range) ?? (hasRelic ? null : AnyHostileWithin(s, u, 1));
                if (t != null) return new UseSkillCommand(u.Id, ember.Id, -1, t.Position);
            }

            SkillDef blink = Ready(u, SkillLibrary.Blink);
            if (blink != null && hasRelic && NearestThreatDistance(s, u, u.Position) <= 1)
            {
                GridPos? dest = null;
                int bestScore = int.MinValue;
                for (int dy = -blink.Range; dy <= blink.Range; dy++)
                    for (int dx = -blink.Range; dx <= blink.Range; dx++)
                    {
                        var p = new GridPos(u.Position.X + dx, u.Position.Y + dy);
                        if (Math.Abs(dx) + Math.Abs(dy) > blink.Range || p == u.Position || !s.Map.IsWalkable(p) || s.UnitAt(p) != null) continue;
                        int score = NearestThreatDistance(s, u, p);
                        if (score > bestScore) { bestScore = score; dest = p; }
                    }
                if (dest.HasValue) return new UseSkillCommand(u.Id, blink.Id, -1, dest.Value);
            }
            return null;
        }

        private GameCommand TryFamiliar(MatchState s, Unit u)
        {
            SkillDef harden = Ready(u, SkillLibrary.Harden);
            if (harden != null && NearestThreatDistance(s, u, u.Position) <= 2 && !u.Statuses.Has(StatusType.Shield)) return new UseSkillCommand(u.Id, harden.Id);
            SkillDef puff = Ready(u, SkillLibrary.CinderPuff);
            if (puff != null && NearestHostileDistance(s, u) == 1) return new UseSkillCommand(u.Id, puff.Id);
            SkillDef seek = Ready(u, SkillLibrary.Seek);
            if (seek != null) return new UseSkillCommand(u.Id, seek.Id); // free; caches are worth finding
            SkillDef grasp = Ready(u, SkillLibrary.MireGrasp);
            if (grasp != null)
            {
                Unit t = PriorityTarget(s, u, 1) ?? AnyHostileWithin(s, u, 1);
                if (t != null && t.IsHunter) return new UseSkillCommand(u.Id, grasp.Id, t.Id);
            }
            return null;
        }

        /// <summary>Tricks with an effect are played for it when the situation fits; otherwise they stay movement cards.</summary>
        private GameCommand TryTrick(MatchState s, Unit u, bool hasRelic)
        {
            IReadOnlyList<Card> hand = u.Deck.Hand;
            bool hurt = u.Hp * 10 < u.Stats.MaxHp * 6;
            for (int i = 0; i < hand.Count; i++)
            {
                Card c = hand[i];
                if (c.Def.Type != CardType.Trick || c.Def.EffectId == null) continue;
                switch (c.Def.EffectId)
                {
                    case CardEffectIds.Mend:
                        if (hurt) return new PlayTrickCommand(u.Id, c.InstanceId, u.Id);
                        break;
                    case CardEffectIds.Snare:
                    {
                        Unit t = PriorityTarget(s, u, 3);
                        if (t != null && !t.Statuses.Has(StatusType.Root)) return new PlayTrickCommand(u.Id, c.InstanceId, t.Id);
                        break;
                    }
                    case CardEffectIds.Ember:
                    {
                        Unit t = PriorityTarget(s, u, 2);
                        if (t != null) return new PlayTrickCommand(u.Id, c.InstanceId, t.Id);
                        break;
                    }
                    case CardEffectIds.ChainSpark:
                    {
                        Unit t = PriorityTarget(s, u, 2) ?? AnyHostileWithin(s, u, 2);
                        if (t != null && (t.CarriedRelics > 0 || t.Hp <= c.Def.Pips + u.Stats.Attack)) return new PlayTrickCommand(u.Id, c.InstanceId, t.Id);
                        break;
                    }
                    case CardEffectIds.LuckyFind:
                        if (u.ApRemaining >= 2) return new PlayTrickCommand(u.Id, c.InstanceId);
                        break;
                    case CardEffectIds.Scan:
                        // Bots may "know" a cache is nearby (simulation shortcut); humans scan on a hunch.
                        if (CacheWithin(s, u.Position, 5) && u.ApRemaining >= 2) return new PlayTrickCommand(u.Id, c.InstanceId);
                        break;
                    case CardEffectIds.LootMagnet:
                        if (u.Carried.Count < u.Stats.Carry && TreasureWithin(s, u.Position, 2)) return new PlayTrickCommand(u.Id, c.InstanceId);
                        break;
                }
            }
            return null;
        }

        private static bool CacheWithin(MatchState s, GridPos p, int r)
        {
            foreach (GridPos c in s.HiddenCaches.Keys) if (c.Manhattan(p) <= r) return true;
            return false;
        }

        private static bool TreasureWithin(MatchState s, GridPos p, int r)
        {
            foreach (KeyValuePair<GridPos, List<LootItem>> pile in s.GroundLoot)
                if (pile.Key.Manhattan(p) <= r && pile.Key != p && pile.Value.Exists(i => !i.IsRelic)) return true;
            return false;
        }

        private static bool HasHarmful(Unit u)
        {
            foreach (StatusInstance st in u.Statuses.All) if (StatusContainer.IsHarmful(st.Type) && st.Type != StatusType.Marked) return true;
            return false;
        }

        private static bool HasCard(Unit u, CardType t)
        {
            foreach (Card c in u.Deck.Hand) if (c.Def.Type == t) return true;
            return false;
        }

        private static bool PileHasRelic(List<LootItem> pile)
        {
            for (int i = 0; i < pile.Count; i++) if (pile[i].IsRelic) return true;
            return false;
        }

        private static SkillDef Ready(Unit u, string id)
        {
            SkillDef d = u.FindSkill(id);
            return d != null && u.Cooldowns.IsReady(id) && u.ApRemaining >= d.ApCost ? d : null;
        }

        // ------------------------------------------------------------------ strikes

        private GameCommand TryStrike(MatchState s, Unit u, bool hasRelic, bool relicCarriersOnly)
        {
            Card best = null;
            IReadOnlyList<Card> hand = u.Deck.Hand;
            for (int i = 0; i < hand.Count; i++)
                if (hand[i].Def.Type == CardType.Strike && (best == null || hand[i].Def.Pips > best.Def.Pips)) best = hand[i];
            if (best == null) return null;
            Unit target = BestStrikeTarget(s, u, u.AttackRange, hasRelic, relicCarriersOnly);
            return target != null ? new AttackCommand(u.Id, best.InstanceId, target.Id) : null;
        }

        /// <summary>Relic carriers first, then wounded. A relic carrier only fights other relic carriers. Empty-handed hunters are ignored.</summary>
        private static Unit BestStrikeTarget(MatchState s, Unit u, int range, bool hasRelic, bool relicCarriersOnly)
        {
            Unit target = null;
            foreach (Unit o in s.Units)
            {
                if (!o.IsActive || !s.AreHostile(u, o) || o.Position.Manhattan(u.Position) > range) continue;
                if (o.IsHunter && o.Carried.Count == 0) continue;
                if ((hasRelic || relicCarriersOnly) && o.CarriedRelics == 0) continue;
                if (target == null || o.CarriedRelics > target.CarriedRelics || (o.CarriedRelics == target.CarriedRelics && o.Hp < target.Hp))
                    target = o;
            }
            return target;
        }

        // ------------------------------------------------------------------ movement

        /// <summary>Fills _goals. Returns false when there is nothing to seek (caller may flee).</summary>
        private bool BuildGoals(MatchState s, Unit u, bool mustBank, bool hasRelic)
        {
            _goals.Clear();
            bool bagFull = u.Carried.Count >= u.Stats.Carry;
            bool heist = s.Rules.Victory == VictoryCondition.RelicHeist;
            if (WantsExit(s, u) || (mustBank && !heist && bagFull && !hasRelic)) { BuildExitGoals(s); return _goals.Count > 0; }

            foreach (KeyValuePair<GridPos, List<LootItem>> pile in s.GroundLoot)
            {
                bool relicPile = PileHasRelic(pile.Value);
                if (relicPile && u.Carried.Count > u.CarriedRelics) { _goals.Add(pile.Key); continue; } // can always swap in a relic
                if (bagFull) continue;
                if (relicPile || pile.Key.Manhattan(u.Position) <= OpportunisticLootRadius) _goals.Add(pile.Key);
            }
            if (s.Rules.PvpAttacks)
                foreach (Unit o in s.Units)
                    if (o != u && o.IsActive && (o.IsHunter || o.IsPursuer) && o.CarriedRelics > 0 && s.AreHostile(u, o))
                    {
                        // Hard bots focus the Marked holder in Grab & Hold — the pile-on humans do naturally.
                        if (_difficulty == BotDifficulty.Hard && HoldThreat(s) != null && o != HoldThreat(s)) continue;
                        _goals.Add(o.Position);
                    }

            if (_goals.Count == 0 && mustBank && u.Carried.Count > (heist ? u.CarriedRelics : 0)) BuildExitGoals(s); // nothing left to fight over: cash in
            return _goals.Count > 0;
        }

        /// <summary>
        /// Should a relic carrier head for the exit now?
        ///  Grab: never.  Heist: only once holding the target.
        ///  Grab & Escape: when carried + banked reaches the target, or when the exit is closer than the next relic
        ///  (otherwise grab the nearby second relic first: one trip home instead of two).
        /// </summary>
        private bool WantsExit(MatchState s, Unit u)
        {
            int carried = u.CarriedRelics;
            if (carried == 0) return false;
            switch (s.Rules.Victory)
            {
                case VictoryCondition.RelicGrab:
                case VictoryCondition.RelicHold: return false;
                case VictoryCondition.RelicHeist: return carried >= s.RelicTarget;
                case VictoryCondition.RelicEscape:
                {
                    if (carried + s.BankedRelics[Math.Max(0, u.PlayerIndex)] >= s.RelicTarget) return true;
                    if (u.Carried.Count > u.CarriedRelics && u.Carried.Count >= u.Stats.Carry) return true;
                    BuildExitGoals(s);
                    _toGoal.Compute(s.Map, _goals);
                    int toExit = _toGoal.DistanceTo(u.Position);
                    _goals.Clear();
                    foreach (KeyValuePair<GridPos, List<LootItem>> pile in s.GroundLoot) if (PileHasRelic(pile.Value)) _goals.Add(pile.Key);
                    if (_goals.Count == 0) return true;
                    _toGoal.Compute(s.Map, _goals);
                    return _toGoal.DistanceTo(u.Position) >= toExit;
                }
                default: return true;
            }
        }

        private void BuildExitGoals(MatchState s)
        {
            _goals.Clear();
            for (int i = 0; i < s.Map.CellCount; i++)
                if (s.Map.Get(i) == TileType.Exit) _goals.Add(s.Map.FromIndex(i));
        }

        private GameCommand BestGoalMove(MatchState s, Unit u)
        {
            _toGoal.Compute(s.Map, _goals);
            int currentDist = _toGoal.DistanceTo(u.Position);
            Card chosen = null;
            GridPos dest = u.Position;
            int bestDist = currentDist;
            IReadOnlyList<Card> hand = u.Deck.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                Card c = hand[i];
                CollectReach(s, u, c);
                for (int r = 0; r < _reach.Count; r++)
                {
                    int d = _toGoal.DistanceTo(_reach[r]);
                    if (d != DistanceField.Unreached) d += DangerPenalty(s, u, _reach[r]);
                    // Better progress wins; on ties keep the lower card (save big cards for fights).
                    // Hard bots also count a reaction card as 2 pips "more expensive" to move with.
                    if (d < bestDist || (d == bestDist && chosen != null && MoveCost(c) < MoveCost(chosen)))
                    { chosen = c; dest = _reach[r]; bestDist = d; }
                }
            }
            return chosen != null && bestDist < currentDist ? new MoveCommand(u.Id, chosen.InstanceId, dest) : null;
        }

        private int MoveCost(Card c) => c.Def.Pips + (_difficulty == BotDifficulty.Hard && c.Def.IsReaction ? 2 : 0);

        private GameCommand RandomMove(MatchState s, Unit u)
        {
            if (u.Deck.Hand.Count == 0 || u.Statuses.Has(StatusType.Root)) return null;
            Card c = u.Deck.Hand[_rng.Range(0, u.Deck.Hand.Count)];
            CollectReach(s, u, c);
            return _reach.Count == 0 ? null : new MoveCommand(u.Id, c.InstanceId, _reach[_rng.Range(0, _reach.Count)]);
        }

        private GameCommand BestFleeMove(MatchState s, Unit u)
        {
            int current = NearestThreatDistance(s, u, u.Position);
            Card chosen = null;
            GridPos dest = u.Position;
            int best = current;
            IReadOnlyList<Card> hand = u.Deck.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                Card c = hand[i];
                CollectReach(s, u, c);
                for (int r = 0; r < _reach.Count; r++)
                {
                    int d = NearestThreatDistance(s, u, _reach[r]);
                    if (d > best || (d == best && chosen != null && c.Def.Pips < chosen.Def.Pips)) { chosen = c; dest = _reach[r]; best = d; }
                }
            }
            return chosen != null && best > current ? new MoveCommand(u.Id, chosen.InstanceId, dest) : null;
        }

        private GridPos? BestTileWithin(MatchState s, Unit u, int allowance, bool flee)
        {
            _fromSelf.Compute(s.Map, u.Position, allowance, _blocked);
            _fromSelf.CollectReachable(_reach);
            GridPos? best = null;
            int bestScore = int.MinValue;
            foreach (GridPos p in _reach)
            {
                int score = flee ? NearestThreatDistance(s, u, p) : -_toGoal.DistanceTo(p);
                if (score > bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        private void CollectReach(MatchState s, Unit u, Card c)
        {
            int allowance = u.Statuses.Has(StatusType.Slow) ? Math.Max(1, c.Def.Pips - 2) : c.Def.Pips;
            _fromSelf.Compute(s.Map, u.Position, allowance, _blocked);
            _fromSelf.CollectReachable(_reach);
        }

        /// <summary>Distance to the nearest rival hunter or pursuer. Pursuers move 6, so they count as 3 tiles closer.</summary>
        private static int NearestThreatDistance(MatchState s, Unit u, GridPos from)
        {
            int best = int.MaxValue;
            foreach (Unit o in s.Units)
            {
                if (o == u || !o.IsActive || !s.AreHostile(u, o)) continue;
                if (o.IsHunter) best = Math.Min(best, o.Position.Manhattan(from));
                else if (o.IsPursuer) best = Math.Min(best, Math.Max(0, o.Position.Manhattan(from) - 3));
            }
            return best;
        }

        private static Unit HoldThreat(MatchState s)
        {
            if (s.Rules.Victory != VictoryCondition.RelicHold) return null;
            foreach (int id in s.SeatOrder)
            {
                Unit h = s.Find(id);
                if (h.IsActive && h.CarriedRelics >= s.RelicTarget) return h;
            }
            return null;
        }

        /// <summary>
        /// Hard bots avoid ending a move near rival hunters/pursuers while carrying relics. Deliberately NOT applied to
        /// regular monsters or to Normal bots: relics sit next to their guardians, and a danger-averse carrier never
        /// fetches the second relic (measured: pre-overtime decisive rate fell from ~60% to ~12%, docs/10).
        /// </summary>
        private int DangerPenalty(MatchState s, Unit u, GridPos p)
        {
            if (_difficulty != BotDifficulty.Hard || u.CarriedRelics == 0) return 0;
            int d = NearestThreatDistance(s, u, p);
            return d <= 1 ? 4 : d <= 3 ? 2 : 0;
        }

        private static int NearestHostileDistance(MatchState s, Unit u)
        {
            int best = int.MaxValue;
            foreach (Unit o in s.Units)
                if (o != u && o.IsActive && s.AreHostile(u, o)) best = Math.Min(best, o.Position.Manhattan(u.Position));
            return best;
        }

        public int ChooseResponse(MatchState s, Unit d, PendingAttack attack)
        {
            if (_difficulty == BotDifficulty.Easy && _rng.Chance(0.6f))
            {
                IReadOnlyList<Card> h = d.Deck.Hand;
                int pick = _rng.Range(-1, h.Count);              // -1 = take it
                return pick >= 0 && h[pick].Def.IsReaction ? h[pick].InstanceId : -1;
            }
            Unit a = s.Find(attack.AttackerId);
            int shield = d.Statuses.StacksOf(StatusType.Shield);

            // Open exchanges: the exact strike is known. Hidden-commit: reason over what the attacker could have played,
            // using only publicly countable cards (decklist minus seen cards), never the attacker's real hand.
            bool hidden = s.Rules.HiddenCommit;
            int total = 0;
            if (hidden)
            {
                if (a.Deck != null) total = a.Deck.UnseenPips(CardType.Strike, _pipHist);
                if (total == 0) { for (int p = 1; p <= 6; p++) _pipHist[p] = 1; total = 6; }
            }

            float bestScore = ExpectedScore(s, a, d, attack, hidden, total, ResponseKind.None, 0, shield);
            int bestCard = -1;
            IReadOnlyList<Card> hand = d.Deck.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                Card c = hand[i];
                if (!c.Def.IsReaction) continue;
                float score = ExpectedScore(s, a, d, attack, hidden, total, CombatResolver.ResponseFor(c.Def.Type), c.Def.Pips, shield);
                if (score < bestScore) { bestScore = score; bestCard = c.InstanceId; }
            }
            return bestCard;
        }

        private readonly int[] _pipHist = new int[10];

        private float ExpectedScore(MatchState s, Unit a, Unit d, PendingAttack attack, bool hidden, int total,
            ResponseKind kind, int pips, int shield)
        {
            if (!hidden) return Score(CombatResolver.Resolve(Context(s, a, d, attack.StrikePips, kind, pips)), pips, shield, d.Hp);
            float sum = 0f;
            for (int p = 1; p < _pipHist.Length; p++)
            {
                if (_pipHist[p] == 0) continue;
                sum += _pipHist[p] * Score(CombatResolver.Resolve(Context(s, a, d, p, kind, pips)), pips, shield, d.Hp);
            }
            return sum / total;
        }

        /// <summary>Same modifiers as the real resolution (terrain, statuses, passives) via the controller's public helpers.</summary>
        private static AttackContext Context(MatchState s, Unit a, Unit d, int strikePips, ResponseKind kind, int responsePips) => new AttackContext
        {
            Attacker = a.Stats, Defender = d.Stats,
            StrikePips = MatchController.AdjustedStrikePips(a, d, strikePips),
            Response = kind, ResponsePips = MatchController.AdjustedResponsePips(d, kind, responsePips),
            AttackerOnHighGround = s.Map.Get(a.Position) == TileType.HighGround && s.Map.Get(d.Position) != TileType.HighGround,
            DefenderMarked = d.Statuses.Has(StatusType.Marked), AttackerBlind = a.Statuses.Has(StatusType.Blind),
            DefenderBurning = d.Statuses.Has(StatusType.Burn), DefenderGreedy = d.Statuses.Has(StatusType.Greed)
        };

        /// <summary>Lower is better: damage taken (lethal heavily penalised) − damage dealt + value of the card spent.</summary>
        private static float Score(AttackOutcome o, int pipsSpent, int shield, int hp)
        {
            int taken = Math.Max(0, o.DamageToDefender - shield);
            float lethal = taken >= hp ? 100f : 0f;
            return taken + lethal - o.DamageToAttacker * 0.6f + pipsSpent * 0.35f;
        }

        /// <summary>SafeDefault timeout: highest Guard in hand, else take the hit.</summary>
        public static int BestGuard(Unit u)
        {
            if (u.Deck == null) return -1;
            Card best = null;
            IReadOnlyList<Card> hand = u.Deck.Hand;
            for (int i = 0; i < hand.Count; i++)
                if (hand[i].Def.Type == CardType.Guard && (best == null || hand[i].Def.Pips > best.Def.Pips)) best = hand[i];
            return best?.InstanceId ?? -1;
        }

        private bool IsBlocked(int index) => _state.UnitAt(_state.Map.FromIndex(index)) != null;
    }
}
