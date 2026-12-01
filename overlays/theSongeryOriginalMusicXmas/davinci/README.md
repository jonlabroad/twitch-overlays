# Xmas overlay: DaVinci Resolve / Fusion

Composites the Unity effect layers (`../renders/Back`, `Pile`, `Caps`, `Front`), the animated logo (`overlays/baseRavenAnimation/images`) and the crow's hat into the final overlay. The output is a transparent PNG sequence:

| Output | Size | Notes |
|---|---|---|
| `renders/export/TheSongeryOriginalMusicXmas0000–0947.png` | 1080×385 | **Ships.** Same names and size as St Paddy's `export/`. |
| `renders/export-native/…` | 1280×456 | Master at the source resolution; also used by the verifier. |

All compositing happens in **one Fusion comp**. Its source of truth is [`fusion/Xmas.comp`](fusion/Xmas.comp), a text file in git. The Resolve project is built *from* it by scripts, and edits made in the Fusion GUI are saved *back* to it.

## One-time setup

1. Run `install.ps1`. It adds the **Workspace → Scripts → TheSongery Xmas** menu: small stub files in your (Dropbox-linked) Resolve `Scripts\Utility` folder, each of which runs the real script from this repo.
   - Re-run it after adding a menu entry, or on another machine or checkout path.
   - Restart Resolve after installing.
2. After **1 Build**, set **Project Settings → Master Settings → Playback frame rate = 60** by hand. The scripting API refuses to set it. It only affects playback in Resolve, not the renders.

## Everyday flow

| Step | Where | What it does |
|---|---|---|
| **1 Build** | any page | Recreates project `OriginalMusicRavenXmas`. The existing project is first backed up to `renders/_backups/*.drp`. Sets up 1410×502 @ 60 fps, DaVinci YRGB, and timeline `Xmas` with one 948-frame clip. Ends on the Fusion page. |
| **2 Load Comp** | Fusion page | Pastes `fusion/Xmas.comp` into the clip (paths expanded), wires MediaOut1, and checks every node. |
| **3 Render** | Fusion page | Checks all 948 input frames exist, clears the outputs, renders frames 0–947 (about 2–3 min; Resolve is unresponsive meanwhile), then checks counts and sizes. |
| `verify.ps1` | terminal | Checks the render against the sources (below). |

- **Only the Unity layers changed:** just run **3 Render**, then `verify.ps1`.
- **`Xmas.comp` changed in git:** run **2 Load Comp** first.
- **Reports:** every script reports PASS/FAIL to the Console (**Workspace → Console**) and to `renders/_logs/<step>-report.txt`.
- **Next:** pack `renders/export` into the overlay's spritesheets with `../sheets/pack.ps1` (see [`../sheets/README.md`](../sheets/README.md)).

## Editing the comp in Resolve

1. Edit nodes in the Fusion page as usual.
2. Run **5 Save Comp**. It writes the comp back to `fusion/Xmas.comp`: Resolve's own MediaIn/MediaOut nodes are dropped, and absolute paths become the tokens `XmasRoot:` (this overlay folder) and `RavenBase:` (`overlays/baseRavenAnimation`).
3. Commit `Xmas.comp`.

Notes:
- **Backups:** the previous version goes to `renders/_backups/`.
- **Safety:** Save Comp refuses if an expected node is missing or renamed (the list is in `scripts/xmas_config.lua`).
- **Stable output:** the file is written in a fixed key order, so saving twice gives an identical file and git diffs show only real edits.
- **Outside files:** a Loader pointing outside those two folders is flagged, because the path won't work on another checkout.
- **What gets lost:** anything you change in Resolve *without* running Save Comp is lost at the next **1 Build** / **2 Load Comp**.

## Node graph

```
Canvas 1280×456 (transparent)
 → Mg_Back  ← Ld_Back   renders/Back/Xmas_Back_####.png   (far falling flakes)
 → Mg_Pile  ← Ld_Pile   renders/Pile/Xmas_Pile_####.png   (snow pile; the subtitle draws over it)
 → Mg_Caps  ← Ld_Caps   renders/Caps/Xmas_Caps_####.png   (snow caps on the letters + their outro fall)
 → Mg_Base  ← Ld_Base   baseRavenAnimation/images/TheSongeryOriginalMusic###.png
 → Mg_Hat   ← Ld_Hat (assets/hat.png) → Hat_Fit → Hat_Track → Hat_Place (onto Hat_Canvas 1410×502) → Hat_Resize 1280×456
 → Mg_Front ← Ld_Front  renders/Front/Xmas_Front_####.png  (near flakes, crow takeoff puff)
 → Composite → Rs_Delivery 1080×385 → SaveDelivery
             → SaveNative
             → MediaOut1 (timeline viewer)
```

- **Unity layers** go in as rendered: same frame numbers, same pixels, no transform, crop or keying. Loaders post-multiply the straight alpha; Savers pre-divide, so the PNGs come out straight-alpha.
- **Layer order** is the Merge chain: behind the logo, the logo, the hat, then in front of everything.
- **Adding a Unity layer** (e.g. `Pile`, which is how `Pile` and `Caps` were added):
  1. Add `Ld_Pile` (Loader on `XmasRoot:renders\Pile\Xmas_Pile_0000.png`, Post-Multiply on).
  2. Add `Mg_Pile` at its place in the chain.
  3. Run **5 Save Comp**.
  4. Add `Ld_Pile`/`Mg_Pile` to `expectTools` and `Pile` to `inputs` in `scripts/xmas_config.lua`, and to `verify.py`'s reference stack if you want the stacking check to cover it.

## The hat

`Hat_Track` is the St Paddy's crow-head track, copied verbatim; the crow footage is the same in every theme. There is one change: a `Size = 0` key at frame 169, because St Paddy's shows no hat before 170.

Because Fusion's Transform keeps its *input's* size, the track only lands correctly for a **970×801** hat image laid out like the St Paddy's hat. That's what the template is for.

### New hat checklist

1. **Draw it on the template.** Open `assets/hat-template.png` (970×801) in GIMP and add a layer above it. Draw or paste the hat so that:
   - the centre of the crown's base sits on the **magenta crosshair** (where the hat meets the head);
   - the brim is about as wide as the guide's (the magenta ticks).

   Hide the template layer and export as **`assets/hat.png`** at the same 970×801 canvas size.
2. In Resolve, on the Fusion page, run **4 Hat Check**. It renders only 12 telling frames into `renders/hat-check/`, in a few seconds, without touching the real outputs.
3. Run `hat-check.ps1`. It opens a sheet of each frame next to the same St Paddy's frame, enlarged around the head.
4. **Fine-tune in `Hat_Fit`, never in `Hat_Track`.** `Hat_Fit` is identity by default, and its pivot is the template anchor, so Size and Angle work around the brim:
   - `Size` for a hat that's slightly too big or small;
   - `Center` for a constant nudge (e.g. an elf hat sitting further back);
   - `Angle` for a constant tilt.
5. Repeat steps 2–4 until it looks right.
6. Run **5 Save Comp** (if you changed `Hat_Fit`), then **3 Render**.

- **Original hat:** `assets/hat-stpaddys.png` is the St Paddy's hat on the template, kept for reference.
- **Verifier hat checks:** while `hat.png` is still the St Paddy's hat, `verify.ps1` checks the hat's position and size against St Paddy's within 2 px, and that it's visible on exactly the same frames.
- **Rebuilding the template:** `tools/make_hat_template.py` regenerates the template.

## Verifying (`verify.ps1`)

On first run it creates `davinci/.venv` (numpy + pillow; git-ignored). It checks:
- both outputs have exactly 948 correctly named RGBA frames at the right size;
- **stacking:** every frame equals Back + Pile + Caps + logo + Front computed independently in numpy, except for hat-sized regions;
- **timing:** no falling snow at frame 0 (shown while idle, before an intro), 726 (hold) or 947 (the last frame React shows; it stays on screen after the outro), and no pile or caps at 0 or 947 (they are meant to be there at the hold);
- **delivery:** the 1080×385 export is a clean downscale of the 1280×456 master;
- **hat:** placement against St Paddy's (see above).

Output: `renders/_logs/verify-report.txt` and `verify-diff.png`.

## OBS preview

`obs-preview.ps1` builds transparent VP9 WebMs in `renders/preview/`:
- `snow-only-alpha.webm`: just the Unity snow.
- `overlay-alpha.webm`: the whole Resolve render. Pass `-Full` to build this one.

In OBS, add them as a Media Source and **untick "Use hardware decoding when available"**. OBS drops the alpha of the 12-bit ProRes `.mov` files from Unity, which is why those show a grey background. These files are for previewing the look only; the overlay ships as the PNG sequence.

## Values

| | |
|---|---|
| Timeline | 1410×502 @ 60 fps (as St Paddy's) |
| Comp working size | 1280×456 (base frames and Unity renders) |
| Frames | 0–947 (948). Unity renders 0–948; 948 is ignored. |
| Hold / outro | 726 / 727 (React) |
| Hat visible | 170–852 |

## Files

| Path | |
|---|---|
| `fusion/Xmas.comp` | The comp (source of truth, clipboard format, path tokens) |
| `scripts/xmas_config.lua` | All project values, inputs, outputs, expected nodes |
| `scripts/build_project.lua`, `load_comp.lua`, `render.lua`, `render_hat_check.lua`, `save_comp.lua` | Menu entries 1–5 |
| `scripts/comp_io.lua`, `xmas_util.lua` | Helpers (comp text writer, paths, reports) |
| `scripts/probe*.lua` | The API spike that settled how all this works (not in the menu) |
| `assets/` | `hat.png` (in use), `hat-stpaddys.png`, `hat-template.png` |
| `install.ps1`, `verify.ps1`, `hat-check.ps1`, `obs-preview.ps1` | Terminal tools |
| `tools/` | `make_hat_template.py`, `hat_check.py` |

## Resolve quirks these scripts work around

| Quirk | Workaround |
|---|---|
| `ImportFusionComp` converts Loaders and Savers into MediaIn/MediaOut | Comps are pasted instead. |
| Page and project switches only happen after a script returns | Hence separate menu steps. |
| Image sequences import at 24 fps | Build sets the clip to 60 fps. |
| `AppendToTimeline` doesn't include `endFrame` | Build passes `0..948` to get frames 0–947. |
| A project can't be exported while it's open | Build hops to a temporary project to back up and delete the old one. |
| The free edition can't be scripted from outside Resolve | Everything runs from the Scripts menu. |
