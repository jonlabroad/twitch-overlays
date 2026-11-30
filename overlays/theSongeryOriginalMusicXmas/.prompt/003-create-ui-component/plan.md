# Plan: 003 Create Xmas UI component

## 1. What I found

### St Paddy's (the pattern to follow)
- **Packer project:** `D:\Cloud\Dropbox\…\OriginalMusicRavenStPaddys\TheSongeryOriginalMusicStPaddys-Packer.ftpp` (free-tex-packer 0.6.7).
  - Settings: `JSON (hash)`, png, max 8192×8192, not power-of-two, `padding 2`, extrude 0, no rotation, `allowTrim` (mode trim, alpha threshold 0), `detectIdentical` off, `MaxRectsBin / BestShortSideFit`, `prependFolderName` (frame keys look like `export/TheSongeryOriginalMusicStPaddys0116.png`).
  - Output: 5 sheets with 231 + 227 + 207 + 207 + 76 = 948 frames, 120 MB in total. The St Paddy's frames trim to about 923×385.
- **Shipped as** `ui/public/images/originalMusicRavenStPaddysCoins/TheSongeryOriginalMusicStPaddysCoins-{0..4}.{json,png}`. Note that the sheets were renamed after packing.
- **Component:** `ui/src/components/TheSongeryOriginalMusicRavenStPaddys/TheSongeryOriginalMusicStPaddys.tsx`.
  - A copy of the normal Raven component: `PixiSpritesheetAnimation` with `{ path, spritesheetFiles, totalFrames: 948, fps: 60 }`.
  - When an original song starts, it plays 0 → 726 and holds there.
  - When the song ends, it plays 727 → end.
  - When idle, it shows **frame 0** (on first load) or **frame 947** (after an outro).
- **Loader** (`ui/src/util/PixiSpritesheetAnimation.ts`):
  - It loads every sheet JSON with `PIXI.Assets.load`. Each JSON's `meta.image` points at its sheet image, so a `.webp` sheet needs no code change.
  - It sorts frames by the first digit run in the key, which works for `TheSongeryOriginalMusicXmas0000.png`.
- **Theme switch** (`TheSongeryOriginalMusicRavenContainer.tsx`):
  - Date checks for the themes, re-checked every 10 s.
  - Priority: Bday, then Valentines, then Halloween, then St Paddy's, then normal.
  - Xmas (11/28 – 1/1) doesn't overlap any of these.
- **Deploy:** `npm run deploy` in `ui/` (S3 sync). The user deploys.

### Xmas renders
- `renders/export`: 948 frames, 1080×385, 444 MB.
- **Nothing to trim:** the snow covers the whole canvas on every frame. I sampled every 4th frame, and all of them use more than 99.9% of the canvas.
- **Sheet estimate at the St Paddy's settings:**
  - 7 frames per row × 21 rows = 147 frames per sheet.
  - That gives **7 sheets of about 7588×8169**, roughly 400 MB as lossless PNG.
  - GPU memory: about 1.7 GB decoded, against about 1.2 GB for St Paddy's.
- **Bug: frame 0 isn't blank.** It has snow at alpha ≤ 12 (Back: 34,675 px; Front: 14,591 px), because the fade-in starts at 1/31 instead of 0. The overlay sits on frame 0 while idle, so faint snow would show on stream.
  - Cause: `DeterministicParticles.OpacityAt`, line 110: `(frame - start + 1) / (fadeInFrames + 1)`.
  - Frame 947 is fine: 2 px at alpha 4, which come from the base logo frame itself.
- **The date range is live now:** today is 11/29, so Xmas shows as soon as this is deployed.

### Tools
- npm: `free-tex-packer-core` 0.5.0 is the engine behind the GUI. It writes the same JSON format.
- `pngquant` and `cwebp` aren't installed. `sharp` (npm) does both palette quantization (libimagequant) and WebP, so it's the only compression dependency.

## 2. Decisions

| Topic | Decision |
|---|---|
| Sheet size | Pack as usual, then **compress**. Compare quantized PNG with lossy WebP, and ship the smallest that has no visible difference. The user checks it in OBS before committing. |
| Packer | **Script**: Node with `free-tex-packer-core` and the St Paddy's options (trim stays on, so a future theme with a trimmable canvas benefits). |
| Component | **Copy the St Paddy's component.** Live overlays stay untouched apart from the container. |
| Testing | A **`?theme=` URL override** on the Raven overlay URL, to force any theme regardless of date. |

## 3. Steps

### Step 1: Unity fix so frame 0 is blank
1. In `DeterministicParticles.OpacityAt`, make the fade-in reach exactly 0 on the start frame: `(frame - start) / (float)fadeInFrames`.
   - The outro starts at 727 at 0, which is correct because the intro already ends at 0 on 726.
2. Update the README line on Fade in.
3. The user re-renders Unity (`render.ps1`), then runs **2 Load Comp**, **3 Render** and `verify.ps1` in Resolve. That's the flow from step 002.
4. Add a timing check to `verify.py`: **frame 0** must have no snow, just like 726 and 947. A frame counts as snow-free when it equals the base logo frame.

### Step 2: Sheet packer (`overlays/theSongeryOriginalMusicXmas/sheets/`)
- **`package.json`:** its own dependencies (`free-tex-packer-core`, `sharp`), so `ui/` stays untouched. `node_modules` is git-ignored.
- **`pack.mjs`** does the following:
  1. Reads `renders/export/*.png`. It refuses unless there are exactly 948 frames, 0000–0947, all 1080×385.
  2. Packs with the St Paddy's `.ftpp` options. The keys are `export/TheSongeryOriginalMusicXmas0000.png`, and the texture name is `TheSongeryOriginalMusicXmas`.
  3. Writes the lossless sheets and JSON to `renders/sheets/lossless/` (git-ignored).
  4. Writes the compressed candidates, `renders/sheets/png8/` and `renders/sheets/webp-q{N}/`, and rewrites `meta.image` in each JSON to match.
  5. With `--ship <variant>`, it copies the chosen variant to `ui/public/images/originalMusicRavenXmas/`, named `TheSongeryOriginalMusicXmas-{n}.json/.{png,webp}`. It deletes stale sheets there first, so moving from 8 sheets to 7 leaves no leftover.
  6. It prints the sheet count, which goes into the component's `spritesheetCount`.
- **`pack.ps1`:** a wrapper that runs `npm install` on first use, then `node pack.mjs`.
- **`verify_sheets.py`**, run through the existing `davinci/.venv`. For each variant:
  - Every frame 0–947 appears exactly once, with `sourceSize` 1080×385, and no frame rectangle crosses a sheet edge or overlaps another.
  - It cuts each frame back out of the sheet and compares it with `renders/export`:
    - lossless must be **exact**;
    - lossy variants get a report of max and mean error in alpha and in colour (weighted by alpha), plus a 99.9th percentile.
  - It prints a table with total MB per variant.
  - It writes `renders/sheets/compare.png`: enlarged crops of the same frames from each variant, with soft snow edges and logo gradients side by side.
- **Picking a variant:** the smallest one with no visible difference in `compare.png` and with the 99.9th-percentile error under a few levels.
  - Expectation: WebP around q90 wins by a wide margin. png8 may band the soft flake edges.
  - The user decides after seeing the table and the sheet.

### Step 3: React component
1. **New component:** `ui/src/components/TheSongeryOriginalMusicRavenXmas/TheSongeryOriginalMusicRavenXmas.tsx`.
   - A copy of St Paddy's, with `path: "images/originalMusicRavenXmas"`, the pattern `TheSongeryOriginalMusicXmas-{n}.json`, `spritesheetCount` taken from the packer, `totalFrames: 948`.
   - Same timings: hold at 726, outro from 727.
2. **Container:** in `TheSongeryOriginalMusicRavenContainer.tsx`, add `isXmasPeriod()`:
   ```ts
   (month === 10 && day >= 28) || month === 11 || (month === 0 && day === 1)
   ```
   It uses local time, like the others, and covers 11/28 through 1/1. Add it to the 10 s re-check and to the render chain, after St Paddy's and before normal.
3. **Theme override:**
   - A `?theme=` parameter: `normal | bday | valentines | halloween | stpaddys | xmas`.
   - When present, the date checks are skipped. Without it, behaviour is unchanged.
   - It's read the same way the existing `streamer`/`token` params are, so it works with HashRouter URLs.
   - An unknown value logs a warning and falls back to the dates.
4. **README:** document `?theme=` in the overlay setup section of `ui/README.md`.

### Step 4: Check in the browser and OBS
1. In `ui/`, run `npm start`, then open the Raven overlay URL with `?theme=xmas` plus the usual streamer and token. Check:
   - all sheets load (the console prints 948 frames);
   - idle frame 0 is empty;
   - an original song plays the intro and holds on 726;
   - when it ends, the outro plays out to an empty 947.
2. Use that same URL as an OBS Browser Source, and compare the shipped variant against the lossless sheets. A temporary `--ship lossless` is just a re-run.
3. Watch GPU memory and load time in OBS (Task Manager → GPU, dedicated memory), against St Paddy's.
4. The user commits and runs `npm run deploy`.

## 4. Risks

- **GPU memory:** about 1.7 GB for 7 decoded sheets, and compression doesn't reduce it. St Paddy's takes about 1.2 GB and works.
  - If OBS struggles, the fallback is the split-layer design: trimmed logo and hat sheets, plus the snow as a transparent video. That's a larger change, and I'd plan it separately.
- **Sheet edge colour bleed:** padding is 2 px with no extrude, as in St Paddy's. The sprite is scaled to the container, so linear filtering could sample a neighbour at the edges. That's been fine for St Paddy's, and the snow touches the frame edges more, so check the edges in step 4. Raising `extrude` to 1 is the fix.
- **First load size in OBS:** even compressed, this is a big download. It's cached after the first load, and the folder is new, so there are no stale-cache problems.
- **Repo size:** the shipped sheets are committed to git, as St Paddy's are. The size is whatever the winning variant comes to.

## 5. Outcome

### Sheets
- **Packing:** `sheets/pack.ps1` packs with free-tex-packer-core into 7 sheets (as estimated), then re-encodes them as **near-lossless WebP**. It writes straight into `ui/public/images/originalMusicRavenXmas/`, with no variants and no ship step.
- **Size:** 73.4 MB, against 120 MB for St Paddy's.
- **Check:** `verify-sheets.ps1` passes. All 948 frames are present once, and the max error is 6/255 (99.9th percentile: 4).
- **Why WebP near-lossless:** the comparison ran on whatever had finished; the user asked for something simple and smallish rather than the smallest possible.
  - The packer's own PNG output: 169 MB, exact.
  - 256-colour PNG: 61 MB. It visibly dithered the crow and the hat (my "png" variant turned out to be palette too, because sharp's `effort` option implies `palette`).
  - WebP near-lossless 60: 73 MB, no visible difference.
  - Lossy WebP (q90/q95) was never measured. It's the next step if size ever matters.

### UI
- **New component:** `TheSongeryOriginalMusicRavenXmas`, a copy of St Paddy's with `spritesheetCount = 7`.
- **Container rewrite:** the date checks became one `themeForDate()`, with the same priorities as before plus Xmas.
  - A single state value with a cleaned-up interval replaces the four booleans.
  - The old interval compared against stale values and was never cleared.
- **`?theme=`:** forces a theme (`useThemeOverride()` in `util/Query.ts`). Documented in `ui/README.md`.

### Still to do (user)
- **Frame 0 fix:** the Unity fix is in the code, but the Unity editor was open, so the frames weren't re-rendered. The shipped sheets still have the faint frame-0 snow until the user runs, in order:
  1. Unity `render.ps1`;
  2. in Resolve, **2 Load Comp** and **3 Render**;
  3. `davinci/verify.ps1`;
  4. `sheets/pack.ps1`;
  5. `sheets/verify-sheets.ps1`.
- **Test in browser and OBS** with `?theme=xmas` (step 4), then commit and deploy.
