using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>
    /// Measures each letter's average cap thickness at the capsFull frame (snow area resting on the letter / its
    /// snow-holding edge length) from the real shader output, and solves per-letter height factors that make them
    /// equal. Stored on <see cref="SnowCaps.balanceFactors"/>; <see cref="SnowCaps.balanceStrength"/> decides how much
    /// of that is applied. The random letterVariance is switched off while measuring and applies on top afterwards.
    /// </summary>
    public static class SnowCapsBalancer
    {
        const string Log = "[OverlayKit]";
        const int Iterations = 4;
        const float MinFactor = 0.5f, MaxFactor = 2.2f;

        public static void Balance(SnowCaps caps, OverlayRig rig, string layerName = "Caps")
        {
            if (!caps || !caps.maps || !rig) throw new Exception("Balance needs a SnowCaps with letter maps and a rig.");
            var maps = caps.maps;
            int W = maps.width, H = maps.height, N = W * H;
            int letters = maps.letters.Count;

            // Which letter each pixel rests on (first solid ink below, within the bake's cap height), and how much
            // snow-holding edge each letter has. Top-left origin.
            var info = ReadPng(maps.letter, W, H);
            var surf = ReadPng(maps.surface, W, H);
            var rest = new int[N];
            var eligible = new int[letters];
            for (int x = 0; x < W; x++)
            {
                int below = -1, dist = int.MaxValue / 2;
                for (int y = H - 1; y >= 0; y--)
                {
                    int i = y * W + x;
                    bool solid = info[i].r >= 128;
                    int idx = info[i].g - 1;
                    if (solid) { below = idx; dist = 0; rest[i] = -1; }
                    else { dist++; rest[i] = dist <= maps.maxCapHeightPx + 4 ? below : -1; }
                    if (surf[i].r > 0 && idx >= 0 && idx < letters && LetterMaps.DecodeSigned(surf[i].r) >= caps.minUpwardness)
                        eligible[idx]++;
                }
            }

            float oldVariance = caps.letterVariance;
            float oldStrength = caps.balanceStrength;
            var factors = Enumerable.Repeat(1f, letters).ToList();
            var thickness = new float[letters];
            var sb = new StringBuilder($"{Log} Snow caps balanced at frame {caps.FullFrame}\n");
            try
            {
                caps.letterVariance = 0f;
                caps.balanceStrength = 1f;
                for (int it = 0; it < Iterations; it++)
                {
                    caps.balanceFactors = factors;
                    Measure(caps, rig, layerName, rest, eligible, thickness, W, H);
                    var valid = Enumerable.Range(0, letters).Where(k => eligible[k] > 0 && thickness[k] > 0).ToList();
                    if (valid.Count == 0) throw new Exception("No snow measured on any letter.");
                    float target = valid.Average(k => thickness[k]);
                    if (it == 0) sb.AppendLine("  before: " + Describe(maps, thickness, valid, target));
                    foreach (int k in valid)
                        factors[k] = Mathf.Clamp(factors[k] * target / thickness[k], MinFactor, MaxFactor);
                    factors = new List<float>(factors);
                }
                caps.balanceFactors = factors;
                Measure(caps, rig, layerName, rest, eligible, thickness, W, H);
                var ok = Enumerable.Range(0, letters).Where(k => eligible[k] > 0 && thickness[k] > 0).ToList();
                sb.AppendLine("  after:  " + Describe(maps, thickness, ok, ok.Average(k => thickness[k])));
                sb.Append("  factors: " + string.Join("  ", Enumerable.Range(0, letters).Select(k => $"{maps.letters[k].label} {factors[k]:F2}")));
            }
            finally
            {
                caps.letterVariance = oldVariance;
                caps.balanceStrength = oldStrength;
                caps.Push();
                EditorUtility.SetDirty(caps);
            }
            Debug.Log(sb.ToString());
        }

        static void Measure(SnowCaps caps, OverlayRig rig, string layerName, int[] rest, int[] eligible, float[] thickness, int W, int H)
        {
            caps.Push();
            var data = OverlayFrameRenderer.CaptureLayer(rig, layerName, caps.FullFrame);
            var area = new double[thickness.Length];
            for (int r = 0; r < H; r++)
            {
                int y = H - 1 - r;
                for (int x = 0; x < W; x++)
                {
                    float a = data[(r * W + x) * 4 + 3];
                    if (a <= 0f) continue;
                    int k = rest[y * W + x];
                    if (k >= 0 && k < area.Length) area[k] += Mathf.Clamp01(a);
                }
            }
            for (int k = 0; k < thickness.Length; k++)
                thickness[k] = eligible[k] > 0 ? (float)(area[k] / eligible[k]) : 0f;
        }

        static string Describe(LetterMaps maps, float[] t, List<int> valid, float mean)
        {
            float min = valid.Min(k => t[k]), max = valid.Max(k => t[k]);
            return $"avg thickness {mean:F1}px, range {min:F1}-{max:F1} (spread {100f * (max - min) / mean:F0}%)  " +
                   string.Join(" ", valid.Select(k => $"{maps.letters[k].label}:{t[k]:F1}"));
        }

        /// <summary>Reads a baked map from its PNG file (top-left origin), independent of import settings.</summary>
        static Color32[] ReadPng(Texture2D tex, int W, int H)
        {
            var path = OverlayProfile.ResolveProjectPath(AssetDatabase.GetAssetPath(tex));
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                t.LoadImage(File.ReadAllBytes(path), false);
                if (t.width != W || t.height != H) throw new Exception($"{path} is {t.width}x{t.height}, expected {W}x{H}.");
                var px = t.GetPixels32();
                var top = new Color32[px.Length];
                for (int r = 0; r < H; r++) Array.Copy(px, r * W, top, (H - 1 - r) * W, W);
                return top;
            }
            finally { UnityEngine.Object.DestroyImmediate(t); }
        }
    }
}
