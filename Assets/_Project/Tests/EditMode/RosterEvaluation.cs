using System;
using System.Collections.Generic;
using NUnit.Framework;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.Random;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// Full six-class roster on the default ruleset (Grab & Hold, Reclaimers + sudden death, Dread waves).
    /// Run: dotnet test Tests.DotNet --filter "FullyQualifiedName~RosterEvaluation" --logger "console;verbosity=detailed"
    /// Results: docs/12_Full_Roster_Balance.md
    /// </summary>
    [Explicit]
    public class RosterEvaluation
    {
        public const int Matches = 300;

        /// <summary>Seeded random class line-up (no duplicates) so every class meets every other class equally often.</summary>
        public static string[] Lineup(int players, int matchIndex)
        {
            var pool = new List<string>(SimulationKit.AllClasses);
            new GameRandom((ulong)(777 + matchIndex)).Shuffle(pool);
            return pool.GetRange(0, players).ToArray();
        }

        public sealed class Result
        {
            public readonly Dictionary<string, int> Wins = new Dictionary<string, int>();
            public readonly Dictionary<string, int> Seats = new Dictionary<string, int>();
            public int Decisive, Draws, Eggs, CachesRevealed;
            public double Rounds;
            public string Share(string key) => !Seats.ContainsKey(key) || Seats[key] == 0 ? "-" :
                $"{100.0 * Wins.GetValueOrDefault(key) / Math.Max(1, Matches - Draws) / ((double)Seats[key] / TotalSeats):F0}";
            public int TotalSeats;
        }

        /// <param name="tagOf">Groups seats (by class, familiar, "geared"...).</param>
        public static Result Run(int players, Func<int, string[]> lineup, Func<HunterSetup, int, int, string> tagOf = null,
            Action<List<HunterSetup>, int> setup = null, ulong seedBase = 20000, Func<RulesetConfig> rules = null)
        {
            var r = new Result();
            SimulationKit.SetupHook = setup;
            var tags = new string[players];
            try
            {
                for (int i = 0; i < Matches; i++)
                {
                    int match = i;
                    SimulationKit.SetupHook = (hs, idx) =>
                    {
                        setup?.Invoke(hs, idx);
                        for (int p = 0; p < hs.Count; p++) tags[p] = tagOf != null ? tagOf(hs[p], p, match) : hs[p].DefinitionId;
                    };
                    MatchController m = SimulationKit.BuildBotMatch(rules != null ? rules() : RulesetConfig.RelicRace(), players, seedBase + (ulong)i, i, null, lineup(i));
                    var mm = new MatchMetrics(m);
                    m.Bus.Subscribe<CacheRevealed>(e => { r.CachesRevealed++; if (e.ContainsEgg) r.Eggs++; });
                    SimulationKit.RunToEnd(m);
                    r.Rounds += mm.Rounds;
                    for (int p = 0; p < players; p++) { r.Seats[tags[p]] = r.Seats.GetValueOrDefault(tags[p]) + 1; r.TotalSeats++; }
                    if (mm.Winner >= 0) r.Wins[tags[mm.Winner]] = r.Wins.GetValueOrDefault(tags[mm.Winner]) + 1; else r.Draws++;
                    if (mm.Reason == "relic target reached") r.Decisive++;
                }
            }
            finally { SimulationKit.SetupHook = null; }
            r.Rounds /= Matches;
            return r;
        }

        public static void PrintClassRow(string label, int players, Result r)
        {
            var cells = new List<string>();
            foreach (string c in SimulationKit.AllClasses) cells.Add(r.Share(c));
            Console.WriteLine($"| {label} | {players} | {r.Rounds:F1} | {100.0 * r.Decisive / Matches:F0}% | {100.0 * r.Draws / Matches:F0}% | {string.Join(" | ", cells)} | {r.Eggs / (double)Matches:F2} |");
        }

        public static void PrintClassHeader()
        {
            Console.WriteLine("| Setup | P | Avg rnds | Decisive | Draw | Vanguard | Duelist | Ranger | Arcanist | Delver | Mender | Eggs found/match |");
            Console.WriteLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
        }

        /// <summary>
        /// Difficulty ordering on the full roster. Each block of 4 matches uses ONE class line-up while the four levels
        /// [Easy, Normal, Hard, Normal] rotate through the seats, so class strength cancels out of the comparison.
        /// </summary>
        [Test]
        public void DifficultyOrderingFullRoster()
        {
            BotDifficulty[] levels = { BotDifficulty.Easy, BotDifficulty.Normal, BotDifficulty.Hard, BotDifficulty.Normal };
            var wins = new Dictionary<BotDifficulty, int> { [BotDifficulty.Easy] = 0, [BotDifficulty.Normal] = 0, [BotDifficulty.Hard] = 0 };
            const int n = 600;
            var hardKos = new double[3];
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < n; i++)
            {
                var seats = new BotDifficulty[4];
                for (int p = 0; p < 4; p++) seats[p] = levels[(p + i) % 4];
                MatchController m = SimulationKit.BuildBotMatch(RulesetConfig.RelicRace(), 4, (ulong)(30000 + i), i, seats, Lineup(4, i / 4));
                var mm = new MatchMetrics(m);
                SimulationKit.RunToEnd(m);
                if (mm.Winner >= 0) wins[seats[mm.Winner]]++;
            }
            Console.WriteLine($"Full roster, per-seat win rate (25% = fair): Easy {100.0 * wins[BotDifficulty.Easy] / n:F0}% · " +
                              $"Normal {100.0 * wins[BotDifficulty.Normal] / (2.0 * n):F0}% · Hard {100.0 * wins[BotDifficulty.Hard] / n:F0}%  " +
                              $"({sw.ElapsedMilliseconds / (double)n:F0} ms/match)");

            // One Hard bot against three Normal bots (seat rotated).
            int hardWins = 0;
            for (int i = 0; i < n; i++)
            {
                var seats = new BotDifficulty[4];
                for (int p = 0; p < 4; p++) seats[p] = p == i % 4 ? BotDifficulty.Hard : BotDifficulty.Normal;
                MatchController m = SimulationKit.BuildBotMatch(RulesetConfig.RelicRace(), 4, (ulong)(40000 + i), i, seats, Lineup(4, i / 4));
                var mm = new MatchMetrics(m);
                SimulationKit.RunToEnd(m);
                if (mm.Winner == i % 4) hardWins++;
            }
            Console.WriteLine($"1 Hard vs 3 Normal: Hard wins {100.0 * hardWins / n:F0}% (25% = no edge)");
            Assert.Greater(wins[BotDifficulty.Hard], wins[BotDifficulty.Normal] / 2.0, "Hard must beat Normal per seat");
        }

        [Test]
        public void ClassBalance()
        {
            PrintClassHeader();
            foreach (int players in new[] { 3, 4, 6 })
                PrintClassRow("Starter kits", players, Run(players, i => Lineup(players, i)));
        }

        [Test]
        public void GearAndFamiliars()
        {
            PrintClassHeader();
            // Everyone kitted (Level Sync: Rare iLvl 10 gear + a Lv-5 familiar, familiars rotated).
            Action<List<HunterSetup>, int> allKitted = (hs, idx) =>
            {
                for (int p = 0; p < hs.Count; p++)
                {
                    SimulationKit.EquipGear(hs[p]);
                    SimulationKit.EquipFamiliar(hs[p], SimulationKit.FamiliarIds[(p + idx) % 4]);
                }
            };
            Func<RulesetConfig> full = () => { var r = RulesetConfig.RelicRace(); r.Equipment = EquipmentRule.Full; return r; };
            foreach (int players in new[] { 3, 4, 6 })
                PrintClassRow("Everyone kitted (Full)", players, Run(players, i => Lineup(players, i), null, allKitted, rules: full));
            foreach (int players in new[] { 3, 4, 6 })
                PrintClassRow("Everyone kitted (Cards & actives, Rivalry default)", players, Run(players, i => Lineup(players, i), null, allKitted));

            // Familiar balance: 4 seats, each a different familiar (Full rules so passives count).
            Result fam = Run(4, i => Lineup(4, i), (h, p, i) => SimulationKit.FamiliarIds[(p + i) % 4], allKitted, rules: full);
            Console.WriteLine($"Familiar win share (4p, 100 = fair): Emberling {fam.Share("emberling")} · Pebblet {fam.Share("pebblet")} · Glimmer {fam.Share("glimmer")} · Brood {fam.Share("brood")}");

            // Power gap: ONE kitted seat (rotating) vs bare starters.
            Action<List<HunterSetup>, int> oneKitted = (hs, idx) =>
            {
                int p = idx % hs.Count;
                SimulationKit.EquipGear(hs[p]);
                SimulationKit.EquipFamiliar(hs[p], SimulationKit.FamiliarIds[idx % 4]);
            };
            foreach (EquipmentRule eq in new[] { EquipmentRule.Full, EquipmentRule.CardsAndActives, EquipmentRule.Off })
                foreach (int players in new[] { 3, 4, 6 })
                {
                    Result gap = Run(players, i => Lineup(players, i), (h, p, i) => p == i % players ? "kitted" : "bare", oneKitted,
                        rules: () => { var r = RulesetConfig.RelicRace(); r.Equipment = eq; return r; });
                    Console.WriteLine($"Power gap [{eq}] {players}p: kitted seat {gap.Share("kitted")} vs bare {gap.Share("bare")} (100 = fair share)");
                }
        }
    }
}
