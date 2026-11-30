# Dread Waves, Reclaimers & Balance Round 4

Follow-up to [doc 09](09_Overtime_Pursuers_and_Bots.md). This round:
- implemented the Dread escalation that earlier docs only described;
- added the overtime telegraph and the *Reclaimers* naming pass;
- re-ran every evaluation;
- re-tuned the Delver;
- found and fixed a confound in the bot-difficulty test.

## 1. What was implemented

| Feature | Rules | Code |
|---|---|---|
| **Dread waves** | Every 4 Dread (before Dread max). The vault **refills and slowly grows**: the live monster population is topped up toward *starting monsters + 2 × wave number*, spending *1 + wave number* tier points (Grunt 1, Brute 3). Spawns land 6–12 path tiles from the nearest hunter: out of reach, but close enough to matter. | `MatchController.SpawnDreadWave` |
| **Elite promotion** | Each wave promotes one random regular monster: +50% max HP (fully healed), +1 ATK, +1 Move | same |
| **Monster cap** | At most 20 live monsters, pursuers included (Switch CPU and draw-call budget) | `RulesetConfig.MaxMonsters` |
| **Overtime telegraph** | One round before Dread max: `PursuersIncoming` event with the predicted target, so players get one full round of warning | `EndWorldPhase` |
| **Presentation hooks** | Banners for waves, the Reclaimer warning, Reclaimer arrival and relic reclaims, each holding the presentation queue (1.2–2 s) so they can't be missed. A siren, camera cut and portal VFX hang off `BoardView.Announce`. | `BoardView` |
| **Naming pass** | Pursuers are now **the Reclaimers**: faceless wardens in chain-wrapped robes swinging hourglass censers. "Time's up — the vault wants its relics back." The internal id stays `pursuer`. | UI strings, docs |
| **Lobby toggle** | Dread waves On/Off | `LobbyController` |
| **Collapse tie-break** | Relics held → loot → **relic-turns held** (who controlled relics longest). Cut collapse draws from up to 16% to 0–4%. | `MatchController.CompareSeats` |

## 2. Waves: first attempt vs final

The first version **accumulated** monsters. Each wave spent *2 + wave + players/2* points, with double weight next to
relics. Result for the default ruleset:
- 13–17 extra monsters per match, peaking at 25–31 live;
- up to 38% draws;
- Delver at 53–77% of fair share, because the fragile class got farmed.

Switching to **refill-and-grow** fixed it.

### Final: default ruleset (Grab & Hold, Reclaimers + sudden death), waves off vs on
200 all-bot matches per row (`OvertimeEvaluation.WavesImpact`):

| Setup | P | Avg rnds | Decisive | Clock end | Draw | Seat spread | V / D win% | Lead chg | Hunter KOs | Wave monsters | Elites | Peak live | Sim ms/match |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| No waves | 3 | 15.9 | 90% | 8% | 2% | **18%** | 103 / 97 | 0.68 | 0.78 | — | — | 6 | 9 |
| **Waves (default)** | 3 | 17.1 | 78% | 18% | 4% | **8%** | 116 / 84 | 0.83 | 2.13 | 6.4 | 3.1 | 14 | 16 |
| No waves | 4 | 16.0 | 95% | 4% | 0% | 4% | 97 / 103 | 0.87 | 1.06 | — | — | 7 | 19 |
| **Waves (default)** | 4 | 17.3 | 83% | 16% | 2% | 8% | 112 / 88 | 1.11 | 2.44 | 7.0 | 3.1 | 15 | 26 |
| No waves | 6 | 16.1 | 98% | 2% | 0% | 12% | 92 / 108 | 1.24 | 1.50 | — | — | 9 | 35 |
| **Waves (default)** | 6 | 16.8 | 97% | 3% | 0% | 8% | 109 / 91 | **1.33** | 2.65 | 7.5 | 3.2 | 17 | 49 |

**Reading it.** Waves trade a little pace and decisiveness, at 3–4 players, for:
- a living vault: 2–3× the hunter knockouts;
- more lead changes;
- better seat fairness at 3 players (18% → 8% spread).

At 6 players they cost almost nothing. Peak live monsters stay at 14–17, under the cap of 20. Simulation cost stays
low: ≤ 50 ms for a whole 6-player match on a desktop CPU. The sim is pure C# and runs between animations, so this
isn't a Switch concern.

**Default: waves On.** Groups who want the tightest race can switch them off in the lobby.

### Time limit × waves (all with waves on, `CollapseVsPursuers`)
| Time limit | P | Avg rnds | Decisive | Clock end | Draw | Hunter KOs by Reclaimers |
|---|---|---|---|---|---|---|
| Vault collapse @20 | 3 / 4 / 6 | 15.5 / 15.6 / 15.3 | 54 / 56 / 62% | 43 / 42 / 36% | 1–3% | — |
| Reclaimers @20 | 3 / 4 / 6 | 18.2 / 18.2 / 17.4 | 56 / 58 / 66% | 39 / 40 / 32% | 2–6% | 0.8–1.0 |
| **Reclaimers + sudden death @20** | 3 / 4 / 6 | 17.3 / 17.2 / 16.3 | **74 / 83 / 94%** | 20 / 14 / 4% | 2–6% | 0.3–0.6 |
| Reclaimers + sudden death @16 | 3 / 4 / 6 | 15.2 / 15.2 / 14.7 | 82 / 85 / 94% | 13 / 12 / 4% | 2–6% | 0.3–0.5 |

Sudden death remains the clear default. With waves on, Reclaimers knock out hunters twice as often as in doc 09
(0.3–0.6 per match), because overtime vaults are busier. At 3 players, Dread 16 is worth offering as a "Quick" preset
(82% decisive, ~15 rounds).

## 3. Delver re-tune

Under monster pressure the Delver (26 HP after the Agility nerf) fell to 69–78% of fair share. Candidates
(`DelverUnderWaves`):

| Delver | 3p V / D | 4p V / D | 6p V / D | 6p decisive |
|---|---|---|---|---|
| AGI 1, HP 26 (old) | 131 / 69 | 130 / 70 | 122 / 78 | 92% |
| **AGI 1, HP 30 (adopted)** | 116 / 84 | 112 / 88 | 109 / 91 | **97%** |
| AGI 2, HP 28 | 112 / 88 | 111 / 89 | 104 / 96 | 96% |

Adopted **HP 30, AGI 1**. It fixes the actual weakness (survivability against monsters) without reverting the evasion
nerf that was made for PvP. The Vanguard still edges the Delver at 3 players (116/84). Re-check once all six classes
exist.

## 4. Bot difficulty: the confound and the fix

**Bug in the test, not the game.** The difficulty test rotated levels as `(seat + match) % 4` and classes as
`(seat + match) % 2`, so every Normal bot was a Delver and every Easy/Hard bot a Vanguard. The "Easy 15 / Normal 26 /
Hard 30" result in doc 09 was measuring class strength. Classes now rotate independently (`(seat + match/4) % 2`).

While fixing it I tried giving Normal bots danger awareness that included regular monsters. **It broke pacing:** relics
sit next to their guardians, so danger-averse carriers never fetched the second relic, and the pre-overtime decisive
rate fell from ~60% to ~12%. Reverted.

**Final levels:**

| Level | Behaviour |
|---|---|
| Easy | Wanders 50% of turns, skips skills 60%, random reactions 60% |
| Normal | Greedy objective play (the bot used in every balance sim) |
| Hard | Normal, plus: avoids rivals and Reclaimers while carrying relics; focuses the Marked holder; moves with non-reaction cards first so it keeps Guards and Counters |

Measured over 400 four-seat matches, with levels and classes rotated independently (fair share 25%):
**Easy 10% · Normal 27% · Hard 34%**. The test now also asserts that Easy never beats Normal.

## 5. Next steps
1. **Humans.** Playtest the sudden-death round, the Reclaimer telegraph and wave banners on a shared TV and on handheld.
2. **Hard bot v2.** A 1-ply look-ahead over move destinations, scoring threat maps. It fits the Switch budget with pooled distance fields.
3. **Remaining four classes in the sim** (Duelist, Ranger, Arcanist, Mender), then re-run all evaluations: class balance is only meaningful with the full roster.
4. **Equipment and familiars in matches.** The systems exist, but no content plugs into the simulation yet (see [doc 11](11_Content_Catalog.md)).
