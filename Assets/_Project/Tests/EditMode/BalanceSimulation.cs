using System;
using System.Collections.Generic;
using NUnit.Framework;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// Quick health check of the default Rivalry preset (Relic Race = Grab & Hold) with the shared SimulationKit.
    /// [Explicit] so it never slows the normal suite. Run:
    ///   dotnet test Tests.DotNet --filter "FullyQualifiedName~BalanceSimulation" --logger "console;verbosity=detailed"
    /// For variant comparisons and class tuning use RivalryEvaluation.
    /// </summary>
    [Explicit]
    public class BalanceSimulation
    {
        [TestCase(2), TestCase(4), TestCase(6)]
        public void RelicRace_Bots(int players)
        {
            const int matches = 100;
            var wins = new int[players];
            var reasons = new Dictionary<string, int>();
            int rounds = 0, draws = 0;
            for (int i = 0; i < matches; i++)
            {
                MatchController m = SimulationKit.BuildBotMatch(RulesetConfig.RelicRace(), players, (ulong)(1000 + i), i);
                var mm = new MatchMetrics(m);
                SimulationKit.RunToEnd(m);
                if (mm.Winner >= 0) wins[mm.Winner]++; else draws++;
                reasons.TryGetValue(mm.Reason, out int n); reasons[mm.Reason] = n + 1;
                rounds += mm.Rounds;
            }
            Console.WriteLine($"--- {players} players, {matches} matches ---");
            Console.WriteLine($"avg rounds {rounds / (float)matches:F1}, draws {draws}");
            for (int p = 0; p < players; p++) Console.WriteLine($"seat {p}: {wins[p]} wins");
            foreach (var kv in reasons) Console.WriteLine($"end: {kv.Key} x{kv.Value}");
        }
    }
}
