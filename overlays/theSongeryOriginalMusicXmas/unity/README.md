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

## How it stays exact

- **Alpha.** Effects render premultiplied into half-float targets. The exporter un-premultiplies to straight-alpha PNGs.
  Additive light (brighter than its coverage) can't be stored in straight alpha, so coverage is raised to the brightest channel, which reproduces the light exactly when composited over black.
- **Gamma blending.** Resolve's default timeline and the browser both composite in gamma space. Unity blending in gamma means the Game view composite matches the final one.
- **Determinism.** Seeds are fixed and the simulation steps once per frame, always from frame 0, including partial renders. Two renders give byte-identical PNGs.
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
