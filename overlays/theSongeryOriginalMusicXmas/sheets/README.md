# Xmas overlay: spritesheets

This folder packs the Resolve render (`../renders/export`, 948 frames of 1080×385, downscaled to 720×257) into the spritesheets the React overlay loads:
`ui/public/images/originalMusicRavenXmas/TheSongeryOriginalMusicXmas-{0..2}.json` plus `.webp`, 37 MB in all.

## Flow

After a new render (`3 Render` in Resolve, and `davinci/verify.ps1` says OK):

```powershell
./pack.ps1            # pack, encode, and replace the sheets in the ui folder  (~4 min)
./verify-sheets.ps1   # check them against renders/export                      (~30 s)
```

Then test the overlay with `?theme=xmas` (see `ui/README.md`) and commit the ui folder.

- **`pack.ps1`:**
  - installs this folder's `node_modules` on first run;
  - fails if the render isn't exactly 948 RGBA frames of 1080×385;
  - removes the old sheets before writing the new ones;
  - warns if the component's `spritesheetCount` doesn't match the new number of sheets. The component is `ui/src/components/TheSongeryOriginalMusicRavenXmas/TheSongeryOriginalMusicRavenXmas.tsx`.
- **`verify-sheets.ps1`** (uses `../davinci/.venv`):
  - checks that every frame is in the sheets exactly once and nothing overlaps;
  - cuts every frame back out and checks it is within 8/255 of the render. The current sheets measure at most 6;
  - writes `renders/sheets/compare.png`, enlarged crops of source vs sheets.

## How it's packed

- **Packing** uses [free-tex-packer-core](https://www.npmjs.com/package/free-tex-packer-core), the engine behind the free-tex-packer app.
  - It uses the St Paddy's settings (`TheSongeryOriginalMusicStPaddys-Packer.ftpp`): max 8192×8192, padding 2, no rotation, trim on, MaxRectsBin / BestShortSideFit.
  - Frame keys look like `export/TheSongeryOriginalMusicXmas0000.png`, the same JSON format the Pixi loader already reads.
  - The settings live in `PACK_OPTIONS` in `pack.mjs`.
- **Encoding:**
  - **The problem:** the snow covers the whole canvas on every frame, so trimming saves nothing. The packer's PNG sheets come to about 170 MB.
  - **The fix:** they're re-encoded as **near-lossless WebP** (`encodeSheet` in `pack.mjs`). Alpha stays lossless and colour moves by a few levels at most, with no visible difference.
  - **Rejected:** a 256-colour PNG was only slightly smaller (61 MB) and visibly dithered the crow and the hat.
  - **Room to shrink:** lossy WebP would be smaller still if size ever matters.
- **GPU memory:** each sheet is decoded to raw RGBA in the browser, about 1.7 GB for all 7 whatever the file format. St Paddy's takes about 1.2 GB.
