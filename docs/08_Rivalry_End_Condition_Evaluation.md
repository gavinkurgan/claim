# Rivalry End-Condition Evaluation

**Question:** should Rivalry end when a hunter is *first to grab* the relics, or only when they *grab them and escape*?

**Decision: neither as originally specced. Ship "Grab & Hold" as the default Relic Race.**
Hold 2 of the 3 relics; you're **Marked** (visible, +1 damage taken), and if you still hold both when your next turn
starts, *after every rival has had a turn*, you win. Grab & Escape stays available as a lobby preset, and Heist (below)
is kept as an experimental preset.

---

## 1. Variants tested

| Variant | Win condition | Rules id |
|---|---|---|
| **Grab** | Instantly, the moment you hold 2 relics | `RelicGrab` |
| **Grab & Escape** | First to *bank* 2 relics at the exit (cumulative: bank one, go back for another) | `RelicEscape` (`RulesetConfig.GrabAndEscape()`) |
| **Heist** | Hold 2 relics, then reach the exit with both (no banking one at a time); Marked while holding 2 | `RelicHeist` |
| **Grab & Hold** ✅ | Hold 2 relics at the start of your turn after every rival has had a turn since you got them; Marked while holding | `RelicHold` (`RulesetConfig.RelicRace()`) |

*Update: the default time limit is now overtime Pursuers with sudden death, which cut clock endings from ~36% to ~3%. See
[doc 09](09_Overtime_Pursuers_and_Bots.md). The tables below were measured with plain collapse.*

Shared for all: 3 relics per map, Dread clock 20 rounds (collapse → most relics held / most loot wins), PvP on,
stealing on, KO spills loot and costs your next turn.

## 2. Method

- `Assets/_Project/Tests/EditMode/RivalryEvaluation.cs` (`[Explicit]`): **200 all-bot matches per variant per player
  count** (2/4/6) = 2,400 matches, seeds 5000–5199, ~25 s total.
- Classes alternate Vanguard / Delver and rotate with the match index (no seat/class confound). Real launch numbers
  (`SimulationKit`): class stats, 26-card class decks, two skills each, chest loot, world deck, monster tiers.
- The bot plays each variant on purpose:
  - **Grab & Escape:** goes home once the target is reachable, but grabs a nearby second relic first if it's closer than the exit.
  - **Heist:** heads home only when holding 2.
  - **Grab & Hold:** a holder runs from rivals and braces.
  - **All variants:** chases relic carriers.

  The bot uses Shield Bash, Rally, Pickpocket and Smoke Bomb.

```
dotnet test Tests.DotNet --filter "FullyQualifiedName~RivalryEvaluation" --logger "console;verbosity=detailed"
```

### Metrics
| Metric | Why it matters | Target |
|---|---|---|
| Avg / P90 rounds | Session length (≈ 1.5–3 min per round with 4 humans) | 12–16 |
| **Decisive** | Ended by the win condition, not the Dread clock | ≥ 60% |
| Collapse / Draw | Clock decided it / nobody won | low |
| Seat spread | max − min seat win share (fairness) | ≤ 10% |
| Class win% | Wins ÷ fair share by seats occupied (100 = fair) | 85–115 |
| **1st relic → win** | Snowball indicator; lower = more comebacks (even odds: 50 / 25 / 17% for 2 / 4 / 6 players) | close to even odds |
| Lead changes | Unique relic leader changes per match | higher = more drama |
| PvP atk, carrier KOs, relic steals | Interaction | higher (within reason) |

## 3. Results (final rules)

| Variant | P | Avg rnds | Decisive | Collapse | Draw | Seat spread | Vanguard / Delver | 1st relic → win | Lead chg | PvP atk | Carrier KOs | Relic steals |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Grab | 2 | **13.9** | **64%** | 34% | 2% | 2% | 108 / 92 | 70% | 0.48 | 1.5 | 0.27 | 0.26 |
| Grab & Escape | 2 | 17.9 | 34% | 66% | 1% | 4% | 106 / 94 | 66% | 0.44 | 1.6 | 0.36 | 0.27 |
| Heist | 2 | 17.0 | 42% | 54% | 4% | 2% | 119 / 81 | **60%** | **0.71** | 1.9 | **0.49** | **0.41** |
| **Grab & Hold** | 2 | 15.2 | 62% | 36% | 2% | 6% | 110 / 90 | 67% | 0.56 | 1.6 | 0.32 | 0.29 |
| Grab | 4 | **14.0** | **66%** | 32% | 2% | 10% | 80 / 120 | 43% | 0.82 | 4.8 | 0.56 | 0.66 |
| Grab & Escape | 4 | 17.9 | 28% | 70% | 2% | 7% | 91 / 109 | 50% | 0.70 | 4.9 | 0.62 | 0.71 |
| Heist | 4 | 17.9 | 34% | 61% | 6% | 8% | 109 / 91 | **37%** | **1.26** | 6.5 | **1.08** | **0.93** |
| **Grab & Hold** | 4 | 15.6 | 60% | 37% | 3% | 10% | 84 / 116 | 41% | 0.91 | 5.5 | 0.69 | 0.76 |
| Grab | 6 | **13.7** | **68%** | 28% | 4% | 10% | 81 / 119 | 29% | 1.07 | 7.3 | 0.80 | 1.25 |
| Grab & Escape | 6 | 18.0 | 23% | 75% | 2% | 3% | 70 / 130 | 37% | 0.83 | 8.7 | 0.83 | 1.51 |
| Heist | 6 | 18.6 | 20% | 76% | 4% | 6% | 97 / 103 | **23%** | **1.76** | 10.4 | **1.48** | **1.81** |
| **Grab & Hold** | 6 | 15.4 | 60% | 35% | 4% | 8% | 92 / 108 | 26% | 1.23 | 8.3 | 0.97 | 1.36 |

## 4. Analysis

**Grab & Escape (the original Relic Race) is the weakest option.**
- Two thirds to three quarters of matches end on the Dread clock (66–75%): the clock decides the game, not the players.
- Matches run ~18 rounds: about 4 more than Grab, roughly 10+ minutes longer with 4 humans.
- Banking relics one at a time locks in progress, so the end-game has fewer lead changes than any other variant.
- Its intended strength is the dangerous walk home. Heist delivers that tension much better, because nothing is safe
  until you're out.

**Grab is fast and decisive, but anticlimactic.**
- Best pace and decisiveness.
- But the winning moment can be a pickup nobody could answer ("I grabbed it, I win").
- In 2-player games the first relic wins 70%: a snowball.

**Heist has the best interaction and balance, but the worst pace at 4–6 players.**
- Most lead changes, most carrier KOs and steals, best comeback rate, best class balance.
- But with 4–6 hunters the Marked carrier gets swarmed on the walk out, and 61–76% of matches end on the clock.

**Grab & Hold is the best overall package.**
- **Keeps Grab's pace and decisiveness:** 15–15.6 rounds and about 60% decisive (vs 64–68%).
- **More interaction than Grab at 4–6 players:** lead changes 0.91 vs 0.82 and 1.23 vs 1.07; carrier KOs +23% and +21%.
- **Best class balance of the fast variants:** 84/116 and 92/108, vs 80/120 and 81/119 for Grab.
- **A dramatic final round on the couch:** the holder is Marked and everyone gangs up. Every rival gets a turn to answer,
  so the win always feels earned.
- **The sims understate it:** bots don't coordinate a pile-on against the Marked holder, but human tables will. We
  expect it to move further toward Heist-level interaction in playtests.

## 5. Bugs and design flaws the evaluation exposed (all fixed)

| Finding | Effect | Fix |
|---|---|---|
| Relic guardians spawned in 1-tile doorways | Sealed relic rooms; whole matches froze | Guardians only on tiles with ≥ 3 walkable neighbours (`DungeonGenerator.FirstFreeNeighbour`) + regression test across 40 seeds |
| Full bags of chest trinkets blocked relic pickup | Hunters stood *on* relics unable to take them | Relics are taken first from a pile and swap out your cheapest non-relic item (`HandleInteract`) |
| Seat rotation let the last seat of round N act first in round N+1 | Under Hold, some holders won with **zero** rival responses | Hold requires every rival to have started a turn since the hold began (`HoldWitnessMask`) |
| Bots brawled guardians and each other over trinkets | Inflated collapse rates (sim artefact) | Bot priority: hit relic carriers → progress to goal → fight only when blocked |
| Relic carriers refused to fight a monster blocking a corridor | Carriers stuck until collapse (sim artefact) | Blocked carriers fight blockers |

## 6. Class balance follow-up (Delver)

Delver over-performed at 4–6 players in every fast variant. Candidates tested on Grab & Hold:

| Change | 2p V / D | 4p V / D | 6p V / D | Side effects |
|---|---|---|---|---|
| Baseline (Delver AGI 2) | 112 / 88 | 75 / 125 | 70 / 130 | — |
| Pickpocket can't steal relics | 143 / 57 | 117 / 83 | 117 / 83 | Overcorrects; lead changes halve; snowball worse ✗ |
| **Delver AGI 2 → 1** ✅ | 111 / 89 | 84 / 116 | 85 / 115 | None measurable |
| AGI 1 + Pickpocket CD 5 | 116 / 84 | 89 / 111 | 89 / 111 | Better at 4–6p, worse at 2p ✗ (revisit with more classes) |

Adopted: **Delver Agility 1** (GDD updated). Relic theft stays: it's a core interaction source.
The remaining Delver edge at 4–6 players (~+15%) scales with the number of steal targets. Re-check once all 6 classes
are in the sim, before tuning further.

## 7. Caveats & next steps

1. **Bots, not people.** These numbers rank rules; they don't measure fun. Validate Grab & Hold vs Heist in paper and
   digital playtests (metric to watch: does the Marked round produce a pile-on in ≥ 50% of holds?).
2. **Collapse is still ~35%** for the fast variants. Collapse endings have a winner, so they aren't broken, but levers
   to try are: relics = ⌈players/2⌉ + 1 at 5–6 players; Dread 18; relics revealed on the minimap after round 8.
3. **2-player snowball** (first relic wins 62–70% in all fast variants). Try: at 2 players, any relic carrier is Marked,
   or use Heist as the 2-player default (42% decisive but most interactive). Needs playtests.
4. **Heist pacing fix to try:** an extra exit per map quadrant at 4+ players (shorter, more varied escape routes).
5. Re-run this evaluation whenever classes, relic counts, map sizes or the Dread clock change.
