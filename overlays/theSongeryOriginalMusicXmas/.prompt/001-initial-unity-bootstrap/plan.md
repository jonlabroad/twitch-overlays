# Plan — 001 Initial Unity Bootstrap

## 1. What I found

### Base animated logo (`overlays/baseRavenAnimation`)
- `images/`: 949 transparent PNGs, `TheSongeryOriginalMusic000.png` … `948.png`, each **1280×456** (RGBA, about 99 MB in total).
- `static-reference.png`: 1280×456 freeze frame.
- `sheets/`: free-tex-packer sheets for the normal overlay at **960×342**, which is a 0.75× downscale.
- React (`ui/src/components/TheSongeryOriginalMusicRaven`): **60 fps**. `playToFrame(726)` holds, then `setFrame(727)` + `play()` runs the outro.

### St Paddy's version (`D:\Cloud\Dropbox\General\art\TheSongery\overlays\OriginalMusic\OriginalMusicRavenStPaddys`)
- `UnityCoins/`: **Unity 6000.3.10f1**, **Built-in RP**, Recorder 5.1.5, Timeline 1.8.10. It was forked from the hoagie-launcher overlay and still carries the AWS/SQS and food-pack baggage.
  - Scene `TheSongeryCoinsV2`: orthographic camera (size 12) with a **solid green background (0,1,0,1)**. Coins come from the `HoagieLauncher` FixedUpdate spawner, which is not seeded.
  - `Recordings/`: 625 frames at **1500×600**. That aspect ratio (2.5) doesn't match the logo (2.807).
- `export/`: the final composite, 948 frames at **1080×385**. `export-higherres/` is 1410×502.
- `packed/`, `release/`: free-tex-packer output, shipped as `ui/public/images/originalMusicRavenStPaddysCoins` (948 frames, 60 fps, hold at 726).
- `OriginalMusicRavenStPaddys.drp`: the Resolve project where the compositing happened.

**Takeaway:** the old flow rendered on green at an unrelated size and aspect ratio. Getting it into Resolve meant hand keying, scaling, positioning and time-aligning. Coin motion couldn't be reproduced. This bootstrap removes all of that. Unity frame N, base frame N and output frame N will be the same moment at the same pixel grid, with real alpha, so the layers drop into Resolve with zero transform.

### Tooling available
- Unity 6000.3.10f1 at `C:\Program Files\Unity\Hub\Editor\6000.3.10f1` (same as St Paddy's). It bundles URP, Recorder 5.1.5 and Timeline 1.8.10.
- ffmpeg 8.0.1 (full build, has `prores_ks`) at `C:\Programs\bin\ffmpeg`.
- Blender 5.0 (not needed for this step).

## 2. Decisions

| Topic | Decision | Why |
|---|---|---|
| Unity version | 6000.3.10f1 | Already installed; matches St Paddy's. |
| Render resolution | **1280×456**, matching the base frames pixel for pixel | Your choice. The downscale to delivery size (1080×385) happens later, as before. |
| Frame rate | 60 fps, frame-locked | Matches the React config. |
| Frame numbering | Output `0000.png` is the same moment as base `000.png` | No time offsetting in Resolve. |
| Frame count | **Read from the base folder** (currently 949: 0–948). It can be overridden in the profile. | Simplest: always 1:1 with the base. Frame 948 is fully transparent (max alpha 0) and 946–947 are nearly so, so the extra frame is harmless. React plays 948 and never shows it. |
| Delivery size | Unity outputs 1280×456 only. Downsampling happens in Resolve. | Your call. |
| Version control | Unity project committed to this repo. Binary art under `overlays/**` goes through **Git LFS** (`.gitattributes` scoped to `overlays/`), including the base frames. `renders/` is git-ignored. | The repo `.git` is already 815 MB without LFS. LFS keeps clone/diff cost down for 99 MB of base frames plus future textures and meshes. git-lfs 3.7.1 is installed. GitHub's LFS storage and bandwidth quota applies. |
| Render pipeline | **URP** (with alpha output enabled) | Unity 6 default and actively developed. Particles, shader graph and 2D lights for later phases. Alpha is verified early (step 4); fall back to Built-in RP if it fights us. |
| Alpha | All FX shaders blend **premultiplied**. The exporter un-premultiplies and writes **straight-alpha** PNGs. | Standard alpha blending onto a transparent target corrupts the alpha channel, giving dark fringes and wrong opacity. Straight-alpha PNG is what Resolve, free-tex-packer and browsers expect. |
| World/pixel mapping | 100 px = 1 world unit. Camera ortho size 2.28, so the view is 12.8 × 4.56 units. A `PixelSpace` helper uses top-left-origin pixel coords to match Resolve and image editors. | Physics stays at sane scales, and positions can be typed in pixels, e.g. "crow lands at (812, 140)". |
| Master clock | Unity **Timeline**, 60 fps, a single PlayableDirector | Scrub-able, keyframe-able, and Control Tracks give deterministic, seeded particle playback. |
| Determinism | Fixed seeds on every particle system. Render by stepping the Timeline frame by frame, never in real time. | A re-render after a tweak matches the previous one. |
| PNG rendering | Our own **frame-stepping renderer** (editor menu + command-line entry point), not the Recorder | It works without play mode and runs headless from the CLI (`-batchmode -executeMethod`). It renders all layers in one pass and can't drop frames. The Recorder package stays installed for ad-hoc use. |
| Movie export | **ProRes 4444 with alpha** per layer, made with ffmpeg from the PNGs (`prores_ks -profile:v 4444 -pix_fmt yuva444p10le`) | Your choice. ffmpeg is more reliable than the Recorder's ProRes path and keeps PNG and movie identical. |
| Project location | `overlays/theSongeryOriginalMusicXmas/unity/` | Next to the `.prompt` docs; base frames are referenced by relative path, not copied. |
| Reusability | Generic code lives in an **embedded package** `Packages/com.thesongery.overlaykit/`. Xmas-specific content lives in `Assets/Xmas/`. | Future themes (Valentine's, Halloween, …) can copy or reference the package without the Xmas content. |

## 3. Architecture

### Project layout
```
overlays/theSongeryOriginalMusicXmas/
  unity/                                 Unity project
    Packages/
      manifest.json                      URP, Timeline, Recorder, (Newtonsoft JSON)
      com.thesongery.overlaykit/         reusable framework
        Runtime/
          OverlayProfile.cs              ScriptableObject: resolution, fps, frame count, base-frame path, timing (see below)
          OverlayTiming.cs               named markers + per-letter timings, query API for effects
          PixelSpace.cs                  pixel <-> world helpers
          BaseSequencePlayer.cs          shows base PNG frame for current Timeline time (preview only)
          OverlayLayer.cs                one output layer = camera + Unity layer + RT + order
          OverlayRig.cs                  root: owns profile, director, layers, preview camera
          Shaders/PremultipliedParticle.shader (+ unlit sprite variant)
        Editor/
          OverlaySceneBuilder.cs         Tools > Overlay > Build/Repair Rig
          ProjectSetup.cs                Unity layers, URP asset w/ alpha, quality, color space
          OverlayRenderer.cs             Tools > Overlay > Render (all/selected layers, frame range)
          MovieExporter.cs               ffmpeg ProRes 4444 per layer, optional composite preview mp4
          OverlayCli.cs                  -executeMethod entry points
          OverlayHud.cs                  scene/game view overlay: frame #, phase (intro/hold/outro), key-frame markers
    Assets/
      Xmas/
        XmasProfile.asset                1280x456, 60fps, hold 726, outro 727, ...
        Scenes/Xmas.unity                built by editor script
        Timeline/Xmas.playable
        Effects/ExampleSnow/             the "very very basic" example
  renders/                               output (git-ignored, not in LFS)
    <layer>/Xmas_<layer>_0000.png ...
    <layer>.mov                          ProRes 4444
    preview_composite.mp4                base + all layers, for quick review
```

### Layer model
- Each **output layer** has a Unity layer (`FX_Back`, `FX_Front`, …), a dedicated orthographic camera that culls only that layer and clears to (0,0,0,0), and a sort order relative to the base logo: *behind* or *in front*.
- The **base logo** sits on its own `BaseGuide` Unity layer, shown by `BaseSequencePlayer` as a quad. Only the preview camera sees it; it is **never** in rendered outputs.
- The **preview camera** (Game view) shows the full stack: back layers, then the base logo, then front layers. That's exactly how Resolve will stack them, so what you see while animating is what you'll get.
- New effect: put objects on a layer and, if needed, add a layer entry to the rig. No camera setup by hand. *Build/Repair Rig* re-creates cameras and render textures from the layer list.

### Timing data (markers and letters)
All values are optional ("unset" is a real state), so effects can be built before the numbers are known.
- **Named markers** (frame, plus an optional pixel position):
  - Built-in: `nameWriteEnd`, `crowLand`, `hold` (726), `outroStart` (727), `crowTakeoff`, `nameUnwriteStart`.
  - You can add your own (e.g. `capsCrumble`).
- **Letters**: an ordered list, one entry per glyph of the name. Each entry has:
  - a label;
  - `writeStart`/`writeEnd` and `unwriteStart`/`unwriteEnd` frames;
  - a pixel bounding box.
  - Bounding boxes can be auto-filled later by scanning `static-reference.png` for connected alpha regions. That's a phase 1 tool, but the data shape is defined now.
- **Query API** for effect scripts:
  - `Timing.TryGetMarker("crowLand", out var m)`
  - `Timing.Letters[i].WriteProgress(frame)` → 0–1
  - `Timing.LetterAt(pixel)`

  This lets, e.g., snow caps grow per letter right after it's written, or flakes react to a letter appearing.
- **Visible while animating**:
  - The HUD lists markers and letters near the current frame.
  - *Tools > Overlay > Sync Markers to Timeline* writes them as Timeline signal markers, so they appear on the timeline when scrubbing (one-way: the profile is the source of truth).
- The example effect reads `hold` through this API (not a hard-coded 726), to prove the path works.

### Base sequence playback
- Frames are loaded from `../../baseRavenAnimation/images` (path in `OverlayProfile`) on demand, with a small LRU cache. Holding all 949 decoded frames would take about 2.2 GB.
- They are read from disk instead of being imported into `Assets/`. That avoids duplicating 99 MB and slow imports, and a re-export from Resolve updates them without touching Unity.
- Frame index = `round(director.time * 60)`, clamped to the frame count.

### Renderer
For each frame f in the range:
1. `director.time = f/60`, then `director.Evaluate()`. Control Tracks deterministically re-simulate the seeded particles.
2. For each enabled layer: `camera.Render()` into an ARGB32 RT, read it back, un-premultiply, then write the PNG on a background thread.
3. Progress bar with cancel, then a summary: frame count, size, and non-empty-alpha bounding box per layer.

After the frames are written, it optionally runs ffmpeg to make the ProRes `.mov` per layer and `preview_composite.mp4`, where the base frames are overlaid in layer order.

CLI form, run with the editor closed:
```
Unity.exe -batchmode -projectPath unity -executeMethod TheSongery.OverlayKit.OverlayCli.RenderAll -quit -logFile -
```
(It renders on the GPU; it doesn't use `-nographics`.) A small `render.ps1` wrapper sits next to the project.

## 4. Implementation steps

1. **Create the project skeleton**
   - Hand-write `Packages/manifest.json`: URP, Timeline, Recorder, test-framework, plus the embedded package. No AWS, NuGet, food pack or collab-proxy.
   - Add a `.gitignore` for Unity (Library/, Temp/, Logs/, obj/, UserSettings/, *.csproj, *.sln) and `../renders/`.
   - Add a `.gitattributes` scoped to `overlays/**`:
     - LFS for `*.png *.psd *.xcf *.fbx *.blend *.mov *.mp4 *.wav *.exr *.tga`;
     - `*.unity *.asset *.prefab *.mat *.playable *.meta` as text with `merge=unityyamlmerge`.
   - Force text serialization and visible meta files.
   - Open once in batchmode so Unity generates `ProjectSettings/`.
2. **ProjectSetup editor script** (idempotent; it also runs from the CLI)
   - Linear color space.
   - URP asset + renderer with alpha output enabled; post-processing off by default.
   - Define the Unity layers (`BaseGuide`, `FX_Back`, `FX_Front`, two spare).
   - Game view resolution 1280×456.
   - Fixed timestep 1/60.
3. **OverlayKit runtime**: OverlayProfile, OverlayTiming (markers + letters, all optional), PixelSpace, OverlayLayer, OverlayRig, BaseSequencePlayer, premultiplied particle and sprite shaders.
4. **Alpha sanity test** (before building any effect): a test layer with known content (a 50%-opaque red square, a soft gradient, an additive glow). Render, check the PNG pixel values against expected straight-alpha values, and composite over the base with ffmpeg. Fix the pipeline here, or fall back to Built-in RP.
5. **Scene builder** (`Tools > Overlay > Build/Repair Rig`): creates the Xmas scene, rig, cameras, director, Timeline asset and HUD from `XmasProfile`. It's safe to re-run.
6. **Renderer + CLI + movie export** (as described above), with frame range and layer selection in a small editor window.
7. **Example effect "ExampleSnow"** (deliberately trivial, to prove the workflow):
   - `FX_Back`: small, dim, slow flakes (seeded particle system, soft round sprite).
   - `FX_Front`: a handful of large, soft flakes.
   - Both start at frame 0 and stop emitting so the screen is clear just before the hold frame (726), driven by Timeline Control clips. This proves timing is driven by the profile and Timeline.
   - Optional `Debug_Registration` layer, off by default: a 1 px border at the canvas edges plus crosshairs at configurable pixel coords. Rendered once to confirm alignment in Resolve.
8. **Verify end to end** (section 5).
9. **README.md** in `unity/`: open project, build rig, preview, add a layer or effect, render (menu and CLI), import into Resolve, project values.

## 5. Verification
- Rendered PNGs are exactly 1280×456, 4-digit numbered, with one PNG per frame for the chosen range (default: all frames).
- Rendering twice gives byte-identical PNGs (determinism).
- Base frame never appears in any layer output (alpha is 0 where only the logo exists).
- The alpha test patch matches expected values within ±1/255; no dark fringes on soft flakes over a white background.
- `preview_composite.mp4` frame 726 matches the Game view preview at frame 726.
- ProRes `.mov` reports `yuva444p10le` / `prores 4444` in ffprobe and imports into Resolve with alpha.
- In Resolve: base + back + front stack at 0,0 with no transform and line up frame-for-frame. I'll ask you to do this check, since I can't drive Resolve.

## 6. Out of scope for this bootstrap
- Real snow look, snow caps on letters, snow pile, puffs, presents (phase 1+).
- Elf hat, string lights (Resolve).
- React app changes, including the phase 3 looping layer.
- Unity MCP hookup (optional later).

## 7. Resolved questions
1. **Frame count:** auto-detected from the base folder (949). The last frame is blank, so this is harmless.
2. **Version control:** commit the Unity project to this repo; binary art goes through Git LFS.
3. **Delivery size:** render at 1280×456 only; Resolve downsamples.
4. **Key frames:** left unset except hold 726 and outro 727 (both known from React). The timing model supports named markers and per-letter timings for later use.
5. **Renders:** `overlays/theSongeryOriginalMusicXmas/renders/`, git-ignored.

## 8. Remaining notes and risks
- **LFS migration:** `overlays/` is untracked today, so LFS applies cleanly from the first commit. No history rewrite is needed. The first push uploads about 100 MB of LFS data.
- **Commit order:** commit the base frames and the empty project skeleton before any agent-driven scene changes, so there's a clean rollback point.
- **URP alpha:** if URP alpha output turns out unreliable in step 4, switch to Built-in RP. It's deprecated-ish in Unity 6 but known to work (St Paddy's used it).

## 9. As built (2026-11-29)
Implemented on branch `xmas-unity-bootstrap`. Usage is documented in `unity/README.md`.

Changes from the plan:
- **Color space: Gamma**, not Linear. St Paddy's also used Gamma. Resolve's default timeline and the browser composite in gamma, so the Unity preview is identical to the final composite, and additive glows export exactly.
- **Base frames are not in LFS.** They were already pushed to `origin/main` (315a13a) as plain blobs. Converting them would need a history rewrite or would store them twice. `overlays/baseRavenAnimation/.gitattributes` opts them out. Every other binary under `overlays/` goes to LFS.
- **Partial renders don't wipe the folder.** Old PNGs are only deleted on full-range renders.
- **Particles:** `DeterministicParticles` always steps one frame at a time from a fixed seed (no Control Track). Scrubbing, playback and rendering all take the same simulation path.

Verified headless (batchmode):
- **Debug layer pixel values are exact:** border at the edge pixels; `ff000080` for 50% red; alpha ramp 1→254; `ffffff80` for additive grey; correct orientation.
- **Determinism:** a full render twice gives byte-identical PNGs (1,898 files). A partial render (600–601) matches the full render.
- **Hold is clear:** both layers are fully transparent from frame 725, so the hold at 726 has no frozen flakes.
- **ProRes:** 4444 with alpha, 949 frames. The preview mp4 has 949 frames.
- **Timeline path:** `director.Evaluate()` drives the rig and particles to the exact frame. All 949 base frames are found.
- **Speed:** a full render of 2 layers takes about 25 s.

Not verified here (needs the GUI):
- Game view preview composite and the Timeline window.
- The HUD and the Scene view handles.
- Importing the layers into Resolve.

**Update:** the GitHub LFS budget was exhausted, so Git LFS is **not used for now**. All binaries are plain git blobs. Re-enable by adding `filter=lfs` rules to `overlays/.gitattributes` once the budget is raised.

**Update: snow in two windows.** The example snow runs in the intro (frame 0 until hold, gone by 726) and in the outro (727 until 948, gone by the last frame). The frozen frame 726 and the last frame 948 are fully transparent.
- **Instant coverage:** each window is prewarmed by one particle lifetime, so the canvas is already covered when the snow appears.
- **Fades:** 30 frames in, 45 frames out.
- **Why fade instead of letting flakes fall off:** the outro is shorter than a flake's fall time, and React leaves the last frame on screen.
- **Component changes:** `DeterministicParticles` gained a start marker, prewarm, fade in, and an end marker with an `EndMode` of FadeOut or LetClear.
- **Rebuild:** `render.ps1 -Build -ResetExample` recreates the example.
