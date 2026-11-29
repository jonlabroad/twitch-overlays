# Plan: 002 Initial DaVinci Resolve Bootstrap

## 1. What I found

### St Paddy's Resolve project (`D:\...\OriginalMusicRavenStPaddys`)
- **`.drp`** (unzipped): one timeline, **1410×502 @ 60 fps**. It holds a single *Fusion Composition* clip of **948 frames** (0 to 947). Everything happens inside that one Fusion comp. The Edit, Color and Deliver pages aren't used for the look.
- **`davinci_export/fusion.txt`**: the comp, in clipboard format. Its node graph:

  | Branch | Nodes | Notes |
  |---|---|---|
  | **Base** | `Loader1` reads `OriginalMusicRavenNormal\image\TheSongeryOriginalMusic000.png` (949 frames, **1410×502**) | Uses Loader, not MediaIn. Loader Post-Multiply is on. |
  | **Hat** | `Loader2` (hat PNG) → `Transform1` | `Transform1` has a 1410×502 reference canvas. Its Center follows `Path1`, a hand-tracked crow-head polyline driven by a `Displacement` spline from 0 to 883. It also has keyframed `Size` (170–883), `Angle` (233–874) and `FlipHoriz` (142–596). |
  | **Clover** | `MediaIn` → `BetterResize` 400² → merged onto a transparent 1410×502 `Background` → ResolveFX `Transform` | Zoom and rotate pop-in/out, frames 177–209 and 849–913. Specific to St Paddy's. |
  | **Coins** | Unity green-screen recording → `3D Keyer` → `Crop` → ResolveFX `Transform` (posY −0.034) → `Merge3` | `Merge3` uses *Under*, with a Blend fade from frame 860 to 900. All of this was manual cleanup to compensate for the old Unity output. |
  | **Out** | `MediaOut1` (to the timeline), plus `Resize1` 1080×385 → `Saver1` | `Saver1` writes `export\TheSongeryOriginalMusicStPaddys0000.png` and up, with Pre-Divide on (straight-alpha PNG). |
- **Outputs on disk:**
  - `export/`: **948 frames, 1080×385**. This is the one that gets packed and shipped. Its packer config is `TheSongeryOriginalMusicStPaddys-Packer.ftpp`.
  - `export-higherres/`: 948 frames, 1410×502.

### This repo
- `renders/Back/Xmas_Back_0000.png` and up, plus `renders/Front/…`: 949 frames each (0 to 948), **1280×456**, straight alpha. They line up frame-for-frame and pixel-for-pixel with `overlays/baseRavenAnimation/images` (also 1280×456). That alignment is the result of step 001.
- **Base frames:**
  - **Same framing:** `baseRavenAnimation/images` (1280×456) has the same framing as St Paddy's `OriginalMusicRavenNormal/image` (1410×502). I downscaled the 1410 frame to 1280 and compared alpha: PSNR is about 41 dB, so the shapes line up.
  - **Hat track carries over:** normalized coordinates, including the St Paddy's hat track, transfer between the two.
  - **Aspect ratio:** 1410×502, 1280×456 and 1080×385 all have an aspect of about 2.807.
- **Old export flow:** the user's `Scripts/Comp/ExportFusionNodes.lua` saves the current comp as text to Dropbox. It shows the "comp as text" export pattern already in use.

### Tooling
- **DaVinci Resolve 20.3.1** is installed, and it was running during this check.
- **Scripting probes:**
  - `fuscript.exe` (Lua) starts but gets **no Resolve connection**. Either this is the free edition, where external scripting is Studio-only, or *Preferences › System › General › External scripting* is set to None.
  - Python 3.12 plus `fusionscript.dll` **segfaults**.
  - So the scripts will be **Lua**, run from inside Resolve.
- ffmpeg 8.0.1 is available for verification composites.

**Takeaway:** most of the St Paddy's comp was compensation: keying, cropping, offsetting, fading, and putting the coins *Under*. The Unity output now arrives aligned and with real alpha, so the Xmas comp reduces to stacking Loaders, plus the reusable hat track and a resize-and-save at the end.

## 2. Decisions

| Topic | Decision | Why |
|---|---|---|
| Where the work happens | **One Fusion comp** holds all compositing. The Edit page has just the one Fusion clip. No Color page, and no Deliver page for the final PNGs. | Same structure as St Paddy's, and "use Fusion wherever possible". |
| Source of truth | **`davinci/fusion/Xmas.comp`** (text, in git). The Resolve project is *built from it* by a script. GUI edits are saved back with a script. | Resolve projects live in a database and `.drp` is a binary zip, so neither diffs or rebuilds cleanly. |
| Comp working resolution | **1280×456**, native to the base and Unity layers. Merges are 1:1 with **no Transform/Crop/Keyer on the Unity layers**. | "Use the renderings directly". |
| Timeline | **1410×502 @ 60 fps**, one Fusion clip of **948 frames** (0 to 947) | Same as St Paddy's. |
| Frame range | Comp frames 0 to 947. Unity's frame 948 is ignored (it's blank anyway). | St Paddy's export and React both use 948 frames: hold at 726, outro from 727. |
| Outputs | Two Fusion **Savers**, both written into the git-ignored `renders/`. Details in the table below. | `export/` has the same names and size as St Paddy's. |
| No 1410×502 export | St Paddy's `export-higherres` is **dropped**. The 1280×456 native output takes its place as the high-res master. | The sources are 1280×456, so a 1410×502 file would only be an upscale: bigger, not sharper. If 1410×502 is ever really needed, re-render Unity at that size instead. |
| Inputs | **Loaders** (not MediaIn) for the base, Unity layers and the hat. Missing frames make the render **fail**. | Fusion reads the files directly with no Resolve colour handling. A partial Unity render fails loudly instead of silently holding a frame. |
| Alpha | Loader *Post-Multiply by Alpha* on, Merges premultiplied, Saver *Pre-Divide* on, so the PNG comes out straight-alpha. | Same settings as St Paddy's, and matches the straight-alpha PNGs from Unity. |
| Colour | Project colour science **DaVinci YRGB**, not colour-managed. No gamma or LUT nodes. | Unity renders in Gamma and the browser composites in sRGB. A gamma-space comp keeps the Unity preview and the final output identical. |
| Paths | The comp uses **path-map tokens**: `XmasRoot:` (this overlay folder) and `RavenBase:` (`overlays/baseRavenAnimation`). The build script sets them as per-comp path maps. | The `.comp` stays portable and repo-relative. If Resolve ignores per-comp path maps, the build script rewrites absolute paths instead (fallback is tested in step 1). |
| Hat | Port the St Paddy's crow-head track **verbatim**: `Path1`, `Displacement`, `Size`, `Angle`, `Flip`, with the same 1410×502 canvas. Then `Resize` it to 1280×456 before merging. The hat image is a swappable placeholder (see §7). | The crow footage is the same in every theme, so the track is reusable. Keeping its original canvas and resizing afterwards gives identical placement without re-tuning keyframes. |
| Dropped from St Paddy's | Clover, 3D Keyer, Crop, coin Transform, the *Under* merge and its fade | All compensation for the old Unity output, or specific to St Paddy's. |
| Scripting language | **Lua**, run inside Resolve from the *Workspace › Scripts* menu | You have the **free edition**, which only runs scripts started from inside Resolve. Lua also avoids the Python/DLL segfault. |
| Who runs what | **You** click Build and Render in Resolve. **I** write the scripts and check the output files on disk. Every script prints a clear OK/FAIL summary to the Console (*Workspace › Console*), so you can paste it back to me. | I can't control Resolve's free edition from outside. |
| Script menu | `install.ps1` puts thin stub scripts in **`Scripts/Utility/TheSongery Xmas/`**, inside your Dropbox-junctioned folder. They then show up as *Workspace › Scripts › TheSongery Xmas › …*. Each stub only `dofile()`s the real script in this repo. | The real code stays version-controlled. The stubs never need updating when the scripts change. |
| Hat swapping | The hat is fitted through a **fixed hat template** and a separate **`Hat_Fit`** node (§3.1). A new hat is a file drop-in, and the tracking keyframes are never edited. | The crow track is the expensive, reusable part, so it should stay untouched. |

Saver outputs:

| Saver | Size | Path | Default |
|---|---|---|---|
| `SaveDelivery` | 1080×385 | `renders/export/TheSongeryOriginalMusicXmas0000.png` and up | On. This is the one that ships. |
| `SaveNative` | 1280×456 | `renders/export-native/…` | On. High-res master, also used by verification. |

## 3. Architecture

### Layout
```
overlays/theSongeryOriginalMusicXmas/
  davinci/
    README.md                     build / edit / render / add-a-layer / verify
    fusion/
      Xmas.comp                   source of truth (text), path-map tokens only
    assets/
      hat.png                     the hat in use (drawn on the template canvas, §3.1)
      hat-template.png            template canvas: guide outline + anchor crosshair
      hat-template.xcf            same, as GIMP layers (guide layer + empty "hat" layer)
      hat-stpaddys.png            St Paddy's hat re-saved on the template (reference + first hat.png)
    scripts/
      xmas_config.lua             project name, sizes, frame range, layer list, paths (one place)
      build_project.lua           create/open project, timeline, Fusion clip, import comp, path maps
      render.lua                  render Savers for 0..947, clean target folders first
      render_hat_check.lua        render only the hat check frames (§3.1) to renders/hat-check/
      save_comp.lua               save the live comp back to fusion/Xmas.comp (absolute paths → tokens)
      stubs/                      the menu stubs install.ps1 copies (Build, Render, Hat Check, Save Comp)
    install.ps1                   copies stubs/ into Resolve's Scripts/Utility/TheSongery Xmas/
    verify.ps1                    ffmpeg checks against the Resolve output (see §5)
    hat-check.ps1                 builds the hat contact sheet from renders/hat-check/
    OriginalMusicRavenXmas.drp    exported snapshot after build (convenience, not the source)
  renders/                        (git-ignored)
    Back/ Front/                  from Unity (step 001)
    export/                       final 1080×385 PNG sequence  ← ships
    export-native/                1280×456 master (also used by verification)
    hat-check/                    hat check frames + contact sheet
```

### Node graph (`Xmas.comp`)
```
Canvas (Background 1280×456, transparent)
  → Mg_Back   (fg: Ld_Back    XmasRoot:renders/Back/Xmas_Back_0000.png)
  → Mg_Base   (fg: Ld_Base    RavenBase:images/TheSongeryOriginalMusic000.png)
  → Mg_Hat    (fg: Ld_Hat XmasRoot:davinci/assets/hat.png → Hat_Fit → Hat_Track [St Paddy's Transform1+Path1+splines, 1410×502] → Hat_Resize 1280×456)
  → Mg_Front  (fg: Ld_Front   XmasRoot:renders/Front/Xmas_Front_0000.png)
  → Composite (PipeRouter)
       ├→ MediaOut1                         (timeline viewer, fit to 1410×502)
       ├→ Rs_Delivery 1080×385 → SaveDelivery
       └→ SaveNative
```
- **Canvas:** a fixed transparent canvas makes the output size explicit, so it never depends on which Loader is upstream.
- **Naming:** `Ld_<Layer>` and `Mg_<Layer>`. A new Unity layer (e.g. `Pile` or `Caps` in phase 1) means adding one Loader and one Merge at its place in the stack, following the README recipe.
- **Fusion-native effects:** phase 2's string lights slot in the same way, as a Fusion branch.
- **Stack order:** the order of the Merge chain *is* the layer order, the same as the Unity preview: back layers, then the logo, then the hat, then front layers.
- **Hat toggle:** the hat branch can be switched off with `Mg_Hat` PassThrough.

### 3.1 Hat drop-in workflow
**The problem.** `Hat_Track` places the *centre* of whatever image it gets, scaled by a `Size` that was tuned for the St Paddy's hat at 970×801. A different hat image would land in the wrong place or at the wrong size, either because it has a different pixel size or because the hat isn't centred the same way in its canvas. The keyframes would then look wrong, even though the track itself is fine.

**The fix: a fixed hat canvas.** Every hat is drawn on the same template canvas.
- **Template:** `hat-template.png`/`.xcf`, 970×801, the St Paddy's hat's canvas.
- **Guide layer:** the St Paddy's hat outline at about 30% opacity.
- **Anchor crosshair:** marks where the hat meets the crow's head (the brim centre). This point is what the track follows.
- **What you do:**
  1. Draw or paste the elf hat on the empty "hat" layer.
  2. Line its brim up with the crosshair, with about the same brim width as the guide.
  3. Hide the guide and export `assets/hat.png`.

  Nothing in Resolve changes. Re-run Render (or *Hat Check*).

**`Hat_Fit`** is a Transform node between the hat Loader and `Hat_Track`. It is identity by default, and it's the *only* place to fine-tune a hat:
- `Size`: hat slightly too big or small overall.
- `Center`: a constant nudge, e.g. an elf hat sits a bit further back on the head.
- `Angle`: a constant tilt.
- `Pivot`: set to the anchor, so the Size and Angle tweaks rotate and scale about the brim, not the image centre.

The tracking keyframes in `Hat_Track` are never touched. A rotation or scale fix belongs in `Hat_Fit`, and a per-frame wobble fix belongs on the template.

**Hat Check** (*Workspace › Scripts › TheSongery Xmas › Hat Check*, then `hat-check.ps1`):
- **Frames:** renders only the frames where a bad fit shows: just after landing, max tilt (~321, ~617), the flip moments (~503–596), hold 726, and takeoff (~836, ~856, ~874).
- **Output:** the native 1280×456 composite with the hat, cropped around the crow's head and upscaled 2×.
- **Contact sheet:** `hat-check.ps1` lays them out as a grid with the frame numbers on, next to the same frames from St Paddy's `export/` as reference.
- **When to use it:** look at the sheet, or send it to me, and adjust `Hat_Fit` or the template. One pass takes seconds rather than a full render.
- **Guide:** the README walks through this as a step-by-step "New hat" checklist.

### Scripts
- **`build_project.lua`** (idempotent; refuses to overwrite an existing project unless `REBUILD=true`):
  1. Open or create project `OriginalMusicRavenXmas`. Set colour science to YRGB and timeline 1410×502 @ 60, with playback at 60.
  2. Import the base sequence into the media pool. That gives an exact 949-frame duration.
  3. Create timeline `Xmas` and append frames 0 to 947, so the clip is 948 frames.
  4. Run `TimelineItem:ImportFusionComp("davinci/fusion/Xmas.comp")` on that clip. The comp's length then equals the clip's length.
     - Fallback: `InsertFusionCompositionIntoTimeline()` plus a manual trim, documented in the README.
  5. Set the per-comp path maps and the render range 0 to 947.
  6. Export `OriginalMusicRavenXmas.drp` into `davinci/`.
- **`render.lua`:** checks that every Loader's frames exist, empties the enabled Savers' target folders, and runs `comp:Render({Start=0, End=947, Wait=true})`. It prints the frame count per output. Fallback: Fusion page › *Fusion › Render All Savers*.
- **`save_comp.lua`:** runs `comp:Save()` to a temp file, rewrites absolute paths back to `XmasRoot:` and `RavenBase:`, and writes `fusion/Xmas.comp`. Edits made in the GUI get into git this way, following the same idea as `ExportFusionNodes.lua`.

## 4. Implementation steps
Steps marked **(you)** need a click in Resolve. For each one I'll tell you exactly what to run and what Console output to paste back.

1. **Menu stubs first:**
   - Write `install.ps1`, a stub for each script, and a `Probe` stub that prints the Resolve version.
   - Run `install.ps1` to copy the stubs into `Scripts/Utility/TheSongery Xmas/`.
   - **(you)** Restart Resolve. Check that *Workspace › Scripts › TheSongery Xmas › Probe* is there and prints to the Console.
2. **Spike: confirm the Resolve APIs** with the `Probe` script, in a throwaway project:
   - per-comp path maps resolve inside Resolve's Fusion page;
   - `ImportFusionComp` on an image-sequence clip gives a comp starting at frame 0;
   - `comp:Render()` drives Savers when called from a Utility script.

   **(you)** run it and paste the output. Pick the fallbacks (§8) for any check that fails.
3. **Config and comp authoring:**
   - Write `xmas_config.lua`.
   - Hand-write `Xmas.comp`: Canvas, the three Loaders, the Merge chain, the PipeRouter, the Resize and two Savers, and MediaOut.
   - Port the hat nodes from `fusion.txt` verbatim: `Transform1` becomes `Hat_Track`, along with `Path1`, `Path1Displacement` and the `Size`, `Angle`, `Aspect` and `Flip` splines.
   - Add `Hat_Fit`.
4. **Hat template assets:**
   - Generate `hat-template.png` and `.xcf` from the St Paddy's hat: guide outline plus anchor crosshair. The anchor is found from the hat's alpha (bottom-centre of the brim).
   - Copy the St Paddy's hat as `hat-stpaddys.png`, and also as `hat.png` to start with. This makes the first render directly comparable to St Paddy's.
5. **`build_project.lua`** → **(you)** *Build*. This creates `OriginalMusicRavenXmas` and exports the `.drp`.
6. **`render.lua`** → **(you)** *Render*. A full render of `export/` and `export-native/`. Then run it once more with the hat off, for the stacking check.
7. **`verify.ps1`** (§5). I run this one.
8. **Hat check:** write `render_hat_check.lua` and `hat-check.ps1` → **(you)** *Hat Check*. I build the contact sheet and compare it to St Paddy's. Fix any drift with `Hat_Fit`.
9. **`save_comp.lua`** round trip → **(you)** *Save Comp*, then rebuild and re-render. The output must be identical.
10. **Wrap-up:** write `davinci/README.md`, with Build, Render, *New hat* checklist, Add a layer, Edit in the GUI then Save Comp, and Verify. `/renders/` already git-ignores all outputs. Commit on a branch.

## 5. Verification
- **Counts and sizes:** `export/` has exactly **948** PNGs, `TheSongeryOriginalMusicXmas0000.png` to `0947.png`, each **1080×385** RGBA. This matches St Paddy's `export/` one-for-one in names and sizes.
- **Pixel-exact stacking:** with the hat off, I build a reference with ffmpeg at 1280×456 (Back, then base, then Front, using premultiplied overlay). It must match `export-native/` within ±1/255 on every frame. This proves there's no hidden transform, offset or gamma change.
- **Timing:** delivery frames 726 (hold) and 947 have **no snow** pixels. That means the alpha outside the logo-plus-hat footprint is 0, matching the Unity renders.
- **Hat port:** with `hat.png` set to the St Paddy's hat and `Hat_Fit` at identity, the hat-check contact sheet must match the St Paddy's `export/` frames by eye. Beyond eyeballing, the hat's alpha centroid in the 1080×385 output must be within about 1 px of the St Paddy's one at each check frame. St Paddy's has clover and coins in other places, so I measure inside a crop around the head.
- **Hat template:** `hat-stpaddys.png` on the template renders identically to the original St Paddy's hat image. That proves the template adds no offset.
- **Straight alpha:** soft flake edges over white in a test composite show no dark fringes.
- **Rebuild determinism:** build, render, then rebuild from `Xmas.comp` and render again. The two `export/` outputs must be byte-identical (or within ±1/255 if PNG encoding varies).
- **In Resolve (needs you):** the timeline plays the comp at 1410×502, and the viewer matches the Unity preview at frame 726.

## 6. Out of scope
- **Elf hat artwork:** drawing the real hat. The template, the `Hat_Fit` node and Hat Check make it a drop-in, and I can help fit it once you have it.
- Snow caps, snow pile, string lights (phase 1 and phase 2 content).
- Packing for React: the free-tex-packer `.ftpp` and the `ui/public` update. A templated `TheSongeryOriginalMusicXmas-Packer.ftpp` that points at `renders/export` is an easy follow-up.
- Movie exports from Resolve. The Unity `.mov` files already exist per layer.

## 7. Resolved questions
1. **Resolve edition:** free. You click Build/Render/Hat Check/Save Comp from the Scripts menu, and I check the output files on disk.
2. **Hat:** keep the St Paddy's track. New hats drop in through the template canvas, `Hat_Fit` and Hat Check (§3.1).
3. **Higher-res export:** the 1410×502 upscale is dropped. The 1280×456 `export-native/` is the high-res master.
4. **Script menu:** install the stubs into the Dropbox-junctioned `Scripts/Utility/TheSongery Xmas/`.
   - The stubs point at this repo's absolute path (`E:\code\twitch-overlays\…`). On another machine with a different checkout path, re-run `install.ps1` there.
   - Dropbox will sync the stubs, so they'll appear in the menu everywhere.
5. **Project name:** `OriginalMusicRavenXmas`.

## 7a. Probe results (steps 1–2 done, 2026-11-29)
Menu stubs are installed (`davinci/install.ps1`, entries `1 Probe`, `2 Probe Render`, `3 Probe Cleanup`). It took four probe runs in Resolve 20.3.1 (free edition). Findings, which **override §3 where they differ**:

| Topic | Result | Consequence for the build |
|---|---|---|
| Project settings | Width, height and `timelineFrameRate` can be set. `timelinePlaybackFrameRate` is **always refused** and stays at 24. | Playback rate gets a one-time manual step: *Project Settings › Master Settings*. It only affects monitoring. |
| Image-sequence import | Imports at 24 fps. `SetClipProperty("FPS","60")` fixes it. | The build sets FPS right after import. |
| `AppendToTimeline` | `endFrame` is **exclusive**. With `0..948`, the clip is exactly 948 frames. | Use `endFrame = 948`. |
| `ImportFusionComp` | **Converts Loader→MediaIn and Saver→MediaOut**, which leaves nothing to render. | **Not used.** The comp is built with `AddFusionComp`, plus Paste or AddTool. |
| `comp:Paste()` on a fresh comp | Returned false (the comp wasn't the active comp yet). `AddTool` works. | The comp is pasted from the **Fusion page** by a second script, where the clip's comp is the active one. `AddTool` is the fallback. |
| Path maps | Work only when embedded in an imported `.comp`, and that route is out. | **Absolute paths** are written at build time. `save_comp.lua` turns them back into `XmasRoot:`/`RavenBase:` tokens. `fusion/Xmas.comp` is stored in **clipboard format** (like St Paddy's `fusion.txt`), not `.comp` format. |
| Saver render from a script | **Works** (free edition): run from the Fusion page, the menu script's global `comp` and `comp:Render({Start,End,Wait=true})`. | `render.lua` is fully scripted. No manual *Render All Savers* is needed. |
| Frame alignment | Saver frame N matches Unity frame N, at 78–104 dB (inf at 726) premultiplied, against 50–57 dB for N±1. Names are `probe0000.png` and up, 1280×456. | No offset. Small differences come from straight/premultiplied rounding. |
| Switching pages or projects | `OpenPage` takes effect only after the script returns. `LoadProject` fails inside the script that created the project, and works from a later script. | Each step needing a page or project change is its own menu entry. |
| `ExportProject` | Works only when the project is **not** open. | The `.drp` snapshot is exported by a later step (e.g. Render) after the build, or skipped. |
| Deliver page | Has PNG (RGB8/RGB16). | Backup render route only. Not needed. |

**Revised menu flow:**
1. **1 Build** (any page): creates `OriginalMusicRavenXmas` (overwriting is OK, per you), with settings, the base clip and the timeline. It ends on the Fusion page.
2. **2 Load Comp** (Fusion page): pastes `fusion/Xmas.comp` into the clip's comp with absolute paths, wires MediaOut1, and checks every tool's type.
3. **3 Render** (Fusion page): pre-checks inputs, clears the outputs, renders 0–947, and checks the counts and sizes.
4. **Save Comp** (Fusion page): saves the GUI edits back to git.
5. **Hat Check** (Fusion page): renders the hat check frames.

## 7b. Status: steps 3–6 written (2026-11-29), awaiting the first run in Resolve
- **Comp:** `fusion/Xmas.comp` has 23 nodes, in clipboard format with `XmasRoot:`/`RavenBase:` tokens.
  - The hat-track nodes are copied verbatim from St Paddy's `fusion.txt` and renamed to `Hat_*`.
  - Checked with fuscript's `bmd.readstring`: every connection points at a node that exists, every node is the expected type, and the tokens expand and convert back exactly.
- **Hat assets:**
  - `assets/hat-template.png` (970×801): anchor at (480, 620), which gives `Hat_Fit` a pivot of (0.4954, 0.2253). The brim is 882 px wide.
  - `assets/hat-stpaddys.png` and `assets/hat.png`, both currently the St Paddy's hat.
  - The generator is `tools/make_hat_template.py`.
  - **No `.xcf`:** to use the template, open the PNG in GIMP and draw on a new layer.
- **Scripts:** `build_project.lua`, `load_comp.lua`, `render.lua` and `xmas_config.lua`. The menu now has 1 Build, 2 Load Comp and 3 Render; the probe entries were removed.
- **Verifier:** `verify.py` and `verify.ps1`, with a git-ignored `davinci/.venv` (numpy + pillow). I self-tested it on synthetic outputs.
- **Found by the verifier:** the Unity layers are **not empty at frame 947** (Back alpha 6/255, Front 3/255). The step 001 fade ends at 948, but React holds 947 on screen. The fix is upstream in the Unity profile: make the outro end marker 947.

## 7c. First Resolve run (2026-11-29)
- **Pipeline works:** Build, Load Comp (the scripted Paste worked from the Fusion page) and Render all ran. The render produced 948 + 948 frames in 180 s.
- **Verified:**
  - Without the hat, the output is identical to Back + logo + Front.
  - The export is a clean downscale of the native output.
- **Hat bug:** a Fusion Transform keeps its input size, so `Hat_Track` outputs a 970×801 frame, not 1410×502. St Paddy's merged that frame centred, at pixel size, onto a 1410×502 canvas. My `Hat_Resize` stretched it instead.
  - **Fix:** `Hat_Canvas` (1410×502) and `Hat_Place` (Merge) go before `Hat_Resize`.
  - **Model check:** a model of that merge predicts the St Paddy's hat position within about 1 px at 5 frames.
  - **New check:** `verify.py` now compares the hat's position and size with St Paddy's `export/`, within 2 px.
- **Frame 947 snow fix (Unity):**
  - New built-in timing marker `lastShown` = 947, React's last frame, which stays on screen.
  - The outro snow now ends at that marker instead of at the profile's last frame (948).
  - Needs `unity/render.ps1 -Build -ResetExample` with the Unity editor closed.
- **Second Resolve run:** everything passes. The hat is within 1 px of St Paddy's, and there's no snow at 726 or 947.
  - Unity was re-rendered with the marker. Only the end markers and the outro length (−1 frame) changed in the scene.
- **Early-hat fix:**
  - The St Paddy's `Size` spline holds 0.02 before its first key (170), so a tiny hat showed on frames 0–169. The St Paddy's export has no hat before 170.
  - Fix: `Hat_TrackSize` [169] = 0.
  - New check: `verify.py` now also checks the hat is visible on exactly the St Paddy's frames (170–852).

## 7d. Remaining steps done (2026-11-29)
- **Hat Check** (menu entry 4, `render_hat_check.lua`):
  - Renders only the 12 check frames into `renders/hat-check/`. While it runs, SaveDelivery is switched off and SaveNative is pointed at the check folder; both are restored afterwards, and the restore is checked.
  - `hat-check.ps1` and `tools/hat_check.py` build a side-by-side sheet against St Paddy's.
  - The sheet was tested with stand-in frames from the real render: they match St Paddy's.
- **Save Comp** (menu entry 5, `save_comp.lua` + `comp_io.lua`):
  - `comp:Save()` to a temp file, `bmd.readfile`, then drop MediaIn/MediaOut/AudioDisplay, then a **deterministic writer** (sorted keys), then tokenize.
  - Why a custom writer: `bmd.writestring` emits hash order, so every save would have reshuffled the whole file.
  - Tested offline: semantically equal to the original, and idempotent (save → save gives the same text).
  - `Xmas.comp` was rewritten once in this canonical form, about 940 lines. The content is identical, which was checked by parsing.
  - The real run in Resolve is still to do.
- **OBS preview:** `obs-preview.ps1` builds VP9-alpha WebMs: snow-only, and the full overlay with `-Full`. The user confirmed the WebM is transparent in OBS.
- **Docs:** `davinci/README.md`, plus notes in the Unity README on `lastShown` and when snow edits are safe from a reset.
- **No `.drp` snapshot in the repo:** Build backs up a `.drp` to `renders/_backups/` before replacing the project, and the project is reproducible from the scripts anyway.

## 8. Risks
- **Path maps, `comp:Render()`, clip offset:** resolved by the probe (§7a).
- **Paste on the active comp:** still to confirm. If `comp:Paste()` also fails from the Fusion page, **2 Load Comp** rebuilds the tools from the parsed table with `AddTool` and sets their inputs. That needs extra code for splines and the hat's PolyPath.
- **Hat track precision:** the track was tuned against the 1410×502 base. The framing match is about 41 dB on alpha, so sub-pixel drift is possible. The hat check in §5 catches it, and a constant offset in `Hat_Fit` fixes it.
- **Free-edition limits:** it can't render outside the GUI, so every render is a click by you. Utility scripts do get a working `resolve` object in the free edition. Step 1 confirms that before anything else is built.
- **Script menu:** Resolve scans the Scripts folder at startup, so new stubs need a Resolve restart to show up. After that, edits to the real scripts take effect straight away.
