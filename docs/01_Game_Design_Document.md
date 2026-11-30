# VAULTBREAKERS — Game Design Document

> **Working title.** A tactical, card-driven treasure-hunting board game in 3D, for 1–6 players on one screen.
> A spiritual successor to the late-90s console "board-game dungeon crawler" genre: original world, characters,
> names and art; shared *genre* mechanics (grid board, dual-use numbered cards, hunters racing for treasure).
> Run a trademark search on the title before you build a store page (see Production → Risks).

| | |
|---|---|
| Platforms | Windows (Steam) first, Nintendo Switch second (Switch-1 budgets as the floor, which also covers Switch 2) |
| Engine | Unity 6 LTS (use the newest 6.x LTS when you start), URP, C# |
| Players | 1–6 same-screen (humans or bots in any seat). Online is a post-launch phase |
| Session length | 20–40 min per vault run; 3–5 hour Saga acts |
| Rating target | E10+/PEGI 7 (cartoon fantasy violence) |
| Price target | $19.99 Early Access → $24.99 1.0 |

**Related docs:** [Combat & Cards](02_Combat_and_Cards.md) · [Modes, Quests, Timers & Multiplayer](03_Modes_Quests_Multiplayer.md) ·
[Technical Architecture](04_Technical_Architecture.md) · [Procedural Generation](05_Procedural_Generation.md) ·
[Production Plan](06_Production_Plan.md) · [Art Direction](07_Art_Direction.md)

---

## 1. Vision

*"Every card is a choice between going further and fighting harder."*

Up to six hunters drop into a freshly generated vault. Each turn you draw cards from **your own deck**. Every card
can be played for its **action** (strike, guard, counter, dash, trick) **or** face-down for **movement equal to its
number**. The relic is 14 tiles away and your best card is a 6-Strike… do you run, or keep it for the hunter who's
about to jump you? Grab treasure, survive the monsters, and get out before the **Dread clock** collapses the vault.

### Design pillars (and what each one forbids)

| Pillar | Means | Therefore we will NOT… |
|---|---|---|
| **1. The board-game table** | Readable state, countable numbers, decks you can track, turns you can follow from the couch | …add real-time elements, hidden dice math, or 3-digit damage numbers |
| **2. Strategic treasure hunting** | Loot is the objective *and* the risk: carrying it slows you, attracts thieves, spills on KO | …make combat the only path to victory |
| **3. Tactical, dual-use cards** | Movement vs action tension on every card; reactions on other players' turns | …give movement for free or let one card type dominate |
| **4. Fresh every run** | Seeded procgen + fairness pass, event deck, mutators | …ship hand-made levels as the main content |
| **5. Easy to learn, hard to master** | 5 card types, 2 AP, one-line combat rule; depth from positioning, reads and deck building | …add a mechanic that needs a tooltip to understand basic play |
| **6. Runs great on Switch** | 30 fps locked handheld from day one; budgets enforced in every milestone | …adopt a tech that we haven't profiled on target hardware |

### Audience
- **Primary:** friends/families who want a couch board game with more tactics than a party game (Mario-Party-adjacent
  social energy, Into-the-Breach-adjacent clarity).
- **Secondary:** solo roguelite deck-builder players (Saga mode + bots).

---

## 2. Core Gameplay Loop

```
          ┌───────────────────────── META LOOP (hub, between runs) ─────────────────────────┐
          │  Bulletin board → pick contract/mode → equip & tune deck → hatch eggs → upgrade  │
          └───────────────▲───────────────────────────────────────────────────┬─────────────┘
                          │ gold, shards, items, eggs, XP, story flags         │ party + loadout
          ┌───────────────┴──────────── RUN LOOP (one vault, 12–25 rounds) ────▼─────────────┐
          │  Explore → find chests/caches/relics → fight or flee → bank at exit → escape       │
          │                 Dread clock ticks every round; danger escalates                     │
          └───────────────▲───────────────────────────────────────────────────┬─────────────┘
                          │                                                    │
          ┌───────────────┴──────────── TURN LOOP (30–90 s) ───────────────────▼─────────────┐
          │  Status tick → draw to 5 → spend 2 AP: move (card) / strike (card) / skill / interact│
          │  → unused AP becomes Brace (shield) → other players react with cards on your hits  │
          └───────────────────────────────────────────────────────────────────────────────────┘
```

### Round structure
1. **Hunter turns** in seat order. The first seat rotates every round (fairness in competitive play).
2. **World phase:** monsters act (utility AI), hazards tick, events resolve, **Dread +1**. Every 4 Dread: an
   escalation: the vault refills toward its starting monster count + 2 per wave, and one monster is promoted to
   Elite (implemented, toggle in lobby; corridor collapses are still design-only). At Dread max, by
   lobby option, either the vault collapses or **overtime Pursuers** drop in to hunt relic holders, with sudden death
   (the Rivalry default; see [doc 09](09_Overtime_Pursuers_and_Bots.md)).

### A turn
| Step | Rule |
|---|---|
| Start | Status effects tick (Poison, Burn, Regen…). Stunned = 0 AP this turn |
| Draw | Draw up to **5** (hand limit 7). Empty draw pile → shuffle discard back in |
| Act (2 AP) | **Move**: play any card face-down, move ≤ its pips (terrain costs). **Strike**: play a Strike on a target in range. **Skill**: class skill (AP + cooldown). **Interact**: pick up / open / bank / revive. **Item**: use a consumable |
| End | Each unused AP → 1 **Brace** (Shield) until your next turn (max 3). Discard down to 7 |

Passing is a real decision, not wasted time — that's what keeps slow, cautious play viable.

---

## 3. Hunter Classes

Six launch classes, each a distinct relationship with **movement, loot, and reactions**. Numbers are starting values
(Level 1). See [Combat](02_Combat_and_Cards.md) for how stats interact with card pips.

| Class | Role | HP | ATK | DEF | AGI | Range | Carry | Passive | Deck identity |
|---|---|---|---|---|---|---|---|---|---|
| **Vanguard** | Tank / protector | 28 | 1 | 1 | 0 | 1 | 3 | *Bulwark* — Guard cards +1 pip | Guard-heavy, few Dashes; wins by outlasting |
| **Duelist** | Melee skirmisher | 26 | 2 | 1 | 2 | 1 | 3 | *Riposte* — winning a Counter draws a card | Counter-heavy; punishes attackers |
| **Ranger** | Ranged control | 30 | 2 | 1 | 2 | 3 | 3 | *Steady Aim* — Strike +1 if you haven't moved this turn | Strikes + trap Tricks; −1 pip when attacking adjacent |
| **Arcanist** | Area / elements | 26 | 2 | 0 | 1 | 2 | 2 | *Conduit* — elemental terrain interactions are amplified | Tricks that combo with water/lava/rubble |
| **Delver** | Treasure specialist | 30 | 1 | 1 | 1 | 1 | 5 | *Treasure Sense* — hidden caches within 4 tiles are visible; +1 Luck | Dash-heavy; draw/AP tricks; the egg finder |
| **Mender** | Support | 26 | 0 | 1 | 1 | 2 | 3 | *Lifebond* — healing an ally heals you 1 | Guards + healing Tricks; in Rivalry, a sustain duelist |

*Delver AGI was lowered 2 → 1 after the Rivalry simulations ([doc 08 §6](08_Rivalry_End_Condition_Evaluation.md#6-class-balance-follow-up-delver)), then HP raised 26 → 30 once Dread waves were in ([doc 10 §3](10_Dread_Waves_and_Balance_Round.md#3-delver-re-tune)). Implementation status of all content: [doc 11](11_Content_Catalog.md). Vanguard, Ranger and Arcanist stats and Shield Bash (Stun → Daze) were re-tuned in the full-roster pass ([doc 12](12_Full_Roster_Balance.md)).*

Post-launch class candidates: **Tinkerer** (deployable turrets), **Beastcaller** (familiar-focused: two familiar slots).

### Skills
Each class has 3 skills, unlocked at Lv 1 / 5 / 10. Skills cost AP and have cooldowns **in rounds** (shown as pips on
the portrait). Skills never cost cards — they're the reliable baseline your deck plays around.

| Class | Lv 1 | Lv 5 | Lv 10 | Signature card (1 per deck) |
|---|---|---|---|---|
| Vanguard | **Shield Bash** (1 AP, CD 3): adjacent, Strike 3 + Stun | **Rally** (1 AP, CD 4): allies within 2 gain Shield 2; monsters within 2 must target you | **Fortress** (2 AP, CD 5): Root self, Shield 6, reflect 1 per hit | *Unbreakable* — Guard 6 (Rare). Perfect guard reflects 2 |
| Duelist | **Lunge** (1 AP, CD 2): move 2 in a line then Strike with a card | **Flurry** (1 AP, CD 4): play two Strikes as one; pips summed −2 | **Feint** (0 AP, CD 3): your next Counter this round +2 | *Crossing Blades* — Counter 5 |
| Ranger | **Snare** (1 AP, CD 3): trap a tile within 3: Root 2 | **Volley** (2 AP, CD 5): 3×3 at range 3, Strike −2 to all | **Hawk Eye** (1 AP, CD 4): reveal fog radius 6, Mark one target | *Pinning Shot* — Strike 4 + Root 1 |
| Arcanist | **Ember Burst** (1 AP, CD 3): 3-tile cone, Burn 2 | **Frost Lock** (1 AP, CD 4): Slow + Root 1, freezes water into floor | **Blink** (1 AP, CD 4): teleport up to 4, ignores terrain & zone of control | *Chain Spark* — Trick 5: Strike that jumps to 2 adjacent units at −2 (+1 jump on water) |
| Delver | **Dig** (1 AP, CD 2): loot an adjacent hidden cache (egg chance) | **Pickpocket** (1 AP, CD 4): steal 1 random carried item from an adjacent hunter (Rivalry) or a monster's drop | **Smoke Bomb** (1 AP, CD 5): Dash 4 ignoring zone of control, leave Blind smoke | *Lucky Find* — Trick 2: draw 2; if either is a Dash, +1 AP |
| Mender | **Mend** (1 AP, CD 2): heal 6 at range 2 | **Ward** (1 AP, CD 3): cleanse + Shield 3 | **Sanctuary** (2 AP, CD 6): 3×3 zone: Regen; in Rivalry no Strikes into it for 1 round | *Second Wind* — Guard 4: on perfect guard heal 3 |

Implementation: `SkillDefinition` ScriptableObjects (`Assets/_Project/Scripts/Data/Definitions.cs`) +
an effect registry (see [Combat §8](02_Combat_and_Cards.md#8-skills-cooldowns--the-effect-registry)).

---

## 4. Progression

Three layers, each with a clear job:

| Layer | Persists | Job | Contents |
|---|---|---|---|
| **In-run** | This vault only | Moment-to-moment escalation | Drafted cards (pick 1 of 3 at shrines), temporary buffs, consumables, carried loot |
| **Hunter** | Per character | Mastery & identity | Level 1–20, skills, perks, equipment, custom deck, familiar bond |
| **Account** | Profile | Breadth & goals | Class unlocks, Card Library (pool for deck building), hub upgrades, Saga progress, cosmetics |

### Hunter levels (1–20)
| Level | Unlock |
|---|---|
| Every level | +1 max HP |
| 1 / 5 / 10 | Skills 1 / 2 / 3 |
| Every 2 levels | Deck budget +2 (30 → 50 at Lv 20) — *options, not raw power* (see deck rules) |
| 3, 7, 12, 16, 20 | **Perk choice** — 1 of 2 (e.g. Vanguard Lv 7: "Rally also cleanses" vs "+1 Carry") |

XP curve: `XP(L→L+1) = 100 + 60·L^1.4`. Target: Lv 10 in ~8 hours of play, Lv 20 in ~30 hours with one hunter.

### Level Sync (Rivalry)
Competitive matches normalize every hunter to **Lv 10 stats, deck budget 40, item level cap 10**. Perks and
skills stay (they are sidegrades). Friends with 2 hours and 40 hours can play the same match fairly.

### Account / hub (the *Waystation*)
| Building | Upgrade levels | Unlocks |
|---|---|---|
| **Bulletin Board** | 3 | More contracts, daily seeded contract, bounty board |
| **Forge** | 5 | Item upgrades (+1…+5), reforging one affix, salvaging |
| **Card Library** | 5 | Buy cards into the account pool; card removal service |
| **Hatchery** | 4 | Incubation slots (1→4), essence feeding, bond training |
| **Outfitter** | 3 | Consumables shop, cosmetic dyes |

---

## 5. Equipment

Slots: **Weapon · Armor · Trinket · Trinket · Familiar**.

**The core rule: gear changes your deck.** Weapons add 2–3 cards, armor 1–2, trinkets 0–1, familiars 2. These cards
sit *outside* the deck-building budget (so finding a great weapon feels great) but are bounded by item level and rarity
(so it can't break the game). Unequip → the cards leave.

| Rarity | Affixes | Granted card quality | Drop color |
|---|---|---|---|
| Common | 0 | 2–3 pips | grey |
| Uncommon | 1 | 3–4 pips | green |
| Rare | 2 | 3–5 pips, may carry an effect | blue |
| Epic | 2 + 1 unique | 4–5 pips + effect | purple |
| Legendary | 1 unique power + 2 | 5–6 pips signature-tier effect | orange |
| Cursed (any tier) | +1 extra affix | adds a **Curse card** to your deck (dead card, exhausts when played) | sickly green outline |

**Stat budget per item:** `budget = 2 + floor(iLvl / 5) + rarityIndex`. Costs: ATK 2, DEF 2, AGI 3, +3 HP 1, +1 Carry 2,
+1 Luck 1. The generator spends the budget on the slot's allowed stats, then affixes. One formula = predictable balance.

Examples:
| Item | Slot | Grants | Stats |
|---|---|---|---|
| Rusted Pike (C, iLvl 1) | Weapon | Strike 3, Strike 2 | ATK +1 |
| Tidecaller's Bow (R, iLvl 8) | Weapon | Strike 4 (*Soak*: target counts as on Water), Strike 3, Dash 3 | ATK +1, AGI +1 |
| Vaultwarden Plate (E, iLvl 14) | Armor | Guard 5 (*Brace +1 on perfect*) | DEF +2, HP +6, *Unique: first hit each round −1* |
| Greedstone (Cursed U) | Trinket | Curse card | Luck +2, Carry +1 |

No durability, no repair costs (friction, not fun). Upgrades at the Forge: +1 per level to the primary stat;
cost `100·1.6^n` gold + `2^n` shards.

---

## 6. Eggs & Familiars (optional loot → equippable companions)

**Fantasy:** you crack open a hidden cache and find a warm, faintly glowing egg. Now you have a problem — it's
fragile, it takes a bag slot, and the Delver next to you has *Pickpocket*.

### Discovery
| Source | Egg chance | Notes |
|---|---|---|
| Hidden caches (revealed by Dig / Hawk Eye / Treasure Sense) | 8%, pity ×1.25 per miss, hard pity 12 | Primary source; rewards exploration |
| Egg Nest event tile | 1 egg, but wakes a guardian | Risk/reward event |
| Mire Matriarch boss | 100% | Signature egg family |
| Other bosses | 25% | Boss-themed egg family |
| Rivalry: stolen from another hunter | — | Eggs drop on KO like any loot |

### Carrying (risk/reward)
- **Relics always fit:** picking up a relic with a full bag swaps out your least valuable non-relic item onto the floor.
- An egg occupies **1 bag slot**, worth 0 points in Rivalry scoring (it's for *you*, not the scoreboard) — so carrying it
  out is a real trade-off against relic space.
- Takes damage? No — eggs never break (frustration). But they **spill on KO** like other loot.

### Hatching (hub)
- Banked eggs go to the **Hatchery**. Progress +1 per completed run (+1 bonus if the egg's element matches the biome).
  Steps to hatch: 2–5 depending on family.
- **Feed elemental essences** (salvaged from items) to steer the outcome: each essence point adds weight to outcomes of
  that element. Hatch result is seeded at discovery → deterministic, no save-scumming.
- Code: `Assets/_Project/Scripts/Core/Familiars/Familiars.cs` (`EggInstance`, `Hatchery.Hatch`).

### Familiars (equip in the Familiar slot)
Each familiar provides:
1. **Passive stat bonus** (small: +1 DEF, +1 Carry, +3 HP…) that grows at Lv 5 and 10.
2. **One active ability** with a cooldown (0 AP — familiars act *for* you, but only once per cooldown).
3. **Two familiar cards** added to your deck (outside budget, like gear).
4. **Bond**: grows by finishing runs together; Bond 3 unlocks **evolution** (branching by dominant fed element).

Familiars perch on the hunter (no separate board unit): zero extra pathfinding/AI cost on Switch, zero clutter on a
6-player board.

| Egg family | Possible hatches (element) | Example familiar kit |
|---|---|---|
| Wyrmling egg | Emberling (Ember), Tidepup (Tide), Galewing (Gale) | **Emberling**: +1 ATK; active *Cinder Puff* (Burn 1 adjacent, CD 3); cards: Strike 3 Burn, Dash 2 |
| Mossback egg | Pebblet (Stone), Bogling (Tide) | **Pebblet**: +1 DEF; active *Harden* (Shield 3, CD 4); cards: Guard 4, Guard 2 |
| Lanternmoth egg | Glimmer (Spark), Duskwing (Umbra) | **Glimmer**: +1 Luck; active *Seek* (reveal caches radius 5, CD 4); cards: Trick 1 Scan, Dash 3 |
| Mire egg (boss) | Matriarch's Brood (Tide/Umbra) | **Brood**: +4 HP; active *Spawnling* (summon a 1-HP decoy, CD 5); cards: Counter 4, Trick 2 |

Competitive guardrail: in Rivalry with Level Sync, familiar level is capped at 5 and evolutions use their base form stats.

---

## 7. Loot Tables

Weighted, nestable tables (`Assets/_Project/Scripts/Core/Loot/LootTable.cs`, authored as `LootTableDefinition` assets).
**Luck reshapes, never invents:** `weight × (1 + luck × rarityIndex × 0.5)`.

### Rarity distribution by chest tier (base weights, Luck 0)
| Tier | Common | Uncommon | Rare | Epic | Legendary |
|---|---|---|---|---|---|
| T1 (near start) | 60 | 30 | 9 | 1 | 0 |
| T2 (mid vault) | 40 | 35 | 20 | 4.5 | 0.5 |
| T3 (deep/guarded) | 20 | 35 | 30 | 12 | 3 |
| Boss | 0 | 20 | 45 | 28 | 7 |

### Example: `Chest_T2` (2 rolls)
| Entry | Kind | Weight | Count | Notes |
|---|---|---|---|---|
| Gold_T2 | Gold | 400 | 15–30 | ×(1 + 0.35·(depth−1)) |
| Weapons_T2 | Table | 180 | 1 | nested by rarity |
| Armor_T2 | Table | 150 | 1 | |
| Trinkets_T2 | Table | 120 | 1 | |
| Consumables | Table | 250 | 1–2 | potions, bombs, keys |
| Essence | Item | 150 | 1–3 | hatchery feed |
| Nothing | Nothing | 50 | — | empty chests make full ones feel good |

### Example: `HiddenCache`
| Entry | Weight | Notes |
|---|---|---|
| Egg (family by biome) | 80 | `PityKey = "egg"`; hard pity 12 |
| Trinkets_T3 | 200 | |
| Relic Shards ×3–6 | 400 | |
| Gold_T3 | 320 | |

### Monster drops
Grunts: 30% gold, 5% consumable. Brutes: 60% gold, 20% Table_T2. Elites: 100% Table_T2 + 25% T3. Vault Thief: drops
everything it stole + 1 roll on T3.

---

## 8. Economy

| Currency | Earned from | Spent on | Design role |
|---|---|---|---|
| **Gold** | Banked loot value, contract rewards, selling | Forge, Card Library, consumables, respec | Main soft currency |
| **Relic Shards** | Salvaging items, relic bonuses, caches | Forge upgrades, rerolls, Legendary crafting | Gates power progression |
| **Elemental Essence** (×6) | Salvage by element, biome nodes | Hatchery feeding & evolutions | Steers familiars; links gear & eggs |

### Faucets & sinks (targets per run at depth tier d)
| | d1 | d2 | d3 | d4 |
|---|---|---|---|---|
| Gold income (avg, banked + rewards) | 150 | 260 | 400 | 560 |
| Shard income | 4 | 7 | 11 | 16 |
| Item drops kept | 2–3 | 3 | 3–4 | 4 |

| Sink | Cost formula |
|---|---|
| Forge +n | `100·1.6^n` gold + `2^n` shards (n = 1…5) |
| Card Library purchase | 50 / 120 / 300 / 700 / 1500 by rarity |
| Card removal (deck thinning in-run at shrines) | 75 gold, +25 per use that run |
| Respec perks | 200 gold |
| Consumable | 30–80 gold, scales with depth |

### Pacing targets (validate with telemetry in Early Access)
- First Forge upgrade after run 2. New class unlock every ~5 hours. Full Card Library ~60 hours. 
- **Sell value** `= 10 × 1.5^rarity × (1 + iLvl/10)`; selling is always worse than salvaging *if* you need shards.

### Mode-specific rules
- **Rivalry rewards are normalized**: winner 100%, others 60% + per-relic bonus. Losing still progresses; no incentive to
  farm weak friends. Banked *in-match* loot is a scoreboard — players keep a reward bundle, not the opponents' loot.
- **Expedition:** shared pool split evenly; failure keeps 40% of banked value.
- **Saga:** shared stash + chapter rewards; failure keeps everything banked and retries the chapter.

---

## 9. Enemy Archetypes

All monsters attack using the shared **World Deck** (1–6 Strikes, two of each) — players can count what's left, which
keeps monster damage swingy *but trackable*: a board-game feel without dice.

| Archetype | Example | HP / Move / Range | Behaviour (utility weights) | Why it exists |
|---|---|---|---|---|
| Grunt | **Gloomling** | 6 / 3 / 1 | Packs of 2–3; approach nearest | Teaches basics, fodder for skills |
| Brute | **Husk Brute** | 18 / 2 / 1, Guard 2 | Slow, hits +1, knockback | Blocks corridors; "go around or commit" |
| Skirmisher | **Skitter** | 8 / 5 / 1 | Prefers wounded targets, flanks, retreats | Punishes isolated hunters |
| Ranged | **Bile Spitter** | 7 / 2 / 3 | Keeps distance, Poison | Forces approach decisions |
| Caster | **Hexweaver** | 10 / 2 / 2 | **Shuffles Curse cards into hunter decks**; buffs allies | Attacks your *deck*, not just HP |
| Ambusher | **Coffer Mimic** | 12 / 0→3 / 1 | Disguised as a chest; steals 1 bag item on reveal | Risk on every chest |
| Thief | **Vault Rat** | 9 / 4 / 1 | High loot greed; grabs floor loot and flees to burrows | Creates chases; drops all on death |
| Sentinel | **Wardstone** | 14 / 0 / 4 (lines) | Immobile; fires down rows/columns | Area denial around relics |

**Elite affixes** (from Dread escalations and depth): Armored (+2 DEF), Swift (+2 move), Vampiric (heals on hit),
Volatile (explodes 3×3 for 2 on death), Warded (ignores first status), Hoarder (extra loot roll).

**Scaling:** HP `× (1 + 0.15·(depth−1))`, ATK `+1 per 2 depth tiers`. Co-op adds enemy *count* via spawn budget
(`× (0.6 + 0.1·players)`), not HP inflation — more targets, not sponges.

---

## 10. Boss Encounters

Rules for every boss:
1. **Telegraphs one round ahead** — threatened tiles are marked during the hunters' turns. Readable on a TV and on
   handheld. Bosses never "gotcha".
2. **Phases at 66% and 33%** with a visual/arena change.
3. **HP** `= base × (0.75 + 0.25·players)` in co-op; fixed in Rivalry.
4. **Breaking** a boss's posture (specific condition per boss) gives the party one free round.
5. Rivalry twist: the boss is a **third party**. It guards the final relic and its aggro prefers the **score leader** — a
   built-in catch-up mechanic. Last hit earns a bonus relic shard.

| Boss | Arena | Signature mechanic | Phases | Break condition | Drops |
|---|---|---|---|---|---|
| **The Lantern Warden** (Act 1) | Pillared crypt | Sweeping light beams along telegraphed rows; pillars block | P2 lamps die → fog of war; P3 summons Gloomlings each round | Extinguish 3 braziers (Interact) | T3 + 25% Lanternmoth egg |
| **Mire Matriarch** (Act 1 alt) | Swamp, spreading water | Lays egg sacs that hatch adds every 2 rounds; water spreads, conducts Shock | P2 submerges (untargetable 1 round in 3); P3 frenzy | Destroy all egg sacs in a phase | **Guaranteed Mire egg** |
| **Tithe Engine** (Act 2) | Clockwork foundry, conveyor tiles | Steals carried loot from adjacent hunters into its "vault" | P2 turret arms (range 4 lines); P3 **cracks open: spills everything** — Rivalry scramble | Jam 2 gears with Trick cards | Everything it stole + Boss table |
| **Cinder Wyrm** (Act 2) | Lava fissures, high ground | Flies (untargetable) on alternate rounds, breath cones; tail knockback into lava | P2 fissures widen each round; P3 grounded, enraged | Hit it from high ground 3 times | T3 + Wyrmling egg 25% |
| **The Hollow Crown** (Act 3 finale) | Collapsing throne room | **Copies the last card each player played into its own deck** — your habits become its weapons | P2 arena loses outer ring each round; P3 mirrors class skills | Make it draw 3 Curses (from Hexweaver adds) | Legendary guaranteed, Saga ending |

---

## 11. Quests — summary
Full detail in [03_Modes_Quests_Multiplayer.md](03_Modes_Quests_Multiplayer.md). Three quest sources:
**Bulletin contracts** (rotating, seeded daily), **Saga chapters** (persistent story), and **in-run events/secret bounties**.

## 12. Multiplayer — summary
Same-screen 1–6 at launch; per-seat controllers; bots fill any seat; optional decision timers; hidden-hand "peek" in
Rivalry. Online (Steam, host-authoritative command relay) is a post-1.0 phase that the deterministic command architecture
already supports. Detail in [03_Modes_Quests_Multiplayer.md](03_Modes_Quests_Multiplayer.md).
