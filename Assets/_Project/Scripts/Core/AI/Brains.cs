using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;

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
        }

        private readonly Dictionary<string, Profile> _profiles = new Dictionary<string, Profile>();
        private readonly Profile _default = new Profile();
        private readonly DistanceField _field = new DistanceField();
        private readonly List<GridPos> _path = new List<GridPos>(32);
        private MatchState _state;
        private readonly Func<int, bool> _blocked;

        public MonsterBrain() { _blocked = IsBlocked; }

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
                float desirability = 0.4f + hpFactor * p.FinisherInstinct + lootFactor * p.LootGreed;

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

    /// <summary>
    /// Greedy hunter bot. Not clever, but sensible and FAST (no look-ahead): good enough for filling seats,
    /// AutoPlay timeouts and autopilot. Difficulty can later add noise or a 1-ply search.
    /// Priorities: bank → pick up → hit something adjacent → move toward goal with the cheapest sufficient card → end.
    /// </summary>
    public sealed class HunterBot : IAutoPlayer
    {
        private readonly DistanceField _toGoal = new DistanceField();
        private readonly DistanceField _fromSelf = new DistanceField();
        private readonly List<GridPos> _goals = new List<GridPos>(16);
        private readonly List<GridPos> _reach = new List<GridPos>(64);
        private MatchState _state;
        private readonly Func<int, bool> _blocked;

        public HunterBot() { _blocked = IsBlocked; }

        public GameCommand ChooseTurnAction(MatchState s, Unit u)
        {
            _state = s;
            if (u.ApRemaining <= 0 || u.Deck == null) return new EndTurnCommand(u.Id);

            TileType here = s.Map.Get(u.Position);
            if (here == TileType.Exit && u.Carried.Count > 0) return new InteractCommand(u.Id);
            if (s.GroundLoot.ContainsKey(u.Position) && u.Carried.Count < u.Stats.Carry) return new InteractCommand(u.Id);

            // Attack the weakest adjacent hostile with the best Strike, keeping at least one reaction card.
            Card bestStrike = null;
            IReadOnlyList<Card> hand = u.Deck.Hand;
            for (int i = 0; i < hand.Count; i++)
                if (hand[i].Def.Type == CardType.Strike && (bestStrike == null || hand[i].Def.Pips > bestStrike.Def.Pips)) bestStrike = hand[i];
            // A relic carrier runs for the exit instead of brawling; hunters are only worth hitting if they carry loot.
            if (bestStrike != null && !HasRelic(u))
            {
                Unit target = null;
                for (int i = 0; i < s.Units.Count; i++)
                {
                    Unit o = s.Units[i];
                    if (!o.IsActive || !s.AreHostile(u, o) || o.Position.Manhattan(u.Position) > u.AttackRange) continue;
                    if (o.IsHunter && o.Carried.Count == 0) continue;
                    if (target == null || o.Hp < target.Hp) target = o;
                }
                if (target != null) return new AttackCommand(u.Id, bestStrike.InstanceId, target.Id);
            }

            // Move toward goals: exit if carrying relics or full, else loot piles.
            _goals.Clear();
            bool headHome = u.Carried.Count >= u.Stats.Carry || HasRelic(u);
            for (int i = 0; i < s.Map.CellCount && headHome; i++)
                if (s.Map.Get(i) == TileType.Exit) _goals.Add(s.Map.FromIndex(i));
            if (!headHome) foreach (GridPos p in s.GroundLoot.Keys) _goals.Add(p);
            if (_goals.Count == 0 || u.Statuses.Has(StatusType.Root)) return new EndTurnCommand(u.Id);

            _toGoal.Compute(s.Map, _goals);
            int currentDist = _toGoal.DistanceTo(u.Position);
            Card chosen = null;
            GridPos chosenDest = u.Position;
            int chosenDist = currentDist;

            for (int i = 0; i < hand.Count; i++)
            {
                Card c = hand[i];
                int allowance = u.Statuses.Has(StatusType.Slow) ? Math.Max(1, c.Def.Pips - 2) : c.Def.Pips;
                _fromSelf.Compute(s.Map, u.Position, allowance, _blocked);
                _fromSelf.CollectReachable(_reach);
                for (int r = 0; r < _reach.Count; r++)
                {
                    int d = _toGoal.DistanceTo(_reach[r]);
                    // Better progress wins; on ties prefer the lower-value card (save big cards for fights).
                    if (d < chosenDist || (d == chosenDist && chosen != null && c.Def.Pips < chosen.Def.Pips && d < currentDist))
                    {
                        chosen = c; chosenDest = _reach[r]; chosenDist = d;
                    }
                }
            }
            if (chosen != null && chosenDist < currentDist) return new MoveCommand(u.Id, chosen.InstanceId, chosenDest);
            return new EndTurnCommand(u.Id);
        }

        public int ChooseResponse(MatchState s, Unit d, PendingAttack attack)
        {
            Unit a = s.Find(attack.AttackerId);
            var baseCtx = new AttackContext
            {
                Attacker = a.Stats, Defender = d.Stats, StrikePips = attack.StrikePips,
                DefenderMarked = d.Statuses.Has(StatusType.Marked), AttackerBlind = a.Statuses.Has(StatusType.Blind),
                DefenderBurning = d.Statuses.Has(StatusType.Burn), DefenderGreedy = d.Statuses.Has(StatusType.Greed)
            };

            baseCtx.Response = ResponseKind.None;
            int shield = d.Statuses.StacksOf(StatusType.Shield);
            float bestScore = Score(CombatResolver.Resolve(baseCtx), 0, shield, d.Hp);
            int bestCard = -1;

            IReadOnlyList<Card> hand = d.Deck.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                Card c = hand[i];
                if (!c.Def.IsReaction) continue;
                AttackContext ctx = baseCtx;
                ctx.Response = CombatResolver.ResponseFor(c.Def.Type);
                ctx.ResponsePips = c.Def.Pips;
                float score = Score(CombatResolver.Resolve(ctx), c.Def.Pips, shield, d.Hp);
                if (score < bestScore) { bestScore = score; bestCard = c.InstanceId; }
            }
            return bestCard;
        }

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

        private static bool HasRelic(Unit u)
        {
            for (int i = 0; i < u.Carried.Count; i++) if (u.Carried[i].IsRelic) return true;
            return false;
        }

        private bool IsBlocked(int index) => _state.UnitAt(_state.Map.FromIndex(index)) != null;
    }
}
