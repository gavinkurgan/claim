using System;
using System.Collections.Generic;
using NUnit.Framework;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Tests
{
    /// <summary>Ablations and candidate fixes for the full-roster imbalance (docs/12). [Explicit].</summary>
    [Explicit]
    public class RosterTuning
    {
        private static readonly SkillDef BashNoStun = new SkillDef("shield_bash_nostun", 1, 4, SkillTarget.AdjacentHostile, 1, 2);

        static RosterTuning()
        {
            SkillEffects.Register(BashNoStun.Id, (m, u, s, c) =>
            {
                Unit t = m.State.Find(c.TargetId);
                if (t == null || !t.IsActive || t.Position.Manhattan(u.Position) != 1 || !m.State.AreHostile(u, t)) return CommandResult.Fail("x");
                m.DealDamage(t, Math.Max(1, s.Magnitude + u.Stats.Attack - t.Stats.Defense), u.Id);
                return CommandResult.Success;
            });
        }

        private static void Swap(HunterSetup h, string skillId, SkillDef replacement)
        {
            int i = h.Skills.FindIndex(k => k.Id == skillId);
            if (i < 0) return;
            if (replacement == null) h.Skills.RemoveAt(i); else h.Skills[i] = replacement;
        }

        private static void Row(string label, Action<List<HunterSetup>, int> hook, Action stats = null)
        {
            stats?.Invoke();
            try
            {
                foreach (int players in new[] { 4, 6 })
                    RosterEvaluation.PrintClassRow(label, players, RosterEvaluation.Run(players, i => RosterEvaluation.Lineup(players, i), null, hook));
            }
            finally { SimulationKit.ResetTuning(); }
        }

        private static Action<List<HunterSetup>, int> ForClass(string cls, Action<HunterSetup> f) =>
            (hs, idx) => { foreach (HunterSetup h in hs) if (h.DefinitionId == cls) f(h); };

        [Test]
        public void VanguardAblations()
        {
            RosterEvaluation.PrintClassHeader();
            Row("Baseline", null);
            Row("Vanguard: Shield Bash without Stun", ForClass("vanguard", h => Swap(h, SkillLibrary.ShieldBash, BashNoStun)));
            Row("Vanguard: no Bulwark passive", ForClass("vanguard", h => h.PassiveId = null));
            Row("Vanguard: no Rally", ForClass("vanguard", h => Swap(h, SkillLibrary.Rally, null)));
            Row("Vanguard: HP 34 → 28", null, () => SimulationKit.BaseStats["vanguard"] = Set(SimulationKit.BaseStats["vanguard"], hp: 28));
        }

        [Test]
        public void CombinedFixes()
        {
            RosterEvaluation.PrintClassHeader();
            Action ranger = () => SimulationKit.BaseStats["ranger"] = Set(SimulationKit.BaseStats["ranger"], hp: 30, def: 1, atk: 2);
            Row("Daze bash (now default)", null);
            Row("Daze + Vanguard HP 30 + Ranger 30/2/1", null, () => { ranger(); SimulationKit.BaseStats["vanguard"] = Set(SimulationKit.BaseStats["vanguard"], hp: 30); });
            Row("…+ Arcanist HP 26", null, () =>
            {
                ranger();
                SimulationKit.BaseStats["vanguard"] = Set(SimulationKit.BaseStats["vanguard"], hp: 30);
                SimulationKit.BaseStats["arcanist"] = Set(SimulationKit.BaseStats["arcanist"], hp: 26);
            });
            Row("…+ Arcanist HP 26, Vanguard HP 28", null, () =>
            {
                ranger();
                SimulationKit.BaseStats["vanguard"] = Set(SimulationKit.BaseStats["vanguard"], hp: 28);
                SimulationKit.BaseStats["arcanist"] = Set(SimulationKit.BaseStats["arcanist"], hp: 26);
            });
        }

        private static void Best()
        {
            SimulationKit.BaseStats["ranger"] = Set(SimulationKit.BaseStats["ranger"], hp: 30, def: 1, atk: 2);
            SimulationKit.BaseStats["vanguard"] = Set(SimulationKit.BaseStats["vanguard"], hp: 28);
            SimulationKit.BaseStats["arcanist"] = Set(SimulationKit.BaseStats["arcanist"], hp: 26);
        }

        private static readonly Vaultbreakers.Core.Cards.CardDef Guard3 = new Vaultbreakers.Core.Cards.CardDef("guard_3", Vaultbreakers.Core.Cards.CardType.Guard, 3);

        [Test]
        public void VanguardGuardWall()
        {
            RosterEvaluation.PrintClassHeader();
            Row("Best so far + Vanguard DEF 1", null, () => { Best(); SimulationKit.BaseStats["vanguard"] = Set(SimulationKit.BaseStats["vanguard"], def: 1); });
            Row("Best so far + Guard 5s → Guard 3s", ForClass("vanguard", h => { for (int i = 0; i < h.Deck.Count; i++) if (h.Deck[i].Id == "guard_5") h.Deck[i] = Guard3; }), Best);
            Row("Best + Guard 5s → 3s, Vanguard HP 30", ForClass("vanguard", h => { for (int i = 0; i < h.Deck.Count; i++) if (h.Deck[i].Id == "guard_5") h.Deck[i] = Guard3; }),
                () => { Best(); SimulationKit.BaseStats["vanguard"] = Set(SimulationKit.BaseStats["vanguard"], hp: 30); });
        }

        [Test]
        public void RangerAndMenderCandidates()
        {
            RosterEvaluation.PrintClassHeader();
            Row("Ranger HP 28, DEF 1", null, () => SimulationKit.BaseStats["ranger"] = Set(SimulationKit.BaseStats["ranger"], hp: 28, def: 1));
            Row("Ranger HP 30, DEF 1, ATK 2", null, () => SimulationKit.BaseStats["ranger"] = Set(SimulationKit.BaseStats["ranger"], hp: 30, def: 1, atk: 2));
        }

        public static Stats Set(Stats s, int hp = -1, int atk = -1, int def = -1, int agi = -1)
        {
            if (hp >= 0) s.MaxHp = hp;
            if (atk >= 0) s.Attack = atk;
            if (def >= 0) s.Defense = def;
            if (agi >= 0) s.Agility = agi;
            return s;
        }
    }
}
