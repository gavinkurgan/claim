# Hard Bot Look-Ahead, Familiar Colors & Design Q&A

## 1. Hard bot: one-turn look-ahead

**How it works** (`Core/AI/LookaheadPlanner.cs`, used by `BotDifficulty.Hard`):
1. Build candidate first actions:
   - the greedy choice;
   - up to **16 destinations per distinct card reach** (best progress first, plus the 2 safest);
   - attacks on every hostile in range;
   - every ready skill × plausible targets (hostiles in range; safe tiles for Blink and Smoke Bomb);
   - every effect Trick on self or on hostiles within 3;
   - interact, and end turn.
2. For each candidate, **clone the match** (`MatchState.Clone`: a deep copy, so the real game is never touched), apply it, and score the resulting position.
3. Pick the best score. *End turn* is scored too, with unused AP counted as Brace.

**The score** combines:
- relics held (mine +250 each, rivals' −80) and immediate wins or losses (±100,000);
- distance to the objective;
- estimated incoming damage from rivals, monsters and Reclaimers, net of Shield, Defense and reaction cards in hand; weighted ×4 while holding the target, plus a lethal-risk penalty;
- HP, hand quality and loot.

**Fairness:**
- In the clone, every rival holds a *generic typical hand* (Guard 3, Guard 3, Counter 3, Dash 3, Strike 3). The bot never reads real hidden cards.
- Opponents and monsters don't move in the simulation; threat is estimated.

**Tuning (400 matches per row, 1 Hard vs 3 Normal; 25% = no edge, ±2% noise):**

| Variant | Hard wins |
|---|---|
| First version (4 moves per card, 2-step greedy playout) | 27–28% |
| Evaluation weights ×0.5 / ×2 (goal, threat, rival relics) | 25–30% (no real effect) |
| No playout | 30% |
| No playout, 8 moves per card | 43% |
| No playout, 12 moves per card, relic weight 250 | 44% |
| **No playout, 16 moves per card, relic weight 250 (adopted)** | **47%** |
| No playout, every reachable tile | 46% |

**Lesson:** a *wide* search over where to stand beats a *deep* greedy playout. Positioning is the skill in this game.

**Final, full six-class roster** (`RosterEvaluation.DifficultyOrderingFullRoster`, 600 matches; lineups held fixed per block while levels rotate, so class strength cancels out):

| | Easy | Normal | Hard |
|---|---|---|---|
| Per-seat win rate (fair = 25%) | **5%** | **23%** | **49%** |
| 1 Hard vs 3 Normal | | | **42%** |

**Cost:** about 93 ms for a whole 4-player match on desktop, roughly 1 ms per Hard decision. Comfortably inside a bot's 0.6 s "think" time on Switch, even at a 5–10× slower CPU.

## 2. Familiar color variants (cosmetic only)

- A hatched familiar rolls a **color variant** from its egg's seed, on a separate stream from the species roll. Feeding steers the species but never the color, and the color is fixed at discovery (no rerolls).

| Tier | Odds | Variants |
|---|---|---|
| Common | 70% | Natural |
| Uncommon | 22% | Dusk, Frost, Moss |
| Rare | 6.5% | Twilight, Coral |
| Epic | 1.3% | Prismatic (+ sparkle trail) |
| Legendary | 0.2% | Gilded (+ trail, name frame, hub perch) |

- **Zero gameplay effect** (tested: identical stats for identical level).
- A cosmetic Hatchery upgrade ("Color Lantern", 0–3) raises Rare+ odds by up to 2.5×; the species is never affected (tested).
- **Unity:** `FamiliarDefinition.colorVariants` maps each color id to a **palette texture swap** (plus optional VFX). That fits the palette workflow in doc 07: a new color is a 256² texture, not a new model.

## 3. Is there a points-based multiplayer mode yet?

**Not as you describe it.** What exists:
- **Bounty:** the winner is whoever has the most *banked loot value* when the vault collapses. It counts treasure only: no battles, damage, monster KOs or relic bonus.
- **Relic Race (Grab & Hold):** relics decide it; loot and relic-turns only break collapse ties.

**Proposed "Score Attack" preset (Rivalry), for your approval before building:**

| Source | Points (starting values to tune by simulation) |
|---|---|
| Win an exchange (you deal damage and take less than you deal) | +5 |
| Damage dealt to hunters | +1 per HP |
| Knock out a hunter | +25 (+25 more if they carried a relic) |
| Monster KOs | Grunt +5 · Brute +15 · Elite +25 · Reclaimer +60 |
| Treasure value | +1 per value point *banked* at the exit (carried treasure counts half at the end) |
| Relic picked up | +40 each time (so stealing pays) |
| **Final relic**: picking up the last relic still on the board | **+100** |
| End | Dread collapse / Reclaimer hard cap; highest score wins (ties: relic-turns held) |

Implementation is small: every source is already a simulation event. `UnitDamaged` needs a source id added. Then a
`ScoreTracker` subscribes and a new victory condition reads it. I'd simulate weights so no single source (for example,
farming monsters) dominates, and so the leader is still catchable.

## 4. What deck strategies exist right now?

**Honest picture: the system supports customization, but the card pool doesn't yet.**

**Card pool today:**
- 42 unique cards: 20 starter cards, 6 signatures, 16 gear/familiar cards.
- Only **6 starter cards have effects** (Ember Strike, Ember, Scan, Snare, Mend, Loot Magnet). The rest are plain numbers.
- No neutral Card Library cards exist yet.
- Bots only play starter decks, so custom decks have never been simulated.

**Archetypes the rules and cards already allow:**

| Archetype | Core idea | Key cards / tools | Best on |
|---|---|---|---|
| **Sprinter** | High-pip Dashes as movement; reach relics first and dodge | Dash 4–5, Lucky Find, Smoke Bomb/Blink | Delver, Arcanist |
| **Wall** | Stack Guards; Brace with spare AP; win by surviving the hold | Guard 4–5, Bulwark, Rally/Ward, Pebblet | Vanguard, Mender |
| **Counter-puncher** | Bait attacks, punish with Counters | Counter 3–5, Feint, Riposte, Brood | Duelist |
| **Controller** | Lock down the relic carrier | Snare, Root (Pinning Shot), Mark, Daze, Mire Grasp | Ranger, Vanguard |
| **Burner** | Damage over time and area denial | Ember Strike, Ember, Ember Burst, Chain Spark, Emberling | Arcanist |
| **Treasure hunter** | Caches, eggs and loot value (strong in Bounty/Score Attack) | Scan, Loot Magnet, Treasure Sense, Glimmer | Delver |

**How the rules keep this balanced:**
- size 24–30;
- point budget (40 under Level Sync);
- **pip ceiling 100** (no all-6s decks);
- minimum Strike, Guard/Counter and Dash counts;
- rarity copy limits.

**Gaps before decks feel truly customizable:**
1. **A neutral Card Library of ~40–60 effect cards**, so that "a lot of cards being used" is real. Examples: Vault Leap (move over a pit or wall), Second Breath (draw 2, discard 1), Bait (force adjacent rival monsters to target you), Grappling Hook (pull a relic carrier 2 tiles), Tripwire (trap a tile), Smoke Screen, Greed Pact, Shieldbreaker Strike (ignores Shield), Echo Counter (Counter that also draws).
2. **Rule-bending cards** (draw/discard engines, card-type synergies like "after you play 2 Dashes…") so archetypes have engines, not just stat skews.
3. **Deck-archetype simulations**: bots building to each archetype, checked for no dominant deck (the target is that the top archetype wins ≤ 55% head-to-head).

## 5. What a battle between two players looks like now, vs. the original

**An exchange today**, for example a Duelist attacking a Vanguard:
1. On the Duelist's turn, with the Vanguard within Strike range, the Duelist spends **1 of 2 AP plus a Strike card**, say a Strike 4. That card could instead have moved them 4 tiles.
2. Modifiers apply: high ground +1, flanking +1, target Marked +1, attacker Blind −2, and passives (Steady Aim and others).
3. The Vanguard **reacts with a card from hand**:
   - **Guard:** block pips + DEF (+1 Bulwark);
   - **Counter:** higher than the strike reflects the hit, a tie costs both 1, lower takes the hit +2;
   - **Dash:** evade if pips + AGI reach the strike;
   - **Take it:** keep the cards.
4. Damage applies. On-hit effects (Burn, Root, Poison, Mark) and reaction effects (Unbreakable reflect, Second Wind heal) trigger. A knockout spills loot and relics.
5. **Battles are just actions inside a turn.** You can move and strike, strike twice, or use a skill and strike. Monsters and Reclaimers attack in the world phase, and the same reaction step applies.

**Compared with the original** (from my understanding of the PS1 game. I can't verify every detail of its battle rules,
so please correct me where your memory differs):

| | Original (as I understand it) | Vaultbreakers now |
|---|---|---|
| Trigger | Hunters meeting on the board start a card battle | Any attack in range on your turn; positional (range 1–3, flanking, high ground) |
| Cards | Numbered cards from your hand for attack / defense / counter-style answers | Same dual role, but every card is also movement, so attacking spends a would-be move |
| Resolution | Numbers + character stats | Numbers + small stats + passives + statuses; one readable formula with UI preview |
| Scope | A self-contained duel | One exchange per attack; multi-unit (third parties flank, monsters interfere) |

**✅ Fixed in [doc 14](14_Hidden_Commit_Battles_and_Unity_Tooling.md): hidden-commit exchanges are now the default.** Original note: **⚠ Design flaw to fix:** the **strike number is revealed before the defender picks a reaction**. That makes Counter a
*safe read* (you only counter when you'll win), not the bet the design intends, and it removes the bluffing that makes
card duels exciting. **Recommended: a "hidden commit" exchange.** The attacker plays the Strike face-down (the defender
sees only that a Strike is coming), the defender commits a reaction face-down, and both flip. That restores bluffing,
and I'd expect it to be closer to the tension of the original duels. Cost: a small rules change, plus bots reasoning
over the attacker's likely pips. It should be a lobby option first, then simulated. **Not built yet; needs your call.**

## 6. What "#5 Unity work" involves

Everything so far is proven in the engine-free simulation. #5 is making it **playable in the Unity editor**:

| Task | What it means | Est. days |
|---|---|---|
| **First compile & scene wiring** | Open the project in Unity 6, fix API issues in the uncompiled Runtime/Data/Editor scripts, build the Boot / Lobby / Match scenes, hook up `MatchRunner`, `BoardView`, `HandView`, `ReactionPanel`, `LobbyController` | 3–5 |
| **Content assets** | ScriptableObjects for 6 classes, ~42 cards, 12 skills + 4 familiar actives, 4 familiars (+ color variants), eggs, rulesets, enemies, then wire `GameDatabase`. Recommended: an **editor importer** that generates these from the same tables the simulations use, so sim and game never drift | 2–3 |
| **Trick & skill UI** | The hand needs a third action ("Play effect") for Tricks; per-effect targeting (enemy within N, self/ally, tile) with highlights; a skill bar (2 skills + familiar active) with cooldown pips; status icons on units | 4–6 |
| **Placeholder art** | Greybox class prefabs with seat colors, simple tiles, card frames (type colour + shape), banners for waves/Reclaimers | 2–3 |
| **Playtest build** | Local 3–4 player build (controllers + bots) to run the first human sessions | 1–2 |

**Total ≈ 2½–4 weeks** for a solo developer to reach a playable, ugly-but-complete prototype for human testing.
