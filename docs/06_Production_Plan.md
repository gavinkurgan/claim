# Production Plan

Assumptions: **one full-time developer** (design + code), contracting **character art/animation** and **music/SFX**,
part-time UI/2D illustrator from the Vertical Slice. Estimates in ideal working days; add 30% buffer per milestone
(already included in the month ranges). If part-time, multiply calendar time by ~2.

```
M0  M1  M2  M3  M4  M5  M6  M7  M8  M9  M10 M11 M12 M13 M14 M15 M16 ... M24
|Pre|────── MVP ──────|──── Vertical Slice ────|──────── Early Access build ────────|──── 1.0 + Switch ────|
         ▲ paper proto     ▲ greybox fun          ▲ Steam page / Next Fest demo     ▲ EA launch           ▲ 1.0 PC + Switch
```

---

## 1. Phase 0 — Pre-production (Month 0–1)

| Task | Days | Output |
|---|---|---|
| **Paper prototype**: print cards, grid on a whiteboard, 3–4 playtests with friends | 5 | Validated dual-use card tension, combat math, round length |
| Spreadsheet: damage vs HP, deck pip curves, economy faucets | 2 | `balance.xlsx` |
| Core architecture + tests (this repo) | 5 | ✅ done: Core sim, procgen, timers, save, bots, harness |
| Rivalry end-condition study (simulated) | 2 | ✅ done: Grab & Hold chosen ([doc 08](08_Rivalry_End_Condition_Evaluation.md)) |
| Art direction test: 1 hunter + 1 tile set block-out, Switch-budget check | 4 | Style frame |
| Nintendo developer portal application, Steamworks account | 1 | Access requests in flight early |

**Exit:** paper game is fun for 4 players for 30 minutes.

---

## 2. MVP (Months 1–4) — "Is it fun on a screen?"

Scope: greybox, 1 biome, 2 classes (Vanguard, Delver), Relic Race, 1–4 players + bots, starter decks, no meta.

| Area | Tasks | Days |
|---|---|---|
| Board | Tile rendering from `GridMap`, combine meshes, camera (rotate/zoom/frame), cursor (mouse + gamepad) | 10 |
| Turn UI | Hand view, card select → reachable tiles / targets, AP pips, end turn, reaction panel (✅ scripts drafted: `BoardController`, `HandView`, `ReactionPanel` — need scene/prefab hookup) | 12 |
| Rules | Wire `MatchController` end-to-end; zone of control; interact (chest/bank); world phase presentation | 8 |
| Content | 2 classes × starter decks; 4 enemy types; 1 tile set (greybox) | 6 |
| Input | `LocalPlayerRegistry` joining, routing by seat, peek | 5 |
| Flow | Boot → Title → Lobby → Match → Results scenes | 4 |
| Timers | `TurnTimer` + `TurnTimerView` + policies | 2 |
| QA | Playtests weekly (3 sessions), bug fixing | 10 |
| Perf | Profile on PC low-end laptop as Switch proxy; GC 0 B/frame in match | 3 |
| **Total** | | **~60 days** |

**Exit criteria:** 4 people finish a Relic Race in 20–35 min and want a rematch; no blockers; 60 fps on low-end PC;
0 GC allocations per frame in match.

---

## 3. Vertical Slice (Months 5–8) — "Final quality, small scope"

Scope: 1 biome at final art (Sunken Crypt), 4 classes, Relic Race + Expedition (Clear & Escape), 1 boss (Lantern Warden),
deck builder (Standard rules), equipment v1 (weapons/armor grant cards), eggs v1 (find → hatch → 3 familiars),
save/load, hub stub (Forge + Hatchery), Omens ×3, **Switch dev-kit build at 30 fps**.

| Area | Tasks | Days |
|---|---|---|
| Art | Toon shader, palette atlas, final crypt tiles/props, 4 hunters (contract), 6 enemies, boss; VFX pass | 25 (+ contractor) |
| Animation | Shared humanoid rig + retargeted set; enemy sets; boss set | 8 (+ contractor) |
| UI/UX | Final card frames, HUD for 6 seats, mode select, lobby, deck builder, results | 15 |
| Systems | Skills/cooldowns + effect registry; equipment cards; loot tables; eggs/hatchery; familiars | 15 |
| Boss | Lantern Warden phases, telegraphs, break | 6 |
| Expedition | Revive, shared loot, extraction victory | 4 |
| Save | Profile + run suspend (command log), migrations, backup | 4 |
| Switch | Platform setup, input (Joy-Con single), save storage, perf pass to budgets | 10 |
| Audio | SFX set, 2 music tracks (contract), mixer | 3 |
| Marketing | **Steam page live**, trailer v1, GIF pipeline, devlog cadence | 5 |
| QA | 2 external playtests (10+ people), bugfix | 10 |
| **Total** | | **~105 days** |

**Exit:** a 20-minute demo a stranger can learn without help; Switch build holds 30 fps; Steam page with ≥ 5k wishlists
by end of slice (Next Fest demo target in the following phase).

---

## 4. Early Access (Months 9–15)

Scope: 6 classes, 3 biomes, Rivalry (Relic Race, Bounty, Secret Bounties), Expedition (4 presets), **Saga Act 1**
(5 chapters + boss), 3 bosses, full hub & economy, quests/bulletin board, 12 eggs/familiars, 9 Omens, bots ×3 difficulty,
achievements, Steam Cloud, Remote Play Together, localization EN + 1.

| Milestone | Month | Key deliverables |
|---|---|---|
| EA-1 Content | 9–10 | Classes 5–6, biome 2 (Fungal Mire), Mire Matriarch, event deck |
| EA-2 Meta | 11 | Hub buildings, economy, Card Library, Bulletin board, contracts |
| EA-3 Saga Act 1 | 12–13 | Chapters, scars, story flags, rival NPC hunter |
| **Next Fest demo** | 12 | Demo build (Relic Race + Expedition, 2 classes) |
| EA-4 Polish | 14 | Biome 3 (Clockwork Foundry), Tithe Engine, accessibility pass, opt-in telemetry |
| **EA launch** | 15 | Steam EA, price $19.99, roadmap published |

**Exit:** ≥ 80% positive reviews in first month; median session ≥ 45 min; crash rate < 0.5% sessions.

---

## 5. Full Release 1.0 + Switch (Months 16–24)

Scope: 5 biomes, Saga Acts 2–3 + finale (Hollow Crown), 5 bosses, King of the Vault, Uneasy Alliance (experimental),
cosmetics, localization (EFIGS + JA + ZH-Hans), full accessibility options, **Switch release** (lotcheck),
post-1.0 online (Steam) in 1.1.

| Milestone | Month | Deliverables |
|---|---|---|
| 1.0-A | 16–18 | Biomes 4–5, Act 2, Cinder Wyrm, EA feedback balance passes (monthly patches) |
| 1.0-B | 19–21 | Act 3 + finale, localization, accessibility, content lock |
| Switch cert | 21–23 | Lotcheck submission, fixes, ratings (IARC/ESRB/PEGI), eShop page |
| **1.0** | 24 | PC + Switch simultaneous if lotcheck allows (otherwise Switch +1–2 months) |
| 1.1 | 26+ | Online multiplayer (Steam P2P host-authoritative) |

---

## 6. Feature prioritization (MoSCoW)

### MVP
| Must | Should | Could | Won't (this phase) |
|---|---|---|---|
| Grid board + dual-use card deck draw | Peek hidden hands | Omens | Meta progression |
| 2 AP turns, reactions, Brace | Turn timers | 3rd class | Equipment |
| Relic Race victory + Dread clock | Bots Normal | Fog of war | Saga |
| Procgen with fairness | Gamepad support | Sound effects | Online |
| 1–4 local seats + bots | 6 seats | | Switch build |
| 2 classes, 4 enemies | Simple skills | | Final art |

### Vertical Slice
| Must | Should | Could | Won't |
|---|---|---|---|
| Final-quality biome + 4 classes | Eggs & 3 familiars | Mimic chests | Saga |
| Expedition mode | Deck builder w/ validator | Hard bots | Online |
| 1 boss with telegraphs | Hub stub | Daily contract | Localization |
| Equipment granting cards | Omens ×3 | | |
| Save/load + migrations | Switch at 30 fps | | |

### Early Access
| Must | Should | Could | Won't |
|---|---|---|---|
| 6 classes, 3 biomes, 3 bosses | Saga Act 1 | Secret bounties | Online |
| Full economy & hub | 12 familiars | Cosmetics | Switch release |
| Quests / bulletin board | Achievements, Cloud | 2nd language | Companion app |
| Stable perf & saves | Accessibility basics | | |

### 1.0
| Must | Should | Could | Won't |
|---|---|---|---|
| Saga complete (3 acts) | Localization ×7 | Uneasy Alliance | Cross-play |
| 5 biomes, 5 bosses | King of the Vault | Heat system | Companion app |
| Switch release | Full accessibility | Photo mode | Dedicated servers |

---

## 7. Risk assessment

| # | Risk | Prob. | Impact | Mitigation | Trigger to act |
|---|---|---|---|---|---|
| 1 | **Scope creep** (6 classes × modes × familiars × Saga) | High | High | MoSCoW per milestone; content is data (cheap); cut Saga Acts 2–3 to post-launch if needed | Milestone slips > 3 weeks |
| 2 | **Switch performance** | Med | High | Budgets enforced from MVP; pure-C# sim; palette atlas; profile on kit each milestone | Any build < 30 fps on kit |
| 3 | **Switch access / lotcheck** | Med | High | Apply in pre-production; consider a porting partner/publisher; budget 2 months for cert | No dev kit by Month 8 |
| 4 | **Deck customization breaks balance** | Med | Med | Five-lever validator, Level Sync, Sealed format, Power Rating visibility, harness | Telemetry: top-10% decks win > 60% |
| 5 | **Same-screen hidden-hand UX** | Med | Med | Peek panels; open hands in co-op; playtest early with 6 | Playtest complaints about "seeing hands" |
| 6 | **Match length too long** (6 players) | High | Med | Timers, map scaling, Dread, bot speed-up toggle, parallel world-phase animation | Median 6p match > 45 min |
| 7 | **Bot quality** (solo players) | Med | Med | Utility AI + harness; Hard bots via 1-ply search | Solo reviews cite dumb AI |
| 8 | **Art throughput** (solo + contractors) | High | Med | Shared rig, palette workflow, modular tiles, outsourcing pipeline doc | Art milestone slip |
| 9 | **IP similarity** to the inspiration | Low | High | Original title, world, names, art, UI; mechanics only (not protectable); store copy says "inspired by classic board-game dungeon crawlers"; trademark search for the title | Any legal notice |
| 10 | **Burnout** (solo, 24 months) | Med | High | 4-day crunch-free weeks during content phases, public roadmap with buffer, EA revenue | Velocity drop 2 sprints |
| 11 | **Discoverability** | High | High | Steam page at Slice, Next Fest, couch-co-op niche communities, creators, GIF-friendly moments (relic steals, counters) | < 7k wishlists before EA |
| 12 | **Save corruption** | Low | High | Envelope + CRC + backup + migrations (implemented and tested) | Any report |

---

## 8. Working cadence (solo-friendly)

- **2-week sprints**, one playable build per sprint; a playtest every second sprint.
- Every sprint: `dotnet test` green, `BalanceSimulation` numbers logged, profiler capture on the Switch-proxy device
  (Switch kit once available).
- Public devlog monthly (wishlists), private changelog per build.
- Definition of Done: feature works with gamepad + keyboard, in 2 and 6 player configurations, with no new GC allocations
  per frame, and has tests if it's in Core.
