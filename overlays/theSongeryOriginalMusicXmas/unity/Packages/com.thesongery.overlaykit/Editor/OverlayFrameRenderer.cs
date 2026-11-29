using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>
    /// Offline, frame-stepped renderer. For each frame: move the Timeline, drive every effect, render each
    /// layer camera into its float render texture, un-premultiply, write a straight-alpha PNG.
    /// No real time and no play mode involved, so nothing is dropped and the result is reproducible.
    /// </summary>
    public static class OverlayFrameRenderer
    {
        public class Options
        {
            public int start = 0;
            /// <summary>Inclusive. -1 = last frame.</summary>
            public int end = -1;
            /// <summary>Output layer names. null = every layer with render = true.</summary>
            public ICollection<string> layers;
            public bool movies = true;
            public bool compositePreview = true;
            /// <summary>Delete the layer's old PNGs first. Only applies to full-range renders, so a partial
            /// re-render (e.g. one frame) never wipes the rest of the sequence.</summary>
            public bool cleanLayerFolders = true;
            public bool showProgress = true;
        }

        public class Result
        {
            public bool ok;
            public bool cancelled;
            public string message;
            public int frames;
            public readonly List<string> layerSummaries = new List<string>();
        }

        class LayerStats
        {
            public int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            public int nonEmptyFrames;
        }

        public static string FrameFileName(OverlayProfile p, OverlayLayer l, int frame) =>
            $"{p.outputPrefix}_{l.name}_{frame:D4}.png";

        public static string FramePattern(OverlayProfile p, OverlayLayer l) =>
            Path.Combine(LayerFolder(p, l), $"{p.outputPrefix}_{l.name}_%04d.png");

        public static string LayerFolder(OverlayProfile p, OverlayLayer l) => Path.Combine(p.OutputFullPath, l.name);

        public static Result Render(OverlayRig rig, Options o)
        {
            var result = new Result();
            if (!rig || !rig.profile) { result.message = "No OverlayRig / profile."; return result; }
            var p = rig.profile;
            int start = Mathf.Clamp(o.start, 0, p.LastFrame);
            int end = o.end < 0 ? p.LastFrame : Mathf.Clamp(o.end, start, p.LastFrame);

            var targets = rig.layers.Where(l => o.layers == null ? l.render : o.layers.Contains(l.name)).ToList();
            if (targets.Count == 0) { result.message = "No layers selected for rendering."; return result; }
            var missingCam = targets.FirstOrDefault(l => !l.camera);
            if (missingCam != null) { result.message = $"Layer '{missingCam.name}' has no camera. Run the scene builder (Build/Repair)."; return result; }

            foreach (var l in targets)
            {
                var dir = LayerFolder(p, l);
                Directory.CreateDirectory(dir);
                if (o.cleanLayerFolders && start == 0 && end == p.LastFrame)
                    foreach (var f in Directory.GetFiles(dir, $"{p.outputPrefix}_{l.name}_*.png")) File.Delete(f);
            }

            int restoreFrame = Mathf.Max(0, rig.CurrentFrame);
            var stats = targets.ToDictionary(l => l, _ => new LayerStats());
            var pending = new List<Task>();
            int w = p.width, h = p.height;
            var started = DateTime.Now;

            rig.IsRendering = true;
            try
            {
                rig.RefreshDrivers();
                // Always step from frame 0 so a partial render matches the same frames of a full render.
                for (int f = 0; f < start; f++)
                {
                    rig.SetFrame(f);
                    if (o.showProgress && f % 20 == 0 &&
                        EditorUtility.DisplayCancelableProgressBar("Overlay render", $"Pre-roll frame {f}/{start}", f / (float)Mathf.Max(1, start) * 0.1f))
                    { result.cancelled = true; break; }
                }

                for (int f = start; f <= end && !result.cancelled; f++)
                {
                    rig.SetFrame(f);
                    foreach (var l in targets)
                    {
                        var rt = rig.GetTexture(l);
                        RenderCamera(l.camera, rt);
                        var req = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBAFloat);
                        req.WaitForCompletion();
                        if (req.hasError) throw new Exception($"GPU readback failed for layer '{l.name}' frame {f}.");
                        var data = req.GetData<float>().ToArray();
                        var path = Path.Combine(LayerFolder(p, l), FrameFileName(p, l, f));
                        var st = stats[l];
                        pending.Add(Task.Run(() => WritePng(data, w, h, path, st)));
                    }

                    if (pending.Count >= 32) { Task.WaitAll(pending.ToArray()); pending.Clear(); }
                    result.frames++;

                    if (o.showProgress && EditorUtility.DisplayCancelableProgressBar("Overlay render",
                            $"Frame {f} / {end}  ({targets.Count} layer(s))", 0.1f + 0.9f * (f - start + 1) / (end - start + 1)))
                        result.cancelled = true;
                }
                Task.WaitAll(pending.ToArray());
            }
            catch (Exception e)
            {
                result.message = e.Message;
                Debug.LogException(e);
                return result;
            }
            finally
            {
                rig.IsRendering = false;
                if (o.showProgress) EditorUtility.ClearProgressBar();
                rig.SetFrame(restoreFrame);
            }

            if (result.cancelled) { result.message = "Cancelled."; return result; }

            var sb = new StringBuilder();
            sb.AppendLine($"[OverlayKit] Rendered frames {start}-{end} ({result.frames}) at {w}x{h} in {(DateTime.Now - started).TotalSeconds:F1}s -> {p.OutputFullPath}");
            foreach (var l in targets)
            {
                var s = stats[l];
                var line = s.maxX < 0
                    ? $"  {l.name}: EMPTY (fully transparent in every frame)"
                    : $"  {l.name}: content in {s.nonEmptyFrames} frames, pixel bounds x {s.minX}-{s.maxX}, y {s.minY}-{s.maxY}";
                result.layerSummaries.Add(line);
                sb.AppendLine(line);
            }

            if (o.movies || o.compositePreview)
            {
                var ffmpeg = MovieExporter.FindFfmpeg(p);
                if (ffmpeg == null) sb.AppendLine("  ffmpeg not found: skipped movies. Set the profile's ffmpegPath or add ffmpeg to PATH.");
                else
                {
                    if (o.movies)
                        foreach (var l in targets)
                            sb.AppendLine("  " + (MovieExporter.ExportProRes(ffmpeg, p, l, start, end, out var mov, out var err) ? $"ProRes: {mov}" : $"ProRes FAILED for {l.name}: {err}"));
                    if (o.compositePreview)
                        sb.AppendLine("  " + (MovieExporter.ExportCompositePreview(ffmpeg, rig, start, end, out var mp4, out var err2) ? $"Preview: {mp4}" : $"Preview FAILED: {err2}"));
                }
            }

            result.ok = true;
            result.message = sb.ToString();
            Debug.Log(result.message);
            return result;
        }

        static void RenderCamera(Camera cam, RenderTexture rt)
        {
            cam.targetTexture = rt;
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (GraphicsSettings.currentRenderPipeline != null && RenderPipeline.SupportsRenderRequest(cam, request))
                RenderPipeline.SubmitRenderRequest(cam, request);
            else
                cam.Render();
        }

        /// <summary>
        /// Premultiplied float RGBA (bottom row first) -> straight-alpha 8-bit PNG.
        /// Additive light (color brighter than coverage) can't exist in straight alpha, so coverage is raised to
        /// the brightest channel: composited "over" black it reproduces the light exactly.
        /// </summary>
        static void WritePng(float[] src, int w, int h, string path, LayerStats stats)
        {
            var bytes = new byte[w * h * 4];
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    float r = Mathf.Max(0, src[i]), g = Mathf.Max(0, src[i + 1]), b = Mathf.Max(0, src[i + 2]);
                    float a = Mathf.Clamp01(src[i + 3]);
                    float m = Mathf.Max(r, Mathf.Max(g, b));
                    if (m > a) a = Mathf.Min(1f, m);
                    if (a < 0.5f / 255f) continue; // stays (0,0,0,0)

                    float inv = 1f / a;
                    bytes[i] = ToByte(r * inv);
                    bytes[i + 1] = ToByte(g * inv);
                    bytes[i + 2] = ToByte(b * inv);
                    bytes[i + 3] = ToByte(a);

                    int py = h - 1 - y; // top-left origin for reporting
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (py < minY) minY = py;
                    if (py > maxY) maxY = py;
                }
            }

            var png = ImageConversion.EncodeArrayToPNG(bytes, GraphicsFormat.R8G8B8A8_UNorm, (uint)w, (uint)h, (uint)(w * 4));
            File.WriteAllBytes(path, png);

            lock (stats)
            {
                if (maxX < 0) return;
                stats.nonEmptyFrames++;
                stats.minX = Math.Min(stats.minX, minX);
                stats.minY = Math.Min(stats.minY, minY);
                stats.maxX = Math.Max(stats.maxX, maxX);
                stats.maxY = Math.Max(stats.maxY, maxY);
            }
        }

        static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
    }
}
