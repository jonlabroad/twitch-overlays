# Plan: 007 Adjust Snow + Dropping Gifts

## 1. What I found

All measurements are on the hold frame (726): the current Pile render plus the base frame.

- **Snow beside the G.** "ORIGINAL SONG" ends at x 718; the G covers about x 645–718, y 345–387.
  - Today the subtitle limit (`subtitleXEndPx` 725, `subtitleBlendPx` 80) lets go right at the G.
  - The pile top is 2–8 px under the subtitle bottom along the G (y 389–395, against 384–387).
  - It then climbs to y 373 at x 740 and y 365 at x 760, so it rises up **beside** the G. That's the crowding.
- **Right edge.** The base pile ends at `xEndPx` 1170 (taper 160). The cane mound (radius 60 at x ~1101) widens the mesh to ±2.5 radii, and its gaussian tail carries visible snow out to about x 1215, with a blue fringe past that. The canes are at x 1036–1154.
- **Space under "ger"** (x 755–1000), from the letter bottoms to the pile top:

  | x | 760–800 | 840–930 | 940–1000 |
  |---|---|---|---|
  | Letter bottom (y) | ~325 (g descender) | 280–305 | 315–333 (y tail) |
  | Pile top (y) | 365–368 | 369–383 | 367–369 |
  | Free height | ~40 px | 77–96 px | 35–55 px |

  - So the middle can take a taller gift; the sides need low, more buried gifts.
  - Lowering the snow by the G (part 1) gives the left gift a little more room.
- **The crow** is perched at x 780–940, y 70–215 from 296. Gifts dropping into "ger" fall **behind** it and behind the letters and caps (the stack is Pile → Caps → Base). It's only a few frames at falling speed.
- **Pile growth:** each vertex grows over its own window inside 20–690, so the pile is roughly 55–70% grown by 430–520. After a gift lands, the snow keeps rising around it, which nestles it in for free.
- **Reusable pieces from 005/006:**
  - the `Ground` root, Pile layer at 3× supersampling, `ZWrite` occlusion by the drift in front;
  - `ISnowPileShaper` (mounds, collars), `SnowPile.SampleHeightPx`, `SnowPuff` with an `IPuffSource`;
  - `SnowLook` lighting, the cane shader's snow-contact tint and its clip under the snow surface.

## 2. Decisions

| Topic | Decision |
|---|---|
| **Gap at the G** | The snow stays **at least about 10 px below and beside the subtitle** around the G, then climbs gently over about 140 px to the right instead of rising beside it. |
| **Right edge** | Pulled in **about 35 px, to about x 1180**. The canes don't move, and there's still snow under and just past them (rightmost cane pixel 1154). |
| Gift placement | **All 3 under "ger"**. Starting layout, set in a per-gift list in the Inspector: **Left** x ~790, low and buried (~36 px showing); **Middle** x ~885, tallest (~55 px); **Right** x ~968, low (~34 px). Different yaws (about −25°, +12°, +35°) so each shows two side faces plus its top. Different depths, so they don't sit in a row. |
| Colours | 2 red and 1 green, ribbons in the opposite colour. **Green in the middle** (red ribbon), red on the sides (green ribbons). Which gift is which is one setting per gift. |
| Model | **Procedural in Unity**, no Blender. A softly bevelled box; a ribbon band each way; a bow of 2 loops, 2 notched tails and a knot, swept from a flat ribbon strip. |
| Look | **Foil wrapping:** strong specular, a fake reflection of the environment (`SnowLook` sky above, snow white below) and a faint crinkle so it glints. **Satin ribbon:** a highlight that runs along the ribbon. Lit by the `SnowLook` light, with the same blue snow-contact tint as the canes. **No snow builds up on the gifts.** |
| Motion | **Closed form, from an artist rest pose** (your pick). You set where each gift ends up; the fall, tumble, plop, rebound and rocking are worked out backwards from that. Deterministic and scrubbable. |
| Snow reaction | **A dent** under each gift (the snow is pushed down under its footprint), **a lip** pushed up round it, **a fluffy ripple** (a damped ring that runs out and settles), **a powder puff**, and a few **clumps** thrown out that land back on the pile. |
| Timing | **Drops at about 430, 470 and 510** (marker `giftsDrop` 430, staggers 0/40/80), before the canes (560). Each is fully at rest about 60 frames after landing. Nothing moves after the pile is full at 690. |
| Outro | **They ride the melting snow down, then drop off the bottom.** Each gift follows the snow surface under it as it melts, tipping a little. Then, staggered from about 845, it falls out of frame. All gone by about 900, before the pile fades (905–935). |
| Layer | **Pile** (under `Ground`). Nothing changes in Resolve. |

## 3. Architecture

### 3.1 Part 1: snow near the G and the right edge (`SnowPile`)
- **The gap at the subtitle**, done in screen space like the existing limit:
  - `subtitleGapPx` (default 10): across the subtitle's span, the limit becomes `subtitleBottom + gap`, not 384.
  - Separate **left and right blends**: `subtitleBlendLeftPx` stays 80; `subtitleBlendRightPx` defaults to 140, so the climb after the G starts later and is gentler.
  - `subtitleXEndPx` is measured from the real G edge (718) + gap rather than 725.
  - The soft compressor (`limitSoftnessPx`) already rounds peaks into the limit, so the ramp stays rolling rather than flat-topped.
- **The right edge:**
  - Each side gets its own taper (`endTaperLeftPx`, `endTaperRightPx`).
  - **Shaper mounds fade out at the pile's ends.** A mound is multiplied by a taper that reaches 0 at `xEndPx + moundOverhangPx` (default 20). The cane mound can no longer carry snow out to 1215. The mesh stops widening by 2.5 radii; it widens only to that limit.
  - Retune the defaults: `xEndPx` about 1160, right taper about 90, cane mound offset −8 px. The target is a visible edge at about x 1180, still clearly under the canes.
- **Check:** the canes still need the drift in front to hide their buried parts during the pop and the sink. Rerun `snow_check.py canes`.

### 3.2 `GiftMesh` (procedural, package `Runtime/Props/`)
A gift is built in its own space, in px, with y up and the bottom face at y = 0. It has three submesh groups, each with its own material slot (or a material ID in the UVs, so one draw call):
- **Box:** width × depth × height, with a small bevel (about 2 px, 2 segments) so the edges catch light. UVs are in px per face, for the crinkle. A face ID is stored for the shader.
- **Ribbon bands:** two strips, one along x and one along z. Each is a thin shell offset about 0.6 px from the faces (top and all four sides), `ribbonWidthPx` wide, with bevelled edges so they read as raised. Their UVs run along the ribbon, for the satin highlight.
- **Bow:** a flat ribbon cross-section (width × thickness) swept along curves with a parallel-transport frame. This is the same sweep code as the cane, moved into a shared `SweepMesh` helper.
  - **2 loops:** teardrop curves from the knot, about ±35° off the top, rising `loopHeightPx` with a slight droop. A half-twist along each loop, so the inside of the ribbon shows.
  - **2 tails:** S-curves lying over the top and down a side face, with V-notched ends.
  - **The knot:** a short wrapped band.
  - Settings: loop count (2–6, so a fuller "pom" bow is one setting away), loop length, width, tilt, droop, tail length and notch depth. They're per gift with shared defaults.
- The mesh is rebuilt only when the shape settings change (a hash check, as for the canes).

### 3.3 `OverlayKit/Gift` shader
- **Foil paper:**
  - Blinn-Phong with a sharp highlight plus a broad sheen, from the `SnowLook` light.
  - A **fake environment reflection**: the reflected view direction picks a gradient, `SnowLook` sky colour above the horizon and snow white below. This is what makes it read as shiny without a real environment.
  - **Crinkle:** a low-amplitude normal noise (cells about 6–10 px), so the highlight breaks into glints.
  - Colour and gloss settings for each paper colour.
- **Satin ribbon:** an anisotropic highlight along the ribbon's UV direction, softer and wider than the foil's.
- **Snow contact:**
  - A blue occlusion band within `contactPx` above the snow, as on the canes.
  - A fake shadow on the gift's own lower faces from the bow (a simple height term, not real shadows).
- **Clipped under the snow surface:**
  - **SnowPile publishes its heightfield** each frame as a small float texture (columns × rows) with its transform.
  - The gift shader samples it at each pixel's ground-space (x, z) and discards anything under the snow.
  - Without this, the gifts' buried bottoms would show through the translucent wet snow in the outro (the same problem the canes had). The canes can move to this later too; their current single-point clip works for them.
- **Output:** premultiplied, `ZWrite On`, `ZTest LEqual`.

### 3.4 `GiftDrop` (component, `IOverlayFrameDriven`, `ISnowPileShaper`, `IPuffSource`, under `Ground`)
- **Per-gift list:**
  - rest pose: x px, depth fraction, yaw, extra tilt, burial depth (px below the final snow surface);
  - size, paper and ribbon colours, bow settings;
  - drop offset and exit offset (from the markers).
- **Rest pose:** the gift sits on the snow, tilted to match the surface. It's lowered by `buryPx` into the *final* (frame 690) surface.
- **Fall** (`dropFrame − fallFrames` → impact):
  - It starts above the top of the frame with a small sideways drift.
  - Height follows gravity, `y(t) = y_impact − ½g(t_impact − t)²`, with `g` in px/frame².
  - **Tumble:** its orientation is the rest pose × a spin about a seeded axis, with an angle that unwinds to a small leftover tilt (about 8–15°) at impact. It looks like it was spinning and lands *nearly* flat.
- **Impact and plop** (closed form after impact, like the cane pop):
  - **Sink:** it punches past its rest depth by `plopPx` (about 10 px), springs back slightly over rest, and settles: `d(t) = rest + plop·e^(−t/τ)·cos(ωt)`.
  - **Rocking:** the leftover tilt decays as a damped spring about the lower edge it landed on, so it rocks onto its base.
  - **Rest:** everything is exactly at rest `settleFrames` (about 60) after impact; past that, the pose is just the rest pose. This keeps the hold check exact.
- **Exit:**
  - **Melt-ride:** the gift's height tracks the melting snow under its footprint (the minimum of a few samples), offset to keep the same burial. Uneven melt tips it slightly.
  - **Fall-out:** at `exitFrame` it falls under gravity with a small tilt. The drift in front covers it as it goes, then it's off the bottom of the frame. A small puff fires as it breaks free.
- **Snow shaping:** a new pile hook (§3.5).
  - **Carve:** inside the rotated footprint (shrunk by about 1 px), the snow is capped at the gift's bottom face, so no snow pokes through the gift. As the pile keeps growing, the snow rises around the gift but never inside it.
  - **Lip:** a ring of raised snow around the footprint. It appears at impact (by about 30% of `plopPx` volume) and grows a little with the pile.
  - **Fluffy ripple:** after impact, a damped radial ring runs outward (amplitude about 3–4 px, gone in about 25 frames), and the dent wobbles with the sink spring. The snow looks soft, not rigid.
- **Puffs:** an impact puff per gift (Pile layer) and an exit puff, through `IPuffSource`, as for the canes.
- **Clumps:**
  - 4–8 seeded bits of snow thrown from the lip on closed-form arcs. They land back on the pile surface (`SampleHeightPx`) and fade into it.
  - They're drawn with the existing `SnowClumps`/powder look in explicit mode, or a small new mode of `SnowPuff` (`chunks`), whichever fits best once I'm in the code.

### 3.5 `SnowPile`: a deformer hook
- `ISnowPileShaper` stays as it is for static shape (mounds, collars).
- New `ISnowPileDeformer.Deform(int frame, SnowPileField field)`. It's called after growth, melt and collars, and gets the vertex grid (px x, z, height) to edit in place.
  - The gifts use it for the carve, lip and ripple.
  - It's a pure function of the frame, like everything else, so scrubbing and partial renders still match.
- The shading pass (the cavity/contact vertex colours) runs **after** the deformers, so the dents get the blue contact shading automatically.
- **Optional, off by default:** a fake soft shadow on the snow from each gift's box, offset away from the `SnowLook` light, written into the contact term. Kept only if it looks better at the hold.

### 3.6 Timing markers (profile)
- `giftsDrop` (430): the first impact; the per-gift staggers are offsets from it.
- `giftsExit` (845): the first fall-out.
- Both are on the Timeline through Sync Markers. `giftsExit` is tied to `outroStart` + 118, so it moves with the outro.

### 3.7 Files
```
unity/Packages/com.thesongery.overlaykit/
  Runtime/Props/     GiftMesh.cs, GiftDrop.cs, SweepMesh.cs (shared with CandyCaneCluster)
  Runtime/Shaders/   Gift.shader
  Runtime/Snow/      SnowPile.cs (+ gap/blend/taper params, mound end-fade, ISnowPileDeformer, height texture)
                     SnowPuff.cs (+ chunks, if used)
unity/Assets/Xmas/
  Effects/Props/     Gift.mat
  Editor/XmasSceneBuilder.cs   + BuildGifts, markers, pile retune, -ResetGifts
davinci/tools/snow_check.py    + gap and gifts checks
```

## 4. Implementation steps

**Part 1: snow** (on its own, so you can review and ship it before the gifts):
1. Add the gap, the split blends, the per-side taper and the mound end-fade to `SnowPile`; retune in the builder.
2. Render Pile at 726 and check the composite (both backgrounds) plus the G gap measurement. **You review.**
3. Full Pile render. Rerun the `clean`, `hold`, `bounds` and `canes` checks.

**Part 2: gifts:**

4. **Mesh and shader, static.** One gift at its rest pose on the 726 hold frame. Tune the foil, the ribbon and the bow against the snow.
5. **The three-gift layout.** Rest poses, colours and burial depths; the height texture and the clip. **You review the hold composite.**
6. **Deformer hook:** carve and lip, static at the hold.
7. **Fall, plop and rock**, plus the ripple. Contact strips at 400–580.
8. **Puffs and clumps.**
9. **Exit:** melt-ride and fall-out. Contact strip at 820–910.
10. **Builder:** `BuildGifts`, then `render.ps1 -Build`, then a full Pile render.
11. **Verify** (§5), then the README (gift settings and markers).
12. **(you)** Resolve: **2 Load Comp** (no comp change), then **3 Render**, then `verify.ps1`, then pack the sheets.

## 5. Verification
- **G gap:** at every frame from 600 to 726, no pile pixel (alpha > 20) is within 10 px of subtitle ink. Checked with a distance transform on the base's subtitle mask.
- **Right edge:** at the hold, the pile has no alpha past x ~1185, and there's snow under every cane's base column.
- **Clean frames:** Pile is empty at 0, 947 and 948.
- **Hold continuity:** Pile at 726 equals 727 within ±1/255, apart from sparkle.
- **Settled:** gift pixels at 700 and 726 are identical (everything is at rest and the pile is full).
- **No snow on the gifts:** inside each gift's screen footprint above the snow line, the pixels at the hold are gift pixels (not snow white).
- **Clearance:** at the hold, the gifts' bounding boxes are at least 4 px from the letter mask and the crow region.
- **Off by 900:** no gift pixels from 900 on.
- **Determinism:** partial renders (440–460 and 850–870) match the full render.
- **Contact sheets:** the gap and the edge at 726; drops at 425, 432, 440, 470, 520; exit at 840, 860, 880. On both backgrounds. **You review the look.**

## 5a. Done (2026-12-01): Part 1, waiting on the Resolve run
- **Code (`SnowPile`):**
  - `subtitleBottomPx` 387, `subtitleEndGapPx` 10, `subtitleEndGapWidthPx` 90, `subtitleRampRightPx` 140;
  - `subtitleXEndPx` 725 → 718, the G's real edge (code default and scene);
  - `moundOverhangPx` 20, `moundEdgeFadePx` 60;
  - `snow_check.py gap`; README updated.
- **Changes from the plan:**
  - **No per-side end taper.** Stopping the cane mound at the edge was enough to bring the edge in; the base pile's `xEndPx` / `endTaperPx` are unchanged.
  - **The cane mound offset isn't changed.** The canes and their mound are exactly as they were.
- **Result at the hold** (`renders/_review/gap_726_full.png`, `gap_726_zoom.png`):
  - closest snow to the G is 12.0 px (it was 1.4);
  - the right edge is at x 1179 (it was 1221);
  - the snow climbs to the old height by about x 870, under "ger";
  - the Short cane now comes out at the start of the right-hand slope instead of on a shelf (`gap_canes_strip.png`).
- **Checks** (full Pile render, 93.5 s):
  - `gap`: closest to the G over frames 300–726 is 12.0 px; snow under every cane column;
  - `clean`, `hold`, `bounds` and `canes` all OK, and the canes still hide their buried parts through the pop and the sink.
- **Still to do (you):** re-render the Unity layers if you're not using this Pile render, then in Resolve **2 Load Comp** (no comp change) → **3 Render** → `verify.ps1` → pack the sheets.

## 5b. Done (2026-12-01): Part 2, waiting on your review and the Resolve run
- **Code:**
  - `Runtime/Props/GiftMesh.cs` (box + bow), `GiftDrop.cs` (motion, dents, puff source), `Runtime/Shaders/Gift.shader`;
  - `SnowPile`: `ISnowPileDeformer` + `SnowPileField`, `HeightTexture`; `SnowPile.shader`: the melting snow stays opaque;
  - builder `BuildGifts` (markers `giftsDrop` 430, `giftsExit` 877, `Puff<i>Land/Free`), `render.ps1 -ResetGifts`;
  - `snow_check.py gifts` (and the cane check now ignores x < 1020, where the red gifts are); README.
- **Revised after review:**
  - **Grouped closely:** Middle x 884 (green, at the back, depth 0.77), Left x 824 and Right x 941 (red, in front, depths 0.60 / 0.61). Footprints about 3 px apart. Bounds at the hold x 795–967, y 341–413; closest to the letters 15.1 px.
  - **They land once the snow has about finished growing:** 620 / 640 / 660 (`giftsDrop` 620), after the canes pop. Within 4 px of full height there by 615, done by 645. `settleFrames` 45, so all are still by 705.
  - **They no longer ride the growing snow up:** the bottom is fixed at `buryPx` under the fully grown snow. `landBuryPx` and the front-snow landing are gone.
  - **The gaps under the gifts were real in editor renders:** the stencil (used to keep the melting snow opaque over the gifts) isn't cleared between frames there, so the snow went missing wherever a gift had plopped. The command-line render was fine, which is why the first check missed it. Fixed by dropping the stencil: the melting pile is simply opaque now (it was 85% opaque when wet).
  - (Earlier, wrong: "the dark gaps are not in the renders".) Checked after the fix: a command-line render forced to DX12 matches the DX11 render exactly (frames 600–760), and `gifts` now fails on any see-through gap right under a gift.
- **Revised again after review:**
  - **In front of the snow:** the group now sits on the front slope of the drift, in full view, just sunk in (`buryPx` 5): Left x 821 / depth 0.21, Middle x 884 / 0.27, Right x 941 / 0.21; yaws −15 / 10 / 20; `followSlopeDepth` 0.85, so they sit flush on the slope. Bounds at the hold x 789–966, y 343–421; closest to the letters 31 px.
  - **Angle and placement (after "ugly 45 degree corner"):** following the front slope tipped them to face the camera. Now upright (`followSlopeDepth` 0.1, pitch 9–10), yaws −22 / 10 / 26, with the front faces just in front of the crest: Left x 818 / depth 0.45, Middle 884 / 0.48, Right 944 / 0.44. Each sits at the snow height along its front face (`SeatPx`), tucked in 5 / 3 / 6 px. Tried and dropped: sitting them on the front slope (shafts cut into the drift behind them, or floating) and banking snow up under them (pillars). At the hold: x 789–970, y 321–391, closest to the letters 6.1 px.
  - **Gravity fixed:** the fall was the wrong way round (fastest at the top, slowing into the snow). Now it comes in at `entrySpeedPx` (4) and accelerates all the way down: about 6 px/frame entering, 22 px/frame at impact. Every Pile frame 560–905 was checked for see-through pixels under the snow line below the gifts. The only ones are sky between boxes, under a falling gift, or round them on the bare ground late in the outro.
- **First layout (superseded):** Left x 792 (red), Middle x 884 (green, red ribbon), Right x 968 (red). Depths 0.66 / 0.64 / 0.68.
- **Changes from the plan:**
  - **Deeper in the pile** (0.64–0.68, not around the crest). With the front face on the crest, the dent removed the snow that should hide the bottom, and the gifts looked perched.
  - **They land into the snow in front of them too** (the lower of the footprint and the snow just in front, then `landBuryPx`), and settle to `buryPx` as the pile grows round them.
  - **Slope following** is mostly side to side (`followSlopeDepth` 0.25): behind the crest the snow falls away and tipped the tops out of sight.
  - **No per-pixel clip under the snow.** It notched the box bottoms in the outro. The melting pile is opaque instead, so there's no ghost (a stencil version broke in the editor, see below).
  - **Ribbon bands are painted** by the shader from the local position, not a separate shell.
  - **Clumps** are the puffs' existing chunks.
  - **Exit is later than planned** (877–891, gone by 906, not 845–900). They ride the melt down to the ground first; the pile fades from 905.
  - **The right gift drifts in from the left**, so its fall stays out of the canes' area (x ≥ 1020).
- **Checks** (full Pile render, 98 s): `gifts`, `gap`, `clean`, `hold`, `bounds`, `canes` all OK. The 700 vs 726 mask differs by 1 px (the snow line's sparkle). Partial renders (440–460, 850–869) match the full render exactly.
- **Review images:** `renders/_review/gifts_726_full.png`, `gifts_726_zoom.png`, `gifts_726_bright.png`, `gifts_drops.png`, `gifts_exit.png`.
- **Open:** the crow in the base frames is partly see-through, so a falling gift shows through it for a few frames (the middle at ~396, the left at ~434). Angling the drops (`driftPx`) can avoid it.
- **Still to do (you):** review, then in Resolve **2 Load Comp** (no comp change) → **3 Render** → `verify.ps1` → pack the sheets (check the WebP size).

## 6. Suggestions (left out for now)
- **Flakes swirl round the falling gifts** (the project description's force-field idea). The flakes are closed form, so it would be a displacement near each gift's path rather than a Unity force field.
- **A gold-edged gift tag** hanging off one bow.
- **A glint sweep:** a single specular streak across the foil as each gift settles.
- **A crow reaction:** a small head turn toward the gifts as they land. It's video, so only through an idle clip (later phase).

## 7. Risks
- **Tight space at the sides** (35–40 px under the g descender and the y tail). The side gifts have to be well buried and fairly flat. The bow height is what usually collides; the clearance check catches it, and the bow settings are per gift.
- **Falling behind the crow and the letters.** It's correct for the layer order and brief. If it looks odd, the drop paths can be angled to come in from the right.
- **Carve vs mesh resolution.** Pile vertices are about 3.3 px apart in x and 4.3 px in depth. Carve edges on a rotated footprint may stair-step. Shrinking the footprint 1 px and letting the gift's own faces cover the edge should hide it; if not, raise `rows`.
- **Foil in Gamma colour space:** the reflection can blow out or go muddy. It's tuned against the contact sheet.
- **Exit crowding:** caps fall from 815, the crow takes off at 854, and the name unwrites from 817 to 877. The gift exits at 845–890 add to a busy stretch; the staggers can spread later if needed, as long as they're gone before the pile fades at 905.
- **Sheet size:** saturated red and green foil with glints is more detail. The WebP size should grow a little; it's checked after packing.
