using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Familiars;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Loot;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Random;
using Vaultbreakers.Core.Save;
using Vaultbreakers.Core.Turn;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// These tests run both inside Unity (EditMode Test Runner) and headless via `dotnet test Tests.DotNet`,
    /// because Vaultbreakers.Core has no engine references. Keep it that way.
    /// </summary>
    public class RandomTests
    {
        [Test]
        public void SameSeed_SameSequence()
        {
            var a = new GameRandom(42);
            var b = new GameRandom(42);
            for (int i = 0; i < 1000; i++) Assert.AreEqual(a.NextUInt(), b.NextUInt());
        }

        [Test]
        public void StateRoundTrip_ResumesSequence()
        {
            var a = new GameRandom(7);
            a.NextUInt();
            RngState saved = a.GetState();
            uint expected = a.NextUInt();
            var b = new GameRandom(saved);
            Assert.AreEqual(expected, b.NextUInt());
        }

        [Test]
        public void Range_StaysInBounds()
        {
            var r = new GameRandom(1);
            for (int i = 0; i < 10000; i++)
            {
                int v = r.Range(1, 7);
                Assert.That(v, Is.InRange(1, 6));
            }
        }
    }

    public class DeckTests
    {
        private static List<Card> MakeCards(int n)
        {
            var list = new List<Card>();
            for (int i = 0; i < n; i++) list.Add(new Card(i + 1, new CardDef("c" + (i % 6 + 1), CardType.Strike, i % 6 + 1)));
            return list;
        }

        [Test]
        public void DrawUpTo_FillsHand_AndReshufflesDiscard()
        {
            var deck = new Deck(MakeCards(6), new GameRandom(3));
            Assert.AreEqual(5, deck.DrawUpTo(5));
            int id = deck.Hand[0].InstanceId;
            for (int i = deck.Hand.Count - 1; i >= 0; i--) deck.Play(deck.Hand[i].InstanceId);
            Assert.AreEqual(5, deck.DiscardCount);
            deck.DrawUpTo(5); // 1 from draw pile, then reshuffle
            Assert.AreEqual(5, deck.Hand.Count);
            Assert.AreEqual(1, deck.ReshuffleCount);
            Assert.AreEqual(6, deck.TotalCards);
        }

        [Test]
        public void Validator_FlagsBudgetPipsAndCopies()
        {
            var six = new CardDef("big_strike", CardType.Strike, 6, CardRarity.Common, deckCost: 3);
            var deckList = new List<CardDef>();
            for (int i = 0; i < 26; i++) deckList.Add(six);
            var issues = new List<DeckIssue>();
            Assert.IsFalse(DeckValidator.Validate(deckList, "vanguard", DeckRules.Standard(), issues));
            var codes = issues.ConvertAll(x => x.Code);
            CollectionAssert.Contains(codes, DeckIssueCode.OverBudget);
            CollectionAssert.Contains(codes, DeckIssueCode.OverPipCeiling);
            CollectionAssert.Contains(codes, DeckIssueCode.TooManyCopies);
            CollectionAssert.Contains(codes, DeckIssueCode.TooFewDefensive);
            CollectionAssert.Contains(codes, DeckIssueCode.MissingSignature);
        }

        [Test]
        public void Validator_AcceptsStarterDeck()
        {
            var issues = new List<DeckIssue>();
            bool ok = DeckValidator.Validate(TestData.StarterDeck("vanguard"), "vanguard", DeckRules.Standard(), issues);
            Assert.IsTrue(ok, string.Join(", ", issues));
        }
    }

    public class CombatTests
    {
        private static AttackContext Ctx(int strike, ResponseKind kind, int resp) => new AttackContext
        {
            Attacker = new Stats { Attack = 1, Defense = 1 },
            Defender = new Stats { Attack = 1, Defense = 1, Agility = 1 },
            StrikePips = strike, Response = kind, ResponsePips = resp
        };

        [Test] public void NoResponse_MinimumOne() => Assert.AreEqual(1, CombatResolver.Resolve(Ctx(0, ResponseKind.None, 0)).DamageToDefender);
        [Test] public void Guard_Perfect() => Assert.IsTrue(CombatResolver.Resolve(Ctx(4, ResponseKind.Guard, 4)).PerfectGuard);

        [Test]
        public void Counter_WinsReflects_LosesPunishes()
        {
            AttackOutcome win = CombatResolver.Resolve(Ctx(3, ResponseKind.Counter, 5));
            Assert.IsTrue(win.Countered);
            Assert.AreEqual(0, win.DamageToDefender);
            Assert.AreEqual(5, win.DamageToAttacker); // 5 + 1 ATK − 1 DEF

            AttackOutcome lose = CombatResolver.Resolve(Ctx(5, ResponseKind.Counter, 3));
            Assert.IsTrue(lose.CounterFailed);
            Assert.AreEqual(5 + 1 - 1 + CombatResolver.FailedCounterPenalty, lose.DamageToDefender);
        }

        [Test]
        public void Dash_EvadesWithAgility_FailIgnoresArmor()
        {
            Assert.IsTrue(CombatResolver.Resolve(Ctx(4, ResponseKind.Dash, 3)).Evaded); // 3 + 1 AGI ≥ 4
            AttackOutcome fail = CombatResolver.Resolve(Ctx(6, ResponseKind.Dash, 2));
            Assert.IsFalse(fail.Evaded);
            Assert.AreEqual(7, fail.DamageToDefender); // 6 + 1 ATK, no DEF
        }

        [Test]
        public void Statuses_PoisonStacks_StunGrantsImmunity()
        {
            var s = new StatusContainer();
            s.Apply(StatusType.Poison, 2, 3);
            s.Apply(StatusType.Poison, 2, 3);
            Assert.AreEqual(4, s.TickTurnStart().Damage);
            s.Apply(StatusType.Stun, 1, 1);
            s.TickTurnStart(); // stun expires → immunity
            Assert.IsFalse(s.Apply(StatusType.Stun, 1, 1));
        }
    }

    public class GridTests
    {
        [Test]
        public void DistanceField_RespectsTerrainCost()
        {
            var map = new GridMap(5, 1);
            for (int x = 0; x < 5; x++) map.Set(new GridPos(x, 0), TileType.Floor);
            map.Set(new GridPos(2, 0), TileType.Water); // cost 2
            var f = new DistanceField();
            f.Compute(map, new GridPos(0, 0));
            Assert.AreEqual(5, f.DistanceTo(new GridPos(4, 0)));
            var path = new List<GridPos>();
            Assert.IsTrue(f.TryGetPath(new GridPos(4, 0), path));
            Assert.AreEqual(5, path.Count);
        }
    }

    public class DungeonTests
    {
        [Test]
        public void Generator_IsDeterministic_AndConnected()
        {
            var settings = new DungeonSettings { Players = 4 };
            DungeonResult a = new DungeonGenerator().Generate(12345, settings);
            DungeonResult b = new DungeonGenerator().Generate(12345, settings);
            Assert.NotNull(a);
            Assert.AreEqual(a.Map.RawTiles, b.Map.RawTiles);
            Assert.AreEqual(4, a.Starts.Count);
            Assert.AreEqual(3, a.Relics.Count);
            var f = new DistanceField();
            f.Compute(a.Map, a.Exit);
            foreach (GridPos s in a.Starts) Assert.IsTrue(f.IsReachable(s));
        }

        [Test]
        public void Generator_UsuallyMeetsFairness()
        {
            var gen = new DungeonGenerator();
            int fair = 0;
            for (ulong seed = 1; seed <= 30; seed++)
                if (gen.Generate(seed, new DungeonSettings { Players = 4 }).Fairness >= 0.8f) fair++;
            Assert.GreaterOrEqual(fair, 24, "fairness pass should succeed for the vast majority of seeds");
        }
    }

    public class LootAndFamiliarTests
    {
        [Test]
        public void Pity_GuaranteesEggEventually()
        {
            var table = new LootTable("chest")
                .Add(new LootEntry { Kind = LootEntryKind.Gold, Weight = 1000, MinCount = 10, MaxCount = 20 })
                .Add(new LootEntry { Kind = LootEntryKind.Item, ItemId = "egg_ember", Rarity = ItemRarity.Epic, Weight = 1, PityKey = "egg" });
            var pity = new PityTracker { HardPity = 20 };
            var rng = new GameRandom(9);
            var drops = new List<LootDrop>();
            bool gotEgg = false;
            for (int i = 0; i < 25 && !gotEgg; i++)
            {
                drops.Clear();
                table.Roll(rng, new LootContext { Depth = 1 }, pity, drops);
                gotEgg = drops.Exists(d => d.ItemId == "egg_ember");
            }
            Assert.IsTrue(gotEgg);
        }

        [Test]
        public void Hatch_IsDeterministic_AndAffinitySteers()
        {
            var def = new EggDef("egg_wyrm", 3);
            def.Outcomes.Add(new HatchOutcome { FamiliarId = "emberling", Affinity = Element.Ember });
            def.Outcomes.Add(new HatchOutcome { FamiliarId = "tidepup", Affinity = Element.Tide });
            int ember = 0;
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var egg = new EggInstance { EggDefId = def.Id, Seed = seed, Progress = 3 };
                egg.Feed(Element.Ember, 8);
                if (Hatchery.Hatch(egg, def).FamiliarDefId == "emberling") ember++;
            }
            Assert.Greater(ember, 140); // 300 vs 100 weight → ~75%
        }
    }

    public class TimerTests
    {
        [Test]
        public void BankTime_UsedAfterLimit_ThenExpires()
        {
            var cfg = new TimerConfig { TurnSeconds = 10, BankSeconds = 5 };
            var t = new TurnTimer(cfg, 2);
            int expiredSeat = -1;
            t.Expired += (seat, kind) => expiredSeat = seat;
            t.Begin(1, InputKind.Turn);
            t.Tick(11f);
            Assert.IsTrue(t.InBankTime);
            Assert.AreEqual(-1, expiredSeat);
            t.Tick(5f);
            Assert.AreEqual(1, expiredSeat);
        }

        [Test]
        public void Pause_FreezesClock()
        {
            var t = new TurnTimer(new TimerConfig { TurnSeconds = 10 }, 1);
            t.Begin(0, InputKind.Turn);
            Assert.IsTrue(t.TryUsePause(30f));
            t.Tick(20f);
            Assert.AreEqual(10f, t.Remaining, 0.001f);
        }
    }

    public class SaveTests
    {
        private sealed class FakeSerializer : ISaveSerializer
        {
            public byte[] Serialize<T>(T data) => Encoding.UTF8.GetBytes(((ProfileSave)(object)data).Gold.ToString());
            public T Deserialize<T>(byte[] bytes) => (T)(object)new ProfileSave { Gold = int.Parse(Encoding.UTF8.GetString(bytes)) };
        }

        [Test]
        public void CorruptSave_FallsBackToBackup()
        {
            var storage = new MemorySaveStorage();
            var svc = new SaveService(new FakeSerializer(), storage);
            svc.Save("profile", new ProfileSave { Gold = 10 });
            svc.Save("profile", new ProfileSave { Gold = 20 });
            byte[] data = storage.Read("profile");
            data[data.Length - 1] ^= 0xFF; // flip a byte
            Assert.AreEqual(LoadStatus.RecoveredFromBackup, svc.TryLoadProfile("profile", out ProfileSave p));
            Assert.AreEqual(10, p.Gold);
        }
    }

    public class MatchTests
    {
        private static MatchController NewMatch(RulesetConfig rules, int players, bool bots, ulong seed = 77)
        {
            DungeonResult d = new DungeonGenerator().Generate(seed, new DungeonSettings { Players = players, EnemyBudget = 6 });
            var hunters = new List<HunterSetup>();
            for (int i = 0; i < players; i++)
            {
                var h = new HunterSetup { DefinitionId = "vanguard", IsBot = bots, Stats = new Stats { MaxHp = 30, Attack = 1, Defense = 1, Agility = 1, ActionPoints = 2, Carry = 3 } };
                h.Deck.AddRange(TestData.StarterDeck("vanguard"));
                hunters.Add(h);
            }
            var worldDeck = new List<CardDef>();
            for (int i = 1; i <= 6; i++) { worldDeck.Add(new CardDef("w" + i, CardType.Strike, i)); worldDeck.Add(new CardDef("w" + i, CardType.Strike, i)); }
            MatchState s = MatchFactory.Build(d, rules, hunters, seed, tier => new MonsterSetup
            {
                DefinitionId = "gloomling", Stats = new Stats { MaxHp = 6 * (int)tier, Attack = (int)tier / 2, Defense = 0 }
            }, worldDeck);
            var m = new MatchController(s, new EventBus()) { AutoPlayer = new HunterBot(), MonsterBrain = new MonsterBrain() };
            return m;
        }

        [Test]
        public void HumanTurn_MoveThenEnd_AdvancesSeat()
        {
            MatchController m = NewMatch(RulesetConfig.RelicRace(), 2, bots: false);
            m.Start();
            Unit first = m.CurrentHunter;
            Assert.AreEqual(InputKind.Turn, m.Awaiting.Kind);
            Assert.AreEqual(5, first.Deck.Hand.Count);

            var reach = new List<GridPos>();
            Card card = first.Deck.Hand[0];
            m.GetReachable(first, card, reach);
            Assert.IsNotEmpty(reach);
            Assert.IsTrue(m.Submit(new MoveCommand(first.Id, card.InstanceId, reach[0])).Ok);
            Assert.AreEqual(1, first.ApRemaining);
            Assert.IsFalse(m.Submit(new MoveCommand(first.Id + 1, 0, reach[0])).Ok, "other seat cannot act");
            Assert.IsTrue(m.Submit(new EndTurnCommand(first.Id)).Ok);
            Assert.AreEqual(1, first.Statuses.StacksOf(StatusType.Shield), "1 unused AP → 1 Brace");
            Assert.AreNotEqual(first.Id, m.CurrentHunter.Id);
        }

        [Test]
        public void AllBotMatch_RunsToCompletion_AndIsDeterministic()
        {
            string RunOnce()
            {
                MatchController m = NewMatch(RulesetConfig.RelicRace(), 4, bots: true, seed: 2024);
                string ending = null;
                m.Bus.Subscribe<MatchEnded>(e => ending = $"{e.WinningPlayer}|{e.Reason}");
                m.Start();
                int safety = 0;
                while (m.State.Phase != MatchPhase.Ended && safety++ < 2000) m.RunAutoPlay();
                Assert.AreEqual(MatchPhase.Ended, m.State.Phase, "bot match should finish (relics or Dread clock)");
                return ending + "|" + m.History.Count + "|" + m.State.Round;
            }
            Assert.AreEqual(RunOnce(), RunOnce());
        }

        [Test]
        public void ReactionTimeout_SafeDefault_ResolvesAndResumes()
        {
            RulesetConfig rules = RulesetConfig.RelicRace();
            MatchController m = NewMatch(rules, 2, bots: false);
            m.Start();
            Unit a = m.CurrentHunter;
            Unit b = m.State.Find(m.State.SeatOrder[1] == a.Id ? m.State.SeatOrder[0] : m.State.SeatOrder[1]);
            b.Position = a.Position + new GridPos(1, 0);
            m.State.Map.Set(b.Position, TileType.Floor);
            Card strike = null;
            foreach (Card c in a.Deck.Hand) if (c.Def.Type == CardType.Strike) strike = c;
            if (strike == null) Assert.Inconclusive("no strike in opening hand for this seed");

            Assert.IsTrue(m.Submit(new AttackCommand(a.Id, strike.InstanceId, b.Id)).Ok);
            Assert.AreEqual(InputKind.Reaction, m.Awaiting.Kind);
            TimeoutResolver.Resolve(m, TimeoutPolicy.SafeDefault);
            Assert.AreEqual(InputKind.Turn, m.Awaiting.Kind);
            Assert.AreEqual(a.Id, m.CurrentHunter.Id);
        }
    }

    public static class TestData
    {
        /// <summary>A legal 26-card starter deck: 8 Strike, 5 Guard, 3 Counter, 5 Dash, 4 Trick, 1 Signature.</summary>
        public static List<CardDef> StarterDeck(string classTag)
        {
            var d = new List<CardDef>();
            void Add(string id, CardType t, int pips, int copies, int cost = 1, CardRarity r = CardRarity.Common)
            { var def = new CardDef(id, t, pips, r, cost); for (int i = 0; i < copies; i++) d.Add(def); }

            Add("strike_2", CardType.Strike, 2, 3); Add("strike_3", CardType.Strike, 3, 3); Add("strike_5", CardType.Strike, 5, 2, 2);
            Add("guard_2", CardType.Guard, 2, 3); Add("guard_4", CardType.Guard, 4, 2, 2);
            Add("counter_4", CardType.Counter, 4, 3, 2);
            Add("dash_3", CardType.Dash, 3, 3); Add("dash_5", CardType.Dash, 5, 2, 2);
            Add("trick_scan", CardType.Trick, 1, 2); Add("trick_trap", CardType.Trick, 2, 2);
            d.Add(new CardDef(classTag + "_signature", CardType.Strike, 4, CardRarity.Rare, 3, classTag, isSignature: true));
            return d;
        }
    }
}
