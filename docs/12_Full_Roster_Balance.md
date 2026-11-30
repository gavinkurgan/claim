# Full Roster, Card Effects, Gear & Familiars: Balance Round 5

What this round built, what the simulations showed, and the rules changes they drove. All results are from all-bot
matches on the default Rivalry rules (Grab & Hold, Reclaimers + sudden death, Dread waves), 300 matches per row.

```
dotnet test Tests.DotNet --filter "FullyQualifiedName~RosterEvaluation" --logger "console;verbosity=detailed"
dotnet test Tests.DotNet --filter "FullyQualifiedName~RosterTuning"     --logger "console;verbosity=detailed"
```

## 1. Built this round

| Feature | Details | Code |
|---|---|---|
| **Six playable classes** | Duelist, Ranger, Arcanist and Mender join Vanguard and Delver. Each has a legal 26-card deck (tested), a passive and two skills | `SimulationKit`, `Skills.cs` |
| **Class passives** | Bulwark (Guard +1), Riposte (winning a Counter draws a card), Steady Aim (+1 Strike if you haven't moved; −1 point-blank), Conduit (Burns +1 turn, Chain Spark +1 jump), Treasure Sense (caches within 4 reveal at your turn start), Lifebond (healing others heals you 1) | `PassiveIds`, `MatchController` |
| **Card effects** | Strike on-hit: Burn, Root, Poison, Mark. Reaction: Unbreakable (reflect 2 on a perfect guard), Second Wind (heal 3 on a perfect guard). Tricks are now real actions (`PlayTrickCommand`, 1 AP): Scan, Snare, Ember, Chain Spark, Mend, Lucky Find, Loot Magnet | `CardEffects.cs` |
| **New skills** | Lunge, Feint (Duelist) · Snare Shot, Hawk Eye (Ranger) · Ember Burst, Blink (Arcanist) · Mend, Ward (Mender) | `SkillEffects` |
| **Hidden caches & eggs** | Caches are invisible until revealed by Scan, Hawk Eye, Seek or Treasure Sense. 8% contain an **egg** | `MatchState.HiddenCaches`, `RevealCaches` |
| **Gear in matches** | Equipment stat bonuses plus granted cards | `HunterSetup.EquipmentStats/Cards` |
| **Familiars in matches** | Level-scaled passive, two cards, and a **0-AP active**: Emberling *Cinder Puff*, Pebblet *Harden*, Glimmer *Seek* (+draw), Brood *Mire Grasp* | `HunterSetup.Familiar*` |
| **Equipment rule** | Full / Cards & actives / Off per ruleset; lobby toggle | `RulesetConfig.Equipment` |
| **Bots** | Use every new skill, Trick and familiar active with simple, legible triggers (disrupt the relic carrier, heal when hurt, escape when holding) | `HunterBot.TryClassSkill/TryFamiliar/TryTrick` |

## 2. Bug found: status durations

Every 1-turn status expired at the start of the victim's turn, **before it could take effect**. Shield Bash's Stun,
Snare's Root and Smoke Bomb's Blind had never actually done anything. Durations now mean "number of the owner's turn
starts the status survives into":
- 0 = until your next turn (Brace, Rally, Feint, Ward);
- 1 = affects exactly one of your turns.

Tests cover both the fix and Brace's lifetime.

## 3. Class balance (fair share = 100)

### First run with all six classes
| P | Vanguard | Duelist | Ranger | Arcanist | Delver | Mender |
|---|---|---|---|---|---|---|
| 3 | **182** | 111 | **66** | 89 | 85 | 68 |
| 4 | **164** | 103 | **49** | 94 | 89 | 104 |
| 6 | **207** | 93 | **40** | 87 | 77 | 97 |

### What was driving it (ablations, `RosterTuning.VanguardAblations`)
| Vanguard change | 4p | 6p |
|---|---|---|
| Baseline | 164 | 207 |
| Shield Bash without Stun | 142 | 170 |
| No Bulwark | 160 | 198 |
| No Rally | 182 | 197 |
| HP 34 → 28 | 143 | 158 |
| **DEF 2 → 1** (with the other fixes) | **97** | **118** |

**Root cause:** Bulwark guards plus DEF 2 blocked 6–9 against typical strikes of 3–7, so almost every hit was a perfect
guard. Fixing durations had also turned on Stun for the first time, and losing a whole turn is both too strong and bad
for humans.

### Changes adopted
| Change | Why |
|---|---|
| **Shield Bash: Stun → Daze** (−1 AP next turn; monsters can't move) | A meaningful interrupt that never deletes a player's turn |
| **Vanguard** 34 HP / DEF 2 → **28 HP / DEF 1** | Breaks the perfect-guard wall; Bulwark and the Guard-heavy deck keep the tank identity |
| **Ranger** 24/1/0 → **30 HP / ATK 2 / DEF 1** | Fragile glass cannon was farmed by waves and Reclaimers |
| **Arcanist** 22 → **26 HP** | Same |

### Final (starter kits)
| P | Avg rnds | Decisive | Vanguard | Duelist | Ranger | Arcanist | Delver | Mender |
|---|---|---|---|---|---|---|---|---|
| 3 | 18.4 | 67% | 118 | 95 | 112 | 102 | 99 | **74** |
| 4 | 18.7 | 72% | 97 | 109 | 88 | 98 | 95 | 114 |
| 6 | 17.9 | 83% | 118 | 122 | 88 | 90 | 90 | 92 |

Every class is within **88–122 at 4–6 players** (target 85–115, so Duelist is slightly hot at 6p). The watch item is
**Mender at 3 players (74)**: with only two rivals, its sustain matters less than tempo.

## 4. Gear & familiars

### The progression power gap
One hunter with a Level-Sync loadout (Rare iLvl-10 weapon and armor, plus a Lv-5 familiar) against bare starter kits
(fair = 100):

| Equipment rule | 3p | 4p | 6p |
|---|---|---|---|
| Full (stats + cards + familiar) | **184** | **205** | **213** |
| **Cards & actives** (no stat bonuses) | 119 | 125 | 130 |
| Off (sanity check) | 111 | 108 | 92 |

Full progression roughly **doubles** your Rivalry win rate. That's fine in co-op, where everyone grows together, but
it's a fairness problem in friendly competitive play with mixed experience.

**Decision:**
- **Rivalry presets default to *Cards & actives*.** Your gear cards and familiar ability still matter and feel good (+20–30%), but stats don't snowball.
- **Expedition and Saga keep *Full*.**
- The lobby can override either way.

### Everyone kitted
| Rules | P | Avg rnds | Decisive | Class shares (V / Du / R / A / De / M) |
|---|---|---|---|---|
| Full | 3 / 4 / 6 | 16.8 / 17.3 / 17.9 | 91 / 91 / 93% | 3p 115/108/92/102/91/92 · 4p 97/114/105/78/97/109 · 6p 84/126/96/84/120/88 |
| Cards & actives | 3 / 4 / 6 | 18.3 / 18.1 / 18.5 | 72 / 79 / 82% | 3p 101/115/110/**65**/97/111 · 4p 92/107/87/87/107/119 · 6p 83/119/93/79/103/123 |

Gear makes matches more decisive, because more damage means holds get broken or confirmed faster.

### Familiar balance (4 players, each seat a different familiar, Full rules)
| Emberling | Pebblet | Glimmer | Brood |
|---|---|---|---|
| 103 | **126** | 86 | 85 |

Glimmer was buffed this round (Seek also draws a card; it was at 82). **Pebblet is strong**: +2 DEF at Lv 5 plus a free
Shield 3. Next pass: make Pebblet's Lv-5 bonus +HP instead of +DEF, and give Brood's Mire Grasp a shorter cooldown.

### Eggs
With 8% egg caches and bots scanning, **0.11–0.16 eggs are revealed per match**: about one egg every 7–9 matches.
That's the intended "rare, exciting" rate before pity.

## 5. Bot difficulty with the full roster

Per-seat win rate over 400 matches (25% = fair): **Easy 6% · Normal 31% · Hard 28%**. Easy is clearly easier. **Hard
is no better than Normal** now that every class has more tools; Hard's extras (danger avoidance, focusing the holder,
keeping reaction cards) don't add up to an edge. Hard needs the planned look-ahead search to earn its name.

## 6. Next steps

1. **Hard bot v2.** A 1-ply look-ahead over destinations, including skill and Trick options, scored by threat maps.
2. **Second balance pass:** Mender at 3 players (74), Duelist at 6 players (122), Pebblet (126), Brood and Glimmer (85–86).
3. **Saga and Expedition simulations** with Full equipment: co-op success rates per party composition.
4. **Humans:** playtest the six classes on a shared screen. Bots can't tell us whether Daze, Feint or Chain Spark *feel* good.
5. **Unity:** class, skill and card assets for the six kits, and the Trick-play UI (HandView needs a "Play Trick" action with targeting).
