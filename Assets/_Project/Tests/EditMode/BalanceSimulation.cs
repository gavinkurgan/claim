using System;
using System.Collections.Generic;
using NUnit.Framework;
using Vaultbreakers.Core.AI;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.ProcGen;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// Headless Monte-Carlo balance harness: plays N all-bot matches and prints aggregate stats.
    /// [Explicit] so it never slows the normal suite. Run:
    ///   dotnet test Tests.DotNet --filter "FullyQualifiedName~BalanceSimulation" --logger "console;verbosity=detailed"
    /// Use it after every balance change: seat win-rate spread, match length and end reasons should stay in band.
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
            int rounds = 0, kos = 0, draws = 0;
            for (int i = 0; i < matches; i++)
            {
                ulong seed = (ulong)(1000 + i);
                DungeonResult d = new DungeonGenerator().Generate(seed, DungeonSettings.ForPlayers(players));
                var hunters = new List<HunterSetup>();
                for (int p = 0; p < players; p++)
                {
                    var h = new HunterSetup { DefinitionId = "vanguard", IsBot = true, Stats = new Stats { MaxHp = 30, Attack = 1, Defense = 1, Agility = 1, ActionPoints = 2, Carry = 3 } };
                    h.Deck.AddRange(TestData.StarterDeck("vanguard"));
                    hunters.Add(h);
                }
                var world = new List<CardDef>();
                for (int pip = 1; pip <= 6; pip++) for (int c = 0; c < 2; c++) world.Add(new CardDef("w" + pip, CardType.Strike, pip));
                MatchState s = MatchFactory.Build(d, RulesetConfig.RelicRace(), hunters, seed,
                    t => new MonsterSetup { DefinitionId = "m" + (int)t, Stats = new Stats { MaxHp = 6 * (int)t, Attack = (int)t / 2 } }, world);
                var m = new MatchController(s, new EventBus()) { AutoPlayer = new HunterBot(), MonsterBrain = new MonsterBrain() };
                int winner = -1; string reason = "";
                m.Bus.Subscribe<MatchEnded>(e => { winner = e.WinningPlayer; reason = e.Reason; });
                m.Bus.Subscribe<UnitKnockedOut>(e => { if (s.Find(e.UnitId).IsHunter) kos++; });
                m.Start();
                int safety = 0;
                while (s.Phase != MatchPhase.Ended && safety++ < 5000) m.RunAutoPlay();
                if (winner >= 0) wins[winner]++; else draws++;
                reasons.TryGetValue(reason, out int n); reasons[reason] = n + 1;
                rounds += s.Round;
            }
            Console.WriteLine($"--- {players} players, {matches} matches ---");
            Console.WriteLine($"avg rounds {rounds / (float)matches:F1}, hunter KOs/match {kos / (float)matches:F2}");
            for (int p = 0; p < players; p++) Console.WriteLine($"seat {p}: {wins[p]} wins");
            Console.WriteLine($"draws: {draws}");
            foreach (var kv in reasons) Console.WriteLine($"end: {kv.Key} x{kv.Value}");
        }
    }
}
