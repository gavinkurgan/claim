# Art Direction

**Style statement:** *a lacquered toy-box adventure* — stylized low-poly 3D, flat-shaded with soft gradients, anime-
inspired hunters with big readable silhouettes, warm torchlit vaults against cool shadows. It should read instantly on
a living-room TV from the couch **and** on a 6-inch handheld screen.

---

## 1. Art pipeline

```
Concept (2D, silhouettes first) → Block-out in Blender (Switch budget meter on) → Final mesh + palette UVs
→ Rig on the shared humanoid skeleton → Animations (retargeted) → FBX export (preset) → Unity import preset
→ Prefab + Addressable address → In-game budget check (Profiler / Frame Debugger) → Approve
```

| Step | Standard |
|---|---|
| Units / scale | 1 Unity unit = 1 m; **1 tile = 1 m**; hunters ~1.1 m tall (stylized) |
| Pivot | Feet centre for units; tile centre at floor level for tiles |
| Naming | `CH_Vanguard`, `EN_HuskBrute`, `TL_Crypt_Floor_A`, `PR_Crypt_Pillar_B`, `FX_Hit_Spark`, `UI_Card_Frame_Rare` |
| Export | FBX, Y-up, apply transforms, no cameras/lights, embedded textures off |
| Unity import presets | Folder-based presets (`Art/Characters`, `Art/Environment`) auto-apply compression, Read/Write (tiles only), rig type |
| Source files | `.blend` / `.psd` in Git LFS under `Art/_Source/` (excluded from builds) |

### The palette-texture workflow (biggest solo-dev win)
All environment and most character meshes use **one shared 256×256 gradient palette texture**; UVs are placed onto
colour swatches instead of painting unique textures.
- One material for every tile/prop in a biome → SRP Batcher + static batching collapse the board into a few draw calls.
- Re-skinning a biome = swapping the palette texture (Crypt → Mire variants for free).
- Tiny memory footprint (a 256² ASTC texture ≈ 30 KB).
- Hunters: palette + one 512² texture for faces/emblems (anime eyes need painted detail).

---

## 2. Character visual style

| Aspect | Direction |
|---|---|
| Proportions | ~4.5 heads tall: stylized, not chibi; large hands/feet/weapons for readability from the isometric camera |
| Faces | Anime: large eyes (texture-swappable for expressions: neutral, determined, hurt, joy), simple nose/mouth |
| Silhouette test | Every class identifiable as a **black silhouette at 64 px tall** from the gameplay camera angle |
| Class shape language | Vanguard: square/tower shield · Duelist: triangles/long coat · Ranger: asymmetry/hood · Arcanist: circles/floating rings · Delver: rounded/backpack & lantern · Mender: soft curves/staff with bell |
| Seat colours | 6 fixed colours (high contrast, colour-blind-tested): floor ring + scarf/trim tint via palette swap |
| Shading | Toon: 2-band ramp + soft rim light; no specular except metal accents |
| Outlines | Characters only — see options below |

### Outline options (ranked for Switch)
1. **Inverted-hull outline on characters only** (chosen) — extra draw pass per character, scales with unit count (≤ 30),
   predictable cost, artist-controllable thickness via vertex colour.
2. Baked "outline" into the palette/rim (no outline pass) — cheapest; use for small enemies at distance/LOD1.
3. Post-process edge detection — beautiful but needs depth/normal textures and a full-screen pass; too expensive on
   Switch at 30 fps.

---

## 3. Environment style

| Biome | Mood | Palette | Signature terrain |
|---|---|---|---|
| **Sunken Crypt** | Torchlit stone, roots, quiet dread | Warm amber vs blue-grey | Pillars, braziers, high-ground daises |
| **Fungal Mire** | Bioluminescent swamp | Teal, magenta glow | Water (Shock spreads), rubble roots |
| **Clockwork Foundry** | Brass, conveyors, steam | Copper, soot black, red alarms | Conveyor tiles, gear doors |
| **Ember Depths** | Lava caverns | Orange/black, ember particles | Lava, collapsing floor |
| **Hollow Court** | Ruined throne halls, dreamlike | Desaturated gold, violet void | Floating tiles, collapsing ring |

Modular kit per biome: floor ×3 variants, wall straight/corner/end, door, rubble, water, lava, high-ground stairs/dais,
pit edge, exit portal, 10–15 props. All snap to the 1 m grid; walls ~1.2 m high and **cut away/fade near the camera**
(dithered transparency shader) so units are never hidden.

Readability rules: floor is the lowest-contrast layer; units the highest; interactables (chests, relics, levers) get a
subtle pulsing rim; danger telegraphs use a single reserved colour (warning red-orange) never used elsewhere.

---

## 4. UI / UX style

| Principle | Implementation |
|---|---|
| **Tabletop diegesis** | Cards look like physical cards (slight bevel, paper texture); the HUD frame is a carved wooden board edge |
| **Numbers first** | Pip numbers are the largest element on a card; damage previews show the exact math ("5 + 1 − 2 = 4") |
| **Type = colour + shape + icon** | Strike ▲ red · Guard ■ green · Counter ◆ purple · Dash ➤ blue · Trick ● gold |
| **Mode identity** | Frame accent colour from the mode family (crimson / teal / gold) |
| **Handheld legibility** | Minimum text 22 px at 1080p reference (≈ 15 px at 720p); card pips ≥ 48 px; test on a real 6" screen |
| **Safe areas** | 5% TV-safe margins; no critical info in corners on Switch docked |
| **Focus navigation** | Every screen fully navigable by gamepad and single Joy-Con; visible focus ring in seat colour |
| **Accessibility** | Colour-blind presets (shapes already carry meaning), text scaling 100–150%, reduced motion, screen-shake off, hold-to-confirm toggle, per-seat timer multipliers |
| **Tech** | uGUI + TextMeshPro for gameplay HUD (mature, batching-friendly); separate canvases for static HUD vs animated hand; SDF font atlases pre-baked per language |

---

## 5. Animation requirements

**One shared humanoid rig** (Mecanim Humanoid) for all hunters → animations retarget across classes; class-specific
clips only where the weapon demands it.

| Set | Clips | Count |
|---|---|---|
| Hunter core (shared) | idle, idle-alert, walk, run, dash, hit-react, KO, revive/get-up, interact/pick-up, dig, victory, defeat, emote ×2 | 14 |
| Hunter per class | strike A, strike B (heavy), guard, counter, skill ×3 | 7 × 6 classes |
| Enemy (per archetype) | idle, move, attack, hit, death, special | 6 × 8 |
| Boss (each) | idle, move/fly, 3 attacks, phase transition, hit, break/stagger, death | ~12 × 5 |
| Familiars | idle-perch, cheer, ability | 3 × 12 |
| UI | card draw/play/flip tweens (code, DOTween-style), timer pulse | code-driven |

Rules: 30 fps sampled clips; root motion off (the grid drives movement; animations are in place); keyframe reduction
on import; Animator per unit kept tiny (a few states + triggers) — gameplay logic never lives in the Animator.
Animator culling: "Cull Update Transforms" for off-screen units.

---

## 6. Asset optimization guidelines

- **LODs:** hunters LOD0/LOD1 (50%); enemies LOD0/LOD1; tiles/props single LOD (camera distance is near-constant).
- **Skinning:** max 2 bone influences per vertex on Switch (Quality setting), ≤ 40 bones per character, ≤ 60 per boss.
- **Textures:** ASTC 4×4 for characters/UI, 6×6 environment; mipmaps on for 3D, off for UI; max 512² per character
  (+ shared palette), 1024² boss, UI in sprite atlases (2048²) per screen.
- **Materials:** ≤ 2 per character (body + face), 1 per biome for environment, shared VFX materials.
- **VFX:** ≤ 50 particles per effect, ≤ 300 on screen; avoid large overlapping transparent quads (overdraw is the
  Switch GPU's weak spot); use flipbooks over physics/sub-emitters.
- **Lighting:** no realtime point-light spam — torches are emissive palette + baked vertex light; ≤ 4 realtime point
  lights (Forward+ not needed); one directional light.
- **Audio:** music streamed Vorbis q0.5; SFX ADPCM, "Load In Background".
- **Checks per asset:** triangle count, bone count, material count, texture size — enforced by an editor
  `AssetPostprocessor` that warns when budgets are exceeded.

---

## 7. Switch-friendly polygon budgets

| Asset | LOD0 tris | LOD1 tris | Notes |
|---|---|---|---|
| Hunter | 3,000–5,000 | 1,500–2,500 | Up to 6 on screen |
| Familiar (perched) | 400–800 | — | Up to 6 |
| Grunt / small enemy | 1,000–2,000 | 600–1,000 | Up to ~20 on screen |
| Brute / elite | 2,500–4,000 | 1,200–2,000 | |
| Boss | 8,000–15,000 | 5,000–8,000 | One at a time |
| Floor tile | 20–150 | — | Hundreds visible, combined |
| Wall segment | 50–300 | — | |
| Prop (small/large) | 50–400 / 400–1,500 | — | |
| Chest / relic | 300–800 | — | Hero interactables get a bit more |
| **Scene total visible** | **≤ 150k handheld / ≤ 200k docked** | | Includes outline passes (hull doubles character tris) |

Worst-case check: 6 hunters × 5k × 2 (outline) = 60k + 20 enemies × 2k = 40k + board ≈ 40k + props/VFX 20k ≈ **160k**
→ use hunter LOD1 when zoomed out on handheld to stay under budget.
