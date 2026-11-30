using System.Collections.Generic;
using NUnit.Framework;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;

namespace Vaultbreakers.Tests
{
    /// <summary>Overtime pursuers, relic reclaiming, sudden death, hard cap, and resumable multi-attack monsters.</summary>
    public class OvertimeRulesTests
    {
        private static LootItem Relic => new LootItem { ItemId = "relic", Value = 100, IsRelic = true };

        private static RulesetConfig Overtime(bool suddenDeath = true)
        {
            RulesetConfig r = RulesetConfig.RelicRace();
            r.TimeLimit = TimeLimitRule.Pursuers;
            r.DreadMax = 1;                 // overtime after the first world phase
            r.OvertimeSuddenDeath = suddenDeath;
            return r;
        }

        private static void PassRound(MatchController m)
        {
            for (int i = 0; i < 2 && m.Awaiting.Kind == InputKind.Turn; i++) m.Submit(new EndTurnCommand(m.CurrentHunter.Id));
        }

        [Test]
        public void CollapseRule_EndsAtDreadMax()
        {
            RulesetConfig r = Overtime();
            r.TimeLimit = TimeLimitRule.Collapse;
            MatchController m = RivalryRulesTests.TinyMatch(r);
            PassRound(m);
            Assert.AreEqual(MatchPhase.Ended, m.State.Phase);
        }

        [Test]
        public void PursuersRule_DropsPursuers_InsteadOfEnding()
        {
            MatchController m = RivalryRulesTests.TinyMatch(Overtime());
            int released = 0;
            m.Bus.Subscribe<PursuersReleased>(e => released += e.Count);
            PassRound(m);
            Assert.AreNotEqual(MatchPhase.Ended, m.State.Phase);
            Assert.IsTrue(m.State.PursuersReleased);
            Assert.AreEqual(1, released, "1 + players/3 pursuers (2 players → 1)");
            Assert.IsTrue(m.State.Units.Exists(u => u.IsPursuer && u.IsActive));
        }

        [Test]
        public void SuddenDeath_DropsTargetToOne_AndMarksHolders()
        {
            MatchController m = RivalryRulesTests.TinyMatch(Overtime());
            Unit van = m.CurrentHunter;
            van.Carried.Add(Relic);
            Assert.AreEqual(2, m.State.RelicTarget);
            PassRound(m);
            Assert.AreEqual(1, m.State.RelicTarget);
            Assert.IsTrue(van.Statuses.Has(StatusType.Marked), "a single relic is now a winning hold");
        }

        [Test]
        public void PursuerKnockout_ReclaimsRelics_FarFromHunters()
        {
            MatchController m = RivalryRulesTests.TinyMatch(Overtime());
            PassRound(m);
            Unit pursuer = m.State.Units.Find(u => u.IsPursuer);
            Unit van = m.State.Find(1);
            van.Carried.Add(Relic);
            van.Hp = 1;
            GridPos koTile = van.Position;
            pursuer.Position = van.Position + new GridPos(1, 0);
            if (m.State.UnitAt(pursuer.Position) is Unit blocker && blocker != pursuer) blocker.Position = new GridPos(5, 0);

            var reburied = new List<GridPos>();
            m.Bus.Subscribe<RelicReburied>(e => reburied.Add(e.Position));
            m.DealDamage(van, 5, pursuer.Id);

            Assert.AreEqual(0, van.CarriedRelics);
            Assert.AreEqual(1, reburied.Count);
            Assert.AreNotEqual(koTile, reburied[0], "relic is re-hidden, not dropped at the victim's feet");
            Assert.IsTrue(m.State.GroundLoot[reburied[0]].Exists(i => i.IsRelic));
        }

        [Test]
        public void HardCap_AlwaysEndsOvertime()
        {
            RulesetConfig r = Overtime(suddenDeath: false);
            r.PursuerHardCapRounds = 2;
            MatchController m = RivalryRulesTests.TinyMatch(r);
            m.MonsterBrain = null; // pursuers idle: only the cap can end this
            for (int i = 0; i < 6 && m.State.Phase != MatchPhase.Ended; i++) PassRound(m);
            Assert.AreEqual(MatchPhase.Ended, m.State.Phase);
            Assert.IsTrue(m.TimeExpired);
        }

        [Test]
        public void MultiAttackMonster_WaitsForEachReaction()
        {
            MatchController m = RivalryRulesTests.TinyMatch(RulesetConfig.RelicRace());
            m.MonsterBrain = new MonsterBrain();
            Unit van = m.State.Find(1), del = m.State.Find(2);
            del.Position = new GridPos(6, 0);
            m.State.Units.Add(new Unit
            {
                Id = 99, DefinitionId = "pursuer", Kind = UnitKind.Boss, IsPursuer = true, Position = van.Position + new GridPos(-1, 0),
                Stats = new Stats { MaxHp = 30, Attack = 4, Defense = 1 }, Hp = 30, MonsterMove = 0, AttacksPerWorldPhase = 2,
                BrainId = MonsterBrain.PursuerBrainId
            });
            PassRound(m);
            Assert.AreEqual(InputKind.Reaction, m.Awaiting.Kind, "first attack");
            Assert.IsTrue(m.Submit(new RespondCommand(van.Id, -1)).Ok);
            if (van.IsActive) Assert.AreEqual(InputKind.Reaction, m.Awaiting.Kind, "second attack resumes after the reaction");
            if (m.Awaiting.Kind == InputKind.Reaction) m.Submit(new RespondCommand(van.Id, -1));
            Assert.AreEqual(InputKind.Turn, m.Awaiting.Kind, "world phase finished, next round started");
        }
    }
}

namespace Vaultbreakers.Tests
{
    public class LobbyRulesTests
    {
        [Test]
        public void Rivalry_NeedsThreeSeats_BotsCount()
        {
            Assert.IsNotNull(Core.Modes.LobbyRules.CanStart(Core.Modes.ModeFamily.Rivalry, 2, 2));
            Assert.IsNull(Core.Modes.LobbyRules.CanStart(Core.Modes.ModeFamily.Rivalry, 3, 1), "1 human + 2 bots is a valid Rivalry table");
            Assert.IsNotNull(Core.Modes.LobbyRules.CanStart(Core.Modes.ModeFamily.Rivalry, 3, 0), "bots-only tables are not a match");
            Assert.IsNull(Core.Modes.LobbyRules.CanStart(Core.Modes.ModeFamily.Saga, 1, 1));
            Assert.AreEqual(3, Core.Modes.LobbyRules.BotsToFill(Core.Modes.ModeFamily.Rivalry, 1));
            Assert.AreEqual(2, Core.Modes.LobbyRules.BotsToFill(Core.Modes.ModeFamily.Rivalry, 1, preferred: 3));
        }
    }
}
