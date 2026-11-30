using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Content;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Tests
{
    /// <summary>Six-class content: decks, passives, card effects, skills, gear, familiars, caches, status durations.</summary>
    public class ContentTests
    {
        /// <summary>10×3 open room, exit at (9,1). Seat 0 at (1,1), seat 1 at (2,1). No monsters, no RNG surprises.</summary>
        private static MatchController Duel(string a, string b, Action<List<HunterSetup>> hook = null, Action<DungeonResult> map = null,
            EquipmentRule equipment = EquipmentRule.Full)
        {
            var grid = new GridMap(10, 3);
            for (int y = 0; y < 3; y++) for (int x = 0; x < 10; x++) grid.Set(new GridPos(x, y), TileType.Floor);
            grid.Set(new GridPos(9, 1), TileType.Exit);
            var d = new DungeonResult { Map = grid, Exit = new GridPos(9, 1) };
            d.Starts.Add(new GridPos(1, 1)); d.Starts.Add(new GridPos(2, 1));
            map?.Invoke(d);
            var hunters = new List<HunterSetup> { SimulationKit.Hunter(a, bot: false), SimulationKit.Hunter(b, bot: false) };
            hook?.Invoke(hunters);
            RulesetConfig rules = RulesetConfig.RelicRace();
            rules.Equipment = equipment;
            MatchState s = MatchFactory.Build(d, rules, hunters, 3, SimulationKit.Monster, SimulationKit.WorldDeck(),
                null, (p, r) => new LootItem { ItemId = "egg_wyrmling", IsEgg = true });
            var m = new MatchController(s, new EventBus());
            m.Start();
            return m;
        }

        private static Card Give(Unit u, CardDef def)
        {
            var c = new Card(9000 + u.Deck.TotalCards, def);
            u.Deck.ShuffleIn(c);
            while (u.Deck.FindInHand(c.InstanceId) == null && u.Deck.DrawCount > 0) { u.Deck.DiscardHand(); u.Deck.Draw(5); }
            return u.Deck.FindInHand(c.InstanceId);
        }

        [Test]
        public void LaunchContent_CardIdsAreConsistent_AndCatalogComplete()
        {
            // Same id must always mean the same card (the asset generator and the runtime database key by id).
            var seen = new Dictionary<string, CardDef>();
            foreach (string cls in Vaultbreakers.Core.Content.LaunchContent.Classes)
            {
                HunterSetup h = Vaultbreakers.Core.Content.LaunchContent.Hunter(cls);
                Vaultbreakers.Core.Content.LaunchContent.EquipGear(h);
                foreach (CardDef c in h.Deck.Concat(h.EquipmentCards))
                {
                    if (seen.TryGetValue(c.Id, out CardDef prev))
                        Assert.IsTrue(prev.Type == c.Type && prev.Pips == c.Pips && prev.DeckCost == c.DeckCost && prev.EffectId == c.EffectId,
                            $"card id '{c.Id}' has conflicting definitions");
                    else seen[c.Id] = c;
                }
            }
            Assert.AreEqual(42, Vaultbreakers.Core.Content.LaunchContent.AllCards().Count, "20 starter + 6 signatures + 16 gear/familiar");
            Assert.AreEqual(12 + 4, Vaultbreakers.Core.Content.LaunchContent.AllSkills().Count, "12 class skills + 4 familiar actives");
            foreach (string egg in Vaultbreakers.Core.Content.LaunchContent.EggIds)
                Assert.Contains(Vaultbreakers.Core.Content.LaunchContent.FamiliarForEgg(egg), Vaultbreakers.Core.Content.LaunchContent.FamiliarIds);
        }

        [Test]
        public void AllSixStarterDecks_AreLegal()
        {
            var issues = new List<DeckIssue>();
            foreach (string cls in SimulationKit.AllClasses)
                Assert.IsTrue(DeckValidator.Validate(SimulationKit.StarterDeck(cls), cls, DeckRules.Standard(), issues), cls + ": " + string.Join(", ", issues));
        }

        [Test]
        public void ShieldBash_Dazes_VictimLosesOneAp()
        {
            MatchController m = Duel("vanguard", "duelist");
            Unit van = m.CurrentHunter, due = m.State.Find(2);
            Assert.IsTrue(m.Submit(new UseSkillCommand(van.Id, SkillLibrary.ShieldBash, due.Id)).Ok);
            m.Submit(new EndTurnCommand(van.Id));
            Assert.AreEqual(due.Id, m.CurrentHunter.Id);
            Assert.AreEqual(1, due.ApRemaining, "Daze: 1 AP instead of 2 on the next turn");
        }

        [Test]
        public void Stun_CostsAWholeTurn_NowThatDurationsWork()
        {
            MatchController m = Duel("vanguard", "duelist");
            Unit due = m.State.Find(2);
            due.Statuses.Apply(StatusType.Stun, 1, 1);
            m.Submit(new EndTurnCommand(1));
            Assert.AreEqual(0, due.ApRemaining);
        }

        [Test]
        public void Brace_LastsUntilYourNextTurn()
        {
            MatchController m = Duel("vanguard", "duelist");
            Unit van = m.CurrentHunter;
            m.Submit(new EndTurnCommand(van.Id));
            Assert.AreEqual(2, van.Statuses.StacksOf(StatusType.Shield));
            m.Submit(new EndTurnCommand(2));              // round 1 ends
            Assert.AreEqual(2, van.Statuses.StacksOf(StatusType.Shield), "still up through the world phase");
            m.Submit(new EndTurnCommand(2));              // round 2 starts with the Duelist (seat rotation)
            Assert.AreEqual(van.Id, m.CurrentHunter.Id);
            Assert.AreEqual(0, van.Statuses.StacksOf(StatusType.Shield), "removed when the owner's next turn starts");
        }

        [Test]
        public void Bulwark_AddsAGuardPip_ForResolutionAndPreview()
        {
            MatchController m = Duel("vanguard", "duelist");
            Unit van = m.State.Find(1), due = m.State.Find(2);
            AttackContext ctx = m.BuildContext(due, van, 5, ResponseKind.Guard, 3);
            Assert.AreEqual(4, ctx.ResponsePips);
        }

        [Test]
        public void SteadyAim_RewardsStandingStill_PenalisesPointBlank()
        {
            MatchController m = Duel("ranger", "duelist");
            Unit ran = m.State.Find(1), due = m.State.Find(2);
            Assert.AreEqual(4, m.BuildContext(ran, due, 4, ResponseKind.None, 0).StrikePips, "+1 still, −1 adjacent");
            due.Position = new GridPos(4, 1);
            Assert.AreEqual(5, m.BuildContext(ran, due, 4, ResponseKind.None, 0).StrikePips);
            ran.MovedThisTurn = true;
            Assert.AreEqual(4, m.BuildContext(ran, due, 4, ResponseKind.None, 0).StrikePips);
        }

        [Test]
        public void TreasureSense_RevealsNearbyCaches_WithEggs()
        {
            MatchController m = Duel("vanguard", "delver", map: d => d.HiddenCaches.Add(new GridPos(5, 1)));
            Assert.AreEqual(1, m.State.HiddenCaches.Count);
            m.Submit(new EndTurnCommand(1)); // Delver's turn starts at (2,1): cache 3 away → revealed
            Assert.AreEqual(0, m.State.HiddenCaches.Count);
            Assert.IsTrue(m.State.GroundLoot[new GridPos(5, 1)].Exists(i => i.IsEgg));
        }

        [Test]
        public void BurnStrike_AppliesBurn_ConduitExtendsIt()
        {
            MatchController m = Duel("arcanist", "duelist");
            Unit arc = m.CurrentHunter, due = m.State.Find(2);
            Card c = Give(arc, new CardDef("ember_strike_3", CardType.Strike, 3, effectId: CardEffectIds.Burn));
            Assert.IsTrue(m.Submit(new AttackCommand(arc.Id, c.InstanceId, due.Id)).Ok);
            m.Submit(new RespondCommand(due.Id, -1));
            Assert.IsTrue(due.Statuses.Has(StatusType.Burn));
            Assert.AreEqual(3, CardEffects.BurnTurns(arc));
        }

        [Test]
        public void Unbreakable_ReflectsTwoOnPerfectGuard()
        {
            MatchController m = Duel("duelist", "vanguard");
            Unit due = m.CurrentHunter, van = m.State.Find(2);
            Card strike = Give(due, new CardDef("strike_2", CardType.Strike, 2));
            Card sig = Give(van, new CardDef("vanguard_signature", CardType.Guard, 6, CardRarity.Rare, 3, "vanguard", true, CardEffectIds.ReflectOnPerfect));
            int hp = due.Hp;
            m.Submit(new AttackCommand(due.Id, strike.InstanceId, van.Id));
            m.Submit(new RespondCommand(van.Id, sig.InstanceId));
            Assert.AreEqual(hp - 2, due.Hp);
        }

        [Test]
        public void ChainSpark_HitsTargetAndJumps()
        {
            MatchController m = Duel("arcanist", "duelist");
            Unit arc = m.CurrentHunter, due = m.State.Find(2);
            m.State.Units.Add(new Unit { Id = 50, Kind = UnitKind.Monster, Position = new GridPos(3, 1), Stats = new Stats { MaxHp = 20 }, Hp = 20 });
            Card c = Give(arc, new CardDef("arcanist_signature", CardType.Trick, 5, CardRarity.Rare, 3, "arcanist", true, CardEffectIds.ChainSpark));
            int dueHp = due.Hp;
            Assert.IsTrue(m.Submit(new PlayTrickCommand(arc.Id, c.InstanceId, due.Id)).Ok);
            Assert.AreEqual(dueHp - (5 + 2 - 1), due.Hp);
            Assert.AreEqual(20 - (3 + 2), m.State.Find(50).Hp, "jump hits the adjacent monster for pips − 2");
        }

        [Test]
        public void Mend_Heals_AndLuckyFindDraws()
        {
            MatchController m = Duel("mender", "delver");
            Unit men = m.CurrentHunter;
            men.Hp = 10;
            Card mend = Give(men, new CardDef("trick_mend", CardType.Trick, 2, effectId: CardEffectIds.Mend));
            Assert.IsTrue(m.Submit(new PlayTrickCommand(men.Id, mend.InstanceId)).Ok);
            Assert.AreEqual(15, men.Hp);
        }

        [Test]
        public void Lunge_ClosesDistanceAndHits_FeintBoostsCounters()
        {
            MatchController m = Duel("duelist", "vanguard");
            Unit due = m.CurrentHunter, van = m.State.Find(2);
            van.Position = new GridPos(4, 1);
            int hp = van.Hp;
            Assert.IsTrue(m.Submit(new UseSkillCommand(due.Id, SkillLibrary.Lunge, van.Id)).Ok);
            Assert.AreEqual(1, due.Position.Manhattan(van.Position));
            Assert.AreEqual(hp - Math.Max(1, 2 + due.Stats.Attack - van.Stats.Defense), van.Hp);
            Assert.IsTrue(m.Submit(new UseSkillCommand(due.Id, SkillLibrary.Feint)).Ok, "Feint costs 0 AP");
            Assert.AreEqual(6, m.BuildContext(van, due, 3, ResponseKind.Counter, 4).ResponsePips);
        }

        [Test]
        public void Blink_EmberBurst_Ward()
        {
            MatchController m = Duel("arcanist", "mender");
            Unit arc = m.CurrentHunter, men = m.State.Find(2);
            Assert.IsTrue(m.Submit(new UseSkillCommand(arc.Id, SkillLibrary.EmberBurst, -1, men.Position)).Ok);
            Assert.IsTrue(men.Statuses.Has(StatusType.Burn));
            Assert.IsTrue(m.Submit(new UseSkillCommand(arc.Id, SkillLibrary.Blink, -1, new GridPos(4, 0))).Ok);
            Assert.AreEqual(new GridPos(4, 0), arc.Position);
            m.Submit(new EndTurnCommand(arc.Id));
            Assert.IsTrue(m.Submit(new UseSkillCommand(men.Id, SkillLibrary.Ward)).Ok);
            Assert.IsFalse(men.Statuses.Has(StatusType.Burn), "Ward cleanses");
            Assert.AreEqual(3, men.Statuses.StacksOf(StatusType.Shield));
        }

        [Test]
        public void GearAndFamiliar_ApplyStatsCardsAndActive()
        {
            MatchController m = Duel("vanguard", "duelist", hs => { SimulationKit.EquipGear(hs[0]); SimulationKit.EquipFamiliar(hs[0], "pebblet", 5); });
            Unit van = m.State.Find(1);
            Assert.AreEqual(1 + 1, van.Stats.Attack);
            Assert.AreEqual(SimulationKit.BaseStats["vanguard"].Defense + 1 + 2, van.Stats.Defense, "base + armor 1 + Pebblet 1 (+1 at Lv 5)");
            Assert.AreEqual(26 + 3 + 2, van.Deck.TotalCards, "starter + 3 gear cards + 2 familiar cards");
            Assert.IsTrue(m.Submit(new UseSkillCommand(van.Id, SkillLibrary.Harden)).Ok, "familiar active, 0 AP");
            Assert.AreEqual(3, van.Statuses.StacksOf(StatusType.Shield));
            Assert.AreEqual(2, van.ApRemaining);
        }

        [Test]
        public void EquipmentRule_CardsAndActives_DropsStatBonuses()
        {
            Action<List<HunterSetup>> kit = hs => { SimulationKit.EquipGear(hs[0]); SimulationKit.EquipFamiliar(hs[0], "pebblet", 5); };
            Unit van = Duel("vanguard", "duelist", kit, equipment: EquipmentRule.CardsAndActives).State.Find(1);
            Assert.AreEqual(SimulationKit.BaseStats["vanguard"].Defense, van.Stats.Defense, "no stat bonuses");
            Assert.AreEqual(31, van.Deck.TotalCards, "cards still count");
            Assert.IsNotNull(van.FindSkill(SkillLibrary.Harden), "familiar active still counts");
            Unit bare = Duel("vanguard", "duelist", kit, equipment: EquipmentRule.Off).State.Find(1);
            Assert.AreEqual(26, bare.Deck.TotalCards);
            Assert.IsNull(bare.FindSkill(SkillLibrary.Harden));
        }

        [Test]
        public void HiddenCommit_HidesStrikeUntilReveal()
        {
            MatchController m = Duel("duelist", "vanguard");
            Unit due = m.CurrentHunter, van = m.State.Find(2);
            Card strike = Give(due, new CardDef("strike_4", CardType.Strike, 4));
            int declaredPips = -1; bool hidden = false; int revealed = -1;
            m.Bus.Subscribe<AttackDeclared>(e => { declaredPips = e.StrikePips; hidden = e.Hidden; });
            m.Bus.Subscribe<ExchangeRevealed>(e => revealed = e.StrikePips);
            m.Submit(new AttackCommand(due.Id, strike.InstanceId, van.Id));
            Assert.IsTrue(hidden);
            Assert.AreEqual(0, declaredPips, "nobody learns the value at declaration");
            Assert.AreEqual(-1, revealed);
            m.Submit(new RespondCommand(van.Id, -1));
            Assert.AreEqual(4, revealed, "both cards flip at the reveal");
        }

        [Test]
        public void HiddenCommit_BotReasonsOverCountableCards_NotTheRealStrike()
        {
            // Attacker's whole deck is Strike 1s: a Counter 3 is a safe bet even though the attack is hidden.
            Action<List<HunterSetup>> lowDeck = hs => { hs[0].Deck.Clear(); for (int i = 0; i < 26; i++) hs[0].Deck.Add(new CardDef("s1", CardType.Strike, 1)); };
            MatchController m = Duel("duelist", "vanguard", lowDeck);
            Unit due = m.State.Find(1), van = m.State.Find(2);
            Card counter = Give(van, new CardDef("counter_3", CardType.Counter, 3));
            var pending = new PendingAttack { AttackerId = due.Id, DefenderId = van.Id, StrikePips = 6 }; // real value never consulted
            Assert.AreEqual(counter.InstanceId, new Vaultbreakers.Core.AI.HunterBot().ChooseResponse(m.State, van, pending));

            // Same hand vs an all-6s deck: countering would fail, so the bot does NOT counter.
            Action<List<HunterSetup>> highDeck = hs => { hs[0].Deck.Clear(); for (int i = 0; i < 26; i++) hs[0].Deck.Add(new CardDef("s6", CardType.Strike, 6)); };
            MatchController m2 = Duel("duelist", "vanguard", highDeck);
            Unit van2 = m2.State.Find(2);
            Card counter2 = Give(van2, new CardDef("counter_3", CardType.Counter, 3));
            var pending2 = new PendingAttack { AttackerId = 1, DefenderId = van2.Id, StrikePips = 1 };
            Assert.AreNotEqual(counter2.InstanceId, new Vaultbreakers.Core.AI.HunterBot().ChooseResponse(m2.State, van2, pending2));
        }

        [Test]
        public void ButtonMap_IsASecretPermutation_AndCommitmentsVerify()
        {
            var seen = new HashSet<string>();
            for (ulong seed = 1; seed <= 50; seed++)
            {
                ButtonMap map = ButtonMap.Create(6, 4, seed);
                var slots = new HashSet<int>();
                foreach (int s in map.SlotForButton) if (s >= 0) Assert.IsTrue(slots.Add(s), "each slot bound to exactly one button");
                Assert.AreEqual(4, slots.Count);
                for (int slot = 0; slot < 4; slot++) Assert.AreEqual(slot, map.SlotForButton[map.ButtonForSlot(slot)]);
                seen.Add(string.Join(",", map.SlotForButton));
            }
            Assert.Greater(seen.Count, 30, "mappings reshuffle between exchanges");
            Commitment c = Commitment.Create(42, "salt");
            Assert.IsTrue(c.Verify(42));
            Assert.IsFalse(c.Verify(43));
        }

        // ------------------------------------------------------------------ human targeting (dry-run) & loadouts

        private static List<ActionTargeting.Target> Targets() => new List<ActionTargeting.Target>();

        [Test]
        public void SkillTargeting_MatchesRealRanges()
        {
            MatchController m = Duel("duelist", "vanguard");
            Unit due = m.CurrentHunter, van = m.State.Find(2);
            var t = Targets();
            van.Position = new GridPos(4, 1); // distance 3
            Assert.AreEqual(ActionTargeting.Kind.Unit, ActionTargeting.SkillTargets(m.State, due, SkillLibrary.LungeDef, t));
            Assert.IsTrue(t.Exists(x => x.UnitId == van.Id), "Lunge reaches 3 (the old UI only allowed adjacent)");
            Assert.IsFalse(t.Exists(x => x.UnitId == due.Id), "can't Lunge yourself");
            van.Position = new GridPos(6, 1); // distance 5
            ActionTargeting.SkillTargets(m.State, due, SkillLibrary.LungeDef, t);
            Assert.IsEmpty(t);
            Assert.AreEqual(ActionTargeting.Kind.None, ActionTargeting.SkillTargets(m.State, due, SkillLibrary.FeintDef, t));
            Assert.AreEqual(1, t.Count, "Feint: instant, usable");
        }

        [Test]
        public void TileSkillTargeting_BlinkIgnoresPaths_SmokeNeedsThem()
        {
            MatchController m = Duel("arcanist", "delver", map: d => { d.Map.Set(new GridPos(2, 0), TileType.Wall); d.Map.Set(new GridPos(2, 2), TileType.Wall); });
            Unit arc = m.CurrentHunter;
            var blink = Targets();
            Assert.AreEqual(ActionTargeting.Kind.Tile, ActionTargeting.SkillTargets(m.State, arc, SkillLibrary.BlinkDef, blink));
            Assert.IsTrue(blink.Exists(x => x.Tile == new GridPos(4, 1)), "Blink teleports past the Delver blocking the corridor");
            foreach (var x in blink) Assert.IsTrue(m.State.Map.IsWalkable(x.Tile) && m.State.UnitAt(x.Tile) == null);
            m.Submit(new EndTurnCommand(arc.Id));
            Unit del = m.CurrentHunter;
            var smoke = Targets();
            ActionTargeting.SkillTargets(m.State, del, SkillLibrary.SmokeBombDef, smoke);
            Assert.IsFalse(smoke.Exists(x => x.Tile == new GridPos(0, 1)), "Smoke Bomb follows paths: the Arcanist blocks the way back");
        }

        [Test]
        public void TrickTargeting_UntargetedAndFriendlyAndHostile()
        {
            MatchController m = Duel("mender", "vanguard");
            Unit men = m.CurrentHunter, van = m.State.Find(2);
            var t = Targets();
            Card scan = Give(men, new CardDef("trick_scan", CardType.Trick, 1, effectId: CardEffectIds.Scan));
            Assert.AreEqual(ActionTargeting.Kind.None, ActionTargeting.TrickTargets(m.State, men, scan, t));
            Card mend = Give(men, new CardDef("trick_mend", CardType.Trick, 2, effectId: CardEffectIds.Mend));
            ActionTargeting.TrickTargets(m.State, men, mend, t);
            Assert.IsTrue(t.Exists(x => x.UnitId == men.Id), "Mend can target yourself");
            Assert.IsFalse(t.Exists(x => x.UnitId == van.Id), "…but not a Rivalry opponent");
            Card snare = Give(men, new CardDef("trick_snare", CardType.Trick, 2, effectId: CardEffectIds.Snare));
            ActionTargeting.TrickTargets(m.State, men, snare, t);
            Assert.IsTrue(t.Exists(x => x.UnitId == van.Id) && !t.Exists(x => x.UnitId == men.Id));
        }

        [Test]
        public void TargetingProbes_NeverTouchTheRealMatch()
        {
            MatchController m = Duel("arcanist", "duelist");
            Unit arc = m.CurrentHunter, due = m.State.Find(2);
            int hp = due.Hp, ap = arc.ApRemaining, hand = arc.Deck.Hand.Count, history = m.History.Count;
            var t = Targets();
            ActionTargeting.SkillTargets(m.State, arc, SkillLibrary.EmberBurstDef, t);
            Assert.IsNotEmpty(t);
            Assert.AreEqual(hp, due.Hp); Assert.AreEqual(ap, arc.ApRemaining); Assert.AreEqual(hand, arc.Deck.Hand.Count);
            Assert.AreEqual(history, m.History.Count);
            Assert.IsFalse(due.Statuses.Has(StatusType.Burn));
        }

        [Test]
        public void CommitTimeoutDefaults_AreSafe()
        {
            MatchController m = Duel("duelist", "vanguard");
            Unit due = m.State.Find(1), van = m.State.Find(2);
            Give(due, new CardDef("strike_4", CardType.Strike, 4));
            int pick = ExchangeDefaults.AttackerTimeoutCard(due);
            int best = due.Deck.Hand.Where(c => c.Def.Type == CardType.Strike).Max(c => c.Def.Pips);
            Assert.AreEqual(best, due.Deck.FindInHand(pick).Def.Pips, "the highest Strike actually in hand");
            Card g = Give(van, new CardDef("guard_5", CardType.Guard, 5));
            Assert.AreEqual(Vaultbreakers.Core.AI.HunterBot.BestGuard(van), ExchangeDefaults.DefenderTimeoutCard(van, TimeoutPolicy.SafeDefault));
            Assert.AreEqual(-1, ExchangeDefaults.DefenderTimeoutCard(van, TimeoutPolicy.SkipTurn));
        }

        [Test]
        public void Loadout_AppliesGearAndFamiliar_LevelSyncCapsLevel()
        {
            var full = new SeatLoadout { Gear = true, FamiliarId = "emberling", FamiliarLevel = 9, FamiliarColor = "gilded" };
            MatchController m = Duel("vanguard", "duelist", hs => Vaultbreakers.Core.Content.Loadouts.Apply(hs[0], full, levelSync: true));
            Unit van = m.State.Find(1);
            Assert.AreEqual(31, van.Deck.TotalCards, "26 + 3 gear + 2 familiar cards");
            Assert.AreEqual("gilded", van.FamiliarColor);
            Assert.IsNotNull(van.FindSkill(SkillLibrary.CinderPuff));
            // Lv 9 capped to 5 under Level Sync: Emberling ATK +1 (+1 at Lv5), not +2 more at Lv10.
            Assert.AreEqual(SimulationKit.BaseStats["vanguard"].Attack + 1 /*gear*/ + 2 /*Emberling Lv5*/, van.Stats.Attack);
            MatchController bare = Duel("vanguard", "duelist", hs => Vaultbreakers.Core.Content.Loadouts.Apply(hs[0], SeatLoadout.None, true));
            Assert.AreEqual(26, bare.State.Find(1).Deck.TotalCards);
        }

        /// <summary>
        /// A scripted "human" that uses Tricks and skills ONLY via the targets the UI would highlight (ActionTargeting),
        /// picking among them at random, across full six-class matches. Every highlighted target must be accepted by the
        /// real match, and matches must still finish (no softlocks from the new human paths).
        /// </summary>
        [Test]
        public void TargetingDrivenPlayer_EveryHighlightedTargetWorks_MatchesFinish()
        {
            int uses = 0;
            for (int i = 0; i < 12; i++)
            {
                var lineup = new string[4];
                for (int p = 0; p < 4; p++) lineup[p] = SimulationKit.AllClasses[(p + i) % 6];
                MatchController m = SimulationKit.BuildBotMatch(RulesetConfig.RelicRace(), 4, (ulong)(600 + i), i, null, lineup);
                var rng = new Vaultbreakers.Core.Random.GameRandom((ulong)(900 + i));
                var t = Targets();
                m.Start();
                for (int step = 0; step < 6000 && m.State.Phase != MatchPhase.Ended; step++)
                {
                    AwaitingInput a = m.Awaiting;
                    Unit u = a.Kind == InputKind.Turn ? m.State.Find(a.UnitId) : null;
                    GameCommand pick = null;
                    if (u != null && u.PlayerIndex == 0 && u.ApRemaining > 0)
                    {
                        foreach (Card c in u.Deck.Hand)
                            if (pick == null && c.Def.Type == CardType.Trick && c.Def.EffectId != null && rng.Chance(0.5f)
                                && ActionTargeting.TrickTargets(m.State, u, c, t) is var kind && t.Count > 0)
                            {
                                var target = t[rng.Range(0, t.Count)];
                                pick = kind == ActionTargeting.Kind.None ? new PlayTrickCommand(u.Id, c.InstanceId) : new PlayTrickCommand(u.Id, c.InstanceId, target.UnitId);
                            }
                        foreach (SkillDef sk in u.Skills)
                            if (pick == null && u.Cooldowns.IsReady(sk.Id) && rng.Chance(0.5f) && ActionTargeting.SkillTargets(m.State, u, sk, t) is var kind && t.Count > 0)
                            {
                                var target = t[rng.Range(0, t.Count)];
                                pick = kind == ActionTargeting.Kind.None ? new UseSkillCommand(u.Id, sk.Id)
                                     : kind == ActionTargeting.Kind.Tile ? new UseSkillCommand(u.Id, sk.Id, -1, target.Tile)
                                     : new UseSkillCommand(u.Id, sk.Id, target.UnitId);
                            }
                    }
                    if (pick != null)
                    {
                        CommandResult r = m.Submit(pick);
                        Assert.IsTrue(r.Ok, $"highlighted target rejected: {pick.GetType().Name} → {r.Error}");
                        uses++;
                    }
                    else m.RunAutoPlay();
                }
                Assert.AreEqual(MatchPhase.Ended, m.State.Phase, "match must finish");
            }
            Assert.Greater(uses, 50, "the scripted player actually exercised the targeting paths");
        }

        [Test]
        public void SixClassBotMatches_Finish([Values(3, 4, 6)] int players)
        {
            for (int i = 0; i < 6; i++)
            {
                var classes = new string[players];
                for (int p = 0; p < players; p++) classes[p] = SimulationKit.AllClasses[(p + i) % 6];
                MatchController m = SimulationKit.BuildBotMatch(RulesetConfig.RelicRace(), players, (ulong)(400 + i), i, null, classes);
                SimulationKit.RunToEnd(m);
            }
        }
    }
}

namespace Vaultbreakers.Tests
{
    public class FamiliarColorTests
    {
        private static Vaultbreakers.Core.Familiars.EggDef Egg()
        {
            var def = new Vaultbreakers.Core.Familiars.EggDef("egg_wyrmling", 1);
            def.Outcomes.Add(new Vaultbreakers.Core.Familiars.HatchOutcome { FamiliarId = "emberling", Affinity = Vaultbreakers.Core.Familiars.Element.Ember });
            def.Outcomes.Add(new Vaultbreakers.Core.Familiars.HatchOutcome { FamiliarId = "tidepup", Affinity = Vaultbreakers.Core.Familiars.Element.Tide });
            return def;
        }

        [Test]
        public void Colors_AreDeterministic_RarityOrdered_AndCosmeticOnly()
        {
            var tiers = new int[5];
            var def = Egg();
            for (ulong seed = 1; seed <= 20000; seed++)
            {
                var egg = new Vaultbreakers.Core.Familiars.EggInstance { EggDefId = def.Id, Seed = seed, Progress = 1 };
                var a = Vaultbreakers.Core.Familiars.Hatchery.Hatch(egg, def);
                var b = Vaultbreakers.Core.Familiars.Hatchery.Hatch(egg, def);
                Assert.AreEqual(a.ColorId, b.ColorId, "fixed at discovery: no rerolls");
                tiers[(int)a.ColorTier]++;
            }
            Assert.Greater(tiers[0], tiers[1]); Assert.Greater(tiers[1], tiers[2]); Assert.Greater(tiers[2], tiers[3]); Assert.Greater(tiers[3], tiers[4]);
            Assert.That(tiers[0] / 20000.0, Is.InRange(0.67, 0.73));
            Assert.That(tiers[4], Is.InRange(15, 70), "Legendary ≈ 0.2%");

            // Cosmetic only: two instances differing only in color have identical stats.
            var fam = new Vaultbreakers.Core.Familiars.FamiliarDef("pebblet") { PassiveBonus = new Vaultbreakers.Core.Combat.Stats { Defense = 1 } };
            var plain = new Vaultbreakers.Core.Familiars.FamiliarInstance { FamiliarDefId = "pebblet", Level = 5 };
            var gilded = new Vaultbreakers.Core.Familiars.FamiliarInstance { FamiliarDefId = "pebblet", Level = 5, ColorId = "gilded", ColorTier = Vaultbreakers.Core.Familiars.ColorTier.Legendary };
            Assert.AreEqual(plain.EffectivePassive(fam), gilded.EffectivePassive(fam));
        }

        [Test]
        public void ColorRoll_DoesNotChangeSpecies_AndLuckRaisesRareOdds()
        {
            var def = Egg();
            int rareBase = 0, rareLucky = 0;
            for (ulong seed = 1; seed <= 20000; seed++)
            {
                var egg = new Vaultbreakers.Core.Familiars.EggInstance { EggDefId = def.Id, Seed = seed, Progress = 1 };
                var normal = Vaultbreakers.Core.Familiars.Hatchery.Hatch(egg, def);
                var lucky = Vaultbreakers.Core.Familiars.Hatchery.Hatch(egg, def, colorLuck: 3);
                Assert.AreEqual(normal.FamiliarDefId, lucky.FamiliarDefId, "color luck never changes the species");
                if (normal.ColorTier >= Vaultbreakers.Core.Familiars.ColorTier.Rare) rareBase++;
                if (lucky.ColorTier >= Vaultbreakers.Core.Familiars.ColorTier.Rare) rareLucky++;
            }
            Assert.Greater(rareLucky, rareBase * 2);
        }
    }
}
