# Content Catalog: Classes, Items, Familiars, Monsters & Art Theme

> **Update (balance round 5, [doc 12](12_Full_Roster_Balance.md)):** all six classes are now ✅ playable, with passives,
> skills and card effects (Tricks are real actions). Hidden caches with **eggs**, **gear** (stats + cards) and
> **familiars** (passive + cards + 0-AP active) are wired into matches. Re-tuned since this catalog was written:
> - Vanguard 28 HP / DEF 1; Shield Bash now **Dazes** (−1 AP) instead of Stunning;
> - Ranger 30 / ATK 2 / DEF 1; Arcanist 26 HP;
> - Glimmer's Seek also draws a card; Brood's active is *Mire Grasp* (Root 1 + Slow 2).
>
> Rivalry defaults to the **Cards & actives** equipment rule. The sections below describe the state before that round,
> except where noted.

An honest inventory of what exists **today**, separated from what is designed but not built.

| Status | Meaning |
|---|---|
| ✅ **Playable** | Implemented in code, used by matches and covered by tests or simulations |
| 🧩 **System only** | The code system exists and is tested, but no content uses it in matches yet |
| 📝 **Designed** | Specified in the design docs; no code yet |

---

## 1. Hunter classes

### 1.1 Playable now (✅): Vanguard and Delver
Defined in `Assets/_Project/Tests/EditMode/SimulationKit.cs` (the game will load the same numbers from
`ClassDefinition` assets).

| | **Vanguard** (tank / protector) | **Delver** (treasure specialist) |
|---|---|---|
| HP / ATK / DEF / AGI | 34 / 1 / 2 / 0 | **30** / 1 / 1 / **1** *(tuned from 26 HP / 2 AGI, docs 08 & 10)* |
| AP / Carry / Range | 2 / 3 / 1 | 2 / 5 / 1 |
| Deck (26) | 8 Strike (2,2,2,3,3,3,5,5) · 7 Guard (3,3,3,4,4,5,5) · 2 Counter 4 · 3 Dash 3 · 5 Trick (1,1,2,2,2) · Signature *Unbreakable* (Guard 6) | 6 Strike (2,2,2,4,4,4) · 4 Guard (2,2,4,4) · 2 Counter 3 · 7 Dash (3,3,3,4,4,5,5) · 6 Trick (1,1,1,2,2,2) · Signature *Lucky Find* (Trick 2) |
| Skill 1 | **Shield Bash**: 1 AP, cooldown 4. Adjacent enemy takes 2 + ATK − DEF (min 1, unblockable) and is **Stunned** (loses next turn's AP) | **Pickpocket**: 1 AP, cooldown 4. Steal a random item, relics included, from an adjacent rival hunter (Rivalry only) |
| Skill 2 | **Rally**: 1 AP, cooldown 4. **Shield 2** on self and allies within 2 until their next turn | **Smoke Bomb**: 1 AP, cooldown 5. Vanish to a tile up to 4 away (ignores zone of control); adjacent enemies left behind are **Blinded** (Strike −2) |
| Measured balance (default rules, 3 / 4 / 6 players) | 116 / 112 / 109% of fair share | 84 / 88 / 91% |

**Known gaps in the playable kits:**
- Class **passives** (Bulwark, Treasure Sense) aren't implemented.
- The Lv-10 skills (Fortress, Dig) aren't implemented.
- **Signature and Trick card effects aren't implemented.** The cards carry an `EffectId`, but nothing resolves it yet,
  so in practice Tricks and signatures are movement or plain numbers.

### 1.2 Designed classes (📝)
Full kits are in [GDD §3](01_Game_Design_Document.md#3-hunter-classes).

| Class | Role | HP / ATK / DEF / AGI · Range · Carry | Passive | Skills (Lv 1 / 5 / 10) | Signature |
|---|---|---|---|---|---|
| Duelist | Melee skirmisher | 26 / 2 / 1 / 2 · 1 · 3 | *Riposte*: winning a Counter draws a card | Lunge · Flurry · Feint | Crossing Blades (Counter 5) |
| Ranger | Ranged control | 24 / 1 / 0 / 2 · 3 · 3 | *Steady Aim*: +1 Strike if you haven't moved | Snare · Volley · Hawk Eye | Pinning Shot (Strike 4 + Root) |
| Arcanist | Area / elements | 22 / 2 / 0 / 1 · 2 · 2 | *Conduit*: terrain interactions amplified | Ember Burst · Frost Lock · Blink | Chain Spark (Trick 5) |
| Mender | Support | 26 / 0 / 1 / 1 · 2 · 3 | *Lifebond*: healing allies heals you 1 | Mend · Ward · Sanctuary | Second Wind (Guard 4) |
| Tinkerer *(post-launch)* | Turrets | — | — | — | — |
| Beastcaller *(post-launch)* | Two familiar slots | — | — | — | — |

---

## 2. Items & loot

### 2.1 What exists
| Thing | Status | Notes |
|---|---|---|
| **Relics** (3 per map) | ✅ | Value 100. The Rivalry objective. They spill on KO, can be pickpocketed, are reclaimed by Reclaimers, and swap out trinkets when your bag is full |
| **Chest treasure** `treasure_t1/t2/t3` | ✅ | Value 15 / 30 / 45 by depth tier; counts for collapse tie-breaks and banking |
| Loot tables with luck and pity | 🧩 | `LootTable`, `PityTracker` (tested: egg pity guarantee) |
| `ItemDefinition` asset (slot, rarity, item level, stat bonus, **granted cards**, cursed flag) | 🧩 | Schema only; zero item assets authored |
| Equipment-granted cards in matches | 🧩 | `HunterSetup.EquipmentCards` → shuffled into the deck by `MatchFactory`; nothing populates it yet. Item **stat** bonuses aren't applied yet |
| Consumables, Forge, salvage, shops | 📝 | GDD §5, §8 |

### 2.2 Designed equipment system (📝)
- **Slots:** Weapon · Armor · Trinket · Trinket · Familiar.
- **Core rule:** *gear changes your deck*. Weapons add 2–3 cards, armor 1–2, trinkets 0–1, familiars 2. These sit
  outside the deck-building budget.
- **Stat budget per item:** `2 + floor(item level / 5) + rarity index`. Costs: ATK 2, DEF 2, AGI 3, +3 HP 1, +1 Carry 2,
  +1 Luck 1.

| Rarity | Affixes | Granted card pips | Notes |
|---|---|---|---|
| Common | 0 | 2–3 | |
| Uncommon | 1 | 3–4 | |
| Rare | 2 | 3–5, may have an effect | |
| Epic | 2 + 1 unique | 4–5 + effect | |
| Legendary | Unique power + 2 | 5–6, signature-tier effect | |
| Cursed (any tier) | +1 | Adds a **Curse** card (dead card, exhausts when played) | |

**Example items:**

| Item | Slot | Grants | Stats / effect |
|---|---|---|---|
| Rusted Pike (Common, iLvl 1) | Weapon | Strike 3, Strike 2 | ATK +1 |
| Tidecaller's Bow (Rare, iLvl 8) | Weapon | Strike 4 (*Soak*: target counts as standing in water), Strike 3, Dash 3 | ATK +1, AGI +1 |
| Vaultwarden Plate (Epic, iLvl 14) | Armor | Guard 5 (+1 Brace on perfect guard) | DEF +2, HP +6; first hit each round −1 |
| Greedstone (Cursed Uncommon) | Trinket | Curse card | Luck +2, Carry +1 |

No durability or repairs. Forge upgrades cost `100·1.6^n` gold + `2^n` shards.

---

## 3. Eggs & pet familiars

### 3.1 What exists (🧩, system only)
`Assets/_Project/Scripts/Core/Familiars/Familiars.cs`, plus `EggDefinition` / `FamiliarDefinition` assets:

| Piece | Behaviour (tested) |
|---|---|
| `EggInstance` | Seeded at discovery, so the hatch result is deterministic (no save-scumming). Tracks progress and 6 elemental affinities |
| Feeding | `Feed(element, amount)`: each point adds +25 weight to hatch outcomes of that element (measured: feeding 8 Ember turns a 50/50 egg into ~75% Ember) |
| `Hatchery.Hatch` | Weighted pick among the egg family's outcomes once progress ≥ steps-to-hatch |
| `FamiliarInstance` | Levels 1–10 (`XP = 40 + 15·L²`), Bond counter, cooldown; passive grows +1 to its main stat at Lv 5 and Lv 10 (HP passives +3 each) |
| Egg drops | Loot-table entries with `PityKey "egg"`: chance rises 25% per miss, guaranteed by miss 12–25 |

**Not yet wired:** eggs don't drop in matches, hatching has no hub UI, and familiar passives and actives aren't applied
in matches. `HunterSetup.FamiliarCards` can already shuffle familiar cards in.

### 3.2 Designed egg families & familiars (📝)
Eggs are rare loot (8% from hidden caches with pity, egg-nest events, guaranteed from the Mire Matriarch boss). They take
a bag slot, spill on KO, and hatch in the hub after 2–5 runs. Every familiar gives:
1. a **passive**;
2. a **0-AP active ability** with a cooldown;
3. **two cards** added to your deck;
4. **evolution at Bond 3**, which branches by dominant fed element.

| Egg family | Hatches (element) | Example familiar kit |
|---|---|---|
| **Wyrmling** | Emberling (Ember) · Tidepup (Tide) · Galewing (Gale) | **Emberling**: +1 ATK. *Cinder Puff* (Burn 1 to adjacent enemies, cooldown 3). Cards: Strike 3 (Burn), Dash 2 |
| **Mossback** | Pebblet (Stone) · Bogling (Tide) | **Pebblet**: +1 DEF. *Harden* (Shield 3, cooldown 4). Cards: Guard 4, Guard 2 |
| **Lanternmoth** | Glimmer (Spark) · Duskwing (Umbra) | **Glimmer**: +1 Luck. *Seek* (reveal caches within 5, cooldown 4). Cards: Trick 1 (Scan), Dash 3 |
| **Mire** (boss egg) | Matriarch's Brood (Tide / Umbra) | **Brood**: +4 HP. *Spawnling* (summon a 1-HP decoy, cooldown 5). Cards: Counter 4, Trick 2 |

Familiars perch on the hunter (no extra board unit), which costs no pathfinding or AI time on Switch. Competitive guardrail:
with Level Sync, familiars are capped at Lv 5 and use base-form stats.

---

## 4. Monsters, bosses & the Reclaimers

| Unit | Status | Stats / behaviour |
|---|---|---|
| Grunt tier (placeholder *Gloomling*) | ✅ | 6 HP, Move 3. Utility AI: approach and attack, prefers wounded or loot-carrying hunters |
| Brute tier (placeholder *Husk Brute*) | ✅ | 18 HP, ATK 1, DEF 1, Guard 2, Move 2. One guards each relic (never in a doorway) |
| Elite tier | ✅ | 30 HP, ATK 2, Move 3 (initial spawns) |
| Wave Elites | ✅ | Promotion: +50% HP, +1 ATK, +1 Move |
| **The Reclaimers** (overtime) | ✅ | 30 HP, ATK 4, DEF 1, Guard 2, Move 6, **2 attacks per world phase**; 1 + players/3 drop near the relic leader, reinforcements every 3 rounds; KO'd carriers' relics are re-hidden far away |
| World Deck | ✅ | Shared monster strike deck: two each of 1–6, so players can count what's left |
| Named archetypes: Skitter, Bile Spitter, Hexweaver (curses your deck), Coffer Mimic, Vault Rat (thief), Wardstone | 📝 | GDD §9 |
| Bosses: Lantern Warden, Mire Matriarch, Tithe Engine, Cinder Wyrm, Hollow Crown | 📝 | GDD §10 (telegraphed attacks, 3 phases, break conditions) |

---

## 5. Art theme (📝 designed; no art assets exist yet)
Full spec in [07_Art_Direction.md](07_Art_Direction.md).

**Style statement:** *a lacquered toy-box adventure*. Stylized low-poly 3D, flat-shaded with soft gradients,
anime-inspired hunters with big readable silhouettes, warm torchlit vaults against cool shadows.

| Area | Direction |
|---|---|
| Characters | About 4.5 heads tall (stylized, not chibi). Anime eyes swappable by texture for expressions. Every class identifiable as a 64-px silhouette. Shape language: Vanguard square/tower shield, Delver rounded with backpack and lantern, Duelist triangles, Ranger asymmetric hood, Arcanist circles and rings, Mender soft curves and a bell staff. Six fixed, colour-blind-safe seat colours |
| Rendering | Toon shader: 2-band ramp + rim light. Inverted-hull outlines on characters only. One shared 256² **palette texture** for all environments (a few draw calls per board; reskin a biome by swapping the palette) |
| Biomes | Sunken Crypt (amber vs blue-grey, pillars, braziers) · Fungal Mire (teal/magenta glow, water conducts Shock) · Clockwork Foundry (copper, conveyors) · Ember Depths (lava, collapsing floors) · Hollow Court (faded gold and violet void, floating tiles) |
| UI | Tabletop feel: cards look like physical cards, numbers first. Each card type has colour + shape + icon (Strike ▲ red, Guard ■ green, Counter ◆ purple, Dash ➤ blue, Trick ● gold). Mode accent colours: Rivalry crimson, Expedition teal, Saga gold |
| Reclaimers | Faceless wardens in chain-wrapped robes swinging hourglass censers; arrive through a sand-portal VFX with a siren sting |
| Switch budgets | Hunters 3–5k tris (LOD1 1.5–2.5k), grunts 1–2k, bosses 8–15k; ≤ 150k visible tris handheld; ≤ 40 bones per character, 2 weights per vertex |

---

## 6. What to build next (content)
1. Implement **Trick/signature card effects** and **class passives**: cheap, and the biggest gap in the playable kits.
2. Add the **four remaining classes** to the sim and re-run all evaluations.
3. Author ~12 starter **items**. Wire equipment cards and stats into `HunterSetup`, then add gear to the sim with Level Sync on.
4. Turn on **egg drops** in matches (hidden caches) and apply familiar passives, actives and cards. Then simulate the
   familiar slot's balance impact.
5. Art: the style-frame milestone (one hunter + crypt tile set) to validate the palette workflow on Switch.
