# Vaultbreakers *(working title)*

A tactical, card-driven treasure-hunting board game in 3D for **1–6 players on one screen** — a spiritual successor to
the late-90s console "board-game dungeon crawler" genre, with an original world, characters and art.
Unity 6 LTS · C# · URP · Windows (Steam) first, Nintendo Switch second.

> Every card is a choice between **going further** and **fighting harder**: play it for its action, or face-down to move
> its number of tiles.

## Design & production docs
| Doc | Contents |
|---|---|
| [01 Game Design Document](docs/01_Game_Design_Document.md) | Vision, pillars, core loop, classes & skills, progression, equipment, **eggs & familiars**, loot tables, economy, enemies, bosses |
| [02 Combat & Cards](docs/02_Combat_and_Cards.md) | Per-turn deck draw, **deck customization rules**, combat math, reactions, statuses, positioning, environment, AI, PvE balance |
| [03 Modes, Quests, Timers & Multiplayer](docs/03_Modes_Quests_Multiplayer.md) | **Rivalry / Expedition / Saga** mode families and selection UX, quest system, **decision timers & timeout policies**, same-screen 6-player UX, online plan |
| [04 Technical Architecture](docs/04_Technical_Architecture.md) | Layers, folders, asmdefs, patterns, ScriptableObjects, save/load, events, FSMs, DI, Addressables, input, **Switch budgets**, setup steps |
| [05 Procedural Generation](docs/05_Procedural_Generation.md) | Dungeon pipeline + fairness pass, treasure, spawning, event deck, difficulty, Omens |
| [06 Production Plan](docs/06_Production_Plan.md) | MVP → Vertical Slice → Early Access → 1.0 roadmaps, task breakdowns, MoSCoW, risks |
| [07 Art Direction](docs/07_Art_Direction.md) | Pipeline, character/environment/UI style, animation lists, optimization, polygon budgets |
| [14 Hidden-Commit Battles & Unity Tooling](docs/14_Hidden_Commit_Battles_and_Unity_Tooling.md) | Secret simultaneous card reveals on a shared screen, bot reasoning, simulation impact, tooling plan for the Unity prototype |
| [13 Hard Bot, Familiar Colors & Design Q&A](docs/13_Hard_Bot_Colors_and_Design_QA.md) | Look-ahead Hard bot, cosmetic familiar colors, points-mode proposal, deck archetypes, battle flow vs the original, Unity work plan |
| [12 Full Roster, Card Effects, Gear & Familiars](docs/12_Full_Roster_Balance.md) | Six playable classes, passives, Tricks, caches & eggs, gear/familiars in matches, class tuning, equipment rule |
| [10 Dread Waves & Balance Round 4](docs/10_Dread_Waves_and_Balance_Round.md) | Escalation waves, Reclaimer telegraph, Delver re-tune, corrected bot difficulty |
| [11 Content Catalog](docs/11_Content_Catalog.md) | What classes, items, familiars, monsters and art exist today vs designed |
| [09 Overtime Pursuers & Bot Players](docs/09_Overtime_Pursuers_and_Bots.md) | Time-limit options (collapse vs relic-hunting Pursuers + sudden death), lobby bots with difficulty, simulation results |
| [08 Rivalry End-Condition Evaluation](docs/08_Rivalry_End_Condition_Evaluation.md) | Grab vs Grab & Escape vs Heist vs **Grab & Hold** across 2,400 simulated matches; decision, bugs found, Delver tuning |

## What's implemented
`Assets/_Project/Scripts/Core` is a **pure C#, deterministic simulation** (no `UnityEngine` references, enforced by its
asmdef): seeded PCG32 RNG, grid + allocation-free distance fields, decks with per-player shuffle streams, deck-building
validator, combat resolver, status effects, the full match turn/round/reaction/world-phase flow, commands, decision
timers with timeout policies, utility-AI monsters, a hunter bot, procedural dungeons with a fairness pass, nested loot
tables with pity, eggs/hatching/familiars, class skills with cooldowns, four Rivalry victory variants, and a versioned,
corruption-tolerant save system.

`Data` holds ScriptableObject definitions; `Runtime` holds the thin Unity layer (composition root, game-flow FSM, match
runner, board view with presentation queue, MVP board controller / hand view / reaction panel, timer UI, 6-seat input
registry, save/platform/Addressables services);
`Editor` has a content validator.

## Run the tests (no Unity needed)
```bash
dotnet test Tests.DotNet                       # 68 tests, ~1 s
dotnet test Tests.DotNet --filter "FullyQualifiedName~BalanceSimulation" --logger "console;verbosity=detailed"
                                               # 300 all-bot matches of the default Relic Race
dotnet test Tests.DotNet --filter "FullyQualifiedName~RivalryEvaluation" --logger "console;verbosity=detailed"
                                               # 2,400 matches: Rivalry end-condition comparison + Delver tuning
dotnet test Tests.DotNet --filter "FullyQualifiedName~OvertimeEvaluation" --logger "console;verbosity=detailed"
                                               # collapse vs overtime Pursuers at 3–6 players + bot difficulty ordering
dotnet test Tests.DotNet --filter "FullyQualifiedName~RosterEvaluation" --logger "console;verbosity=detailed"
                                               # six-class balance, gear/familiar power gap, familiar balance
```
The same test files run in Unity's Test Runner (EditMode).

## Open in Unity
1. `git lfs install`, then add this folder in Unity Hub with the newest **Unity 6 LTS**.
2. Unity generates `ProjectSettings/` and resolves `Packages/manifest.json`.
3. Follow [Technical Architecture §14](docs/04_Technical_Architecture.md#14-unity-project-setup-step-by-step) to create
   scenes, the `GameDatabase` asset and the first card/class definitions.

> The Unity-side scripts (`Data`, `Runtime`, `Editor`) are written against Unity 6 APIs but have not yet been compiled in
> the editor; `Core` and the tests are compiled and verified with .NET (C# 9, matching Unity).
