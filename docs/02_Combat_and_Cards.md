# Combat & Card System

The card layer is the heart of the game and stays a **per-turn deck draw**: every hunter has their own deck, draws to
5 each turn, and every card is **dual-use** (action *or* movement). This document covers the card system, deck
customization, the tactical combat model, AI and PvE balance — each with design, architecture, Unity steps, code,
bottlenecks and Switch notes.

Code lives in `Assets/_Project/Scripts/Core/` (engine-free, unit-tested with `dotnet test Tests.DotNet`).

---

## 1. Cards

### 1.1 Anatomy
```
┌────────────────────┐   Type   : Strike ▲ (red) · Guard ■ (green) · Counter ◆ (purple) · Dash ➤ (blue) · Trick ● (gold)
│ ▲ STRIKE        5  │   Pips   : 1–6 (big number top-right = action value AND movement value)
│                    │   Rarity : frame colour; Origin badge: base / gear / familiar / drafted / curse
│     [art]          │   Effect : optional one-liner ("+ Burn 1"). Max ONE line of rules text per card.
│ + Burn 1           │   Cost   : deck-building points (bottom-left), only visible in the deck builder
│ 2            ◈gear │
└────────────────────┘
```
Shape + colour + icon for every type → colour-blind safe and readable on a 720p handheld.

### 1.2 Card types
| Type | As action | When | Typical pips |
|---|---|---|---|
| **Strike** | Attack a target in range: power = pips + ATK | Your turn | 2–6 |
| **Guard** | Reaction: block (pips + DEF) | When attacked | 2–6 |
| **Counter** | Reaction: if pips > strike → attacker takes the hit; equal → both take 1; lower → you take full +2 | When attacked | 3–5 |
| **Dash** | Reaction: evade if pips + AGI ≥ strike (fail = full damage, no armor). Or on your turn: move ignoring zone of control | Either | 2–5 |
| **Trick** | Utility: trap, scan, steal, buff, heal (effect id) | Your turn | 1–3 (low pips: weak movers, strong effects) |

**Any card can be played face-down for movement = its pips.** That's the core tension.

### 1.3 Deck flow (implemented: `Core/Cards/Deck.cs`)
- Draw to hand size 5 at turn start (hand limit 7; excess discarded at end of turn, lowest first if auto).
- Played cards → discard. Draw pile empty → discard reshuffled (event `Reshuffled` lets mutators add Fatigue).
- **Curse cards** exhaust when played (leave the run). **Exhaust** is also used by powerful one-shot Tricks.
- Each deck has its **own forked RNG stream** — one player's shuffle never changes another player's draws, which keeps
  replays stable and makes bug reports reproducible.

```csharp
// MatchFactory: each hunter gets an independent, deterministic shuffle stream
Deck = new Deck(cards, s.Rng.Fork(1000UL + (ulong)i));
```

---

## 2. Deck Customization without breaking balance

Goal: **playstyle expression, not power creep.** Five independent levers, each closing one degenerate strategy
(implemented in `Core/Cards/DeckRules.cs`, validated by `DeckValidator`):

| Lever | Standard value | Prevents |
|---|---|---|
| **Size window** | 24–30 cards | Thin decks that always draw their best card |
| **Point budget** | 30 + 2 per 2 levels (cap 50) | Taking only premium cards; cards cost 1–4 points by power |
| **Pip ceiling** | total pips ≤ 100 | "All 6s" decks — high pips are better movement *and* better actions |
| **Type minimums** | ≥6 Strike, ≥6 Guard/Counter, ≥3 Dash | Glass cannons that can't react, or turtles that can't threaten |
| **Copy limits** | C/U ×3, Rare ×2, Epic ×1, Legendary 1 per deck | Consistency combos |
| **Signature** | exactly 1 class signature | Every deck keeps a class identity |

Why the **pip ceiling** matters most: pips are the universal currency (move OR act). Budget alone would let a player buy
lots of cheap high-pip commons. The ceiling forces a real choice: *a few 6s and some 1–2 utility, or a flat curve of 3–4s?*

### 2.1 Where cards come from
| Source | Counts against budget? | Notes |
|---|---|---|
| Class starter deck | yes | 26 cards, always legal, always available ("reset to starter") |
| Card Library (account pool) | yes | Bought with gold; neutral + class cards |
| **Equipment-granted cards** | **no** | Bounded by item level/rarity; leave when unequipped |
| **Familiar cards** | **no** | 2 per familiar |
| In-run drafts (shrines: pick 1 of 3) | n/a (run only) | Lets players adapt to a map/opponents |
| In-run removal (shrine burn) | n/a | 75g, escalating; deck thinning has a price |
| Curses (Hexweaver, cursed gear) | n/a | Dead cards; exhaust on play |

### 2.2 Formats (per mode)
| Format | Used by | Rules |
|---|---|---|
| **Sealed** | Tournament / "fair night" toggle | Class starter decks only; gear cards on; Level Sync |
| **Standard** | Rivalry default | Full validator rules above; Level Sync budget 40 |
| **Open** | Expedition, Saga | Budget at your level, copy limits relaxed (+1), still needs type minimums |

### 2.3 Visibility
Lobby shows each deck's **Power Rating** (0–100: average pips, rarity, reaction coverage — `DeckValidator.PowerRating`).
Groups can handicap visibly (e.g. +1 hand size for the lowest-rated deck) instead of discovering imbalance mid-game.

### 2.4 Deck builder UX (Unity)
- Left: Library grid filtered by type/pips/class. Right: deck list grouped by type with a **pip curve histogram** and the
  five lever meters (each turns red with the validator's message). Invalid decks can be saved but not taken into Standard.
- "Suggest fix" button: removes/adds the minimal cards to satisfy rules (greedy on point cost).

---

## 3. Combat Model

### 3.1 Turn order & action points
- Seat order; **first seat rotates each round**. World phase after all hunters.
- **2 AP** per turn (Haste +1). Move, Strike, Skill and Interact each cost 1 AP (some skills 0 or 2).
- Unused AP → **Brace** (Shield 1 each, max 3) until your next turn.

Why fixed seat order and not initiative? On a shared screen with up to 6 players, a predictable order lets everyone
know when they're up; initiative rolls add bookkeeping without decisions. (Saga can enable an "Agility initiative"
mutator for solo/duo players who want it.)

### 3.2 The exchange (implemented: `Core/Combat/CombatResolver.cs`)
```
effective strike  = strike pips − 2 if Blind (min 1) + 1 high ground + 1 flanking + 1 if target Marked
power             = effective strike + attacker ATK
No response       : damage = max(1, power − DEF)
Guard (g pips)    : damage = max(0, power − (g + DEF))          (Burn: g − 1)   perfect = 0
Counter (c pips)  : c > strike → attacker takes max(1, c + defATK − attDEF); c = strike → both take 1;
                    c < strike → defender takes max(1, power − DEF) + 2
Dash (d pips)     : d + AGI ≥ strike → evade; else damage = power (no DEF)
Greed status      : +1 to any damage taken
Shield            : absorbs before HP
```
**One sentence to teach:** *"Guard is safe, Counter is a bet, Dash is all-or-nothing, and not responding saves your cards."*

### 3.3 Reaction window
When a hunter is attacked by anyone (hunter or monster), the match enters `AwaitingReaction`. The defender chooses a
reaction card or passes. This is the moment of reads and bluffs — the attacker *knows* you have 5 cards; do you hold a
Counter? Timers apply (see [Modes & Timers](03_Modes_Quests_Multiplayer.md#4-decision-timers)).

Bots/autoplay choose by expected-damage minimization (`HunterBot.ChooseResponse`).

### 3.4 Tactical positioning
| Rule | Effect |
|---|---|
| **Flanking** | +1 strike if another hostile is adjacent to the defender |
| **High ground** | +1 strike from a HighGround tile onto a lower tile; ranged +1 range |
| **Zone of control** | Moving out of a tile adjacent to a hostile ends your move (Dash ignores) |
| **Line of sight** (ranged) | Bresenham line; walls & Brutes block; other units don't |
| **Push** (some Strikes/skills) | 1 tile; into wall = +2 dmg; into Pit = KO (Rivalry) / downed (co-op); into Lava = Burn |
| **Corridors** | 1-wide by design in procgen — chokepoints where a Vanguard can hold |

### 3.5 Status effects (implemented: `Core/Combat/StatusEffects.cs`)
| Status | Effect | Stacking |
|---|---|---|
| Poison | 1 dmg/stack at turn start (max 5) | stack |
| Burn | 2 dmg at turn start; Guard −1 | refresh |
| Bleed | 1 dmg per tile moved (per stack) | stack |
| Stun | 0 AP next turn, can't react; then 2 turns immunity | ignore |
| Root | can't move | refresh |
| Slow | movement pips −2 (min 1) | refresh |
| Blind | strike pips −2 (min 1) | refresh |
| Marked | incoming strikes +1; visible through fog | refresh |
| Shield | absorbs damage | additive |
| Haste | +1 AP | refresh |
| Regen | heal 2 at turn start | refresh |
| **Greed** | +1 loot roll per chest, +1 damage taken | refresh |

Rules live in one static table (`Rules[]`) so a balance pass is a one-line edit; stun immunity prevents lock chains.

### 3.6 Risk / reward mechanics
| Mechanic | Risk | Reward |
|---|---|---|
| **Dual-use cards** | Spending your best card to move leaves you defenceless | Reach the relic first |
| **Counter** | Lose by any margin → +2 damage | Win → attacker eats the hit |
| **Carrying loot** | Spills on KO; thieves & bosses target carriers; Rivalry opponents get +1 Pickpocket chance | Points, gear, eggs |
| **Greed shrines** | Accept Greed status: +1 dmg taken | +1 roll on every chest this run |
| **Push-your-luck digging** | Each extra Dig on the same cache: +1 Dread | Another roll at +1 rarity |
| **Banking early vs late** | Early: walking back costs rounds | Late: risk collapse with everything on you |
| **Brace (passing)** | No progress | Up to Shield 3 |
| **Cursed gear** | Curse cards clog your deck | Extra affix |
| **Dread clock** | Lingering raises danger every 4 rounds | More time to loot |

### 3.7 Environmental interactions
| Terrain/Object | Base | With interactions |
|---|---|---|
| Rubble | move cost 2 | Ember Burst → clears to floor |
| Water | cost 2 | **Shock/Spark spreads** to all units in the connected water; Frost Lock → walkable ice (cost 1, Dash +1) |
| Lava | Burn on entry | Push targets in; Frost Lock → cooled stone for 3 rounds |
| High ground | +1 strike, +1 range | Destroying the stairs (Brute smash) isolates it |
| Pit | impassable | Push = KO/down |
| Explosive barrel | object | Any Strike or Burn → 3×3, 4 dmg, destroys rubble |
| Brazier | object | Interact to light/extinguish (Lantern Warden break); lit = no fog radius 3 |
| Doors | block LoS | Interact to open/close (0 AP if adjacent); Vault Rats can't open |
| Collapsing floor | after Dread escalation | Becomes Pit at end of round (telegraphed) |

Architecture: terrain is data in `GridMap` (flat `TileType[]`); objects are lightweight `BoardObject` entries in
`MatchState`; interactions are rules functions keyed by `(effectElement, tileType)` — no MonoBehaviours in the logic.

---

## 4. AI Decision-Making

### 4.1 Approach ranking for this project
1. **Utility scoring (chosen)** — each option (attack X, approach X, flee, steal, wait) scored as weight × product of
   considerations in 0..1. Archetype personality = weights. Cheap (dozens of evaluations per monster), tunable in data,
   easy to debug with an on-screen score overlay.
2. **Behaviour trees** — better for real-time action; verbose for "pick the best move this turn".
3. **GOAP** — overkill planning for a solo dev; harder to debug.
4. **Search (minimax/MCTS)** — 6 players + hidden hands + Switch CPU = no.

### 4.2 Monster brain (implemented: `Core/AI/Brains.cs → MonsterBrain`)
For every hunter: desirability = `0.4 + wounded × FinisherInstinct + carriedLoot × LootGreed`; in range → attack score;
otherwise approach score via one shared `DistanceField` path (move up to `MonsterMove`, attack if it arrives in range).
Profiles per archetype:

| Profile | Attack | Approach | LootGreed | Finisher | Aggro range |
|---|---|---|---|---|---|
| Gloomling | 1.0 | 0.6 | 0.3 | 0.5 | 8 |
| Skitter | 1.0 | 0.8 | 0.2 | 1.0 | 10 |
| Vault Rat | 0.4 | 0.9 | 1.0 | 0.0 | 12 |
| Husk Brute | 1.3 | 0.4 | 0.0 | 0.3 | 6 |

### 4.3 Hunter bot (implemented: `HunterBot`)
Greedy priority list: bank at exit → pick up → strike adjacent (unless carrying a relic) → move toward goals using the
**cheapest card that makes the best progress** (saving big cards for fights) → end turn (brace). Reactions minimize
`damage taken (+100 if lethal) − 0.6 × damage dealt + 0.35 × pips spent`.

Difficulty tiers (post-MVP): Easy = 25% random legal action; Normal = greedy; Hard = 1-ply look-ahead over move
destinations scoring threat maps (still < 2 ms on Switch with pooled `DistanceField`s).

### 4.4 Telegraphing
Monster intent for the coming world phase is shown as icons above heads after each hunter turn (re-evaluated, so
players can manipulate it). Bosses telegraph a full round ahead.

---

## 5. PvE Balance

### 5.1 Targets
| Metric | Target | Measured by |
|---|---|---|
| Match length | 12–20 rounds (Rivalry), 15–22 (Expedition) | `BalanceSimulation` + playtests |
| Seat win-rate spread (bots, 4p) | ≤ ±5% from even | `BalanceSimulation` |
| Hunter KOs per match | 0.5–1.5 per player in Rivalry | sim + telemetry |
| Expedition success, Normal | 55–65% for a 2-player team on first attempt | playtests |
| Time per turn (human) | 30–60 s median | telemetry |
| Damage per typical hit | 2–5 (HP 22–34) → 6–10 hits to KO | spreadsheet + sim |

### 5.2 The balance harness (in the repo, already paying off)
`Assets/_Project/Tests/EditMode/BalanceSimulation.cs` plays 100 all-bot matches per player count in seconds:
```
dotnet test Tests.DotNet --filter "FullyQualifiedName~BalanceSimulation" --logger "console;verbosity=detailed"
```
**First run findings (fixed in this commit):**
| Finding | Cause | Fix |
|---|---|---|
| Seat 0 won 73% of 2-player games | Collapse tie-break defaulted to seat 0 | Tie-break by carried value, then declare a draw |
| 99% of games ended by vault collapse | 44×44 maps: relics 45–60 tiles away vs ~7 tiles/turn of card movement | `DungeonSettings.ForPlayers`: 28/32/36 maps; Relic Race to 2 of 3; Dread 20 |
| Seat 0 still won least in 4–6p | Starts assigned farthest-room-first | Shuffle seat→start mapping |

Second round (skills, chest loot, class kits, Rivalry variants): see
[08_Rivalry_End_Condition_Evaluation.md](08_Rivalry_End_Condition_Evaluation.md). Draws are now 2–4%; seat spread
≤ 10%; Relic Race (Grab & Hold) averages ~15 rounds. Three real rule bugs were found and fixed:
- guardians sealing doorways;
- full bags blocking relics;
- seat rotation skipping rivals' response turns.

Delver Agility was lowered from 2 to 1.

### 5.3 Balance process (solo-friendly)
1. Spreadsheet first (damage per card vs HP, expected hits-to-KO) → 2. paper prototype → 3. harness → 4. human
playtest → 5. telemetry (Early Access: anonymous, opt-in match summaries).

---

## 6. Unity Implementation

### 6.1 Architecture
```
 Input (Unity) ──► Command (data) ──► MatchController.Submit() ──► rules mutate MatchState
                                                   │
                                                   └──► EventBus.Publish(struct events) ──► BoardView queue ──► animations/UI/audio
 TurnTimer (pure) ticked by MatchRunner ──► Expired ──► TimeoutResolver ──► Command (same path as humans)
```
- **Simulation never waits for animations**; presentation consumes events from a queue and `MatchRunner` only asks for the
  next decision when the queue is idle (`BoardView.IsIdle`).
- One code path for humans, bots, timeouts and (later) network peers: commands.

### 6.2 Implementation steps
1. Open the project, run `Window → General → Test Runner → EditMode → Run All` (same tests as `dotnet test`).
2. Create card assets: `Create → Vaultbreakers → Card` (one per unique card). Use ids like `strike_3`, `vanguard_signature`.
3. Create class assets with a starter deck; run `Vaultbreakers → Validate Game Database`.
4. Create `GameDatabase` asset, assign all definitions.
5. Match scene: empty GameObject `MatchRunner` (+ `BoardView`, + `TurnTimerView` on a Canvas). Assign tile prefabs.
6. Build the hand UI: a `HandView` listening for `TurnStarted`/`CardPlayed`, showing the active seat's hand
   (or face-down with peek in Rivalry). Card selection → highlight `GetReachable()` tiles (move) or targets (strike).
7. Add `ReactionPanel` shown on `AttackDeclared.AwaitingResponse`, routed to the defender's controller.

### 6.3 Skills, cooldowns & the effect registry (implemented: `Core/Skills/Skills.cs`)
Implemented for the MVP classes: Shield Bash, Rally (Vanguard), Pickpocket, Smoke Bomb (Delver), via
`UseSkillCommand` → `MatchController.HandleSkill` (AP, cooldown, turn validation) → `SkillEffects` registry.
`SkillDefinition` assets build the runtime `SkillDef`; the editor validator flags skills without a registered effect.
Original sketch:
```csharp
// Core/Skills/CooldownTracker.cs — per unit, ticks at the owner's turn start
public sealed class CooldownTracker
{
    private readonly Dictionary<string, int> _remaining = new Dictionary<string, int>(4);
    private readonly List<string> _keys = new List<string>(4); // reused: no GC per tick

    public bool IsReady(string skillId) => !_remaining.TryGetValue(skillId, out int r) || r <= 0;
    public int Remaining(string skillId) => _remaining.TryGetValue(skillId, out int r) ? r : 0;
    public void Trigger(string skillId, int rounds) => _remaining[skillId] = rounds;

    public void Tick()
    {
        _keys.Clear();
        _keys.AddRange(_remaining.Keys); // can't mutate a Dictionary while enumerating it
        foreach (string k in _keys) _remaining[k] = Math.Max(0, _remaining[k] - 1);
    }
}

// Core/Effects/EffectRegistry.cs — effect ids from cards/skills map to pure functions
public delegate void EffectFn(MatchController m, Unit source, Unit target, GridPos tile, int magnitude);

public static class EffectRegistry
{
    private static readonly Dictionary<string, EffectFn> Effects = new Dictionary<string, EffectFn>
    {
        ["apply_burn"]   = (m, s, t, p, n) => t?.Statuses.Apply(StatusType.Burn, 1, n),
        ["apply_root"]   = (m, s, t, p, n) => t?.Statuses.Apply(StatusType.Root, 1, n),
        ["shield_self"]  = (m, s, t, p, n) => s.Statuses.Apply(StatusType.Shield, n, 1),
        ["heal_target"]  = (m, s, t, p, n) => { if (t != null) t.Hp = Math.Min(t.Stats.MaxHp, t.Hp + n); },
    };
    public static bool TryGet(string id, out EffectFn fn) => Effects.TryGetValue(id, out fn);
}
```
Why a registry of functions instead of a ScriptableObject-per-effect class hierarchy: effects are logic, not data;
keeping them in code makes them testable and refactorable, while magnitudes/ids stay in data.

### 6.4 Performance bottlenecks
| Hotspot | Risk | Mitigation (already in code) |
|---|---|---|
| Reachability per card hover | 5 flood fills × 36² cells on every cursor move | `DistanceField` is allocation-free (bucket queue, reused buffers). Cache per (unit, card) per turn |
| Monster AI with 30 monsters | one flood fill each per world phase | Single field per monster, cached delegate; < 0.1 ms each |
| Bot hunters | flood fill per card per action | 5 cards × ~0.05 ms; fine. Hard bots: budget 2 ms/frame, spread over frames |
| Event delegates | allocation per lambda subscription | Subscribe once at construction; events are structs |
| `List.Find`/LINQ in rules | GC | Banned in Core hot paths (plain loops) |

### 6.5 Switch optimizations
- Run AI in the world phase **behind animation playback**: compute the next monster's decision while the previous one
  animates (sim is fast; spreading presentation hides any spike).
- Reachability highlight uses one instanced quad mesh (GPU instancing / single combined mesh), not one GameObject per tile.
- Card hand: one UI canvas for the hand, separate from the static HUD canvas (avoid whole-canvas rebuilds when a card moves).
- Keep `TextMeshPro` updates to change-only (`SetText` with numeric args — see `TurnTimerView`).
