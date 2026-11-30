# Prototype Tooling: From Repo to Playable Greybox in a Few Clicks

This implements the "speedy workarounds" from [doc 14 §2](14_Hidden_Commit_Battles_and_Unity_Tooling.md#2-is-5-unity-work-manual-no-most-of-it-can-be-generated).

## What was built

| # | Item | Where | Status |
|---|---|---|---|
| 1 | **One content catalog in code**: classes, decks, skills, passives, gear, familiars, eggs, monsters, world deck, loot | `Core/Content/LaunchContent.cs` | ✅ Simulations moved onto it; **byte-identical results** verified with a 30-match fingerprint |
| 1 | **Runtime database from the catalog**: the game runs with **zero hand-made assets** | `Data/CatalogDatabaseBuilder.cs`; `GameBootstrap` falls back to it | ✅ Compiles (stub check) |
| 1 | **"Vaultbreakers → Generate Content Assets"**: writes 42 cards, 16 skills, 6 classes, 4 enemies, 4 familiars, 4 eggs, 6 rulesets and a GameDatabase under `Data/Generated` | `Editor/ContentAssetGenerator.cs` | ✅ Compiles (stub check) |
| 2 | **"Vaultbreakers → Build Prototype Scenes"**: greybox materials and prefabs; Boot / Title / Lobby / Match / Results scenes (+ ModeSelect/Hub stubs); full UI built in code with every serialized field wired; Build Settings | `Editor/PrototypeSceneBuilder.cs` | ✅ Compiles (stub check) |
| 2 | Input actions written as text (Board map + Commit map: 6 secret buttons + Peek) | `Settings/Vaultbreakers.inputactions` | ✅ |
| 2 | Prototype screens: Title, Results, match HUD (banners, simultaneous reveal, toasts, per-hunter status) | `Runtime/Prototype/PrototypeScreens.cs` | ✅ Compiles (stub check) |
| 2 | Board view: seat-coloured units, views for wave and Reclaimer spawns, respawn sync, relic/treasure/egg markers, camera framing | `Runtime/Board/BoardView.cs` | ✅ Compiles (stub check) |
| 3 | UI from code instead of hand-built prefabs | (in #2) | ✅ uGUI generated in code. UI Toolkit wasn't needed, since the goal (no editor clicking) is met |
| 4c | **Compile check without Unity**: Data/Runtime/Editor against **real UnityEngine reference assemblies** (NuGet `UnityEngine.Modules` 2021.3) + real Newtonsoft + signature stubs for package/editor APIs | `Tests.UnityCompile` (`dotnet build Tests.UnityCompile`, also in CI) | ✅ Passes; deliberate typos are caught |
| 4a | **GameCI**: real Unity compiles everything and runs EditMode tests | `.github/workflows/unity-ci.yml` | ⏸ Skips with a notice until license secrets are added |
| 5 | Placeholder art | Unity primitives, auto-generated | ✅ (Kenney CC0 packs can replace them later) |

### Bugs the tooling work found and fixed
- **The Runtime asmdef never referenced `UnityEngine.UI`**, even though `HandView`, `ReactionPanel` and others use `Image`/`Button`. It would have failed to compile in Unity.
- **`MatchRunner` ignored class passives and used no chest/cache loot.** The game would have played differently from the simulations. It now uses LaunchContent exactly like the sims.
- **Units spawned mid-match** (Dread waves, Reclaimers) and **respawns had no visuals**; relics, treasure and eggs weren't drawn at all.
- **Board controls and the secret-commit buttons shared bindings**: pressing Y to lock a card would also have triggered Interact. The board now ignores input while an exchange is open.
- **The lobby only offered 3 classes** (a placeholder unlock list); all six are now unlocked for the prototype.

## Your steps (about 15 minutes)

1. Install **Unity 6000.6.11f1** via Unity Hub (`ProjectSettings/ProjectVersion.txt` pins it; another 6.x works after
   the upgrade prompt). Add the repo folder as a project. On first open Unity resolves the editor-bundled package
   versions (URP, uGUI, Test Framework) and writes `packages-lock.json` and the rest of `ProjectSettings/`: commit those.
   **Build Prototype Scenes** creates and assigns a URP asset (`Assets/_Project/Settings/Rendering/VB_URP.asset`) if
   none is active, because newer Unity 6 releases deprecate the Built-in pipeline. Also available as
   **Vaultbreakers → Set Up URP**.
   If the first open reports compile errors inside `Library/PackageCache/com.unity.inputsystem@…` or
   `com.unity.addressables@…` (e.g. `TreeView is obsolete`, `GetInstanceID is obsolete`), those package versions
   predate your editor: choose **Enter Safe Mode**, open **Window → Package Manager → In Project**, press **Update** on
   Input System and Addressables, then exit Safe Mode and commit `Packages/manifest.json` + `packages-lock.json`.
2. On first open, Unity resolves packages. If asked to **enable the new Input System backend**, say **Yes** (the editor restarts).
3. Menu **Vaultbreakers → Build Prototype Scenes**. On the very first run it imports TextMeshPro essentials and asks you
   to run it again; do so.
4. Open `Assets/_Project/Scenes/Boot.unity` and press **Play** → Title → Lobby.
5. In the lobby, press any button or key to join, then **Fill with bots** (or add bots per seat) → **Start Match**.

**Controls (prototype):** WASD / stick move the cursor · Enter / A confirm · **F / RT attack** (pick a target, then
both players lock cards secretly) · M / X toggle move mode · Q, R skills · E interact · Space end turn · **hold Tab /
LT to peek** · **1–6 / face buttons + shoulders lock a secret card**. Click a card's MOVE button to move with it.

**Optional (authoritative CI):** add repository secrets `UNITY_LICENSE` (contents of your `.ulf`), `UNITY_EMAIL` and
`UNITY_PASSWORD`. Every push then compiles in real Unity and runs the EditMode tests.

## What is verified vs not

| Verified here | Not verifiable here (needs real Unity: GameCI or your machine) |
|---|---|
| All simulation rules (69 tests), sim/game content parity (fingerprint) | Package APIs match my stubs exactly (Input System, TMP, uGUI, Addressables) |
| Every Unity-side script compiles against the real UnityEngine API | Editor behaviour: asset/scene generation, serialized-field wiring, `.inputactions` import producing references |
| | Visual layout, feel, frame rate |

The builder logs a warning for every field or input action it fails to wire, so problems surface by name instead of as
silent null references.

## Round 2: the former gaps, now built

| Gap | Now | Tested |
|---|---|---|
| **Trick cards (humans)** | Hand cards with an effect show **USE**. Untargeted Tricks (Scan, Lucky Find, Loot Magnet) play instantly; targeted ones (Snare, Ember, Chain Spark, Mend) highlight legal targets → confirm | ✅ Core tests + scripted-player test |
| **Skill targeting was wrong** | The old UI only allowed adjacent targets for Lunge (range 3), Snare Shot (3) and Hawk Eye (6), and treated Blink (teleport) like Smoke Bomb (path). Targets now come from **dry-running each candidate command on a cloned match** (`Core/Match/ActionTargeting.cs`), so highlights *are* the rules. Instant skills fire immediately; cooldowns show "ready in N rounds" | ✅ Range, path, self/ally/hostile and "probe never touches the match" tests |
| **Gear / familiar picker** | Each lobby seat (humans and bots) has **GEAR** (Level-Sync kit) and **FAMILIAR** (none → each owned familiar, shown with its cosmetic color, e.g. "pebblet (twilight)"). New profiles own all four familiars with seeded colors. `MatchRequest.SeatLoadouts` → `Loadouts.Apply` (Level Sync caps familiars at Lv 5); the ruleset's Equipment rule still decides what counts | ✅ Loadout test (cards, stats, active, color, cap) |
| **Familiar visuals** | A perched orb on the hunter, tinted by its color variant (Prismatic cycles hues); HUD shows ✦familiar(color) and skill cooldowns | ✅ Compile check |
| **Secret commits had no timer** | Commits use the ruleset's reaction timer: a countdown in each panel. At expiry the attacker locks their highest Strike and the defender locks the safe default (best Guard; SkipTurn → take it), with **identical lock-in visuals** | ✅ Default-choice tests |
| **Click-through** | A mouse click on a hand or panel button no longer also acts on the board tile under the cursor | ✅ Compile check |

**Scripted-player test:** a player that uses Tricks and skills *only* through the UI's highlight lists, choosing
randomly, plays 12 full six-class matches. **Every highlighted target was accepted, and every match finished.**

## Remaining gaps
- **Single sideways Joy-Con bindings** need the Switch input package (platform access); generic gamepads and keyboard work.
- **Placeholder visuals:** generated placeholder art now exists (docs/16); final art replaces it.
- **Pass-the-pad is removed by design:** one device per human seat, so secret commits stay private.
- **Editor-run verification:** all of this compiles against real UnityEngine plus package stubs. The first real-Unity
  run (GameCI or your machine) is still the authoritative check.
