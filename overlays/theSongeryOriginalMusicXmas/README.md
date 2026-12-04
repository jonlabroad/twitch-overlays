# The Songery Original Music: Xmas overlay

Builds the Christmas version of the overlay's animation, from the logo frames to the spritesheets the React overlay loads.

```
baseRavenAnimation/images  ──┐
                             ├─ Unity (effects) ─► Resolve/Fusion (composite) ─► sheets ─► ui
                             └─ Unity layers: Back, Pile, Caps, Front
```

| Stage | Folder | Makes |
|---|---|---|
| 1. Effects (snow, snow pile, candy canes, gifts, falling flakes) | [`unity/`](unity/README.md) | `renders/<Layer>/Xmas_<Layer>_####.png` (1280×456, straight alpha) |
| 2. Composite with the logo and the crow's hat | [`davinci/`](davinci/README.md) | `renders/export/` (1080×385, ships) and `renders/export-native/` (1280×456) |
| 3. Pack the spritesheets | [`sheets/`](sheets/README.md) | `.webp` + `.json` sheets in the ui folder |

`renders/` is git-ignored. Everything in it can be regenerated from what's in git.

## Prerequisites

- Windows, PowerShell.
- **Unity 6000.3.10f1** (via Unity Hub, installed at `C:\Program Files\Unity\Hub\Editor\6000.3.10f1`). `unity/render.ps1` finds it from `ProjectSettings/ProjectVersion.txt`.
- **DaVinci Resolve**, which runs the scripts from its Workspace → Scripts menu.
- **Python 3** on the PATH (the verifiers create their own `.venv`).
- **Node.js** (for the sheet packer).
- The logo frames in `overlays/baseRavenAnimation/images` (`TheSongeryOriginalMusic000.png` to `948.png`, 949 files).

## One-time setup

1. In `davinci/`, run `./install.ps1`, then restart Resolve. It adds **Workspace → Scripts → TheSongery Xmas**.
2. Open `unity/` in Unity Hub once so it imports the project. Then close Unity: the headless render can't run while the editor has the project open.

## Generate it end to end

### 1. Render the Unity layers (a few minutes; the Pile layer alone takes about 100 s)

Close the Unity editor, then from `unity/`:

```powershell
./render.ps1 -Build -NoMovie -NoComposite
```

- `-Build` (re)runs project setup and builds the scene. It's safe to repeat and keeps your tuning.
- `-NoMovie -NoComposite` skips the ProRes movies and the preview video. Resolve only needs the PNGs. Leave both off if you want `renders/Xmas_*.mov` and `renders/preview_composite.mp4` for a quick look.
- Output: `renders/Back`, `Pile`, `Caps` and `Front`, 949 frames each (0–948).
- To re-render only some frames or layers: `./render.ps1 -Start 600 -End 760 -Layers Pile -NoMovie -NoComposite`. Partial renders match the full one exactly.
- The letter maps (`Assets/Xmas/Effects/Snow/Baked`) are committed. Only re-bake them (`./render.ps1 -Bake -NoRender`) if the logo frames change.

### 2. Check the snow layers (about 1 minute)

From `davinci/`:

```powershell
$py = ".venv/Scripts/python.exe"      # created by verify.ps1 on first run; run ./verify.ps1 once first if it's missing
foreach ($c in "gifts","canes","gap","clean","hold","bounds") { "== $c"; & $py -I tools/snow_check.py $c }
```

Every check should end with `OK`. (`caps` is an extra report on the snow caps, not a pass/fail.) Details are in [`unity/README.md`](unity/README.md#look-reset-checks).

### 3. Composite in Resolve (about 5 minutes)

Resolve must be running. From **Workspace → Scripts → TheSongery Xmas**:

1. **1 Build** (first time, or to start clean). Then set **Project Settings → Master Settings → Playback frame rate = 60** by hand.
2. **2 Load Comp** on the Fusion page. Run it whenever `davinci/fusion/Xmas.comp` or the project changes.
3. **3 Render**. Renders frames 0–947 (about 2–3 minutes; Resolve is unresponsive meanwhile).

If only the Unity layers changed, steps 2 and 3 are enough.

### 4. Verify the render

From `davinci/`:

```powershell
./verify.ps1
```

It checks frame counts and sizes, the layer stacking, the timing (no falling snow at frames 0, 726 and 947), the 1080×385 downscale and the hat. It writes `renders/_logs/verify-report.txt`. It must end with OK.

### 5. Pack the spritesheets (about 5 minutes)

From `sheets/`:

```powershell
./pack.ps1            # pack, encode, and replace the sheets in the ui folder
./verify-sheets.ps1   # check them against renders/export
```

### 6. Try it in the overlay

Open the overlay with `?theme=xmas` (see `ui/README.md`), check the intro, the hold at frame 726 and the outro, then commit the ui folder.

## Quick reference

| I changed… | Re-run |
|---|---|
| Unity effect settings, shaders or timing | 1, 2, then Resolve **3 Render**, 4, 5 |
| `davinci/fusion/Xmas.comp` (or edited the comp in Resolve and ran **5 Save Comp**) | Resolve **2 Load Comp**, **3 Render**, 4, 5 |
| The hat (`davinci/assets/hat.png`) | Resolve **4 Hat Check**, `davinci/hat-check.ps1`, then **3 Render**, 4, 5 (see [`davinci/README.md`](davinci/README.md#the-hat)) |
| The logo frames | `./render.ps1 -Bake -NoRender`, then everything from 1 |

## Troubleshooting

- **"Another Unity instance is running with this project open":** close the editor, then run `render.ps1` again.
- **A render from the editor (Tools → Overlay → Render…) looks different from `render.ps1`:** they should match. If you find a difference, trust neither until the checks in step 2 pass on the frames you're using.
- **Resolve menu entries missing:** run `davinci/install.ps1` again and restart Resolve.
- **`verify.ps1` fails:** read `renders/_logs/verify-report.txt` (and `verify-diff.png`). It names the frame and the check.
- **Where things are documented:** every stage has its own README with the settings and how each effect works: [`unity/`](unity/README.md), [`davinci/`](davinci/README.md), [`sheets/`](sheets/README.md).
