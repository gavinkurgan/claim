using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Core.AI
{
    /// <summary>
    /// Hard-bot brain: a one-turn look-ahead. For each candidate first action it clones the match, applies the action,
    /// finishes the turn with the Normal policy, and scores the resulting position. Picks the best-scoring first action.
    ///
    /// Honest limits (deliberate, for speed and fairness):
    ///  - opponents and monsters do not move in the simulation (threat is estimated, not searched);
    ///  - opponents' hidden hands are never read: defender reactions in the clone use the Normal response policy;
    ///  - draw effects inside the clone can peek at the bot's own next cards (minor; accepted for bots).
    /// Cost: ~20–50 candidates × (clone + ≤2 greedy steps). Fine for a 0.6 s bot "think" on Switch, spreadable over frames.
    /// </summary>
    public sealed class LookaheadPlanner
    {
        public int MovesPerCard = 4;
        public int ContinuationSteps = 2;

        /// <summary>Evaluation weights (tuned with RosterEvaluation; see docs/13).</summary>
        public static double RelicWeight = 250, RivalRelicWeight = 80, GoalWeight = 4.0, ThreatScale = 1.0, HpWeight = 0.8;
        public static int DefaultMovesPerCard = 16, DefaultContinuation = 0; // wide search beats deep greedy playout (docs/13)

        private readonly HunterBot _greedy = new HunterBot(BotDifficulty.Normal, 99);
        private readonly DistanceField _field = new DistanceField();
        private readonly DistanceField _goal = new DistanceField();
        private readonly List<GridPos> _reach = new List<GridPos>(64);
        private readonly List<GridPos> _goals = new List<GridPos>(16);
        private readonly List<GameCommand> _candidates = new List<GameCommand>(64);
        private MatchState _blockState;
        private readonly Func<int, bool> _blocked;

        public long Evaluations { get; private set; }

        public LookaheadPlanner() { MovesPerCard = DefaultMovesPerCard; ContinuationSteps = DefaultContinuation; _blocked = i => _blockState.UnitAt(_blockState.Map.FromIndex(i)) != null; }

        public GameCommand Choose(MatchState s, Unit u)
        {
            if (u.ApRemaining <= 0 || u.Deck == null) return new EndTurnCommand(u.Id);
            BuildCandidates(s, u);

            GameCommand best = new EndTurnCommand(u.Id);
            double bestScore = Evaluate(s, s.Find(u.Id), u.ApRemaining); // "end now": unused AP becomes Brace
            foreach (GameCommand cmd in _candidates)
            {
                double score = Simulate(s, u.Id, cmd);
                if (score > bestScore + 0.01) { bestScore = score; best = cmd; }
            }
            return best;
        }

        // ------------------------------------------------------------------ simulation

        private double Simulate(MatchState s, int unitId, GameCommand first)
        {
            MatchState clone = s.Clone();
            foreach (Unit h in clone.Units)
            {
                if (!h.IsHunter) continue;
                h.IsBot = true; // reactions resolve instantly via the Normal policy
                if (h.Id != unitId && h.Deck != null) h.Deck = GenericHand(); // never read a rival's real hand
            }
            var m = new MatchController(clone, new EventBus()) { AutoPlayer = _greedy, MonsterBrain = null };
            if (!m.Submit(first).Ok) return double.MinValue;
            Evaluations++;

            for (int step = 0; step < ContinuationSteps; step++)
            {
                if (clone.Phase != MatchPhase.HunterTurn || m.CurrentHunter.Id != unitId) break;
                Unit me = clone.Find(unitId);
                if (me.ApRemaining <= 0) break;
                GameCommand next = _greedy.ChooseTurnAction(clone, me);
                if (next is EndTurnCommand || !m.Submit(next).Ok) break;
            }
            Unit self = clone.Find(unitId);
            int braceAp = clone.Phase == MatchPhase.HunterTurn && m.CurrentHunter.Id == unitId ? self.ApRemaining : 0;
            return Evaluate(clone, self, braceAp);
        }

        private static readonly CardDef[] Typical =
        {
            new CardDef("guess_guard", CardType.Guard, 3), new CardDef("guess_guard", CardType.Guard, 3),
            new CardDef("guess_counter", CardType.Counter, 3), new CardDef("guess_dash", CardType.Dash, 3),
            new CardDef("guess_strike", CardType.Strike, 3)
        };

        /// <summary>A rival's assumed hand in the simulation: an average mix, so the planner reasons about likely reactions.</summary>
        private static Deck GenericHand()
        {
            var cards = new List<Card>(Typical.Length);
            for (int i = 0; i < Typical.Length; i++) cards.Add(new Card(-1000 - i, Typical[i]));
            var d = new Deck(cards, new Random.GameRandom(7));
            d.DrawUpTo(5);
            return d;
        }

        // ------------------------------------------------------------------ evaluation

        private double Evaluate(MatchState s, Unit me, int braceAp)
        {
            int seat = me.PlayerIndex;
            if (s.Phase == MatchPhase.Ended)
            {
                // Clone never advances past this turn, so "ended" means someone just won (or collapse tie-breaks).
                foreach (int id in s.SeatOrder)
                {
                    Unit h = s.Find(id);
                    if (h.CarriedRelics >= s.RelicTarget || s.BankedRelics[h.PlayerIndex] >= s.RelicTarget)
                        return h.PlayerIndex == seat ? 100000 : -100000;
                }
            }

            double score = 0;
            bool escapeMode = s.Rules.Victory == VictoryCondition.RelicEscape;
            int myRelics = me.CarriedRelics + (escapeMode ? s.BankedRelics[seat] * 2 : 0);
            bool holdingTarget = me.CarriedRelics >= s.RelicTarget;

            score += RelicWeight * myRelics;
            if (!me.IsActive) score -= 200;

            foreach (int id in s.SeatOrder)
            {
                Unit o = s.Find(id);
                if (o == me) continue;
                score -= RivalRelicWeight * o.CarriedRelics;
                if (o.CarriedRelics >= s.RelicTarget) score -= 150;               // a rival hold about to win
                if (!o.IsActive) score += o.CarriedRelics > 0 ? 40 : 10;
                double wound = o.Stats.MaxHp - o.Hp;
                score += (o.CarriedRelics > 0 ? 2.0 : 0.25) * wound;              // damage on carriers matters
            }

            // Objective distance: relics (or relic carriers) until I hold the target; the exit when banking.
            if (me.IsActive && !holdingTarget)
            {
                _goals.Clear();
                foreach (var pile in s.GroundLoot) foreach (LootItem it in pile.Value) if (it.IsRelic) { _goals.Add(pile.Key); break; }
                foreach (Unit o in s.Units) if (o != me && o.IsActive && o.CarriedRelics > 0 && s.AreHostile(me, o)) _goals.Add(o.Position);
                if (escapeMode && me.CarriedRelics > 0)
                    for (int i = 0; i < s.Map.CellCount; i++) if (s.Map.Get(i) == TileType.Exit) _goals.Add(s.Map.FromIndex(i));
                if (_goals.Count > 0)
                {
                    _goal.Compute(s.Map, _goals);
                    int d = _goal.DistanceTo(me.Position);
                    score -= GoalWeight * Math.Min(d == DistanceField.Unreached ? 40 : d, 40);
                }
            }

            // Threat: expected damage before my next turn, net of Shield and reaction cards in hand.
            if (me.IsActive)
            {
                double threat = 0;
                foreach (Unit o in s.Units)
                {
                    if (o == me || !o.IsActive || !s.AreHostile(me, o)) continue;
                    int d = o.Position.Manhattan(me.Position);
                    if (o.IsHunter) { if (d <= 8) threat += 4.0 * (1.0 - d / 9.0) * (me.CarriedRelics > 0 ? 1.5 : 0.6); }
                    else if (o.IsPursuer) { if (d <= 7) threat += o.AttacksPerWorldPhase * (3.5 + o.Stats.Attack); }
                    else if (d <= o.MonsterMove + o.AttackRange) threat += 3.0 + o.Stats.Attack;
                }
                int reactions = 0;
                foreach (Card c in me.Deck.Hand) if (c.Def.IsReaction) reactions++;
                double mitigation = me.Statuses.StacksOf(StatusType.Shield) + Math.Min(braceAp, 3) + 1.5 * Math.Min(reactions, 3) + me.Stats.Defense;
                threat = Math.Max(0, threat - mitigation);
                bool lethal = threat >= me.Hp;
                score -= ThreatScale * (threat * (holdingTarget ? 4.0 : me.CarriedRelics > 0 ? 2.0 : 1.0) + (lethal ? (me.CarriedRelics > 0 ? 150 : 40) : 0));

                score += HpWeight * me.Hp + 1.2 * reactions + 0.3 * me.Deck.Hand.Count + 0.08 * (me.CarriedValue - 100 * me.CarriedRelics);
            }
            return score;
        }

        // ------------------------------------------------------------------ candidates

        private void BuildCandidates(MatchState s, Unit u)
        {
            _candidates.Clear();
            _candidates.Add(_greedy.ChooseTurnAction(s, u));
            if (s.GroundLoot.ContainsKey(u.Position) || s.Map.Get(u.Position) == TileType.Exit) _candidates.Add(new InteractCommand(u.Id));

            // Moves: per card, the tiles that make the most objective progress and the safest tiles.
            if (!u.Statuses.Has(StatusType.Root))
            {
                _goals.Clear();
                foreach (var pile in s.GroundLoot) _goals.Add(pile.Key);
                foreach (Unit o in s.Units) if (o != u && o.IsActive && o.CarriedRelics > 0) _goals.Add(o.Position);
                bool haveGoals = _goals.Count > 0;
                if (haveGoals) _goal.Compute(s.Map, _goals);
                _blockState = s;
                var seenCost = new HashSet<int>();
                foreach (Card c in u.Deck.Hand)
                {
                    int allowance = u.Statuses.Has(StatusType.Slow) ? Math.Max(1, c.Def.Pips - 2) : c.Def.Pips;
                    if (!seenCost.Add(allowance * 1000 + (c.Def.IsReaction ? 1 : 0))) continue; // same reach as a card already listed
                    _field.Compute(s.Map, u.Position, allowance, _blocked);
                    _field.CollectReachable(_reach);
                    if (haveGoals) _reach.Sort((a, b) => _goal.DistanceTo(a).CompareTo(_goal.DistanceTo(b)));
                    for (int i = 0; i < _reach.Count && i < MovesPerCard; i++) _candidates.Add(new MoveCommand(u.Id, c.InstanceId, _reach[i]));
                    _reach.Sort((a, b) => ThreatDistance(s, u, b).CompareTo(ThreatDistance(s, u, a)));
                    for (int i = 0; i < _reach.Count && i < 2; i++) _candidates.Add(new MoveCommand(u.Id, c.InstanceId, _reach[i]));
                }
            }

            // Attacks with the best Strike on every hostile in range.
            Card bestStrike = null;
            foreach (Card c in u.Deck.Hand) if (c.Def.Type == CardType.Strike && (bestStrike == null || c.Def.Pips > bestStrike.Def.Pips)) bestStrike = c;
            if (bestStrike != null)
                foreach (Unit o in s.Units)
                    if (o.IsActive && s.AreHostile(u, o) && o.Position.Manhattan(u.Position) <= u.AttackRange)
                        _candidates.Add(new AttackCommand(u.Id, bestStrike.InstanceId, o.Id));

            // Skills: every ready skill × plausible targets.
            foreach (SkillDef sk in u.Skills)
            {
                if (!u.Cooldowns.IsReady(sk.Id) || u.ApRemaining < sk.ApCost) continue;
                switch (sk.Target)
                {
                    case SkillTarget.Self: _candidates.Add(new UseSkillCommand(u.Id, sk.Id)); break;
                    case SkillTarget.AdjacentHostile:
                    case SkillTarget.AdjacentHostileHunter:
                        foreach (Unit o in s.Units)
                            if (o.IsActive && s.AreHostile(u, o) && o.Position.Manhattan(u.Position) <= Math.Max(1, sk.Range)
                                && (sk.Target != SkillTarget.AdjacentHostileHunter || o.IsHunter))
                                _candidates.Add(new UseSkillCommand(u.Id, sk.Id, o.Id));
                        break;
                    case SkillTarget.Tile:
                        foreach (Unit o in s.Units) // area skills on hostiles…
                            if (o.IsActive && s.AreHostile(u, o) && o.Position.Manhattan(u.Position) <= sk.Range)
                                _candidates.Add(new UseSkillCommand(u.Id, sk.Id, -1, o.Position));
                        AddSafeTiles(s, u, sk.Range, t => _candidates.Add(new UseSkillCommand(u.Id, sk.Id, -1, t))); // …escapes to safe tiles
                        break;
                }
            }

            // Tricks with effects: self and each hostile within 3.
            foreach (Card c in u.Deck.Hand)
            {
                if (c.Def.Type != CardType.Trick || c.Def.EffectId == null) continue;
                _candidates.Add(new PlayTrickCommand(u.Id, c.InstanceId));
                foreach (Unit o in s.Units)
                    if (o.IsActive && s.AreHostile(u, o) && o.Position.Manhattan(u.Position) <= 3)
                        _candidates.Add(new PlayTrickCommand(u.Id, c.InstanceId, o.Id));
            }
        }

        private void AddSafeTiles(MatchState s, Unit u, int range, Action<GridPos> add)
        {
            GridPos best = u.Position, second = u.Position;
            int b1 = -1, b2 = -1;
            for (int dy = -range; dy <= range; dy++)
                for (int dx = -range; dx <= range; dx++)
                {
                    var p = new GridPos(u.Position.X + dx, u.Position.Y + dy);
                    if (Math.Abs(dx) + Math.Abs(dy) > range || p == u.Position || !s.Map.IsWalkable(p) || s.UnitAt(p) != null) continue;
                    int t = ThreatDistance(s, u, p);
                    if (t > b1) { second = best; b2 = b1; best = p; b1 = t; }
                    else if (t > b2) { second = p; b2 = t; }
                }
            if (b1 >= 0) add(best);
            if (b2 >= 0) add(second);
        }

        private static int ThreatDistance(MatchState s, Unit u, GridPos p)
        {
            int best = 99;
            foreach (Unit o in s.Units)
            {
                if (o == u || !o.IsActive || !s.AreHostile(u, o)) continue;
                int d = o.Position.Manhattan(p) - (o.IsPursuer ? 3 : o.IsHunter ? 0 : 1);
                if (d < best) best = d;
            }
            return best;
        }
    }
}
