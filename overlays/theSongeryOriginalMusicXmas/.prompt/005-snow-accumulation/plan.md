# Plan: 005 Snow Accumulation

## 1. What I found

### Base animation timing (measured from `baseRavenAnimation/images`)
| Event | Frames | Notes |
|---|---|---|
| "The Songery" writes in | ~2 → 180 | Pen stroke, left to right. |
| Crow flies in | ~120 → 290 | Settles on top of the "r/y". Feet at about y 217, x ≈ 830–880. |
| "ORIGINAL SONG" appears | ~255 → 265 | Fast reveal. Bbox about x 265–718, y 345–387. |
| Hold | 726 | |
| Crow crouches, feet leave | ~825 → ~845 | The exact frame gets measured in step 1. |
| Name unwrites | ~815 → 880 | Also left to right: the left letters are gone by ~820, the right ones by ~876. |
| Subtitle disappears | ~850 → 880 | |
| Last frame shown | 947 | Must be clean. |

- **Outro length:** 727–947 is 220 frames, about 3.7 s. The caps can start falling around 815, so the pile has about 2 s to melt.
- **Profile timing data:** `XmasProfile.timing.letters` is empty. Only `hold`, `outroStart` and `lastShown` are set.
- **Colours:** the letters are a cream colour and the crow is dark, so a colour test separates them in every frame.
- **Frame hook:** effects plug into the clock through `IOverlayFrameDriven`, the same way `DeterministicParticles` does. Everything here is a pure function of the frame (or seeded and stepped), so scrubbing, partial renders and full renders all match.

## 2. Decisions

| Topic | Decision |
|---|---|
| Subtitle | No snow on "ORIGINAL SONG". Its pixels are excluded from the letter mask; they're identified by their write time (≥ 240) and bbox. |
| Cap thickness | **Heavy by default** (about 14 px max at 1280). Thickness, noise, slope limit, overhang and per-letter variance are all live material/component parameters, so they can be tweaked in the editor without re-baking. |
| Cap timing | Per **pixel**, from baked write and unwrite maps, plus an optional offset per letter. Every letter grows to a **shared `capsFull` frame**, so the amounts end up about equal (seeded ±15% per letter). |
| Cap placement | New Unity layer **`Caps`, behind the base**. The letter covers the bottom edge of the cap and the crow's feet cover the caps for free. |
| Caps in the outro | They break into clumps when the stroke under them unwrites. The clumps fall, break up into **powder that drifts off on a breeze**, and fade out **before** they reach the pile. |
| Ground | A real **3D heightfield mesh** inside a `Ground` root **tilted about 15° toward the camera** (a parameter). The camera is unchanged. The future tree and presents go under the same root. |
| Pile layer | New Unity layer **`Pile`, behind the base**. Where the pile rises behind "ORIGINAL SONG", the subtitle stays readable on top of it. `subtitleClearancePx` limits how high the pile goes behind the subtitle: by default up to about its lower third. Set it positive to keep the pile fully below the subtitle. |
| Takeoff puff | A powder burst at the crow's feet when they leave the letter (about 845), in **`Front`** so it shows in front of the legs. No footprints. |
| Look | **Realistic and flashy:** sparkle glints, crisp blue shadows and AO, translucent edges, rim light. One shared **`SnowLook`** asset with a master `intensity` plus per-feature sliders, used by the caps, pile, clumps and puff so they all match. |
| Falling snow | The existing example snow stays as it is. Accumulation is timed to finish as it tapers off (it's gone by 726). |
| Resolve | Two new Loader + Merge pairs (`Pile`, `Caps`). I edit `Xmas.comp`; you run Load Comp and Render. |

New stack order, which is the same in the Unity preview and in Resolve:
`Back flakes → Pile → Caps → Base (letters + crow) → Hat → Front (big flakes + puff)`

## 3. Architecture

### 3.1 Letter map bake (`Tools > Overlay > Xmas > Bake Letter Maps`, editor only, run once)
It reads base frames 0–947, classifies the cream pixels (by alpha and colour), and writes to `Assets/Xmas/Effects/Snow/Baked/`:
- **`LetterMask`:** the union of the cream pixels over 300–800, so the crow's feet don't cut holes in it. The subtitle is removed.
- **`WriteTime` (R16):** the first frame each pixel is inked.
- **`UnwriteTime` (R16):** the last frame each pixel is inked.
- **`LetterId`:** connected regions, plus a manual list of x-splits where the cursive joins letters together.
- **`SurfaceBelow`:** for each pixel, the nearest **upward-facing** surface pixel (ink with empty space above it) within `maxCapHeight` above it and ±`maxOverhang` sideways. It stores the offset (dx, dy) to that surface.
- **`SurfaceAttr`:** for each surface pixel:
  - slope (from the blurred alpha gradient);
  - free space above it, in px, before the next stroke;
  - distance to the ends of its run, for rounded cap ends;
  - letter ID;
  - write and unwrite time.

It also fills `profile.timing.letters` with labels, bounds and write/unwrite ranges. It sets the markers `nameWriteEnd`, `crowLand`, `crowTakeoff` and `nameUnwriteStart`, and adds `crowFeetLeave` with its pixel position.

The baked textures are max-range data. The live parameters (thickness, overhang and so on) are applied at runtime **within** those maxima, so tweaking never needs a re-bake. The bake limits are generous: about 30 px height and 6 px overhang.

### 3.2 `SnowCaps` (component + 2-pass shader on a full-screen quad, layer `Caps`)
1. **Height pass**, into an R16 render texture. For each pixel p, look up its surface s, then:
   `H(s) = thickness × noise(s.x) × slopeFactor(s) × min(1, space/…) × endTaper(s) × letterVar(s) × growth(frame, s)`
   - The pixel is snow if `dy(p→s) < H(s)`.
   - `growth` eases from `writeTime(s) + capsDelay` to `capsFull`, the same end frame for every letter.
2. **Shade pass.** It takes the normal from the height RT gradient, then applies the `SnowLook` lighting:
   - wrap diffuse, blue ambient occlusion where the cap meets the letter, subsurface-like translucent edges, rim light;
   - sparkle glints: a hashed sparkle field that twinkles over time. It's a function of the frame, so it's frozen at 726, which is fine.
   - Output is premultiplied, following the overlay pipeline.
3. **Outro.** At `frame ≥ release(s) = unwriteTime(s) − releaseLead + letterOffset`, the cap above surface s is removed from the quad. The `CapClumps` system takes over that snow (§3.3).

### 3.3 `CapClumps` + powder (closed-form, one mesh, layer `Caps`)
- **Setup:** the cap at the `hold` frame (height + shade RT) is snapshotted and cut into clumps of 3–8 px, using a seeded Voronoi split of the cap mask. Each clump is a quad that samples its piece of the snapshot. The snapshot is cached and rebuilt when parameters change.
- **Release:** each clump has a release frame, the earliest release of the surface pixels under it.
- **Motion:** in the vertex shader, `p₀ + v₀t + ½gt²` plus spin. The clump shrinks and softens as it falls, while N powder puffs (soft sprites) spawn along its path.
- **Breeze:** the powder gets a horizontal breeze drift (`windDir`, `windStrength`, noise), grows, and fades.
- **Lifetime:** each clump and its powder are fully gone before `pileTopY(x)` and before 947. Lifetime is clamped to the fall time to that height.

### 3.4 `SnowPile` (3D mesh under the tilted `Ground` root, layer `Pile`)
- **Mesh and extent:** a heightfield grid of about 256×32 vertices. It spans x ≈ 120–1160 and thins out toward the edges, rather than running the full width.
- **Shape:** the depth profile mounds toward the front and falls away toward the back, so the back edge reads as a soft top contour.
- **Heights:** computed on the CPU each frame. This is cheap, and it's shared data that the phase 4 present dents will write into.
  - **Accumulate (0 → `pileFull`, ≈ 690, ease-in-out):** several seeded noise layers grow in at staggered times, so it fills in unevenly instead of just scaling up.
  - **Subtitle limit:** in screen space, heights are clamped so the projected top stays at or below `subtitleBottom − overlapAllowance` across the subtitle's x range.
- **Shader:** a custom lit URP shader in the same `SnowLook`:
  - sparkle, blue shadowed dips, translucent rim;
  - it **receives main-light shadows**, ready for the tree and presents.
- **Melt (`meltStart` ≈ 727 → `meltEnd` ≈ 905):**
  - the height sinks unevenly, thin noise areas first;
  - a `wetness` value raises gloss, darkens the albedo and boosts translucency;
  - sparkle dies off;
  - then an alpha fade from `meltEnd` to `pileGone` (≈ 935).

### 3.5 `TakeoffPuff` (seeded particles, layer `Front`)
A burst at `crowFeetLeave`, at the feet position: a few chunky bits that arc down and a soft powder cloud that drifts with the same breeze. It uses `DeterministicParticles`, ending by 947.

### 3.6 Timing markers (profile; shown on the Timeline through Sync Markers)
`capsDelay` (offset, default 20 frames), `capsFull` (≈ 660), `pileFull` (≈ 690), `capsReleaseLead` (default 4), `meltStart`, `meltEnd`, `pileGone`, `crowFeetLeave`. Per-letter `writeOffset` and `releaseOffset` go on `LetterTiming`.

### 3.7 Files
```
unity/Packages/com.thesongery.overlaykit/
  Runtime/Snow/          SnowLook.cs (ScriptableObject), SnowCaps.cs, CapClumps.cs, SnowPile.cs,
                         Shaders/SnowCapHeight.shader, SnowCapShade.shader, SnowClump.shader,
                         SnowPowder.shader, SnowPileLit.shader, SnowCommon.hlsl
  Editor/LetterMapBaker.cs
unity/Assets/Xmas/
  Effects/Snow/          SnowLook.asset, materials, Baked/*.png|.asset
  Editor/XmasSceneBuilder.cs   + Pile/Caps layers, BuildSnowCaps/BuildPile/BuildPuff, Ground root
davinci/fusion/Xmas.comp       + Ld_Pile/Mg_Pile, Ld_Caps/Mg_Caps (between Back and Base)
davinci/verify.py              + checks below
```
The snow components go in the package, because they're reusable for any letter-based theme. The Xmas-specific assets and parameters stay in `Assets/Xmas`.

## 4. Implementation steps
1. **Letter bake.** Write `LetterMapBaker`, run it headless, and check:
   - a debug PNG of the mask, surfaces, write-time heatmap and letter IDs;
   - the profile letters and markers.
   You review the letter splits.
2. **Caps, static.** Height and shade passes at the hold frame; tune thickness and look; add the `SnowLook` asset.
3. **Caps, growth.** Per-pixel timing, equal-amount check, per-letter variance.
4. **Pile.** Ground root and tilt, mesh, accumulation, subtitle limit, lit shader.
5. **Melt.** Pile melt and wetness, final fade.
6. **Clumps and powder.** Hold snapshot, Voronoi clumps, closed-form fall, breeze powder.
7. **Takeoff puff.**
8. **Scene builder and layers.** Add `Pile` and `Caps` to `DefaultLayers`, then Build Scene (`render.ps1 -Build`).
9. **Resolve.** Add the two Loader + Merge pairs to `Xmas.comp` and update the README layer list. **(you)** run Load Comp and Render.
10. **Verify** (§5), then the README: snow parameters, re-baking, what each slider does.

## 5. Verification
- **Clean frames:** frames 0, 947 (and 948) have alpha 0 on `Caps` and `Pile`, plus the existing checks.
- **Hold continuity:** `Caps` and `Pile` at 726 equal 727 within ±1/255, so there's no pop when the song ends.
- **Equal amounts:** at `capsFull`, the cap area per letter divided by its surface length is within the configured variance (±15%, plus noise tolerance).
- **No snow on the subtitle:** inside its bbox, `Caps` has alpha 0. The pile there is behind the base, so the subtitle pixels in the composite equal the base pixels.
- **No powder reaches the pile:** clump and powder alpha below `pileTopY(x)` is 0 on every outro frame.
- **Determinism:** a full render twice is byte-identical, and a partial render (e.g. 820–830) matches the full render.
- **Contact sheet:** frames 180, 400, 726, 830, 860, 900, 940, composited over a mid-grey and a bright background. You review the look.

## 5a. Step 1 done: letter bake (2026-11-30)
- **Code:**
  - `LetterMapBaker` + `LetterBakeSettings` (package, Editor/Snow);
  - `LetterMaps` (package, Runtime/Snow);
  - `XmasSnowBake` (menu + CLI);
  - `render.ps1 -Bake -NoRender`.
- **Run time:** about 1 min headless (948 frames).
- **Changes from §3.1:**
  - **Byte-exact 8-bit PNGs, not half-float EXR.** Unity's importer clamps HDR to 0..1 in this Gamma project; it was caught by the bake's own GPU read-back check. Frames are hi/lo byte pairs. The encoding is in `LetterMaps.cs`.
  - **3 textures** (times, letter, surface) instead of LetterMask/WriteTime/UnwriteTime/LetterId/SurfaceBelow/SurfaceAttr. The "nearest surface below" is a per-pixel distance; the sideways overhang search happens in the shader (step 2).
  - **Letter shape comes from a clean reference frame** (auto-picked: 181), not a max over all frames. The crow's light matte fringe makes letter edge pixels read as inked while it flies over them (frames 206–290).
  - **Timing trust rules:**
    - a write time is trusted only if the pixel is solid in the reference frame and wasn't occluded before it was written;
    - an unwrite time is trusted only if the pixel is still inked at the hold and the crow wasn't over it afterwards.
    - Everything else (anti-aliased edges, pixels under the crow) is filled from the nearest trusted pixel along the stroke.
  - **Letters are split by write frame** (`LetterBake.asset`, editable), because cursive joins letters and the "y" tail sweeps back under "ger".
  - **No `crowFeetLeave` marker:** the built-in `crowTakeoff` is the first frame the feet are off the letters, with the feet position.
- **Measured:**
  - name writes 1–181 and unwrites 817–877;
  - crow lands 296 (feet ≈ 864, 216) and takes off 854 (feet ≈ 853, 210);
  - letters T h e S o n g e r y, each with tight write/unwrite ranges.
- **Verified:**
  - the GPU read-back is byte-exact;
  - decoding the PNGs independently in Python agrees with the prototype maps (write 99.9%, unwrite 99.9% on solid pixels);
  - the subtitle region has no ink;
  - orientation is correct.
- **Known quirks:**
  - The thin top flourish of the "S" is written just after the S body (frames 85–92), so it's assigned to "o".
  - 5 px at the end of the "y" stroke unwrite at 817 (the pen tip goes first).
  - Neither matters for snow: the timing is per pixel either way.

## 5b. Step 2 done: static caps (2026-11-30)
- **Code:**
  - `SnowCaps` (component), `SnowLook` (asset);
  - the `OverlayKit/SnowCaps` shader and `SnowCommon.hlsl` (hashes/noise, LetterMaps decoding, the shared `ShadeSnow` lighting);
  - layers `FX_Caps` / `FX_Pile` in project setup;
  - `Caps` output layer (behind the base, between Back and the logo);
  - `render.ps1 -ResetSnow`;
  - `davinci/tools/review_composite.py`.
- **Rig fix:** `BuildOrRepairRig` now inserts a missing default layer at its default stack position instead of appending it.
- **Changes from §3.2:**
  - **One pass, not two.** Each pixel evaluates the ellipse union directly, plus 4 neighbour evaluations for normals.
  - **Quad size.** The quad only covers the name's bounding box plus the reach of the caps.
  - **Hard-max silhouette, soft-max shading.** The silhouette is the hard max of the ellipses (crisp). The shading height is a softmax-weighted average over all overlapping ellipses; without it, neighbouring columns whose surfaces sit 1 px apart showed as vertical streaks.
  - **Neighbours inside the ink count as level.** Otherwise the letter edge reads as a cliff: dark streaks along the contact line.
- **Tuned defaults:**
  - thickness 16 px, width ratio 1.3, sink 2.5 px;
  - minimum upwardness 0.5 with slope power 1.6: steep strokes like the "T" and "h" stems stay bare, which at 0.3 looked like an offset shadow of the stroke;
  - space fill 0.6, with gaps under about 14 px holding proportionally less, so the loops stay open and the name stays legible.
- **Look:**
  - sun 1.0, wrap 0.55, sky 0.5 (light blue) with a 40% floor, so undersides are blue, never black;
  - contact shadow only in the lowest 45% of the cap;
  - sparkle density 0.22, intensity 3.
- **Timing, already per pixel:**
  - growth from write + 20 frames to `capsFull` (660, a new marker), ease-out;
  - temporary outro: a cap vanishes 4 frames before its stroke unwrites.
- **Measured over a full Caps render (13 s for 949 frames):**
  - frames 0–30 are empty, and growth starts around 40;
  - full at 660 (about 31.7k px of snow), steady through the hold;
  - stroke by stroke from 815, gone by 876, so 947 and 948 are empty.
  - Frames 726 and 727 differ only by sparkle twinkle, which is continuous motion, not a pop.
- **Not yet:** checking per-letter equality, and tuning the growth curve (step 3).

## 5c. Steps 3–9 done (2026-11-30), awaiting the Resolve run
- **Step 3, balance:**
  - The per-letter growth timing was already fair: every letter is full at 660.
  - The final amounts weren't: thickness ranged 4.8–15.5 px per px of snow-holding edge (103% spread), from shape alone (long flat tops versus slanted strokes and tight gaps).
  - Added `SnowCapsBalancer`: it measures the real shader output at `capsFull` with the random variance off, then iterates per-letter height factors (clamped 0.5–2.2). `balanceStrength` 0.8 is applied live.
  - Result: spread 17% at full strength. With strength 0.8 plus the random ±15%, every letter is within ±25% of the mean.
- **Step 4, pile:** as in §3.4, with these changes:
  - mounds plus drifts;
  - a soft compressor at the screen-space limits instead of a hard cap (a hard cap gave a flat slab);
  - drifts scaled ×0.65 under the subtitle, so it keeps its shape;
  - subtitle limit at y 384, which just nestles its bottom edge (376 hurt readability on bright backgrounds);
  - cavity contact shadow, a `relief` grazing light, `exposure` 0.88;
  - no translucency on the thin fringe.
- **Kit additions:**
  - **Per-layer `supersample`** (Pile = 3): renders at N×, box-filtered on export, for anti-aliased mesh silhouettes.
  - **Leak fix:** the renderer leaked one `AsyncGPUReadback` buffer per layer per frame in headless renders, and ran out of memory at about 40 GB with the 3× pile. It now does a synchronous `ReadPixels` into one reused texture. Checked byte-identical to before on all 949 Back frames.
- **Step 5, melt:** as planned, eased in (`meltEaseIn` 1.8), so the pile holds while the letters lose their snow.
- **Step 6, falling caps:**
  - The cap field moved to `SnowCapField.hlsl`, shared with the clump and powder shaders.
  - The cap is cut into 6 px brick cells. Each cell's release frame (stroke under it unwrites − 4) and whether it holds snow are computed on the GPU by every shader from the same field, so the handoff is seamless. There is no hold-frame snapshot, unlike §3.3.
  - Clumps (`OverlayKit/SnowClumps`) fall and crumble, always before the pile top.
  - Powder (`OverlayKit/SnowPowder`, 3 puffs per clump) drags into a breeze of 0.9 px/frame and fades out.
- **Step 7, takeoff puff:** `SnowPuff` (powder shader, explicit mode) on Front at `crowTakeoff` 854 − 4, at the feet. Per-puff data goes in TEXCOORD4, because vertex COLOR is clamped to 0..1, which first made every puff about 1 px.
- **Step 8, builder:**
  - layers Back, Pile, Caps (behind the base), then Front;
  - Ground root, all the snow objects, markers `capsFull` 660, `pileFull` 690, `pileGone` 935;
  - menu items Balance Snow Caps and Rebuild Snow Accumulation;
  - `render.ps1 -ResetSnow`.
- **Step 9, Resolve:**
  - `Xmas.comp` gains `Ld_Pile`/`Mg_Pile` and `Ld_Caps`/`Mg_Caps` between Back and the logo. Checked with fuscript: 29 tools, no dangling inputs, chain Canvas → Back → Pile → Caps → Base → Hat → Front.
  - `xmas_config.lua` gets the inputs and expected tools.
  - `verify.py` stacks Pile and Caps in its reference, and checks Pile and Caps are empty at 0 and 947.
- **Checks on the full Unity render** (4 layers, 161 s), with `davinci/tools/snow_check.py`:
  - clean: 0, 947 and 948 are empty on every layer;
  - hold: 726 → 727 differs only in a handful of sparkle pixels;
  - bounds: no falling snow overlaps the pile in any outro frame;
  - caps: all letters within ±25%;
  - partial versus full render: 15 of 16 frames byte-identical; one pile frame differs by 1/255 in one pixel.
- **Still to do (you):** in Resolve run **2 Load Comp**, then **3 Render**, then `verify.ps1`, then pack the sheets. Then review the full motion and tune.

## 6. Out of scope
- Snow on the subtitle, footprints.
- Tree, presents, dents (the heightfield and shadows are ready for them).
- Replacing the example falling snow, and the looping hold snow (phase 3).
- String lights (phase 2).

## 7. Risks
- **Cursive letter splits:** connected components will merge joined letters. The manual x-split list in the bake fixes this; it's only needed for per-letter variance and offsets, since timing is per pixel anyway.
- **Gamma colour space:** lighting in a custom shader under Gamma needs care so the snow doesn't look grey or blown out. It's tuned against the contact sheet.
- **Tilt and pixel registration:** only the `Ground` root is tilted, so the letters and caps stay pixel-exact. The tilt changes where the pile's top appears on screen, so the subtitle clamp is done in screen space.
- **Sheet size:** the snow adds detail. The canvas is already full, so the sheet count shouldn't change, but the WebP size may grow a little.
- **Bright stream backgrounds:** white snow over white content. The blue shading and AO help, and the contact sheet includes a bright background to check.
