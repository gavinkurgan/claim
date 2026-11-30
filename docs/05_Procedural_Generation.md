# Procedural Generation

Implemented: `Assets/_Project/Scripts/Core/ProcGen/DungeonGenerator.cs` (deterministic, tested for connectivity and
fairness). Seeds are shareable as short codes ("7K4-QX2-M9P") — the same seed + settings produce the same vault on
PC and Switch.

---

## 1. Dungeon generation

### Algorithm options (ranked for this project)
| Rank | Approach | Fit |
|---|---|---|
| **1** | **Rooms + corridors with a graph pass (MST + loops), then a fairness/validation pass** (chosen) | Readable board-game layouts (rooms = places, corridors = chokepoints), easy to reason about distances, trivial to validate, cheap |
| 2 | Hand-authored **room templates** stamped onto the graph | Best quality; add in Vertical Slice — the graph pass stays, rooms become prefab-like templates with props/terrain baked in |
| 3 | BSP partitioning | Even coverage but boxy, fewer loops |
| 4 | Cellular automata | Organic caves — good for one biome (Fungal Mire) as a room-filler, poor overall readability |
| 5 | Wave Function Collapse | Beautiful local detail; hard to control global structure/fairness; expensive to debug for a solo dev |

### Pipeline
```
seed ─► 1 scatter rooms (rejection sampling, 2-tile margin)
      ─► 2 connect: Prim MST on room centres + 20% extra loops (flank routes, escapes)
      ─► 3 carve L-shaped 1-wide corridors; sprinkle terrain patches (rubble/water/high ground)
      ─► 4 exit = room nearest map centre; starts = farthest band of rooms, seat mapping shuffled
      ─► 5 per-start distance fields (DistanceField × N, copied once)
      ─► 6 relics: maximise (closest-player distance − 1.5 × spread between players)
      ─► 7 fairness score → reroll the attempt (forked seed) if below threshold; keep the fairest of 24
      ─► 8 chests (tier by depth from starts), hidden caches, event tiles
      ─► 9 enemy budget: relic guardians first, then random rooms ≥ 5 tiles from any start
      ─►10 validate: every start and relic reachable from the exit
```

**Map size scales with seats** (`DungeonSettings.ForPlayers`): 28² (2p), 32² (4p), 36² (6p). Tuned with the balance
harness: card movement averages ~7 tiles/turn, so relics sit ~15–25 path tiles from starts.

### Fairness (competitive maps)
`fairness = min over players(Σ dist(start, relic) + ½ dist(start, exit)) / max over players(…)`.
Rivalry rejects < 0.8 (tests assert ≥ 80% of seeds pass on the first attempts; the generator falls back to the fairest
attempt rather than failing). Co-op modes can lower the threshold for more variety.

---

## 2. Treasure placement

| Treasure | Placement rule | Why |
|---|---|---|
| **Relics** | Distinct rooms, far from every start, equidistant between starts; one guardian adjacent on a tile with ≥ 3 open neighbours (never a doorway) | The contested objective must be fair and dangerous, never sealed off |
| **Chests** | Random room tiles; tier = 1 + depth band from nearest start (T1 near, T3 deep) | Exploration pays; risk scales with reward |
| **Hidden caches** | Rooms not containing the exit; prefer dead ends | Rewards Delver/scouting; where eggs live |
| **Coffer Mimics** | 10–15% of chests at depth ≥ 2 swapped for mimics | Keeps every chest a decision |
| **Ground loot** | Spilled from KOs, dropped by monsters | Emergent scrambles |

Loot contents use a dedicated loot RNG stream, so adding a roll never shifts monster AI or deck shuffles. The MVP
pre-rolls chest contents at match build (`MatchFactory`'s `chestLoot` callback). From the Vertical Slice, roll on open
from a per-chest seed (`hash(matchSeed, chestIndex)`): still deterministic, but the item isn't fixed until opened, so
Luck/Greed at the time of opening counts.

---

## 3. Enemy spawning

```
budget = EnemyBudget(8 + 2·depth) × (1 + 0.25·(depth−1)) × (0.6 + 0.1·players)
costs:  Grunt 1 · Brute 3 · Elite 5          (biome spawn table maps tier → concrete enemy)
order:  1 guardian (Brute) per relic → random rooms, ≥ MinSpawnDistanceFromStart from every start
```
- Elite chance grows with depth (15% + 5%/depth when budget allows).
- **Dread escalations** (every 4 rounds) spend a fresh mini-budget at spawner nests out of hunters' line of sight, and
  promote one random monster to Elite.
- Monster packs: a Grunt spawn places 1–3 Gloomlings on adjacent tiles (pack size from biome data).
- Biome spawn tables are `LootTableDefinition`-style weighted lists of `EnemyDefinition` per tier.

---

## 4. Event encounters — the Event Deck

Event tiles ("?") draw from a **biome event deck** (cards again — consistent board-game language). Each event card is a
small choice with a visible risk:

| Event | Choice | Outcome |
|---|---|---|
| **Wandering Merchant** | Buy 1 of 3 items with carried gold | Shop mid-run |
| **Greed Shrine** | Accept Greed | +1 chest roll, +1 damage taken this run |
| **Forge Spirit** | Burn 1 card from your deck (free) / draft 1 of 3 | Deck thinning or growth |
| **Trapped Hunter** | Free them (1 AP + fight 2 Gloomlings) | Temporary NPC ally (co-op) / bounty (Rivalry) |
| **Egg Nest** | Take the egg | Egg in bag, guardian wakes next world phase |
| **Collapsing Vault** | Sprint or take cover | Dash card or 3 damage |
| **Gambler's Altar** | Discard your hand | Draw 7, keep 5 |
| **Whispering Idol** | Shuffle a Curse into your deck | Gain a Rare card now |
| **Old Map** | Reveal | Shows hidden caches in radius 8 |

Saga chapters inject **story events** into the deck (scripted flags) — the same system carries narrative.

Architecture: `EventCardDefinition` SO (id, title, art, choices[] with effect ids & costs); `EventDeck` in Core uses the
event RNG stream; resolution goes through the effect registry → commands → events → UI.

---

## 5. Difficulty scaling

| Axis | Lever |
|---|---|
| **Depth tier** (1–5, per biome/chapter) | Enemy HP ×(1 + 0.15·(d−1)), ATK +1 per 2 tiers, elite chance, chest tiers, budget |
| **Player count** | Spawn budget ×(0.6 + 0.1·n) (more monsters, not spongier); boss HP ×(0.75 + 0.25·n) |
| **Dread clock** | Escalation every 4 rounds; collapse at max |
| **Bot difficulty** | Easy/Normal/Hard brains |
| **Saga tier** | `DifficultyTier = 1 + chapter/2` |
| **Dynamic (co-op only, subtle)** | If the party is ≥ 2 relics ahead of Dread pace, next escalation spends +2 budget; if a party wipe is imminent, the next event card is weighted toward help. Never in Rivalry |

---

## 6. Replayability modifiers — *Omens*

Omens are mutators chosen in the lobby (or rolled for the daily contract). Each is one `RulesetConfig`/settings tweak:

| Omen | Effect | Type |
|---|---|---|
| **Darkness** | Fog of war radius 3; light sources matter | Harder |
| **Gold Rush** | +50% chests, +50% spawn budget | Chaos |
| **Glass Hunters** | All HP −40%, all Strikes +1 | Faster |
| **Famine** | Hand size 4 | Harder |
| **Lucky Stars** | Luck +2 for everyone | Easier |
| **Short Fuse** | Dread max −6 | Faster |
| **Mirror Vault** | Point-symmetric map for perfect competitive fairness | Competitive |
| **Thieves' Guild** | Vault Rats ×3; they steal from chests too | Chaos |
| **Sealed Decks** | Starter decks only | Fair |

**Heat** (post-launch, for veterans): stacking Omens raises a Heat score that multiplies rewards and unlocks cosmetics.

---

## 7. Unity implementation

**Steps**
1. `MatchRunner.Build` calls `new DungeonGenerator().Generate(seed, DungeonSettings.ForPlayers(seats, depth))`.
2. `BoardView.BuildDungeon` instantiates tile prefabs (walls only where they border floor), then
   `StaticBatchingUtility.Combine` → a few draw calls.
3. Biome = a `BiomeDefinition` SO (tile prefabs per `TileType`, prop sets, spawn tables, event deck, lighting preset,
   Addressables label).
4. Props: scatter by room "tags" (pillar ring, debris corners) with the procgen RNG — decorative only, never blocking
   unless reflected in `GridMap`.

**Bottlenecks & Switch notes**
| Concern | Mitigation |
|---|---|
| Generation time | 24 attempts worst case on a 36² grid ≈ a few ms (pure C#, pooled fields) — run on the loading screen anyway |
| Instantiating ~1,000 tile objects | Spawn during the loading screen; walls only where visible; combine; consider writing a single combined mesh per biome chunk directly (`Mesh.CombineMeshes`) if instantiate time > 1 s on Switch |
| No baked lightmaps on procedural maps | Bake AO/lighting into tile vertex colours and the palette texture; one realtime directional light; light probes not needed |
| Memory | One biome resident at a time (Addressables label preload/release) |
| Fog of war | Single low-res texture (1 texel per tile) sampled in the tile shader — not per-tile GameObjects |
