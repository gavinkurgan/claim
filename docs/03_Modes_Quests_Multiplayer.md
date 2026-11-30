# Game Modes, Quests, Decision Timers & Multiplayer

---

## 1. Mode Families

Modes are **data, not subclasses**: one `RulesetConfig` (`Core/Modes/RulesetConfig.cs`) holds every rule a mode can vary;
presets are `RulesetDefinition` ScriptableObjects. Adding a mode = authoring an asset.

| | **RIVALRY** — competitive | **EXPEDITION** — cooperative | **SAGA** — co-op story |
|---|---|---|---|
| Pitch | "Every hunter for themselves." | "One team. One way out." | "A story that remembers." |
| Colour / icon | Crimson · crossed blades | Teal · linked hands | Gold · open book |
| Victory | Hold 2 of 3 relics through a full round of rival turns (Relic Race = *Grab & Hold*) · most value at collapse (Bounty) | Bank every relic **and** every living hunter extracts | Chapter objective (boss, escort, survive, purge…) |
| PvP strikes | On | Off | Off |
| Stealing | On (Pickpocket, KO spills) | Off | Off |
| Loot | Individual scoreboard | Shared pool | Shared stash, persists |
| Knockout | Spill loot, respawn at start next round (costs that turn) | Downed; ally revives (1 AP, adjacent) | Downed; may gain a **Scar** |
| Decks | Standard + Level Sync | Open | Open |
| Persistence | Rewards only | Rewards only | Party, scars, story flags, chapter, stash |
| Dread clock | 20 rounds, then **overtime Pursuers + sudden death** (default; [doc 09](09_Overtime_Pursuers_and_Bots.md)) | 20, collapse | 18 + chapter, collapse |
| Boss role | Third party; targets the score leader | Main objective | Story set piece |
| HUD | Scoreboard strip (banked / carried per seat) | Shared team bar + relic checklist | Chapter objective tracker + party bar |
| Music | Driving percussion | Warm adventurous | Leitmotif per act |

### 1.1 Rivalry presets
| Preset | Rules | Length |
|---|---|---|
| **Relic Race** (default) — *Grab & Hold* | 3 relics on map. Holding 2 makes you **Marked**; still holding both when your turn starts, after every rival has had a turn, wins. Collapse → most relics held, then loot | 14–16 rounds |
| **Grab & Escape** (option) | First to bank 2 relics at the exit | ~18 rounds, often clock-decided |
| **Heist** (experimental, 2–3 players) | Hold 2, then walk them out of the exit; Marked while holding | 17–18 rounds, most interaction |
| **Bounty** | Most banked value at collapse; KO a hunter → steal their **bounty token** (+value) | 14 rounds |
| **Secret Bounties** (mutator) | Each player draws 2 hidden **Bounty cards** at start ("Bank an Ember item", "KO a relic carrier", "Open 3 chests") worth bonus points revealed at the end | +0 |
| **King of the Vault** (post-EA) | Hold the throne tile; points per round | 12 rounds |

Why Grab & Hold and not "first to grab" or "grab and escape": see the simulation study in
[08_Rivalry_End_Condition_Evaluation.md](08_Rivalry_End_Condition_Evaluation.md).

### 1.2 Expedition presets
| Preset | Objective |
|---|---|
| **Clear & Escape** (default) | Recover every relic, everyone alive extracts |
| **Purge the Nest** | Destroy all spawners before Dread 14, then extract |
| **Rescue** | Find a trapped NPC (event tile), escort them (they move 2/turn, have HP) to the exit |
| **Hold the Line** | Survive 10 rounds at a ritual site while waves escalate |

### 1.3 Saga (co-op campaign with continuity)
- **Structure:** 3 Acts × 5 chapters + finale. Each chapter = a seeded vault with a story objective and a hand-written
  intro/outro (text + portraits — cheap content).
- **Progressive difficulty:** `DifficultyTier = 1 + chapter/2`; enemy depth tier, Dread length and elite chance scale.
  Failing a chapter keeps banked loot and retries with a **different seed** (or the same seed via toggle).
- **Continuity:**
  | Thread | Example |
  |---|---|
  | Persistent party | Same hunters, levels, decks, familiars across chapters |
  | **Scars** | Being downed 2+ times in a chapter → a lasting quirk ("Old Wound: −2 max HP" / "Battle-Hardened: +1 DEF, −1 AGI") until healed at the Shrine (gold) |
  | Story flags | Choices at event tiles ("free the caged merchant?") change later chapters (merchant shop appears in Act 2) |
  | Shared stash | Loot pooled for the party; split decisions are made in the hub |
  | Rival hunter NPC | A recurring AI hunter who races you for relics in some chapters — teaches Rivalry concepts |
- **Ironman toggle:** a hunter downed with no reviver this chapter is **lost**; for veterans.
- **Drop-in/out:** seats can be added between chapters; new hunters join at party average level −2.

### 1.4 Hybrid (post-launch experiment): *Uneasy Alliance*
Co-op until the boss dies, then the vault starts collapsing and it's every hunter for themselves to the exit with the
boss loot. Uses existing rules: switch `PvpAttacks`/`AllowSteal` on at a story trigger.

---

## 2. Mode Selection UX

```
┌──────────────────────── CHOOSE YOUR HUNT ─────────────────────────┐
│  ┌─────────────┐   ┌─────────────┐   ┌─────────────┐               │
│  │  ⚔ RIVALRY  │   │ ⛓ EXPEDITION│   │  📖 SAGA     │   big panels, │
│  │  crimson    │   │   teal      │   │   gold      │   family art, │
│  │ PvP·Steal·  │   │ Co-op·Shared│   │ Co-op·Story·│   3 tag chips │
│  │ First-to-2  │   │ loot·Revive │   │ Persistent  │               │
│  └─────────────┘   └─────────────┘   └─────────────┘               │
└────────────────────────────────────────────────────────────────────┘
        ▼ pick family → preset list (Relic Race / Bounty / …) → LOBBY
┌──────────────────────────── LOBBY ────────────────────────────────┐
│ Seats 1–6: [press any button to join] [add bot ▸ Easy/Normal/Hard]│
│ [Fill with bots]   Rivalry needs 3+ hunters (bots count)           │
│ Time limit: [Reclaimers + sudden death | Reclaimers | Vault collapse]│
│ Dread waves: [On | Off]                                            │
│ Hunter + deck (Power Rating 62) per seat                          │
│ Mutators: Timer [Off|Relaxed|Standard|Blitz|Chess] · Decks [Sealed│
│ |Standard] · Dread [Short|Normal|Long] · Secret Bounties [on/off] │
│ Seed: [random] or enter a shared code  (e.g. 7K4-QX2-M9P)          │
└────────────────────────────────────────────────────────────────────┘
```
Distinguishing the families beyond the menu: frame colour persists through the lobby and the in-match HUD; the loot
pickup sting differs (Rivalry: coin "cha-ching" with your seat colour; co-op: shared chime); the results screen shows a
podium (Rivalry) vs a team ledger (Expedition) vs a story epilogue + "next chapter" (Saga).

Unity: `ModeSelect` scene reads `GameDatabase.rulesets`, groups by `config.Family`, builds panels from
`RulesetDefinition.icon/accent/lobbyTags`. Lobby edits a **copy** (`CreateConfig()`) and hands a `MatchRequest` to `GameFlow`.

---

## 3. Quest System

### 3.1 Design
| Source | Mode compatibility | Cadence | Example |
|---|---|---|---|
| **Bulletin contracts** | Any (contract states its family) | 3 visible, rotate on completion; 1 daily seeded contract shared by all players (leaderboard later) | "Expedition: Recover 3 relics from the Fungal Mire with no one downed" |
| **Saga chapters** | Saga | Linear with branches | "Escort Elder Moss to the Sunken Gate" |
| **In-run event quests** | Any | Event deck draws | "A trapped hunter begs for help: escort for 3 rounds → ally for this run" |
| **Secret bounties** | Rivalry | Per match | "KO a hunter who is carrying a relic" |
| **Class trials** | Solo/any | Per class | "Win a Relic Race as Delver without striking a hunter" → cosmetic + perk unlock |

### 3.2 Architecture
```
QuestDefinition (SO)                     QuestTracker (Core, pure)
 ├ id, title, giver, family filter        ├ listens to sim events (LootBanked, UnitKnockedOut, …)
 ├ objectives: [ObjectiveSpec]            ├ evaluates ObjectiveSpec → progress
 ├ constraints: [ConstraintSpec]          ├ fails on constraint breach (e.g. "no one downed")
 ├ rewards: gold, shards, item table      └ emits QuestProgressed / QuestCompleted
 └ prerequisites, repeatable, weight
```
Objective kinds (enum + parameters, no subclass explosion): `BankRelics(n)`, `BankValue(v)`, `Defeat(enemyId|tag, n)`,
`ReachTile(tag)`, `Escort(npcId)`, `Survive(rounds)`, `OpenChests(n)`, `HatchEgg`, `WinAs(classId)`, `NoDowns`,
`FinishBeforeDread(n)`.

```csharp
// Core/Quests/QuestTracker.cs (sketch) — objectives are evaluated from events; zero coupling to UI.
public sealed class QuestTracker
{
    private readonly List<ActiveObjective> _active = new List<ActiveObjective>();
    public event Action<string> Completed;

    public QuestTracker(EventBus bus)
    {
        bus.Subscribe<LootBanked>(e => Advance(ObjectiveKind.BankRelics, e.Relics, e.PlayerIndex));
        bus.Subscribe<UnitKnockedOut>(e => Advance(ObjectiveKind.Defeat, 1, -1));
        bus.Subscribe<MatchEnded>(e => Finalize(e));
    }

    private void Advance(ObjectiveKind kind, int amount, int seat)
    {
        for (int i = 0; i < _active.Count; i++)
        {
            ActiveObjective o = _active[i];
            if (o.Kind != kind || (o.Seat >= 0 && o.Seat != seat)) continue;
            o.Progress += amount;
            if (o.Progress >= o.Target && !o.Done) { o.Done = true; Completed?.Invoke(o.QuestId); }
            _active[i] = o;
        }
    }
    private void Finalize(MatchEnded e) { /* evaluate Survive/NoDowns/FinishBeforeDread */ }
}
```
Daily contract seed = `hash(yyyy-mm-dd)` → same vault for everyone that day (no server required).

---

## 4. Decision Timers

Implemented in `Core/Turn/TurnTimer.cs` (pure, tested) and driven by `Runtime/Board/MatchRunner.cs`.

### 4.1 Options (lobby "Timer" mutator)
| Preset | Turn | Reaction | Bank (chess clock) | Increment | Timeout policy (turn / reaction) |
|---|---|---|---|---|---|
| **Off** (couch default, Saga default) | — | — | — | — | — |
| Relaxed | 90 s | 15 s | — | — | AutoPlay / SafeDefault |
| Standard | 45 s | 10 s | — | — | AutoPlay / SafeDefault |
| Blitz | 20 s | 6 s | — | — | SkipTurn / SafeDefault |
| Chess | 30 s | 10 s | 180 s | +10 s | AutoPlay / SafeDefault |

### 4.2 Timeout policies
| Policy | Turn | Reaction |
|---|---|---|
| **SkipTurn** | Turn ends; unused AP still becomes Brace | Take the hit (no card) |
| **AutoPlay** | The bot plays the rest of your turn (same `HunterBot` as bots) | Bot picks the best reaction |
| **SafeDefault** | Brace and end | Best Guard in hand, else no response |

Reactions never draw from the bank — they must stay snappy so the active player isn't held hostage.

### 4.3 Anti-frustration
- **Pause tokens:** 2 per player per match ("Hold on!" — freezes your clock 30 s).
- **Warnings:** at 5 s the ring turns red and **only that seat's controller rumbles** (HD rumble on Switch).
- **Autopilot:** 3 consecutive timeouts → seat switches to bot ("AUTOPILOT — press any button to take over").
  Covers the friend who left for snacks.
- **Disconnect:** controller disconnect pauses that seat's clock and shows the re-pair prompt.
- **Suspend:** Switch HOME / PC alt-tab suspends all timers (`GameBootstrap.OnApplicationPause`).
- **Accessibility:** per-seat time multiplier ×1.5 / ×2 (handicap without stigma — set in the seat's profile).

### 4.4 Why the timer is outside the simulation
The sim never reads wall-clock time. Timeouts become **ordinary commands** (`EndTurnCommand{TimedOut=true}`,
`RespondCommand{TimedOut=true}`), so replays and (future) online play stay deterministic.

---

## 5. Same-Screen Multiplayer (launch)

### 5.1 Seats & controllers
- Up to **6 seats**, each bound to one device (`Runtime/Input/LocalPlayerRegistry.cs`): keyboard+mouse, any gamepad,
  or one sideways Joy-Con. Press any button to join; bots fill seats.
- **One device per human seat. No pass-the-pad:** hidden-commit battles need each player's secret pick to stay
  private, which is impossible when two players hold the same controller. The registry refuses to bind a device twice.
- Input routing: gameplay input is accepted only from the device bound to the seat being awaited
  (`DeviceControlsSeat`). Menus accept any seated device.

### 5.2 Hidden hands on one screen (ranked)
1. **Peek panels (default for Rivalry):** each seat's hand is face-down in their HUD corner; **hold a button to peek**.
   Honour system, zero friction with 6 players, preserves Counter bluffs.
2. ~~Pass-the-pad curtain~~ — dropped (see 5.1).
3. **Companion phone app** (hands on phones via local network): best UX, big scope — post-1.0 at the earliest.
4. **Open hands:** simplest; default in Expedition/Saga (co-op benefits from shared information; table talk is the fun).

### 5.3 Screen layout for 6
Shared tactical camera; **active seat's hand** at the bottom centre at full size; other seats as compact portrait cards
along the top (HP, AP, carried loot, hand count, cooldown pips, timer ring). Seat colours are fixed and also used for
floor rings under units and cursor colour.

### 5.4 Camera
Isometric-style perspective (narrow FOV ≈ 20–25°, pitch 50°) with 4 snap rotations (Q/E, shoulder buttons) and 3 zoom
levels; auto-frames the active unit + its reachable area; reaction moments cut to a framed two-shot. Perspective with a
narrow FOV (rather than true orthographic) keeps depth cues for high ground while reading as isometric.

---

## 6. Online Multiplayer (later phases)

The architecture already supports it: deterministic sim, serializable commands, timer outside the sim.

| Option (ranked) | How | Pros | Cons |
|---|---|---|---|
| **1. Host-authoritative command relay** | One player hosts; clients send commands; host validates via `MatchController.Submit` and broadcasts resulting events *filtered per player* | Hidden hands stay hidden; cheat-resistant enough; no servers; latency irrelevant for turn-based | Host migration needed on host leave (re-host from command log) |
| 2. Deterministic lockstep | All peers run the sim; only commands are exchanged | Tiny bandwidth, simple | Every client knows every hand → trivial cheating in Rivalry |
| 3. Dedicated servers | Headless Core sim on a server | Strongest integrity, async play possible | Hosting cost and ops for a solo dev |

Transport: Steamworks P2P / Steam Datagram Relay (Facepunch.Steamworks or Steamworks.NET) on PC. Switch online requires
Nintendo's networking stack and Nintendo Switch Online — treat it as a separate port milestone. Cross-play is out of scope.

Ship order: **Steam Remote Play Together** works out of the box for same-screen games — advertise it at Early Access
(online-ish play with zero netcode), then add native online in 1.x.
