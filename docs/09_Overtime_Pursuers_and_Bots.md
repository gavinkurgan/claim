# Overtime Pursuers & Bot Players

> **Updates in [doc 10](10_Dread_Waves_and_Balance_Round.md):**
> - Pursuers are now named **the Reclaimers**.
> - Dread waves are implemented.
> - **The bot-difficulty numbers in §4 below were confounded with class** (every Normal bot was a Delver). The corrected
>   result is Easy 10% · Normal 27% · Hard 34%.

## 1. What happened at the time limit before this change

**Only the vault collapse.** At Dread max the match ended and was scored (relics held, then loot). The "wave every 4
Dread" escalation described in earlier docs was only an event flag; no monsters spawned. There was no overtime chaser.

## 2. New option: overtime Pursuers

This is the genre's classic "time's up, now something terrible hunts you" beat, rebuilt as an original mechanic.
Lobby → **Time limit**:

| Option | At Dread max | Then |
|---|---|---|
| Vault collapse | Match ends, ranked by relics held → loot | — |
| Pursuers | Pursuers drop in and hunt | Reinforcements every 3 rounds (max 3); vault collapses after 6 overtime rounds (hard cap, so every match ends) |
| **Pursuers + sudden death** ✅ default | As above, **and the relic target drops to 1**: anyone holding a relic is Marked, and still holding it once every rival has had a turn wins | Same hard cap |

**Pursuer rules** (`MatchController.DefaultPursuer`, overridable by an `EnemyDefinition` with id `pursuer`):
- **Count:** 1 + players/3 at once: 2 at 3–5 players, 3 at 6.
- **Spawn:** 5–9 path tiles from the relic leader. They can strike next world phase, and the leader gets one turn to react.
- **Stats:** HP 30, ATK 4, DEF 1, Guard 2, Move 6, **two attacks per world phase**. It's killable with teamwork, but nobody wants to try.
- **Brain** (`MonsterBrain.PursuerBrainId`): unlimited aggro range, strongly prefers whoever holds the most relics.
- **Capture:** a hunter knocked out by a Pursuer loses their relics to the vault. Each relic is **re-hidden at a random
  spot among the 5 farthest from every hunter**. The leader is punished, but relics never leave the game. An earlier
  version kept them on the Pursuer, which caused stalemates and 12% draws at 3 players.
- **Bots** treat Pursuers as threats (each counts as 3 tiles closer because of Move 6), flee them while holding relics,
  and chase relic carriers.

## 3. Simulation results

200 all-bot Grab & Hold matches per row, 3–6 players (`OvertimeEvaluation.CollapseVsPursuers`):

| Time limit | P | Avg rnds | P90 | Decisive | …in overtime | Clock end | Draw | Seat spread | 1st relic → win | Lead chg | Hunter KOs by pursuers |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Collapse @20 | 3 | 15.2 | 20 | 57% | — | 40% | 3% | 2% | 51% | 0.71 | — |
| Pursuers @20 | 3 | 17.7 | 26 | 62% | 4% | 24% | **14%** | 4% | 49% | 0.88 | **0.86** |
| **Pursuers @20 + sudden death** | 3 | 16.3 | 23 | **94%** | 36% | **3%** | 4% | 12% | 54% | 0.75 | 0.26 |
| Pursuers @16 + sudden death | 3 | 14.6 | 22 | 89% | 40% | 7% | 4% | 6% | 52% | 0.64 | 0.34 |
| Collapse @20 | 4 | 15.1 | 20 | 62% | — | 36% | 2% | 4% | 48% | 0.83 | — |
| Pursuers @20 | 4 | 17.1 | 26 | 68% | 6% | 26% | 6% | 4% | 45% | 1.04 | **0.71** |
| **Pursuers @20 + sudden death** | 4 | 16.0 | 23 | **94%** | 32% | **3%** | 3% | 6% | 48% | 0.90 | 0.21 |
| Pursuers @16 + sudden death | 4 | 14.5 | 19 | 94% | 41% | 4% | 2% | 6% | 46% | 0.78 | 0.23 |
| Collapse @20 | 6 | 15.6 | 20 | 60% | — | 36% | 4% | 6% | 32% | 1.12 | — |
| Pursuers @20 | 6 | 18.0 | 26 | 64% | 4% | 32% | 4% | 6% | 29% | **1.50** | **1.14** |
| **Pursuers @20 + sudden death** | 6 | 16.5 | 22 | **96%** | 37% | **3%** | 0% | 9% | 32% | 1.21 | 0.26 |
| Pursuers @16 + sudden death | 6 | 14.8 | 18 | 98% | 46% | 2% | 0% | 15% | 38% | 1.04 | 0.22 |

**Reading it:**
- **Pursuers + sudden death (new default):** almost every match is won by play (94–96%) instead of the clock (36–40%
  under Collapse). It costs about one extra round on average.
- **Pursuers without sudden death:** the most monster mayhem (about one hunter knocked out by pursuers per match, the
  most lead changes at 6 players). But with relics split 1-1-1 the game still often runs out the cap, and at 3 players
  draws jump to 14%. Kept as a "chaos" option.
- **Dread 16 + sudden death:** fastest (~14.6 rounds), but seat fairness slips at 6 players (15% spread). Fine as a
  "quick match" setting, not as the default.
- **Pursuers rarely land knockouts under sudden death** (~0.25 per match), because holds resolve within about a round.
  Their real job there is *threat*: they force holders to run, brace and spend reactions. Expect more drama with humans,
  who will also chase holders deliberately.

## 4. Bots in multiplayer

- **Lobby:** any empty seat → **Add Bot**; a bot seat → cycle **Easy / Normal / Hard** or **Remove**.
  **Fill with bots** tops the table up to the preset minimum or the preferred size (default 4). Humans join by pressing
  any button and are never replaced by bots. (`LobbyController`, `LocalPlayerRegistry.AddBot/CycleBotDifficulty/RemoveSeat/FillWithBots`.)
- **Seat rules** (`LobbyRules`, tested): Rivalry needs **3+ hunters, and bots count**, so one human plus two bots is a
  valid table. Co-op modes start at 1. At least one human is required.
- **Per-seat brains** (`SeatAutoPlayer`): each bot seat plays at its own difficulty. Human seats get a Normal bot that
  only acts for AutoPlay timeouts and autopilot.
- **Difficulty levels** (`BotDifficulty`):
  - **Easy:** wanders 30% of turns, skips skills half the time, picks random reactions 40% of the time.
  - **Normal:** greedy objective play.
  - **Hard:** Normal, plus it avoids ending moves near threats while carrying relics, and gangs up on the Marked holder.
- **Verified ordering** (300 four-seat matches, levels rotated across seats; fair share = 25%):
  **Easy 15% · Normal 26% · Hard 30%** per seat.

## 5. Bug found along the way

A monster that paused for a **human's** reaction restarted its whole action when the world phase resumed, so it
attacked again, forever. Bots react instantly without pausing the world phase, so the simulations never hit it; a unit
test did. Fixed with a resumable world phase (`WorldActing` / `WorldAttacksLeft`), which also enables multi-attack
monsters.

## 6. Next steps

- Implement the real Dread **escalation waves** (every 4 Dread) and re-run both evaluations.
- Playtest the sudden-death round with humans: do non-holders gang up on Marked holders? Do pursuer drops read clearly
  on a shared screen? (They need a big telegraph: a siren sting, a camera cut, and a portal VFX one phase ahead.)
- Pursuer art and naming pass. Placeholder concept: hooded lantern-bearers ("Wardens of the Vault") whose lanterns
  sweep toward relic holders.
