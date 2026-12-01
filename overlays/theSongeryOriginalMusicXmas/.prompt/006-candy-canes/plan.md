# Plan: 006 Candy Canes

## 1. What I found

- **Canvas:** 1280×456 at 60 fps, 100 px per unit. The hold frame is 726, the outro starts at 727 and the last frame shown is 947.
- **The right side at the hold frame** (`renders/_review/pile_caps_726_full.png`):
  - the pile's right shoulder tops out at about y 370 between x 1000 and 1100, then thins out to x 1170 (`endTaperPx` 160);
  - the tail of the "y" comes down to about x 1050, y 330;
  - the crow stands at about x 780–940.
  - So **x 1070–1130 is open from the pile up to the top of the frame.**
- **The pile is already a 3D scene:**
  - a heightfield mesh under the tilted `Ground` root (15°), on layer `FX_Pile`;
  - `ZWrite On`, with 3× supersampling on the Pile layer.
  - Anything placed under `Ground` on the same layer gets **nestled into the snow for free**: the drift in front hides the buried part through the depth test. This is what §3.4 of plan 005 set up for the tree and presents.
- **No scene lights.** All snow shading is custom, driven by `SnowLook` (`lightDirection` (-0.45, 0.75, 0.55) from the upper left and front; sky, rim and sparkle). The pile doesn't receive real shadows. The canes have to use the same `SnowLook` light, or they won't match.
- **Pile timing:**
  - grows unevenly from 20 to `pileFull` 690;
  - melts eased in (`meltEaseIn` 1.8) from 727 to 905, so it's still about 87% there at 785;
  - gone by `pileGone` 935.
- **Puffs:** `SnowPuff` already does a closed-form powder burst at a given frame and position (the crow takeoff puff on Front).
- **No existing models, and none are needed.** A candy cane is a tube swept along a straight shaft and a hook arc. I'll generate it as a procedural mesh in C#, with the stripes in the shader. That means:
  - no Blender step, no FBX import, no axis or scale conversion;
  - shape settings (length, hook radius, thickness, stripe count and twist) are live Inspector values, and the mesh rebuilds when they change, like `SnowPile` does.
  - If you later want a hand-modelled cane in Blender, the component can take an imported mesh instead, with the same shader and animation.

## 2. Decisions

| Topic | Decision |
|---|---|
| Placement | **Right of the name**, base cluster at about x 1100, at or just behind the pile's crest. Clear of the "y" tail and the crow. |
| Count and style | **3 classic red/white canes**: a thick red helical stripe, with thin red pinstripes beside it, on sugar white. Glossy hard-candy highlight. |
| Arrangement | The buried ends almost touch, like a bundle stuck in the snow. Visible heights about 115, 95 and 75 px, about 11 px thick. Leans about −14°, +5° and +20°. The hooks face different ways (left, right, and 3/4 toward the camera), so the 3D reads. Everything is set in a per-cane list in the Inspector. |
| Snow under them | The pile is thinning out at x 1100, so a **local mound** is added there. A small **collar** of raised snow goes around each cane where it comes out of the snow. |
| Entrance | **Pop up, staggered.** Each cane shoots out of the snow along its own axis, with a springy overshoot plus a lean wobble that settles down. A powder puff goes off as it breaks the surface. Default pops at 440, 470 and 500, after the crow lands (296) and with the pile already deep. All settled by about 560, well before the hold. |
| Exit | **Sink into the snow**, the pop in reverse but quicker, staggered at 740, 752 and 764 (about 18 frames each). A small puff each. They're gone by about 785, before the pile's main melt and before the caps fall (815) and the crow takes off (854). |
| Layer | **`Pile`** (under `Ground`). Nothing changes in Resolve: the canes come out in the existing Pile sequence. |
| Lighting | A custom shader that uses `SnowLook`'s light direction, sky and rim. So the canes and the snow are lit by the same fake sun. |

## 3. Architecture

### 3.1 `CandyCaneMesh` (procedural, package `Runtime/Props/`)
- **Path:** a straight shaft of length `L`, then a hook arc of radius `R` through about 200°. The hook stays a little open, which reads more like a real cane than a closed semicircle.
- **Tube:** a circle of `radius` swept along the path. It uses a parallel-transport frame, so it doesn't twist, and has a rounded hemispherical cap on the hook end. The buried end stays open, since it's never seen.
- **UVs:** `u` = arc length (in px, so the stripe density is the same in the hook as in the shaft) and `v` = angle around the tube, 0..1.
- **Resolution:** about 64 rings × 24 sides. It's cheap, and at 3× supersampling the silhouette stays round.
- The mesh is rebuilt only when the shape settings change (a hash check, the same pattern as `SnowPile`).

### 3.2 `OverlayKit/CandyCane` shader
- **Stripes:** `s = frac(u / pitch + v × twistSign)` gives a helical band.
  - The main red band covers about 35% of each pitch.
  - Two thin pinstripes sit beside it.
  - The stripe edges are anti-aliased with `fwidth`.
  - Colours, pitch, widths and twist direction are all properties.
- **Lighting**, from `SnowLook`:
  - wrap diffuse;
  - a sharp specular highlight and a softer broad sheen (hard candy);
  - a slight translucent glow on the white (sugar);
  - the `SnowLook` rim colour;
  - sky ambient, so the shaded side picks up the same cold blue as the snow.
- **Snow contact:** the cane darkens with a blue tint close to the snow surface. The cane knows its burial depth, which gives a contact-shadow band like the pile's own.
- **Output:** premultiplied, with `ZWrite On` and `ZTest LEqual`, like `SnowPile`. It's clipped below the ground plane (y < 0 in `Ground` space), so a cane can never poke out of the bottom of the pile.

### 3.3 `CandyCaneCluster` (component, `IOverlayFrameDriven`, under `Ground`)
- **Per-cane list:**
  - base position (x px, depth fraction);
  - lean (degrees), hook yaw, length, hook radius, thickness;
  - pop frame and sink frame (as offsets from the markers).
- **Pop, a closed-form function of the frame:**
  - The cane slides along its own axis from fully buried to its rest depth: `d(t) = 1 − e^(−ζωt)·cos(ω_d t)` (about 15% overshoot, settling in about 40 frames).
  - The lean wobble is a separate damped spring on the angle around the base pivot. It's kicked by the pop and settles to the rest lean.
  - Everything is deterministic, so scrubbing, partial renders and full renders all match.
- **Sink:** an ease-in slide back down with a small wobble, then hidden once it's fully under.
- **Puffs:** one `SnowPuff` per cane in explicit mode, on the frame the tip breaks the surface (and again on the sink), at the cane's screen position.
  - **Puff layer:** Pile (in front of the cane through depth) or Front. It goes on Pile unless the puff needs to show over the canes; I'll decide when I see it.

### 3.4 `SnowPile` additions (generic: the phase 4 presents can reuse them)
- **`mounds`:** a list of extra mounds (x, depth, radius, height, grow window), added to the shape before the subtitle limit. The cluster registers one under itself.
- **`collars`:** a small raised ring of snow around a point. Each cane registers one where it breaks the surface; it grows in with the pop and goes away with the sink.
- **Contact shading:** the existing cavity and contact term darkens the snow right around each collar. No real shadows are needed.
- **Optional `capsuleShadows`:** a soft fake shadow from each cane on the snow, using the `SnowLook` light direction. The cane is treated as a few capsules in the pile shader. It's off by default and kept only if it looks better.

### 3.5 Timing markers (profile, shown on the Timeline through Sync Markers)
`canesPop` (440) and `canesSink` (740). The per-cane staggers are offsets from these.

### 3.6 Files
```
unity/Packages/com.thesongery.overlaykit/
  Runtime/Props/     CandyCaneMesh.cs, CandyCaneCluster.cs
  Runtime/Shaders/   CandyCane.shader
  Runtime/Snow/      SnowPile.cs (+ mounds, collars), SnowPuff.cs (if it needs multi-instance tweaks)
  Runtime/Shaders/   SnowPile.shader (+ optional capsule shadows)
unity/Assets/Xmas/
  Effects/Props/     CandyCane.mat
  Editor/XmasSceneBuilder.cs   + BuildCandyCanes (under Ground, layer FX_Pile), markers, -ResetCanes
davinci/tools/snow_check.py    + cane checks (below)
```

## 4. Implementation steps
1. **Mesh and shader, static.** Build one cane at the hold frame and render the Pile layer at 726. Tune the stripes, gloss and lighting against the snow using `review_composite.py` (dark and bright backgrounds).
2. **Cluster layout.** Add the three canes, leans, hook yaws and the local mound plus collars. You review the hold frame composite.
3. **Pop and sink animation.** Springs, stagger and markers. Render 420–580 and 730–800 as contact strips.
4. **Puffs.**
5. **Builder.** `BuildCandyCanes`, then `render.ps1 -Build`, then a full Pile render.
6. **Verify** (§5), then the README: the cane settings and markers.
7. **Resolve:** no comp change. **(you)** re-render in Resolve and pack the sheets as before.

## 5. Verification
- **Clean frames:** Pile is still empty at 0, 947 and 948.
- **Hold continuity:** Pile at 726 equals 727 within ±1/255, apart from sparkle.
- **Settled by the hold:** the cane pixels at 600 and 726 are identical, so nothing is still wobbling.
- **Hidden when buried:** no cane pixels before the first pop or after the last sink. Below the snow surface, depth only, never a hard clip edge on screen.
- **Clearance:** the canes' bounding box at every frame stays clear of the letter mask and the crow region.
- **Determinism:** a partial render (e.g. 460–480) matches the full render.
- **Contact sheet:** 430, 450, 480, 520, 726, 745, 770, 790, on both backgrounds. You review the look.

## 5a. Done (2026-11-30): steps 1–6, waiting on the Resolve run
- **Code:**
  - `CandyCaneCluster` (package `Runtime/Props/`): the procedural mesh, the motion, and the `ISnowPileShaper` + `IPuffSource` hooks;
  - the `OverlayKit/CandyCane` shader;
  - `SnowPile`: `ISnowPileShaper` (mounds plus collars), the mesh widens to fit the mounds, and pure `SampleHeightPx` / `FinalHeightPx`;
  - `SnowPuff`: an optional `source` + `sourceIndex` in place of a marker;
  - builder: `BuildCandyCanes`, markers, the menu item **Rebuild Candy Canes (reset tuning)**, and `render.ps1 -ResetCanes`;
  - `snow_check.py canes`;
  - the README section.
- **Changes from the plan:**
  - **Pops at 560, not 440** (staggers 0/22/44). At 440 the pile was well short of full: the first cane came out almost its whole length, and the snow then grew up around it. At 560 the snow is nearly full, and the last cane is at rest by 674.
  - **`xPx` / `depth` mean where the cane comes out of the fully grown snow**, not where it enters the ground. With about 80 px of snow, the leans had fanned the ground-anchored bases across 130 px. The ground point is now worked back from the lean, so the canes stay bunched at the snow.
  - **Clipped under the snow surface, not just the ground.** The melting pile is slightly translucent (alpha × 0.85 when wet), so the buried part showed through as pink ghosts in the outro. The shader now discards the cane below the snow height where it comes out.
  - **Layout:** Tall x 1101 (lean +4°, hook right), Mid x 1091 (−12°, hook left), Short x 1112 (+19°, hook toward the camera). The mound is 60 px high, radius 60 px, which extends the pile to about x 1250.
  - **Puffs on Pile**, as 6 `SnowPuff` children (a pop and a sink per cane). They're subtle wisps. Each puff's `puffs`, `sizePx` and `opacity` turn them up.
  - **Capsule shadows not built** (they were optional). The collar plus the cane's blue contact band read well enough.
- **Checks** (full Pile render, about 95 s):
  - `canes`: visible 562–778; 680 vs 726 identical on the cane pixels; bounds x 1036–1154, y 262–401; 0 px within 4 px of the letters or the crow.
  - `clean`, `hold` and `bounds` still pass.
  - Partial versus full render: 575, 590, 600 and 765 byte-identical. 750 differs by 1/255 in 2 pile pixels at x 814–911, away from the canes: the same pile float noise as in 005.
- **Still to do (you):** re-render the Unity layers (the Pile output changed), then in Resolve **2 Load Comp** (no comp change) → **3 Render** → `verify.ps1` → pack the sheets.

## 6. Suggestions (deferred: left out for now)
- **A dusting of snow on the hooks:** a small cap on top of each hook, reusing the cap look. It would shake off as powder on the pop and on the sink.
- **A mint-green pinstripe** on one cane, as a little accent.
- **Sugar sparkle:** a few `SnowLook`-style glints on the white stripes, so the canes twinkle like the snow during the intro.
- **A crow reaction:** a small extra wobble of the tallest cane when the crow lands (296). That's before the pops, though, so it only works if the pops move earlier.

## 7. Risks
- **Occlusion of the buried part:** it only works if the snow in front of the cane is high enough on screen. Placing the bases at or behind the pile's crest, plus the local mound, handles it. Step 2 checks it at the extreme sink and pop poses.
- **Gamma colour space:** the red can go muddy or neon under the custom lighting. It's tuned against the contact sheet, as with the snow.
- **The melt catching the canes:** if `meltStart` or the ease change later, the sink has to stay ahead of it. `canesSink` defaults to `outroStart` + 13, so it moves with the outro.
- **Sheet size:** a small saturated red area. The WebP size impact should be minor.
