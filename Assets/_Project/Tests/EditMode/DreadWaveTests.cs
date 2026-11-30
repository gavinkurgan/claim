using NUnit.Framework;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;

namespace Vaultbreakers.Tests
{
    public class DreadWaveTests
    {
        private static void PassRound(MatchController m)
        {
            for (int i = 0; i < 2 && m.Awaiting.Kind == InputKind.Turn; i++) m.Submit(new EndTurnCommand(m.CurrentHunter.Id));
        }

        private static RulesetConfig WaveEveryRound()
        {
            RulesetConfig r = RulesetConfig.RelicRace();
            r.DreadWaveEvery = 1;
            r.DreadMax = 50;
            return r;
        }

        [Test]
        public void Wave_SpawnsOutOfReach_AndPromotesAnElite()
        {
            MatchController m = RivalryRulesTests.TinyMatch(WaveEveryRound());
            int spawned = -1, promoted = -1;
            m.Bus.Subscribe<DreadWave>(e => { spawned = e.Spawned; promoted = e.PromotedId; });
            PassRound(m);
            Assert.Greater(spawned, 0);
            Unit elite = m.State.Find(promoted);
            Assert.IsTrue(elite.IsElite);
            foreach (Unit u in m.State.Units)
            {
                if (u.IsHunter || u.SpawnPosition.Manhattan(new Vaultbreakers.Core.Grid.GridPos(1, 0)) == 0) continue;
                Assert.GreaterOrEqual(u.SpawnPosition.X, 7, "waves spawn ≥ 6 tiles from the nearest hunter");
            }
        }

        [Test]
        public void Waves_RespectMonsterCap_AndCanBeDisabled()
        {
            RulesetConfig r = WaveEveryRound();
            r.MaxMonsters = 1;
            MatchController m = RivalryRulesTests.TinyMatch(r);
            m.MonsterBrain = null;
            for (int i = 0; i < 4; i++) PassRound(m);
            int monsters = m.State.Units.FindAll(u => !u.IsHunter && u.IsActive).Count;
            Assert.LessOrEqual(monsters, 1);

            RulesetConfig off = WaveEveryRound();
            off.DreadWaves = false;
            MatchController m2 = RivalryRulesTests.TinyMatch(off);
            PassRound(m2);
            Assert.AreEqual(0, m2.State.WavesSpawned);
        }

        [Test]
        public void Pursuers_AreTelegraphedOneRoundAhead()
        {
            RulesetConfig r = RulesetConfig.RelicRace();
            r.DreadMax = 2;
            MatchController m = RivalryRulesTests.TinyMatch(r);
            int warnedAtDread = -1;
            m.Bus.Subscribe<PursuersIncoming>(e => warnedAtDread = m.State.Dread);
            PassRound(m);
            Assert.AreEqual(1, warnedAtDread);
            Assert.IsFalse(m.State.PursuersReleased);
            PassRound(m);
            Assert.IsTrue(m.State.PursuersReleased);
        }
    }
}
