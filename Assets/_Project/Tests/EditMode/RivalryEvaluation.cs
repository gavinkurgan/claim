using System;
using System.Collections.Generic;
using NUnit.Framework;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// Compares Rivalry end conditions across player counts with all-bot matches:
    ///   GRAB          – first to HOLD 2 relics wins instantly
    ///   GRAB & ESCAPE – first to BANK 2 relics at the exit wins (current Relic Race)
    /// Run: dotnet test Tests.DotNet --filter "FullyQualifiedName~RivalryEvaluation" --logger "console;verbosity=detailed"
    /// Results and the decision are recorded in docs/08_Rivalry_End_Condition_Evaluation.md.
    /// </summary>
    [Explicit]
    public class RivalryEvaluation
    {
        private const int Matches = 200;

        [Test]
        public void CompareEndConditions()
        {
            Console.WriteLine("| Variant | P | Avg rnds | P90 rnds | Decisive | Collapse | Draw | Seat spread | Vanguard / Delver win% | 1st relic → win | Lead chg | PvP atk | Carrier KOs | Relic steals | 1st relic rnd | PvE atk | Relics banked |");
            Console.WriteLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (int players in new[] { 2, 4, 6 })
            {
                Run("Grab", RulesetConfig.RelicGrab, players);
                Run("Grab & Escape", RulesetConfig.GrabAndEscape, players);
                Run("Heist", RulesetConfig.RelicHeist, players);
                Run("Grab & Hold", RulesetConfig.RelicHold, players);
            }
        }

        /// <summary>Delver over-performs at 4–6 players; compare candidate nerfs on the recommended mode.</summary>
        [Test]
        public void DelverTuning()
        {
            Console.WriteLine("| Variant | P | Avg rnds | P90 rnds | Decisive | Collapse | Draw | Seat spread | Vanguard / Delver win% | 1st relic → win | Lead chg | PvP atk | Carrier KOs | Relic steals | 1st relic rnd | PvE atk | Relics banked |");
            foreach (int players in new[] { 2, 4, 6 })
            {
                SimulationKit.DelverAgility = 2;
                Run("Hold, Delver AGI 2 (old)", RulesetConfig.RelicHold, players);
                Run("Hold, no relic pickpocket", () => { var r = RulesetConfig.RelicHold(); r.StealRelics = false; return r; }, players);
                SimulationKit.DelverAgility = 1;
                Run("Hold, Delver AGI 1", RulesetConfig.RelicHold, players);
                SimulationKit.PickpocketCooldown = 5;
                Run("Hold, AGI 1 + Pickpocket CD 5", RulesetConfig.RelicHold, players);
                SimulationKit.PickpocketCooldown = 4;
            }
        }

        private static void Run(string name, Func<RulesetConfig> rules, int players)
        {
            var wins = new int[players];
            var classWins = new Dictionary<string, int> { ["vanguard"] = 0, ["delver"] = 0 };
            var classSeats = new Dictionary<string, int> { ["vanguard"] = 0, ["delver"] = 0 };
            var rounds = new List<int>();
            int decisive = 0, collapse = 0, draws = 0, firstWins = 0, firstCount = 0;
            long lead = 0, pvp = 0, carrierKos = 0, steals = 0, pve = 0, banked = 0, firstRound = 0, firstRoundN = 0;

            for (int i = 0; i < Matches; i++)
            {
                MatchController m = SimulationKit.BuildBotMatch(rules(), players, (ulong)(5000 + i), i);
                var mm = new MatchMetrics(m);
                SimulationKit.RunToEnd(m);

                rounds.Add(mm.Rounds);
                for (int seat = 0; seat < players; seat++) classSeats[m.State.Find(m.State.SeatOrder[seat]).DefinitionId]++;
                if (mm.Winner >= 0)
                {
                    wins[mm.Winner]++;
                    classWins[m.State.Find(m.State.SeatOrder[mm.Winner]).DefinitionId]++;
                }
                else draws++;
                if (mm.Reason == "relic target reached") decisive++; else if (mm.Winner >= 0) collapse++;
                if (mm.FirstRelicSeat >= 0 && mm.Winner >= 0) { firstCount++; if (mm.FirstRelicSeat == mm.Winner) firstWins++; }
                pve += mm.MonsterAttacksByHunters; banked += mm.RelicsBanked;
                if (mm.FirstRelicRound > 0) { firstRound += mm.FirstRelicRound; firstRoundN++; }
                lead += mm.LeadChanges; pvp += mm.PvpAttacks; carrierKos += mm.RelicCarrierKOs; steals += mm.RelicSteals;
            }

            rounds.Sort();
            int minW = int.MaxValue, maxW = 0;
            foreach (int w in wins) { minW = Math.Min(minW, w); maxW = Math.Max(maxW, w); }
            // Class win% is normalised by how many seats each class occupied (100% = fair share).
            string ClassShare(string c) => classSeats[c] == 0 ? "-" :
                $"{100.0 * classWins[c] / (Matches - draws) / ((double)classSeats[c] / (Matches * players)):F0}";

            Console.WriteLine($"| {name} | {players} | {Avg(rounds):F1} | {rounds[(int)(rounds.Count * 0.9)]} | {Pct(decisive)} | {Pct(collapse)} | {Pct(draws)} " +
                              $"| {Pct(maxW - minW)} | {ClassShare("vanguard")} / {ClassShare("delver")} | {(firstCount == 0 ? "-" : $"{100.0 * firstWins / firstCount:F0}%")} " +
                              $"| {lead / (double)Matches:F2} | {pvp / (double)Matches:F1} | {carrierKos / (double)Matches:F2} | {steals / (double)Matches:F2} | {(firstRoundN == 0 ? 0 : firstRound / (double)firstRoundN):F1} | {pve / (double)Matches:F1} | {banked / (double)Matches:F2} |");
        }

        private static string Pct(int n) => $"{100.0 * n / Matches:F0}%";

        private static double Avg(List<int> l) { double s = 0; foreach (int v in l) s += v; return s / l.Count; }
    }
}
