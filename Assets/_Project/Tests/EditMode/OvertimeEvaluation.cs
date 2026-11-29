using System;
using System.Collections.Generic;
using NUnit.Framework;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// Time-limit options for Rivalry (Relic Race = Grab & Hold) at 3–6 players:
    ///   COLLAPSE – Dread max ends the match (ranked by relics held / loot)
    ///   PURSUERS – Dread max drops relic-hunting Pursuers; hard cap collapses the vault later
    /// plus a bot-difficulty sanity check. Results: docs/09_Overtime_Pursuers_and_Bots.md
    /// Run: dotnet test Tests.DotNet --filter "FullyQualifiedName~OvertimeEvaluation" --logger "console;verbosity=detailed"
    /// </summary>
    [Explicit]
    public class OvertimeEvaluation
    {
        private const int Matches = 200;

        [Test]
        public void CollapseVsPursuers()
        {
            Console.WriteLine("| Time limit | P | Avg rnds | P90 | Decisive | …in overtime | Clock end | Draw | Seat spread | V / D win% | 1st relic → win | Lead chg | Relics reclaimed | Pursuer KOs | Hunter KOs by pursuers |");
            Console.WriteLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (int players in new[] { 3, 4, 6 })
            {
                Run("Collapse @20", () => { var r = RulesetConfig.RelicRace(); r.TimeLimit = TimeLimitRule.Collapse; return r; }, players);
                Run("Pursuers @20, no sudden death", () => { var r = Pursuers(20); r.OvertimeSuddenDeath = false; return r; }, players);
                Run("Pursuers @20 + sudden death", () => Pursuers(20), players);
                Run("Pursuers @16 + sudden death", () => Pursuers(16), players);
            }
        }

        private static RulesetConfig Pursuers(int dread)
        {
            RulesetConfig r = RulesetConfig.RelicRace();
            r.TimeLimit = TimeLimitRule.Pursuers;
            r.DreadMax = dread;
            return r;
        }

        private static void Run(string name, Func<RulesetConfig> rules, int players)
        {
            var wins = new int[players];
            var classWins = new Dictionary<string, int> { ["vanguard"] = 0, ["delver"] = 0 };
            var classSeats = new Dictionary<string, int> { ["vanguard"] = 0, ["delver"] = 0 };
            var rounds = new List<int>();
            int decisive = 0, overtime = 0, clock = 0, draws = 0, firstWins = 0, firstCount = 0;
            long lead = 0, captured = 0, pursuerKos = 0, kosByPursuers = 0;

            for (int i = 0; i < Matches; i++)
            {
                MatchController m = SimulationKit.BuildBotMatch(rules(), players, (ulong)(7000 + i), i);
                var mm = new MatchMetrics(m);
                SimulationKit.RunToEnd(m);
                rounds.Add(mm.Rounds);
                for (int seat = 0; seat < players; seat++) classSeats[m.State.Find(m.State.SeatOrder[seat]).DefinitionId]++;
                if (mm.Winner >= 0) { wins[mm.Winner]++; classWins[m.State.Find(m.State.SeatOrder[mm.Winner]).DefinitionId]++; }
                else draws++;
                if (mm.Reason == "relic target reached") decisive++; else if (mm.Winner >= 0) clock++;
                if (mm.DecidedInOvertime) overtime++;
                if (mm.FirstRelicSeat >= 0 && mm.Winner >= 0) { firstCount++; if (mm.FirstRelicSeat == mm.Winner) firstWins++; }
                lead += mm.LeadChanges; captured += mm.RelicsCaptured; pursuerKos += mm.PursuerKOs; kosByPursuers += mm.HunterKOsByPursuers;
            }
            rounds.Sort();
            int minW = int.MaxValue, maxW = 0;
            foreach (int w in wins) { minW = Math.Min(minW, w); maxW = Math.Max(maxW, w); }
            string Share(string c) => $"{100.0 * classWins[c] / Math.Max(1, Matches - draws) / ((double)classSeats[c] / (Matches * players)):F0}";
            double avg = 0; foreach (int r in rounds) avg += r; avg /= rounds.Count;
            Console.WriteLine($"| {name} | {players} | {avg:F1} | {rounds[(int)(rounds.Count * 0.9)]} | {Pct(decisive)} | {Pct(overtime)} | {Pct(clock)} | {Pct(draws)} " +
                              $"| {Pct(maxW - minW)} | {Share("vanguard")} / {Share("delver")} | {(firstCount == 0 ? "-" : $"{100.0 * firstWins / firstCount:F0}%")} " +
                              $"| {lead / (double)Matches:F2} | {captured / (double)Matches:F2} | {pursuerKos / (double)Matches:F2} | {kosByPursuers / (double)Matches:F2} |");
        }

        /// <summary>Bot difficulty must be ordered: Hard beats Normal beats Easy when they share a table.</summary>
        [Test]
        public void BotDifficultyOrdering()
        {
            BotDifficulty[] levels = { BotDifficulty.Easy, BotDifficulty.Normal, BotDifficulty.Hard, BotDifficulty.Normal };
            var winsByLevel = new Dictionary<BotDifficulty, int> { [BotDifficulty.Easy] = 0, [BotDifficulty.Normal] = 0, [BotDifficulty.Hard] = 0 };
            const int n = 300;
            for (int i = 0; i < n; i++)
            {
                var seats = new BotDifficulty[4];
                for (int p = 0; p < 4; p++) seats[p] = levels[(p + i) % 4]; // rotate levels across seats
                RulesetConfig rules = RulesetConfig.RelicRace();
                rules.TimeLimit = TimeLimitRule.Pursuers;
                MatchController m = SimulationKit.BuildBotMatch(rules, 4, (ulong)(9000 + i), i, seats);
                var mm = new MatchMetrics(m);
                SimulationKit.RunToEnd(m);
                if (mm.Winner >= 0) winsByLevel[seats[mm.Winner]]++;
            }
            // Normal fills two seats: report per-seat win rate (fair share = 25%).
            Console.WriteLine($"Win rate per seat — Easy {100.0 * winsByLevel[BotDifficulty.Easy] / n:F0}%, " +
                              $"Normal {100.0 * winsByLevel[BotDifficulty.Normal] / (2.0 * n):F0}%, Hard {100.0 * winsByLevel[BotDifficulty.Hard] / n:F0}%");
            Assert.Less(winsByLevel[BotDifficulty.Easy], winsByLevel[BotDifficulty.Hard]);
        }

        private static string Pct(int x) => $"{100.0 * x / Matches:F0}%";
    }
}
