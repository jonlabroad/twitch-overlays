using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>
    /// Builds movies from the rendered PNGs with ffmpeg, so PNGs and movies are always identical:
    ///  - one ProRes 4444 .mov with alpha per layer (for Resolve);
    ///  - preview_composite.mp4: background, back layers, base logo, front layers, for quick review.
    /// </summary>
    public static class MovieExporter
    {
        public static string FindFfmpeg(OverlayProfile p)
        {
            if (!string.IsNullOrEmpty(p.ffmpegPath))
            {
                var full = OverlayProfile.ResolveProjectPath(p.ffmpegPath);
                if (File.Exists(full)) return full;
            }
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator))
            {
                try
                {
                    var exe = Path.Combine(dir.Trim('"'), "ffmpeg.exe");
                    if (File.Exists(exe)) return exe;
                    exe = Path.Combine(dir.Trim('"'), "ffmpeg");
                    if (File.Exists(exe)) return exe;
                }
                catch { /* bad PATH entry */ }
            }
            return null;
        }

        public static bool ExportProRes(string ffmpeg, OverlayProfile p, OverlayLayer l, int start, int end, out string outPath, out string error)
        {
            outPath = Path.Combine(p.OutputFullPath, $"{p.outputPrefix}_{l.name}.mov");
            var args = $"-y -v error -framerate {p.fps} -start_number {start} -i \"{OverlayFrameRenderer.FramePattern(p, l)}\" " +
                       $"-frames:v {end - start + 1} -c:v prores_ks -profile:v 4444 -pix_fmt yuva444p10le -alpha_bits 16 -vendor apl0 " +
                       $"-r {p.fps} \"{outPath}\"";
            return Run(ffmpeg, args, out error);
        }

        public static bool ExportCompositePreview(string ffmpeg, OverlayRig rig, int start, int end, out string outPath, out string error)
        {
            var p = rig.profile;
            outPath = Path.Combine(p.OutputFullPath, "preview_composite.mp4");
            var baseSrc = p.BaseFrames;
            int count = end - start + 1;

            var inputs = new List<string>();
            var bg = ColorUtility.ToHtmlStringRGB(p.previewBackground);
            inputs.Add($"-f lavfi -i \"color=c=0x{bg}:s={p.width}x{p.height}:r={p.fps}\"");

            // Stack order: back layers, base, front layers. Only layers that have frames on disk for this range.
            bool HasFrames(OverlayLayer l) => File.Exists(Path.Combine(OverlayFrameRenderer.LayerFolder(p, l), OverlayFrameRenderer.FrameFileName(p, l, start)));
            var back = rig.layers.Where(l => l.placement == LayerPlacement.BehindBase && l.showInPreview && HasFrames(l));
            var front = rig.layers.Where(l => l.placement == LayerPlacement.InFrontOfBase && l.showInPreview && HasFrames(l));
            foreach (var l in back) inputs.Add(ImageInput(p.fps, start, OverlayFrameRenderer.FramePattern(p, l)));
            if (baseSrc.Count > 0) inputs.Add(ImageInput(p.fps, start, baseSrc.FfmpegPattern));
            foreach (var l in front) inputs.Add(ImageInput(p.fps, start, OverlayFrameRenderer.FramePattern(p, l)));

            var filter = new StringBuilder();
            string last = "[0:v]";
            for (int i = 1; i < inputs.Count; i++)
            {
                string label = i == inputs.Count - 1 ? "[out]" : $"[v{i}]";
                filter.Append($"{last}[{i}:v]overlay=format=auto:eof_action=pass{label}");
                if (i < inputs.Count - 1) filter.Append(';');
                last = label;
            }
            if (inputs.Count == 1) filter.Append("[0:v]null[out]");

            var args = $"-y -v error {string.Join(" ", inputs)} -filter_complex \"{filter}\" -map \"[out]\" " +
                       $"-frames:v {count} -c:v libx264 -pix_fmt yuv420p -crf 16 -preset medium -r {p.fps} \"{outPath}\"";
            return Run(ffmpeg, args, out error);
        }

        static string ImageInput(int fps, int start, string pattern) =>
            $"-framerate {fps} -start_number {start} -i \"{pattern}\"";

        public static bool Run(string exe, string args, out string error)
        {
            error = null;
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                };
                using var proc = Process.Start(psi);
                var stderr = proc.StandardError.ReadToEndAsync();
                proc.StandardOutput.ReadToEnd();
                proc.WaitForExit();
                if (proc.ExitCode == 0) return true;
                error = $"exit {proc.ExitCode}: {stderr.Result.Trim()}\n  {exe} {args}";
                return false;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }
    }
}
