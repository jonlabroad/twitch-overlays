# Xmas overlay: Unity effects project

This Unity project renders effect layers that sit on top of (or behind) the existing animated logo
(`overlays/baseRavenAnimation/images`). Each layer is a transparent PNG sequence plus a ProRes 4444 movie.
The layers line up with the logo pixel-for-pixel and frame-for-frame, so they drop into Resolve at 0,0 with no transform.

- Unity **6000.3.10f1**, URP, **Gamma** color space
- Canvas **1280×456 @ 60 fps**. The frame count is read from the logo folder (949, frames 0–948; frame 948 is blank)
- Frame N of the logo = frame N on the Unity Timeline = output frame N

## Layout

| Path | What |
|---|---|
| `Packages/com.thesongery.overlaykit/` | Reusable framework (any themed overlay): rig, clock, renderer, exporter, shaders |
| `Assets/Xmas/XmasProfile.asset` | Canvas, fps, paths, output prefix, **timing** (markers + letters) |
| `Assets/Xmas/Scenes/Xmas.unity` | The scene (built by script) |
| `Assets/Xmas/Timeline/Xmas.playable` | Master clock, 60 fps |
| `Assets/Xmas/Editor/XmasSceneBuilder.cs` | Builds/repairs the scene, creates the example effect |
| `../renders/` | Output (git-ignored) |

## Everyday use

1. Open the project in Unity Hub, then open `Assets/Xmas/Scenes/Xmas.unity`.
   If something looks broken, run **Tools → Overlay → Xmas → Build Scene**. It's safe to re-run: it repairs the rig and cameras and never touches your effects.
2. Set the **Game view** to *Overlay 1280x456*. The Game view shows the composite exactly as it will stack in Resolve:
   back layers, then the logo, then front layers, over a dark background.
3. Scrub with the **Timeline** window (select `OverlayRig`) or with the *Frame* slider in the OverlayRig inspector.
   Every effect follows the frame. The Scene view shows the logo as a guide behind the effects, the canvas outline,
   marker positions and letter boxes.
4. Render with **Tools → Overlay → Render…** (frame range, layers, movies), or headless with the editor closed:
   ```powershell
   ./render.ps1                       # everything
   ./render.ps1 -Start 700 -End 760   # a range
   ./render.ps1 -Layers Back,Front,Debug -NoMovie
   ./render.ps1 -Build                # project setup + scene build first
   ```

Output in `overlays/theSongeryOriginalMusicXmas/renders/`:
```
Back/Xmas_Back_0000.png …   Front/Xmas_Front_0000.png …    straight-alpha PNGs, 1280x456
Xmas_Back.mov  Xmas_Front.mov                               ProRes 4444 + alpha
preview_composite.mp4                                       background + back + logo + front, for quick review
```

### Into Resolve
Put the logo sequence and the layer PNGs/movies on a 1280×456, 60 fps timeline, all at position 0,0, scale 1, starting at the same frame:
`Back` under the logo, `Front` over it. Downscale to the delivery size at the end, as before.

## Adding things

**A new effect** goes on an existing layer. Put the objects on that layer's Unity layer (`FX_Back` or `FX_Front`), and position them in pixels with `profile.Pixels.ToWorld(x, y)`
(top-left origin, like Resolve). World space: the canvas runs from (0,0) to (12.8, 4.56), at 100 px per unit.

**A new output layer** (e.g. `Caps`): add an entry to `OverlayRig → Layers` (name, Unity layer such as `FX_Extra1`, Behind/InFront),
then click **Repair cameras**. Its camera, render target, preview slot and output folder all follow automatically.

**Materials:** use the `OverlayKit/Premultiplied` shader (or `OverlaySceneBuilder.EnsureMaterial`). Ordinary alpha-blended
shaders render onto a transparent target with wrong alpha (dark fringes). Tick *Additive* for glows.

**Animation:**
- **Keyframes:** put Animation tracks on the Timeline.
- **Code:** implement `IOverlayFrameDriven.ApplyFrame(ctx)`. It's called with the exact frame during scrubbing, playback and rendering. It must be deterministic and idempotent (the same frame twice is a no-op).
- **Particles:** add `DeterministicParticles` next to a ParticleSystem. It sets a fixed seed and steps once per frame over a window:
  - **Start:** a frame or a marker such as `outroStart`.
  - **Prewarm:** simulates ahead so the canvas is already covered when the effect appears.
  - **Fade in:** opacity is exactly 0 on the start frame. This matters for frame 0, which React shows while idle.
  - **End:** a frame or a marker such as `hold`. Either fade out (opacity reaches 0 at the end frame) or let the particles clear on their own.

**Timing:** everything is optional and lives in `XmasProfile → Timing`.
- **Markers:** `nameWriteEnd`, `crowLand`, `hold` (726), `outroStart` (727), `crowTakeoff`, `nameUnwriteStart`, `lastShown` (947), plus your own. Each has an optional pixel position.
  - **`lastShown`:** the last frame React plays. It stays on screen after the outro, so anything in the outro must be gone by it. Use it, not the end of the sequence: the base folder has 949 frames, but React plays 948 (0–947).
- **Letters:** label, write/unwrite frame ranges, pixel bounds.
- **From code:** `ctx.Timing.TryGetFrame("crowLand", out var f)`, `letter.WriteProgress(frame)`, `Timing.LetterAt(pixel)`.
- **On the Timeline:** **Tools → Overlay → Sync Markers to Timeline** shows them while scrubbing. The profile stays the source of truth.

## Snow letter maps

The snow caps don't look at the base frames. They read **letter maps** baked from them once:
**Tools → Overlay → Xmas → Bake Letter Maps**, or headless with `./render.ps1 -Bake -NoRender`. Re-bake whenever the base animation changes.

- **Inputs:** `Assets/Xmas/Effects/Snow/LetterBake.asset`. This holds the ink colour, the subtitle exclusion rect, and the **letter cuts**.
  - Letters are split by the frame the pen starts writing them, not by position: cursive joins letters, and the "y" tail sweeps back under "ger".
  - To fix a letter boundary, change its `writeStartFrame`.
- **Outputs:** `Assets/Xmas/Effects/Snow/Baked/LetterMaps.asset`, plus three byte-exact PNGs. The encoding is documented in `LetterMaps.cs`:
  - write/unwrite frame per pixel;
  - letter ID, ink coverage, and distance down to the stroke below;
  - upward-facing surfaces, with slope, free space above, and run ends.
- **Profile updates:** the bake also fills `XmasProfile → Timing → Letters` and sets the markers `nameWriteEnd`, `nameUnwriteStart`, `crowLand` and `crowTakeoff`, with the crow's feet positions.
- **Debug images:** in `../renders/_bake/`:
  - `letters.png`: letters in colour, surfaces in white, crow feet crosses.
  - `writeTime.png` and `unwriteTime.png`.
  - `filled.png`: red/blue = timing filled in from neighbours, where the crow hid the pixel.
  - `capEnvelope.png`: where flat 14 px caps would sit.
  - `crowContact.csv`.
- **How it handles the crow:**
  - The letter shape comes from one clean reference frame (auto: the full name before the crow touches it, frame 181). The crow's light matte fringe makes edge pixels look inked while it passes, so a max over all frames would be wrong.
  - Pixels the crow hid when they were written or unwritten take their timing from the nearest trustworthy pixel along the stroke.

### Snow caps
`Effects/Snow/Caps` (component `SnowCaps`, shader `OverlayKit/SnowCaps`) draws the caps on the **Caps** layer, behind the base.
It has no simulation: the caps are a function of the frame and the letter maps, so scrubbing is instant and every render matches.
- **Shape (on the `SnowCaps` component, all live):**
  - `thicknessPx`: overall amount.
  - `widthRatio`: lump width and overhang.
  - `minUpwardness` / `slopePower`: how steep a stroke can still hold snow.
  - `spaceFill`: how much of the gap to the stroke above can fill.
  - `endTaperPx`, `noiseAmount` / `noiseScalePx`, `letterVariance`, `seed`.
  - `letterOverrides`: per-letter height scale and grow offset, by index in `LetterMaps.letters`.
- **Timing:**
  - Each stroke's cap starts `growDelayFrames` after the pen writes it.
  - Every cap is full by the `capsFull` marker (660), so late letters catch up.
  - In the outro, the cap is cut into `clumpCellPx` cells. Each cell stops drawing `releaseLeadFrames` before the stroke under it unwrites, and falls as a clump instead (see below).
- **Balance:** letter shapes differ a lot (long flat tops versus slanted strokes), so some letters would end up with far less snow.
  - **Tools → Overlay → Xmas → Balance Snow Caps** renders the caps at `capsFull`, measures each letter's average cap thickness, and stores per-letter `balanceFactors`. It runs automatically when the caps are created or reset.
  - `balanceStrength` (0.8) decides how much of that is applied.
  - Re-run it after big shape changes.
- **Shared code:** the shape and shading are in `SnowCapField.hlsl`, shared with the falling clumps.

### Falling caps, powder, takeoff puff (outro)
- **`Effects/Snow/CapClumps`** (`CapFalloff`, mode Clumps, layer Caps): each released cell falls as a clump of exactly the cap pixels it held.
  - Motion is closed-form: gravity, a sideways pop, spin.
  - It crumbles away within `crumbleFrames`, and always before it reaches `pileTopPx`.
  - `wind` is the breeze.
- **`Effects/Snow/CapPowder`** (`CapFalloff`, mode Powder): `puffsPerClump` soft puffs shed by each crumbling clump. Drag pulls them into the breeze, and they fade before the pile. It uses the Clumps object's motion settings.
- **`Effects/Snow/TakeoffPuff`** (`SnowPuff`, layer Front, in front of the crow's legs): a burst at the `crowTakeoff` marker's frame and feet position. Count, direction, cone, size, opacity and breeze are all on the component.
- **Determinism:** release frames, which cells hold snow, and all motion are computed in the shaders from the frame, so scrubbing and partial renders match.

### Snow pile
- **Object:** `Effects/Snow/Ground/Pile` (`SnowPile`, shader `OverlayKit/SnowPile`, layer Pile, behind the base).
  - It's a 3D heightfield mesh. Its parent `Ground` is tilted `tiltDegrees` (15) toward the camera, so the top of the snow shows.
  - Future things that sit in the snow (presents, a tree) go under `Ground`.
- **Shape:**
  - drifts plus `mounds`, tapering at both ends;
  - `heightPx` sets the height;
  - `maxTopPx` / `subtitleTopPx` limit how high it reaches on screen, with peaks rounded off over `limitSoftnessPx`;
  - under the subtitle the drifts are scaled by `subtitleHeightScale`.
  - The subtitle always draws over the pile, so a little overlap only nestles it.
  - **At the subtitle's last letter (the G)**, the pile keeps a clear gap below and beside it instead of nestling:
    - `subtitleEndGapPx` (10) below `subtitleBottomPx` (387), over the last `subtitleEndGapWidthPx` (90) of the subtitle, which ends at `subtitleXEndPx` (718);
    - past the gap, the limit climbs back to `maxTopPx` over `subtitleRampRightPx` (140).
  - **Mounds added by props** (e.g. the candy canes') fade out over `moundEdgeFadePx` (60) and stop `moundOverhangPx` (20) past the pile's ends. That keeps them from carrying the pile out past `xEndPx`; the right edge is at about x 1180.
- **Timing:**
  - It grows unevenly from `growStartFrame` to the `pileFull` marker (690).
  - It melts from `outroStart` to `meltEndFrame` (905): eased in (`meltEaseIn`), thin parts first, turning wet and glossy, with sparkle dying off.
  - Then it fades out, gone by the `pileGone` marker (935).
- **Shading:** `relief` (grazing light that shows the drifts' shape) and `exposure` (keeps tops from blowing out), on top of the shared SnowLook.
- **Supersampling:** the Pile output layer has `supersample = 3`. It renders at 3× and is box-filtered down on export, which anti-aliases the mesh silhouette. That's most of the render time.
- **Shapers:** components under `Ground` that implement `ISnowPileShaper` add mounds to the pile's shape (they grow and melt with it) and collars of snow on top (with frame windows). The pile finds them itself each frame. `SnowPile.SampleHeightPx(x, depth, frame)` gives the snow height anywhere, as a pure function. The candy canes use both.
- **Deformers:** components under `Ground` that implement `ISnowPileDeformer` push the snow about per frame (the gifts' dents, lips and ripples). They run after growth, melt and collars, before the contact shading, so dents get the blue shadow. `SampleHeightPx` doesn't see them.
- **Height texture:** `SnowPile.HeightTexture` is this frame's snow height (deformers included), one texel per vertex. The gift shader uses it for its contact shadow.
- **Opaque while melting:** the wet snow goes darker and glossier but stays opaque (only the thin fringe fades), so a prop's buried part never ghosts through the drift in front of it. Don't use the stencil for this: the Unity editor's renderer (DX12) doesn't clear it between frames, which left holes in the snow wherever a gift had been.

### Candy canes
- **Object:** `Effects/Snow/Ground/CandyCanes` (`CandyCaneCluster`, shader `OverlayKit/CandyCane`, layer Pile).
  - They sit under `Ground` like the pile, so the drift hides their buried part, and they come out in the Pile render. Resolve doesn't change.
  - **No model files:** the mesh is generated from the settings: a straight shaft, a hook bent `hookArcDeg` round, and a rounded tip.
- **Per cane** (the `canes` list):
  - `xPx` / `depth`: where it comes out of the fully grown snow;
  - `leanDeg` (+ = top leans right), `pitchDeg` (+ = toward the camera), `hookYawDeg` (0 right, 90 toward the camera, 180 left);
  - `shaftPx`, `hookRadiusPx`, `radiusPx`;
  - `popOffset` / `sinkOffset` from the markers.
- **Timing:**
  - Markers `canesPop` (560) and `canesSink` (740 = `outroStart` + 13).
  - Pop: an ease-out shot up out of the snow (`popRiseFrames`, `overshootPx`), a damped bounce (`bounceFrames`, `bounceDecay`) and a lean wobble. Exactly at rest `settleFrames` (70) after its pop.
  - Sink: a small hop (`sinkAnticipationPx`), then it ducks under over `sinkFrames` (18). All under by about 780, before the caps fall (815) and the pile's real melt.
- **Snow:** a mound under the cluster (`moundHeightPx`, `moundRadiusPx`; it's cut off at the pile's edge, see the pile's `moundOverhangPx`) and a collar round each cane while it's out (`collarHeightPx`, `collarRadiusPx`).
- **Puffs:** `Puff<i>Pop` / `Puff<i>Sink` children are ordinary `SnowPuff`s whose `source` is the cluster. It supplies the frame the tip breaks (or leaves) the surface and the screen position. Size, count and lifetime are on each puff.
- **Look:**
  - `red`, `white`, `stripePitchPx` (one turn of the spiral), `bandWidth`, `pinWidth`, `pinOffset`, `twist`;
  - `specular` / `glossPower` / `sheen` for the hard-candy shine;
  - `contactPx` for the blue shading where it meets the snow;
  - `exposure`.
  - Light, sky and rim come from the shared SnowLook.
- **Reset:** `./render.ps1 -Build -ResetCanes`, or **Tools → Overlay → Xmas → Rebuild Candy Canes (reset tuning)**.

### Gifts
- **Object:** `Effects/Snow/Ground/Gifts` (`GiftDrop`, shader `OverlayKit/Gift`, layer Pile).
  - They sit under `Ground` like the canes and come out in the Pile render. Resolve doesn't change.
  - **No model files:** `GiftMesh` builds each one from the settings: a bevelled box, and a bow of `bowLoops` loops, two V-notched tails and a knot, swept from a flat ribbon. The ribbon bands round the box are painted by the shader.
- **Per gift** (the `gifts` list; a close group under "ger" in full view: the green one with a red ribbon in the middle, a red one either side):
  - `xPx` / `depth`: where it rests. Its front face should sit just in front of the drift's crest (depth about 0.45): further back the crest hides its bottom, further forward it sits on the steep front slope. Their footprints are about 5 px apart; moving one can make the boxes intersect;
  - `yawDeg`, `pitchDeg` (+ = top toward the camera), `rollDeg`;
  - `buryPx`: how far its bottom is tucked under the snow at its front face;
  - `sizePx` (width, height, depth), `paper`, `ribbon`, `bowScale`;
  - `dropOffset` / `exitOffset` from the markers;
  - `driftPx` (sideways over the fall, + = from the right), `tumbleDeg`, `seed` (the rock axis).
- **Timing:**
  - Markers `giftsDrop` (620: the first impact, once the pile has about finished growing under them; offsets 0 middle, 20 left, 40 right) and `giftsExit` (877 = `outroStart` + 150; offsets 0 right, 6 middle, 14 left).
  - Fall: it comes in at the top of the frame already falling (`entrySpeedPx`) and speeds up under gravity (`gravityPx`) all the way down, tumbling, unwinding to `landTiltDeg` at impact.
  - Plop: it punches `plopPx` past its resting depth and springs back (`plopFrames`, `plopDecay`), and rocks the leftover tilt out (`rockPeriod`, `rockDecay`). Exactly at rest `settleFrames` (45) after impact, so the last one is still by 705.
  - It rests with its bottom `buryPx` under the fully grown snow along its front face (the part you see), and doesn't move again until the outro. It leans with the snow side to side by `followSlope`, and hardly at all front to back (`followSlopeDepth` 0.1), so it stays upright: mostly sides, with a little of the top and the bow (`pitchDeg`).
  - Outro: it rides the melting snow down, sitting on the ground once the snow's gone. At its exit frame it tips forward (`exitTipDeg`) and falls off the bottom of the frame (`exitGravityPx`). All gone by about 906.
- **Snow:** a dent under the box (`carveInsetPx` in from its sides, so the step is hidden inside the box), a lip round it (`lipHeightPx`, `lipWidthPx`) and a ripple out from the impact (`rippleHeightPx`, `rippleWavelengthPx`, `rippleSpeedPx`, `rippleDecay`).
- **Puffs:** `Puff<i>Land` / `Puff<i>Free` children are `SnowPuff`s whose `source` is the `GiftDrop`; their chunks are the thrown clumps.
- **Look:**
  - foil paper: `specular`, `glossPower`, `sheen`, `reflection` (a fake environment: snow below, night at the horizon, sky above), `crinkle` / `crinkleScalePx`;
  - satin ribbon: `satin`, `satinPower`;
  - `contactPx` (blue shading just above the snow), `exposure`.
  - Mesh: `bevelPx`, `ribbonWidth`, `loopLength`, `loopFat`, `loopRiseDeg`, `loopDroopPx`, `loopCurlPx`, `tailLength`, `tailSpreadDeg`, `notchPx`.
- **Reset:** `./render.ps1 -Build -ResetGifts`, or **Tools → Overlay → Xmas → Rebuild Gifts (reset tuning)**.

### Look, reset, checks
- **Look:** `Assets/Xmas/Effects/Snow/SnowLook.asset` is shared by all the snow effects. `intensity` is the master flashiness knob (sparkle, translucency, contact shadow, lumpiness); light, sky, shadow tint and sparkle each have their own sliders.
- **Reset:** `./render.ps1 -Build -ResetSnow`, or **Tools → Overlay → Xmas → Rebuild Snow Accumulation (reset tuning)**, puts every snow object and the look back to the code defaults (and re-balances the caps).
- **Quick look:** `../davinci/tools/review_composite.py <frame> Pile,Caps` composites layers under the logo, on a dark and a bright background, into `../renders/_review/`.
- **Checks:** `../davinci/tools/snow_check.py`, run after a render:
  - `caps`: per-letter amounts and the growth curve;
  - `clean`: frames 0, 947 and 948 are empty;
  - `hold`: no jump between 726 and 727;
  - `bounds`: falling snow never reaches the pile;
  - `canes`: canes hidden outside their pop/sink window, settled by 680, clear of the letters and the crow;
  - `gifts`: gifts only on screen from their fall (after the canes pop) to before the pile's gone, settled by 710, no see-through gap between them and the snow, no snow on them, at least 4 px from the letters and clear of the crow;
  - `gap [px]`: snow stays at least 10 px (or the given px) from the G on every intro frame, the pile's right edge is at or left of x 1190, and there's snow under the canes.

## How it stays exact

- **Alpha.** Effects render premultiplied into half-float targets. The exporter un-premultiplies to straight-alpha PNGs.
  Additive light (brighter than its coverage) can't be stored in straight alpha, so coverage is raised to the brightest channel, which reproduces the light exactly when composited over black.
- **Gamma blending.** Resolve's default timeline and the browser both composite in gamma space. Unity blending in gamma means the Game view composite matches the final one.
- **Determinism.** Seeds are fixed and the simulation steps once per frame, always from frame 0, including partial renders. Two renders give byte-identical PNGs.
  The snow effects are pure functions of the frame. The one known exception: a partial render's first frame of the supersampled pile can differ from a full render by 1/255 in a pixel or two (GPU rounding).
- **Readback.** Frames are read back synchronously through one reused texture, not with `AsyncGPUReadback`. Its buffers are only freed when the editor advances a frame, which a headless render never does, so it leaked a frame-sized buffer per layer per frame and ran out of memory once a layer was supersampled.
- **Debug layer** (off by default; render it with `-Layers Debug`). It contains:
  - a 1 px border on the canvas edges;
  - crosshairs at (640,228) and at every marker that has a position;
  - alpha test patches: 50% red → `(255,0,0,128)`, a white alpha ramp, and additive grey 0.5 → `(255,255,255,128)`.

  Drop it on top in Resolve to confirm alignment.

## Notes

- `render.ps1` and the CLI need the editor to be **closed** on this project.
- **Tuning the example snow:** edit the particle systems under `Effects/ExampleSnow` in the editor and save the scene. The intro and outro have separate systems (`BackFlakes` and `OutroBackFlakes` etc.).
  - **Safe:** rendering, `render.ps1 -Build` and *Build Scene* keep your edits; they only create missing objects.
  - **Wipes your edits:** `render.ps1 -ResetExample` and **Tools → Overlay → Xmas → Rebuild Example Snow** recreate the snow from the values in `XmasSceneBuilder.MakeSnow`. Copy settings you want to keep there.
- **Next step:** the layers are composited in Resolve. See `../davinci/README.md`.
- Particle systems you have *selected* in the editor may auto-simulate in the Scene view (Unity's particle preview). Deselect them to see the driven state.
- The logo frames are read from disk on demand (never imported). After re-exporting them from Resolve, click **Rebuild preview** on the OverlayRig to drop cached frames.
- ffmpeg is found on PATH; otherwise set `ffmpegPath` in the profile.
