# Technical Architecture

Guiding rules: **maintainable over clever, simple over general, Switch budgets from day one.**
Everything below is reflected in the code in this repository.

---

## 1. Layered architecture

```
┌──────────────────────────────────────────────────────────────────────────────┐
│ Vaultbreakers.Editor     (editor-only tools: validators, debug windows)       │
├──────────────────────────────────────────────────────────────────────────────┤
│ Vaultbreakers.Runtime    MonoBehaviours: bootstrap, flow, views, input, save  │
│                          storage, platform, Addressables. Thin. Calls Core.   │
├──────────────────────────────────────────────────────────────────────────────┤
│ Vaultbreakers.Data       ScriptableObject definitions → immutable runtime twins│
├──────────────────────────────────────────────────────────────────────────────┤
│ Vaultbreakers.Core       PURE C# (noEngineReferences): RNG, grid, cards,      │
│                          combat, match rules, AI, procgen, loot, familiars,   │
│                          save model. Deterministic. Unit-tested with dotnet.  │
└──────────────────────────────────────────────────────────────────────────────┘
          dependencies point DOWN only; Core knows nothing about Unity
```

### Options considered (ranked for this project)
| Rank | Approach | Verdict |
|---|---|---|
| **1** | **Pure C# simulation + thin Unity presentation** (chosen) | Deterministic replays, headless balance sims, 2-second test runs, online-ready, Switch-friendly (no per-frame MonoBehaviour logic). Cost: a translation layer (events → views). |
| 2 | Classic MonoBehaviour gameplay (logic on GameObjects) | Fastest first week; becomes untestable spaghetti by the vertical slice; hard to replay/network |
| 3 | DOTS/ECS | Built for 10,000s of entities; a turn-based board with < 100 units gains nothing and pays a large complexity tax |

---

## 2. Folder structure

```
Assets/
  _Project/                      ← everything we own (third-party stays outside, easy upgrades)
    Scripts/
      Core/                      Vaultbreakers.Core.asmdef (noEngineReferences: true)
        AI/  Cards/  Combat/  Commands/  Events/  Familiars/  Grid/
        Loot/  Match/  Modes/  ProcGen/  Random/  Save/  StateMachines/  Turn/
      Data/                      Vaultbreakers.Data.asmdef  (ScriptableObject definitions, GameDatabase)
      Runtime/                   Vaultbreakers.Runtime.asmdef
        Assets/ Board/ Bootstrap/ Flow/ Input/ Platform/ Save/ UI/
      Editor/                    Vaultbreakers.Editor.asmdef (Editor platform only)
    Tests/EditMode/              Vaultbreakers.Tests.EditMode.asmdef (also compiled by Tests.DotNet)
    Data/                        definition assets: Cards/ Classes/ Items/ Enemies/ Loot/ Rulesets/ Eggs/ Familiars/
    Art/                         Characters/ Environment/<Biome>/ Props/ VFX/ UI/ Materials/ Shaders/
    Audio/                       Music/ SFX/
    Prefabs/                     Units/ Tiles/<Biome>/ UI/
    Scenes/                      Boot, Title, ModeSelect, Lobby, Hub, Match, Results
    Settings/                    URP assets per quality tier, Input actions, Addressables profiles
  Plugins/                       third-party (Switch SDK plugins are NEVER committed — NDA, see .gitignore)
Packages/manifest.json
Tests.DotNet/                    headless test project for Core (outside Assets: Unity ignores it)
docs/
```

---

## 3. Assembly definitions

| Assembly | References | Platforms | Why |
|---|---|---|---|
| `Vaultbreakers.Core` | none, **noEngineReferences** | all | Compiler-enforced purity: `using UnityEngine` is a build error. Enables `dotnet test` |
| `Vaultbreakers.Data` | Core | all | Designers' data; can't depend on views |
| `Vaultbreakers.Runtime` | Core, Data, Unity.InputSystem, Unity.Addressables, Unity.ResourceManager, Unity.TextMeshPro | all | The only place that touches scenes/GameObjects |
| `Vaultbreakers.Editor` | Core, Data, Runtime | Editor | Tools never ship |
| `Vaultbreakers.Tests.EditMode` | Core, nunit | Editor, `UNITY_INCLUDE_TESTS` | Same files run in Unity and in dotnet |

Benefits: faster iteration (changing a view recompiles only Runtime), enforced dependency direction, a test harness
that runs in CI without a Unity license. Don't split further until compile times demand it (over-splitting is a common
indie time sink).

**Unity C# version:** Unity 6 compiles C# 9. `Tests.DotNet` pins `LangVersion 9.0` so code that builds there builds in
Unity (no file-scoped namespaces, records, or `global using`).

---

## 4. Design patterns in use

| Pattern | Where | Why (and what we avoid) |
|---|---|---|
| **Command** | `Core/Commands/GameCommands.cs` | One path for humans, bots, timeouts, replays, network. Commands are ids+values only |
| **Observer (event bus)** | `Core/Events/EventBus.cs`, `Match/GameEvents.cs` | Sim publishes struct events; views subscribe. Bus is per-match, not static |
| **State** | `Core/StateMachines/StateMachine.cs`, `Runtime/Flow/GameFlow.cs`, `MatchPhase` | Explicit flow; no boolean soup |
| **Strategy** | `IAutoPlayer`, `IMonsterBrain`, `IPlatformServices`, `ISaveStorage`, `ISaveSerializer` | Swap behaviour per difficulty/platform/test |
| **Factory** | `MatchFactory`, `PlatformServicesFactory` | Construction logic in one place |
| **Registry / Repository** | `GameDatabase` | id → definition lookups; saves reference ids, never asset GUIDs |
| **Composition Root + DI** | `GameBootstrap` / `Services` | See §8 |
| **Object Pool** | unit views, VFX, damage numbers | No Instantiate/Destroy mid-match (GC + Switch hitches) |
| **Presentation queue** | `BoardView` | Instant simulation, sequential animations |

Avoid: singletons (except the one documented `SceneContext` handoff), deep inheritance trees for units/items
(use data + composition), `Update()` polling for game state, `FindObjectOfType`, `SendMessage`.

---

## 5. ScriptableObject systems

**Rule: ScriptableObjects hold immutable design data; runtime state lives in Core objects.**

| Asset type | Purpose | Runtime twin |
|---|---|---|
| `CardDefinition` | card stats & art | `CardDef` (immutable, cached via `Runtime`) |
| `ClassDefinition`, `SkillDefinition` | class kits | `HunterSetup` |
| `ItemDefinition` | gear + granted cards | stats + `CardDef`s |
| `EnemyDefinition` | monster stats, brain id, drop table | `MonsterSetup` |
| `LootTableDefinition` | nested tables | `LootTable` (cycle-safe build) |
| `EggDefinition`, `FamiliarDefinition` | familiar system | `EggDef`, `FamiliarDef` |
| `RulesetDefinition` | mode presets | `RulesetConfig` (copied per lobby — never mutate the asset) |
| `GameDatabase` | registry of all of the above | id dictionary |

Why runtime twins? The simulation must not depend on `UnityEngine.Object` (testability, threading, determinism),
and mutating ScriptableObjects at runtime is a classic bug: in the Editor the change persists to disk; in builds it
doesn't.

**ScriptableObject event channels** (ranked): useful for *designer-wired UI glue* (e.g. "PlayButtonPressed"), but not
for gameplay. Gameplay events use the typed per-match `EventBus` — explicit, testable, no hidden scene wiring.

Stable ids: `DefinitionAsset.OnValidate` derives an id from the asset name on creation; after that the id is fixed —
renaming files never breaks saves.

---

## 6. Save / Load

Implemented in `Core/Save/SaveSystem.cs` + `Runtime/Save/SaveImplementations.cs`.

| Save | Contents | When written |
|---|---|---|
| **Profile** | currencies, unlocks, hunters (level, deck ids, equipment ids), eggs, familiars, sagas, pity counters, hub levels | Returning to hub, after results, on settings change |
| **Run suspend** | dungeon seed, ruleset id, seats, match RNG state, **command log** | End of each round (Switch: checkpoint only) |
| Settings | audio, controls, accessibility (JsonUtility, separate file) | On change |

**Run saves replay commands instead of serializing the object graph.** Determinism makes this exact; the file is tiny and
survives refactors of runtime classes. It doubles as a replay and bug-report file ("attach your save").

Robustness:
- Envelope `[magic][CRC32][payload]`; previous good save rotated to `.bak`; load falls back automatically
  (`LoadStatus.RecoveredFromBackup`) — tested.
- **Versioning:** `ProfileSave.Version` + an ordered chain of `IProfileMigration` (vN → vN+1). Never edit old migrations.
- Atomic writes on PC (temp → `File.Replace`). Steam Cloud: enable Auto-Cloud on the `saves/` folder.
- Serializer ranking: Newtonsoft.Json (chosen) > MessagePack (if size/time becomes measured problem) > JsonUtility
  (settings only) > BinaryFormatter (never).
- IL2CPP: add a `link.xml` preserving the save model types so code stripping can't remove members Newtonsoft needs.

**Switch:** save data is mounted once, written then **committed**, with declared save size and journal size; write only
at checkpoints (never per action); honour the platform's save-indicator requirements. Implementation uses Nintendo's
SDK (NDA — not committed; `SwitchSaveStorage` is a stub behind `#if UNITY_SWITCH`).

---

## 7. Event-driven systems

Three tiers, each with its own mechanism:

| Tier | Mechanism | Example |
|---|---|---|
| Simulation → presentation | `EventBus` struct events (synchronous) | `UnitMoved`, `AttackResolved`, `LootBanked` |
| Presentation sequencing | `BoardView` queue of coroutines; `IsIdle` gate | move → hit flash → KO → next decision |
| App-level | `GameFlow` state changes, C# events on services | `SeatLost`, `SeatJoined`, flow `Changed` |

Rules: subscribe in `Construct`, unsubscribe/`Clear()` on destroy (`MatchRunner.OnDestroy`); no event handler mutates
simulation state (views read, commands write).

---

## 8. Dependency injection strategy

| Rank | Option | Notes |
|---|---|---|
| **1** | **Hand-written composition root** (chosen) | `GameBootstrap` builds `Services` once. Plain classes get constructor injection; MonoBehaviours get `Construct(...)` method injection from whoever spawns them. Zero dependencies, compile-time safe |
| 2 | VContainer | Adopt if the root exceeds ~30 services; fast, IL2CPP/Switch-friendly |
| 3 | Zenject/Extenject | Reflection-heavy startup (noticeable on Switch), heavier mental model |
| 4 | Singletons / service locator everywhere | Fast to write; hidden coupling; untestable |

Scene handoff: `SceneContext.Flow` is the single static, written by `GameFlow` before loading a scene and read once by
that scene's installer (e.g. `MatchRunner.Awake`).

---

## 9. State machines

| FSM | Implementation | States |
|---|---|---|
| Game flow | `StateMachine<FlowState>` in `GameFlow` | Boot → Title → ModeSelect → Lobby → Hub → Match → Results |
| Match phase | `MatchPhase` enum driven by `MatchController` | NotStarted, HunterTurn, AwaitingReaction, WorldPhase, Ended |
| Input context | Input action-map switching per phase | Board / Hand / Reaction / Menu |
| UI screens | stack of panels (push/pop) | per scene |
| Monster AI | **not** an FSM — utility scoring | see Combat doc |

The generic `StateMachine<TKey>` throws on re-entrant transitions (a common FSM bug); transitions from `Enter` are
deferred to the next `Tick` (see `BootState`). The Animator is never used as a logic FSM.

---

## 10. Addressables setup

| Group | Contents | Bundle mode | Loaded when |
|---|---|---|---|
| `Shared_UI` | fonts, UI atlas, card frames | Pack Together | Boot (always resident) |
| `Hunters_<Class>` | class prefab, materials, animations | Pack Together | Lobby confirm (only chosen classes) |
| `Biome_<Name>` | tile set, props, enemies, lighting preset | Pack Together **by label** `biome_<name>` | Match loading screen (`AssetService.PreloadLabel`) |
| `Bosses_<Name>` | boss prefab & arena | Pack Separately | Only when the floor has that boss |
| `Audio_Music` | music (streamed) | Pack Separately | On demand |

Settings: local build/load paths only, **no remote catalog**, LZ4 compression, "Unique Bundle IDs" off, run
`Analyze → Check Duplicate Bundle Dependencies` before each milestone. Small text data (definitions) stays in the
`GameDatabase` loaded at boot — it's a few hundred KB and simpler than async lookups.

Unity steps: `Window → Asset Management → Addressables → Groups → Create Addressables Settings`; create the groups above;
mark prefabs addressable and use their address in `ClassDefinition.prefabAddress` / `EnemyDefinition.prefabAddress`;
build content (`Build → New Build → Default Build Script`) as part of the player build.

Bottlenecks: synchronous loads (`WaitForCompletion`) stall the Switch main thread — banned outside the loading screen;
forgetting `Release` leaks bundles (`AssetService.ReleaseAll()` on match unload).

---

## 11. Cross-platform input

New **Input System** with one `.inputactions` asset:

| Action map | Actions |
|---|---|
| Global | Pause, Peek (hold), PauseToken, ToggleHelp |
| Board | MoveCursor (stick/WASD/dpad), Point (mouse), Confirm, Cancel, RotateCam L/R, Zoom, CycleUnits, EndTurn |
| Hand | PrevCard, NextCard, PlayAction, PlayAsMove, Inspect |
| Reaction | PrevCard, NextCard, Respond, Pass |
| Menu | Navigate, Submit, Back, TabL/R |

Control schemes: **KeyboardMouse**, **Gamepad** (Xbox/PS/Pro Controller), **JoyConSingle** (sideways Joy-Con: stick +
4 face buttons + SL/SR → design every action to fit this minimal layout!).

- Gamepad grid navigation uses a snapping cursor; mouse uses raycast hover. Both produce the same `GridPos` selection.
- Button glyphs from the last-used device per seat (Xbox / PlayStation / Switch / keyboard sprite sets).
- Rebinding UI via `InputActionRebindingExtensions`; save overrides as JSON per profile.
- Switch: Nintendo's controller applet for pairing; respect the A/B confirm/back convention.
- Seats & routing: `LocalPlayerRegistry` (manual joining — see Modes doc §5).

---

## 12. Nintendo Switch compatibility

Target **original Switch** budgets (they also cover Switch 2 via backward compatibility; a native Switch 2 build can
raise resolution/frame rate later). Apply for Nintendo developer access early — dev kits and the Unity Switch
platform package take time to obtain.

### Performance budgets (enforced from the MVP milestone)
| Budget | Handheld (720p) | Docked (1080p target) |
|---|---|---|
| Frame rate | **30 fps locked** | 30 fps locked |
| CPU main thread | ≤ 20 ms | ≤ 20 ms |
| Draw calls / SetPass | ≤ 150 / ≤ 60 | same |
| Visible triangles | ≤ 150k | ≤ 200k |
| Texture memory | ≤ 600 MB | same |
| Total app memory | ≤ 2.5 GB | same |
| GC allocations in match | **0 B/frame** steady state | same |
| Loading screen | ≤ 10 s | same |

### URP settings (Switch quality tier)
Forward renderer · HDR off · MSAA off (FXAA if needed) · depth/opaque textures off · 1 directional shadow, 1 cascade,
1024 map, hard shadows, distance 25 (or blob shadows for units) · post: color grading LUT only (no SSAO, no bloom) ·
render scale 0.85 docked with dynamic resolution · SRP Batcher on · GPU instancing for repeated props.

### Build settings
IL2CPP · Managed stripping *Medium* + `link.xml` · Incremental GC on · ASTC textures (6×6 environment, 4×4 characters/UI)
· Vorbis streaming for music, ADPCM for SFX · Strip unused shader variants (URP shader stripping + a ShaderVariantCollection
warmed on the loading screen).

### Code-level rules
- No allocations per frame in match (no LINQ, no closures in hot paths, no string concatenation in `Update`, cache
  `WaitForSeconds`).
- No `Resources.UnloadUnusedAssets` / `GC.Collect` mid-match — only on scene transitions.
- Profile on hardware every milestone (Unity Profiler over network + Nintendo's tools).
- Handle: HOME button suspend, Joy-Con detach/reattach, docking/undocking (resolution change event), low battery.

---

## 13. Testing & CI

- `dotnet test Tests.DotNet` — 22 Core tests in < 1 s (determinism, deck rules, combat math, procgen connectivity &
  fairness, loot pity, hatching, timers, save corruption recovery, full bot matches).
- Unity Test Runner runs the same EditMode tests; add PlayMode smoke tests for scene loading later.
- CI (GitHub Actions): job 1 `dotnet test` on every push (no Unity license needed); job 2 GameCI Unity build nightly
  (Windows) once a license is set up.
- `Vaultbreakers → Validate Game Database` (and `-executeMethod …ValidateForCI`) lints content.

---

## 14. Unity project setup (step by step)

1. Install Unity Hub → the newest **Unity 6 LTS** with Windows Build Support (IL2CPP). Switch support requires
   Nintendo developer registration and the Switch module from Nintendo/Unity.
2. Clone the repo; `git lfs install`; open the folder in Unity Hub (`Add → Add project from disk`). Unity generates
   `ProjectSettings/` and resolves `Packages/manifest.json` (it upgrades package versions to your editor's minimums).
3. `Edit → Project Settings → Player`: Scripting Backend IL2CPP, Api Compatibility .NET Standard 2.1, Active Input
   Handling = Input System Package.
4. Create URP assets (`Settings/URP_PC`, `Settings/URP_Switch`) and assign per Quality level.
5. Create scenes listed in `GameFlow` (Boot, Title, ModeSelect, Lobby, Hub, Match, Results) and add them to Build Settings
   (Boot first). Boot contains one GameObject with `GameBootstrap` + `LocalPlayerRegistry`.
6. Create the `GameDatabase` asset and initial definitions (`Create → Vaultbreakers → …`).
7. Run Test Runner → EditMode → all green. Run `Vaultbreakers → Validate Game Database`.
8. Match scene: `MatchRunner` + `BoardView` + Canvas with `TurnTimerView`; enable Read/Write on tile meshes for runtime
   static batching.
