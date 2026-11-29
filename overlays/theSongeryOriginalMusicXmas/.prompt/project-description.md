# Christmas Overlay — Project Description

## Overview

A Christmas-themed version of the streamer's animated "now playing" stream overlay. It's one of a series of themed variants (the most recent is the St. Patrick's Day version). The goal is to ship a minimum viable version as soon as possible, then add to it in phases before Christmas.

## How the overlay works

- A custom React app plays the overlay as a transparent PNG sequence, shown in OBS as a browser source.
- Sequence of events:
  1. **Intro:** the streamer's artist name writes itself in, and a crow flies in and lands on the name.
  2. **Hold:** the sequence pauses on a chosen frame for as long as the current song plays.
  3. **Outro:** when the song ends, playback resumes: the crow flies away and the name "unwrites" itself.
- The pause and resume frames are configured per overlay.
- **The crow is video footage.** Its flight, landing and takeoff are the same in every theme and can't be changed. Themes add costume pieces (e.g. a hat) and effects around it.

## Existing workflow

| Step | Tool |
|---|---|
| Particle and physics effects (e.g. the falling, piling coins) | Unity |
| 3D objects (e.g. the coins) | Blender |
| Animation, compositing, writing/unwriting the name, the crow | DaVinci Resolve (including Fusion) |
| Final output | Transparent PNG sequence, loaded by the React app |

## Christmas concept

Snow falls and builds up on top of the letters of the name and in a pile along the bottom of the screen. The crow wears an elf hat. Later phases add string lights, snow that keeps falling during the song, and a Christmas tree with presents that drop into the snow.

## Phases

Each phase is released on its own, as soon as it's done. Every phase must include a complete intro → hold → outro, with an exit for anything it adds.

### Phase 1 — Snow on the letters, snow pile, elf hat (MVP)
- Falling snow.
- Snow caps grow on top of the letters after the name finishes writing.
- A snow pile builds up along the bottom.
- Elf hat on the crow.
- Snowfall tapers off before the hold frame, so no flakes are frozen mid-air during the song.
- Exit: the snow caps crumble off before the unwrite; the pile melts or sinks.

### Phase 2 — String lights
- Lights along the name that turn on in sequence as it writes, glowing under the snow caps.
- They switch off in reverse as the name unwrites.

### Phase 3 — Looping snow during the hold
- Light snow keeps falling while the song plays.
- Requires the React app to play a looping snow layer on top of the frozen frame. This is reusable for all future themes.
- Replaces the phase 1 taper with a softer one.

### Phase 4 — Tree + presents
- A Christmas tree appears.
- Presents drop into the snow pile, denting it and kicking up snow dust.
- Presents need their own exit.
- To decide at that point: whether the lights stay on the name, move to the tree, or both.

### Later / polish (optional)
- Snow puff when the crow lands, and its wingbeats blowing snow off on takeoff.
- Falling flakes swirl out of the way of falling presents.
- A few large, blurry foreground flakes drifting in front of the crow.
- Crow idle animations during the hold: every idle clip starts and ends on the exact hold frame. A short head movement can be played forward then backward ("ping-pong") so it returns to the hold pose.

## Technical approach

### General
- **Offline rendering.** Effects are rendered from Unity to transparent PNG sequences with the Unity Recorder at a constant frame rate. Real-time performance doesn't matter: the editor can run slowly and the output still comes out smooth.
- **Scene setup.** Unity scene in 3D with an orthographic camera facing straight on, matched pixel-for-pixel to the overlay resolution.
- **Repeatable renders.** Fix random seeds so a re-render matches the previous one after a tweak.
- **Separate layers.** Render effect layers as separate sequences where useful so they can be ordered around the crow in Resolve (e.g. foreground flakes in front of the crow).

### Snow caps on the letters
- Don't simulate snow piling on the letters. Generate the caps from the name itself so they line up automatically.
- Input: one frame of the fully written name, exported from Resolve at the exact overlay resolution as a transparent PNG. In Unity it's a hidden guide; it isn't rendered.
- A shader or script finds the top edges of the letter shapes and grows lumpy caps upward. One 0→1 value, animated over a frame range, drives the growth.
- Growth starts after the name finishes writing (optionally sweeping left to right behind the pen).
- Falling flakes collide with a 2D collider built from the same image and disappear on contact.
- Exit: the caps crumble off before the unwrite, so the snow never needs to match the unwrite mask.

### Snow pile
- A surface, not particles: a strip along the bottom whose top edge is a list of heights that rise over time with noise. It's the same idea as the caps.
- Look: soft, slightly ragged top edge; faint blue shading in dents and under objects; optional sparkle.
- Phase 4: a landing present lowers the heights under it and raises a lip of snow around it.

### Falling flakes
- Standard Unity particle system.
- Soft round sprites, not hard dots.
- Three depth layers: far (tiny, dim, slow), middle (most of the snow), near (a few large, blurry flakes).
- Noise for flutter and sideways drift; vary size, brightness and speed.
- A slight blue-gray tint or faint dark edge so the white snow is visible over bright stream content.

### Puffs and reactions
- **Crow landing/takeoff puff:** one particle burst at a known frame and position.
- **Present impact:** fine powder (soft, large, slow-fading, heavy drag) plus a few clumps that arc down onto the pile. Triggered by a short script on each present's first collision.
- **Flakes swirling around falling presents:** a Particle System Force Field attached to each present, with the External Forces module enabled on the snow particles.

### String lights (Resolve/Fusion)
- If the name's write-on is a Fusion paint or polyline stroke: duplicate the stroke and raise its spacing until it breaks into dots. The dots appear in order as the name writes, and the existing write-off removes them in reverse.
- Add glow, plus offset copies in different colors.

### Tree + presents (phase 4)
- **Tree options:** drawn with the same pen stroke as the name (and unwritten with it), or growing up out of the snow pile and shaking snow off. Lights on the tree with the star at the top lighting last.
- **Present entrance options** (can be mixed):
  - Fall into the snow (physics; rerun with different seeds until the resting layout looks good on the hold frame).
  - Tumble in end over end (keyframed 90° flips; exact resting spots).
  - Slide in across the snow.
  - Pop up out of the snow, and sink back in as the exit.
- **Timing:** name writes → tree appears → crow lands → presents arrive → everything settles before the hold frame.
- **Assets:** presents modeled in Blender and imported into Unity as meshes, because they have to collide with the pile and push flakes around. Lighting and soft shadows match the coins from the St. Patrick's Day version.

### Looping snow during the hold (phase 3)
- The React app plays the overlay as layers: a background snow loop that runs independently, the name + caps held still, and the crow on its hold frame.
- Seamless loop: record steady-state snowfall and crossfade its end into its start in Resolve.
- If PNG sequences get too heavy, transparent WebM video plays in OBS browser sources.

## Working with Claude

### Unity
- Claude Code works directly in the Unity project folder, writing the C# scripts, shaders and editor tools.
- Scenes are built by editor scripts (e.g. a menu item like *Tools → Build Snow Scene*) rather than by clicking through the Inspector. That keeps setup repeatable and easy to fix.
- Build and check one piece at a time: flake layers → pile → letter caps → presents + dents → puffs → force-field wake.
- Commit before letting an agent change scenes.
- Optional: connect Claude to the open editor through an MCP server, either Unity's official MCP server or the community "MCP for Unity".

### Blender
- Claude Code writes Python scripts that build the scene and runs them with Blender in the background (`blender -b -P script.py`), then renders a test frame to check the result.
- Adjustable settings (sizes, colors, ribbon width) go at the top of each script.
- Each asset has one source of truth: either the script or a hand-edited .blend. Re-running a script overwrites manual changes.
- New assets copy the lights, world and camera from the coin .blend so they match the existing look.
- Exports to Unity handle scale and axis orientation (Blender is Z-up, Unity is Y-up).

## Project values to fill in

- Overlay resolution:
- Frame rate:
- Frame where the name finishes writing:
- Frame where the crow lands:
- Crow landing position (pixels):
- Hold (pause) frame:
- Frame where the outro starts:
- Location of the coin .blend (for lighting reference):
