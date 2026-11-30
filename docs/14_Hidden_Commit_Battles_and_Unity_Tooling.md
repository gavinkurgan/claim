# Hidden-Commit Battles & Unity Tooling Plan

## 1. Hidden-commit exchanges (now the default: `RulesetConfig.HiddenCommit = true`)

### Rules
- **The attacker picks a target publicly. Both players then pick their cards secretly**: the attacker a Strike, the
  defender a Guard, Counter, Dash or "take it".
- When both have locked in, **both cards flip at the same moment** (`ExchangeRevealed`), then the exchange resolves as
  before.
- **Monster and Reclaimer strikes are hidden too.** The defender only learns the value at the flip.
- Hunters attacking monsters are unchanged (monsters auto-guard, so there's no secret to keep).

### Shared-screen secrecy (how the buttons encode the card)
Each committing player gets a `SecretCommitPanel` in their own screen corner:
1. Cards are shown **face-down**, with no button glyphs. Onlookers see nothing.
2. While the owner **holds Peek on their own controller**, the cards flip face-up, and each card shows the physical
   button bound to it for this exchange. The binding is **reshuffled every exchange** (`Core.Match.ButtonMap`; tested
   to be a permutation that changes between exchanges).
3. Pressing any mapped button **locks in**. Every lock-in looks and sounds identical ("LOCKED ✓"). Unused buttons give
   no feedback, so nothing leaks. Watching which button someone pressed tells you nothing about which card it was.
4. The choice is stored as a **salted SHA-256 commitment** and verified at reveal. Locally that guards against UI bugs;
   in a future online mode it proves nobody changed their card after seeing the other's.
5. The attacker and defender lock in **at the same time** from their own controllers. Bots lock in instantly.
6. The flip holds both cards on screen for 1.4 s, readable across the room, before the hit or evade plays.

**Controls:** the button pool is South / East / West / North / L / R. A single sideways Joy-Con uses its four face
buttons plus SL / SR; keyboard uses 1–6. If there are ever more choices than buttons, choices are paged.

**One controller per player.** Pass-the-pad (several players sharing one controller) is **not supported**: two
players holding the same pad can't hide their picks from each other, which defeats hidden commits. Every human seat
needs its own device (keyboard, gamepad, or one sideways Joy-Con). The classic open exchange remains a ruleset option.

### Bots under hidden commit
Bots never see the real strike. They choose the reaction that minimizes **expected** damage over what the attacker
*could* have played, using only **publicly countable cards**:
- for hunters, the decklist minus cards already seen in their discard pile;
- for monsters, the world deck's unseen cards.

Bot reactions now also include passives and terrain (Bulwark, Steady Aim, high ground…). This is tested: against an
all-1s deck the bot Counters; against an all-6s deck it doesn't.

### Simulation (300 matches per row, full roster)
| Exchange | P | Avg rnds | Decisive | Vanguard | Duelist | Ranger | Arcanist | Delver | Mender |
|---|---|---|---|---|---|---|---|---|---|
| Open | 4 | 18.6 | 72% | 90 | 120 | 74 | 103 | 93 | 122 |
| **Hidden** | 4 | 19.0 | 65% | 96 | 120 | 89 | 98 | 84 | 114 |
| Open | 6 | 17.8 | 84% | 116 | 130 | 80 | 84 | 90 | 98 |
| **Hidden** | 6 | 18.6 | 77% | 103 | 119 | 87 | 77 | 109 | 107 |

| Counter behaviour (4p) | Used on | Won | Tied | Failed |
|---|---|---|---|---|
| Open | 11% of attacks | **62%** | 28% | 10% |
| **Hidden** | 8% of attacks | **36%** | 17% | **48%** |

**Takeaways:**
- **Counter is now a real bet.** That's the intended design, and it restores bluffing.
- **Class spread tightens slightly.** The Ranger in particular benefits from opponents no longer reacting perfectly.
- **Matches are a little less decisive** (−7 points), because unknown strikes make reactions more conservative. Watch
  this in playtests; Dread 16 is the lever if it drags.
- **Watch items for the next balance pass:** Duelist (119–120) and Arcanist at 6p (77).

## 2. Is "#5 Unity work" manual? No: most of it can be generated

The estimate in doc 13 assumed hand-authoring assets and scenes in the Unity editor. **Almost all of that can be done
with code**, and I can write that code here. The truly manual parts are small:
- installing Unity and a license;
- opening the project once;
- a final look and feel and playtesting.

What I can't do from this container is **run the Unity editor**: it isn't installed, and it needs a license. That's
the only real constraint.

### Speedy workarounds (ranked)
| Rank | Workaround | What it removes | Effort |
|---|---|---|---|
| **1** | **One content catalog in code** (`Core/Content/LaunchContent.cs`): move the six class kits, cards, skills, familiars and gear tables out of the test kit into Core, used by both simulations and the game. For the prototype the game builds its `GameDatabase` straight from it, so **no ScriptableObject authoring at all**. Later, a menu item "Vaultbreakers → Generate Assets" writes real ScriptableObjects for designers in one click | All content data entry; drift between sim and game | ~1 day (me) |
| **2** | **Scene and prefab generator** editor script: "Vaultbreakers → Build Prototype Scenes" creates Boot / Lobby / Match scenes, cameras, canvases, `MatchRunner`, `BoardView`, `HandView`, `SecretCommitPanel` ×2, `ExchangeController`, `LobbyController`, input actions, and greybox prefabs (seat-coloured capsules, tile cubes, card frames) | Hand-building scenes and UI | ~1–2 days (me) |
| **3** | **UI Toolkit (UXML/USS)** for menus and panels. They're text files I can author directly, instead of uGUI prefabs that need the editor | Most UI layout clicking | Part of #2 |
| **4** | **Compile and test without me having Unity:** (a) a **GameCI** GitHub Action that compiles and runs EditMode tests in batch mode (needs your Unity license as a repository secret); (b) **connect your computer** to this session so I can run Unity batch mode there; (c) as a quick partial check here, compile the Runtime scripts against public Unity reference assemblies to catch API typos | The "fix compile errors in the editor" loop | ½–1 day |
| **5** | **Placeholder art from CC0 packs** (Kenney low-poly dungeon and characters) or Unity primitives, auto-assigned by the generator | Art blocking the prototype | Hours |

**With 1–4, "#5" drops from about 2½–4 weeks to roughly 1 week**, most of it code I can write here. Your part is
opening Unity, clicking the two generator menus, adding a license secret (or connecting your machine), and playtesting.
