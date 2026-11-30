using System.Collections.Generic;
using NUnit.Framework;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Tests
{
    /// <summary>Skills, relic pickup rules and the Rivalry victory variants on a tiny hand-built board.</summary>
    public class RivalryRulesTests
    {
        /// <summary>1-row corridor, 10 tiles, exit at x=9. Seat 0 = Vanguard at x=1, seat 1 = Delver at x=2. No monsters.</summary>
        internal static MatchController TinyMatch(RulesetConfig rules)
        {
            var map = new GridMap(10, 1);
            for (int x = 0; x < 10; x++) map.Set(new GridPos(x, 0), TileType.Floor);
            map.Set(new GridPos(9, 0), TileType.Exit);
            var d = new DungeonResult { Map = map, Exit = new GridPos(9, 0) };
            d.Starts.Add(new GridPos(1, 0));
            d.Starts.Add(new GridPos(2, 0));
            var hunters = new List<HunterSetup> { SimulationKit.Hunter("vanguard", bot: false), SimulationKit.Hunter("delver", bot: false) };
            MatchState s = MatchFactory.Build(d, rules, hunters, 1, SimulationKit.Monster, SimulationKit.WorldDeck());
            var m = new MatchController(s, new EventBus());
            m.Start();
            return m;
        }

        private static LootItem Relic => new LootItem { ItemId = "relic", Value = 100, IsRelic = true };
        private static LootItem Trinket(int v) => new LootItem { ItemId = "trinket", Value = v };

        [Test]
        public void ShieldBash_DamagesDazes_AndGoesOnCooldown()
        {
            MatchController m = TinyMatch(RulesetConfig.RelicRace());
            Unit van = m.CurrentHunter, del = m.State.Find(2);
            int hp = del.Hp;
            Assert.IsTrue(m.Submit(new UseSkillCommand(van.Id, SkillLibrary.ShieldBash, del.Id)).Ok);
            Assert.AreEqual(hp - 2, del.Hp);                    // 2 + ATK 1 − DEF 1
            Assert.IsTrue(del.Statuses.Has(StatusType.Daze), "Shield Bash Dazes (−1 AP) since docs/12");
            Assert.IsFalse(m.Submit(new UseSkillCommand(van.Id, SkillLibrary.ShieldBash, del.Id)).Ok, "on cooldown");
            Assert.AreEqual(4, van.Cooldowns.Remaining(SkillLibrary.ShieldBash));
        }

        [Test]
        public void Pickpocket_RespectsStealRules()
        {
            RulesetConfig rules = RulesetConfig.RelicRace();
            rules.StealRelics = false;
            MatchController m = TinyMatch(rules);
            Unit van = m.CurrentHunter, del = m.State.Find(2);
            van.Carried.Add(Relic);
            m.Submit(new EndTurnCommand(van.Id));
            Assert.IsFalse(m.Submit(new UseSkillCommand(del.Id, SkillLibrary.Pickpocket, van.Id)).Ok, "relics protected");
            van.Carried.Add(Trinket(30));
            Assert.IsTrue(m.Submit(new UseSkillCommand(del.Id, SkillLibrary.Pickpocket, van.Id)).Ok);
            Assert.AreEqual(1, van.CarriedRelics);
            Assert.AreEqual("trinket", del.Carried[0].ItemId);
        }

        [Test]
        public void FullBag_RelicSwapsOutCheapestTrinket()
        {
            MatchController m = TinyMatch(RulesetConfig.RelicRace());
            Unit van = m.CurrentHunter;
            van.Carried.Add(Trinket(45)); van.Carried.Add(Trinket(15)); van.Carried.Add(Trinket(30)); // Carry 3 = full
            m.State.GroundLoot[van.Position] = new List<LootItem> { Trinket(99), Relic };
            Assert.IsTrue(m.Submit(new InteractCommand(van.Id)).Ok);
            Assert.AreEqual(1, van.CarriedRelics, "relic taken first, even under a trinket");
            Assert.IsFalse(van.Carried.Exists(i => i.Value == 15), "cheapest trinket dropped");
            Assert.IsTrue(m.State.GroundLoot[van.Position].Exists(i => i.Value == 15));
        }

        [Test]
        public void Grab_WinsInstantly()
        {
            MatchController m = TinyMatch(RulesetConfig.RelicGrab());
            Unit van = m.CurrentHunter;
            van.Carried.Add(Relic);
            m.State.GroundLoot[van.Position] = new List<LootItem> { Relic };
            m.Submit(new InteractCommand(van.Id));
            Assert.AreEqual(MatchPhase.Ended, m.State.Phase);
        }

        [Test]
        public void GrabAndHold_MarksHolder_WinsAtNextTurnStart_UnlessRobbed()
        {
            MatchController m = TinyMatch(RulesetConfig.RelicRace());
            int winner = -2;
            m.Bus.Subscribe<MatchEnded>(e => winner = e.WinningPlayer);
            Unit van = m.CurrentHunter, del = m.State.Find(2);
            van.Carried.Add(Relic);
            m.State.GroundLoot[van.Position] = new List<LootItem> { Relic };
            m.Submit(new InteractCommand(van.Id));
            Assert.AreNotEqual(MatchPhase.Ended, m.State.Phase, "holding is not winning yet");
            Assert.IsTrue(van.Statuses.Has(StatusType.Marked), "holder is Marked for everyone to see");
            m.Submit(new EndTurnCommand(van.Id));

            // Delver's response turn: steal one relic → the hold is broken, no win.
            Assert.IsTrue(m.Submit(new UseSkillCommand(del.Id, SkillLibrary.Pickpocket, van.Id)).Ok);
            m.Submit(new EndTurnCommand(del.Id));
            Assert.AreEqual(-2, winner);
            Assert.IsFalse(van.Statuses.Has(StatusType.Marked));
        }

        [Test]
        public void GrabAndHold_SurvivingTheRoundWins()
        {
            MatchController m = TinyMatch(RulesetConfig.RelicRace());
            int winner = -2;
            m.Bus.Subscribe<MatchEnded>(e => winner = e.WinningPlayer);
            Unit van = m.CurrentHunter;
            van.Carried.Add(Relic);
            m.State.GroundLoot[van.Position] = new List<LootItem> { Relic };
            m.Submit(new InteractCommand(van.Id));    // hold begins
            m.Submit(new EndTurnCommand(van.Id));
            m.Submit(new EndTurnCommand(2));          // Delver responds (passes) — round 1 ends
            m.Submit(new EndTurnCommand(2));          // round 2 starts with Delver (rotation), passes again
            Assert.AreEqual(0, winner);               // Vanguard's turn starts with the hold intact → win
        }

        [Test]
        public void GrabAndHold_SeatRotationCannotSkipRivals()
        {
            MatchController m = TinyMatch(RulesetConfig.RelicRace());
            int winner = -2;
            m.Bus.Subscribe<MatchEnded>(e => winner = e.WinningPlayer);
            m.Submit(new EndTurnCommand(1));          // Vanguard passes
            Unit del = m.CurrentHunter;               // Delver goes LAST in round 1…
            del.Carried.Add(Relic);
            m.State.GroundLoot[del.Position] = new List<LootItem> { Relic };
            m.Submit(new InteractCommand(del.Id));
            m.Submit(new EndTurnCommand(del.Id));     // …and FIRST in round 2: no rival has responded yet
            Assert.AreEqual(-2, winner, "must not win before the Vanguard gets a turn");
            Assert.AreEqual(del.Id, m.CurrentHunter.Id);
            m.Submit(new EndTurnCommand(del.Id));
            m.Submit(new EndTurnCommand(1));          // Vanguard had its chance
            Assert.AreEqual(-2, winner);
            m.Submit(new EndTurnCommand(1));          // round 3 order is [Vanguard, Delver]: Vanguard's second chance
            // Delver's turn now starts with every rival having responded → win.
            Assert.AreEqual(1, winner);
        }

        [Test]
        public void Heist_RequiresBothRelicsAtTheExit()
        {
            MatchController m = TinyMatch(RulesetConfig.RelicHeist());
            Unit van = m.CurrentHunter;
            van.Position = new GridPos(9, 0);
            van.Carried.Add(Relic); van.Carried.Add(Trinket(30));
            Assert.IsTrue(m.Submit(new InteractCommand(van.Id)).Ok, "banks the trinket only");
            Assert.AreEqual(1, van.CarriedRelics, "a single relic can't be banked in Heist");
            van.Carried.Add(Relic);
            m.Submit(new InteractCommand(van.Id));
            Assert.AreEqual(MatchPhase.Ended, m.State.Phase);
        }

        [Test]
        public void RelicGuardians_NeverSealChokepoints()
        {
            var gen = new DungeonGenerator();
            for (ulong seed = 1; seed <= 40; seed++)
            {
                DungeonResult d = gen.Generate(seed, DungeonSettings.ForPlayers(4));
                foreach (SpawnPoint sp in d.Spawns)
                {
                    if (!sp.GuardsRelic) continue;
                    int open = 0;
                    foreach (GridPos dir in GridPos.Directions4) if (d.Map.IsWalkable(sp.Position + dir)) open++;
                    Assert.GreaterOrEqual(open, 3, $"seed {seed}: guardian at {sp.Position} sits in a doorway");
                }
            }
        }

        [TestCase(VictoryCondition.RelicGrab), TestCase(VictoryCondition.RelicEscape), TestCase(VictoryCondition.RelicHeist), TestCase(VictoryCondition.RelicHold)]
        public void EveryRivalryVariant_BotMatchesFinish(VictoryCondition v)
        {
            for (int i = 0; i < 5; i++)
            {
                RulesetConfig rules = RulesetConfig.RelicRace();
                rules.Victory = v;
                MatchController m = SimulationKit.BuildBotMatch(rules, 4, (ulong)(900 + i), i);
                SimulationKit.RunToEnd(m); // throws on softlock
            }
        }
    }
}
