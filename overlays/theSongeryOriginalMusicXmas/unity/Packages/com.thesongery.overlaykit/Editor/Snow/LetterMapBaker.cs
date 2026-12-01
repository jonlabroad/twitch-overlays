using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>
    /// Scans the base sequence once and bakes <see cref="LetterMaps"/>: where the letters are, when each pixel
    /// is written and unwritten, which letter it belongs to, and where snow can sit on top of the strokes.
    /// Also measures when the crow lands on / leaves the letters, and writes it all into the profile's timing.
    ///
    /// Internally everything is top-left origin, y down (like the base PNGs); textures are flipped on write.
    /// </summary>
    public static class LetterMapBaker
    {
        const string Log = "[OverlayKit]";

        public static LetterMaps Bake(LetterBakeSettings s, OverlayProfile profile, string mapsAssetPath, bool showProgress)
        {
            var src = profile.BaseFrames;
            if (src.Count == 0) throw new Exception(src.Error ?? "No base frames.");
            int W = profile.width, H = profile.height, N = W * H;
            int last = s.lastFrame >= 0 ? s.lastFrame : profile.timing.GetFrameOr(OverlayTiming.LastShown, profile.LastFrame);
            last = Mathf.Min(last, src.FrameCount - 1);
            int hold = profile.timing.GetFrameOr(OverlayTiming.Hold, last / 2);

            var excluded = new bool[N];
            foreach (var r in s.excludeRects)
                for (int y = Mathf.Max(0, r.yMin); y < Mathf.Min(H, r.yMax); y++)
                for (int x = Mathf.Max(0, r.xMin); x < Mathf.Min(W, r.xMax); x++)
                    excluded[y * W + x] = true;

            var mx = new byte[N];
            var wt = new int[N];
            var lastOn = new int[N];
            var lastOcc = new int[N];
            var wtBad = new bool[N];
            var everOcc = new bool[N];
            for (int i = 0; i < N; i++) { wt[i] = -1; lastOn[i] = -1; lastOcc[i] = -1; }

            var ink = new byte[N];
            var crow = new bool[N];
            var occ = new bool[N];
            var contact = new List<int>[last + 1];
            var refInk = new byte[N];
            int refFrame = -1, refOn = 0;
            int tol = s.colorTolerance, occR = s.occluderDilatePx, conR = s.contactRadiusPx;
            var inkC = s.inkColor;

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            try
            {
                for (int f = 0; f <= last; f++)
                {
                    if (showProgress && f % 8 == 0 &&
                        EditorUtility.DisplayCancelableProgressBar("Bake Letter Maps", $"Scanning frame {f}/{last}", f / (float)last))
                        throw new OperationCanceledException("Bake cancelled.");
                    if (!src.TryGetPath(f, out var path)) throw new Exception($"Base frame {f} missing.");
                    tex.LoadImage(File.ReadAllBytes(path), false);
                    if (tex.width != W || tex.height != H)
                        throw new Exception($"Base frame {f} is {tex.width}x{tex.height}, profile is {W}x{H}.");
                    var px = tex.GetPixels32();

                    int bx0 = W, bx1 = -1, by0 = H, by1 = -1;
                    for (int r = 0; r < H; r++)
                    {
                        int y = H - 1 - r, row = r * W, o = y * W;
                        for (int x = 0; x < W; x++)
                        {
                            int i = o + x;
                            ink[i] = 0; crow[i] = false;
                            var c = px[row + x];
                            if (c.a == 0) continue;
                            bool isInk = Math.Abs(c.r - inkC.r) <= tol && Math.Abs(c.g - inkC.g) <= tol && Math.Abs(c.b - inkC.b) <= tol;
                            if (isInk) { if (!excluded[i]) ink[i] = c.a; }
                            else if (c.a >= s.occluderAlpha)
                            {
                                crow[i] = true;
                                if (x < bx0) bx0 = x; if (x > bx1) bx1 = x;
                                if (y < by0) by0 = y; if (y > by1) by1 = y;
                            }
                        }
                    }

                    // Occluder mask (dilated) and contact with already-written ink.
                    Array.Clear(occ, 0, N);
                    List<int> touching = null;
                    if (bx1 >= 0)
                    {
                        for (int y = by0; y <= by1; y++)
                        for (int x = bx0; x <= bx1; x++)
                        {
                            if (!crow[y * W + x]) continue;
                            bool touches = false;
                            int r = Mathf.Max(occR, conR);
                            for (int dy = -r; dy <= r; dy++)
                            {
                                int yy = y + dy; if (yy < 0 || yy >= H) continue;
                                for (int dx = -r; dx <= r; dx++)
                                {
                                    int xx = x + dx; if (xx < 0 || xx >= W) continue;
                                    int j = yy * W + xx;
                                    if (Math.Abs(dx) <= occR && Math.Abs(dy) <= occR) occ[j] = true;
                                    if (!touches && Math.Abs(dx) <= conR && Math.Abs(dy) <= conR && mx[j] > 0) touches = true;
                                }
                            }
                            if (touches) (touching ??= new List<int>()).Add(y * W + x);
                        }
                    }
                    contact[f] = touching;

                    int onCount = 0;
                    for (int i = 0; i < N; i++)
                    {
                        if (excluded[i]) continue;
                        byte a = ink[i];
                        if (a > mx[i]) mx[i] = a;
                        bool o = occ[i];
                        if (a >= s.onAlpha)
                        {
                            onCount++;
                            if (wt[i] < 0) { wt[i] = f; wtBad[i] = everOcc[i] || o; }
                            lastOn[i] = f;
                        }
                        if (o) { everOcc[i] = true; lastOcc[i] = f; }
                    }

                    bool isRef = s.referenceFrame >= 0
                        ? f == s.referenceFrame
                        : f <= hold && (touching == null || touching.Count < s.contactMinPixels) && onCount > refOn;
                    if (isRef) { Array.Copy(ink, refInk, N); refFrame = f; refOn = onCount; }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
                if (showProgress) EditorUtility.ClearProgressBar();
            }

            // ---------------------------------------------------------------- timing, with occluded pixels filled in
            if (refFrame < 0) throw new Exception("No reference frame: set LetterBakeSettings.referenceFrame to a frame showing the whole name.");
            var inkPx = new bool[N];
            var validW = new bool[N];
            var validU = new bool[N];
            for (int i = 0; i < N; i++)
            {
                // The letter shape is the reference frame; timings are trusted only for pixels solidly inked in it.
                inkPx[i] = refInk[i] > 0;
                bool solidAtRef = refInk[i] >= s.onAlpha;
                validW[i] = solidAtRef && wt[i] >= 0 && wt[i] <= refFrame && !wtBad[i];
                // Unwrite is untrustworthy if the pixel was gone before the hold (hidden, not unwritten),
                // or the crow was still over it after it was last seen.
                validU[i] = solidAtRef && lastOn[i] >= hold && lastOcc[i] < lastOn[i];
                mx[i] = refInk[i];
            }
            var wtF = Fill(wt, validW, inkPx, W, H, out int filledW);
            var utF = Fill(lastOn, validU, inkPx, W, H, out int filledU);

            // ---------------------------------------------------------------- letters
            var cuts = new List<LetterCut>(s.letters);
            cuts.Sort((a, b) => a.writeStartFrame.CompareTo(b.writeStartFrame));
            if (cuts.Count == 0) cuts.Add(new LetterCut("name", 0));
            var letterIdx = new int[N];
            for (int i = 0; i < N; i++)
            {
                letterIdx[i] = -1;
                if (!inkPx[i] || wtF[i] < 0) continue;
                int k = 0;
                while (k + 1 < cuts.Count && cuts[k + 1].writeStartFrame <= wtF[i]) k++;
                letterIdx[i] = k;
            }

            // ---------------------------------------------------------------- surfaces
            float solidA = s.solidCoverage;
            var cov = new float[N];
            var solid = new bool[N];
            for (int i = 0; i < N; i++) { cov[i] = mx[i] / 255f; solid[i] = cov[i] >= solidA; }
            var blur = Blur5(cov, W, H);

            var isSurface = new bool[N];
            var up = new float[N];
            var nx = new float[N];
            var space = new float[N];
            var dyBelow = new float[N];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                if (!solid[i] || (y > 0 && solid[i - W])) continue;
                isSurface[i] = true;
                float gx = blur[y * W + Mathf.Min(W - 1, x + 1)] - blur[y * W + Mathf.Max(0, x - 1)];
                float gy = blur[Mathf.Min(H - 1, y + 1) * W + x] - blur[Mathf.Max(0, y - 1) * W + x];
                float len = Mathf.Sqrt(gx * gx + gy * gy);
                if (len < 1e-5f) { up[i] = 1f; nx[i] = 0f; }
                else { up[i] = gy / len; nx[i] = -gx / len; } // gradient points into ink; outward normal is its negative
            }

            for (int x = 0; x < W; x++)
            {
                int nextSolid = -1;
                for (int y = H - 1; y >= 0; y--)
                {
                    int i = y * W + x;
                    if (solid[i]) { nextSolid = y; continue; }
                    if (nextSolid >= 0 && nextSolid - y <= s.maxCapHeightPx) dyBelow[i] = nextSolid - y;
                }
                int prevSolid = -1;
                for (int y = 0; y < H; y++)
                {
                    int i = y * W + x;
                    if (!solid[i]) continue;
                    if (isSurface[i]) space[i] = Mathf.Min(s.maxSpaceAbovePx, prevSolid >= 0 ? y - prevSolid - 1 : y);
                    prevSolid = y;
                }
            }

            // Runs: chains of upward-facing surface pixels, neighbour = closest run pixel in the next column within 2 px.
            var inRun = new bool[N];
            for (int i = 0; i < N; i++) inRun[i] = isSurface[i] && up[i] >= s.minUpwardness;
            var distL = new float[N];
            var distR = new float[N];
            for (int x = W - 2; x >= 0; x--)
                for (int y = 0; y < H; y++)
                {
                    int i = y * W + x;
                    if (!inRun[i]) continue;
                    int j = RunNeighbour(inRun, W, H, x + 1, y);
                    if (j >= 0) distR[i] = Mathf.Min(255f, distR[j] + 1f);
                }
            for (int x = 1; x < W; x++)
                for (int y = 0; y < H; y++)
                {
                    int i = y * W + x;
                    if (!inRun[i]) continue;
                    int j = RunNeighbour(inRun, W, H, x - 1, y);
                    if (j >= 0) distL[i] = Mathf.Min(255f, distL[j] + 1f);
                }

            // ---------------------------------------------------------------- per-letter stats
            var baked = new List<BakedLetter>();
            for (int k = 0; k < cuts.Count; k++)
                baked.Add(new BakedLetter
                {
                    label = cuts[k].label,
                    write = new FrameRange(int.MaxValue, int.MinValue),
                    unwrite = new FrameRange(int.MaxValue, int.MinValue),
                    pixelBounds = new RectInt(int.MaxValue, int.MaxValue, 0, 0),
                });
            var bmin = new Vector2Int[cuts.Count];
            var bmax = new Vector2Int[cuts.Count];
            for (int k = 0; k < cuts.Count; k++) { bmin[k] = new Vector2Int(W, H); bmax[k] = new Vector2Int(-1, -1); }
            int writeEnd = -1, unwriteStart = int.MaxValue, unwriteEnd = -1;
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x, k = letterIdx[i];
                if (k < 0) continue;
                var b = baked[k];
                b.inkPixels++;
                if (inRun[i]) b.surfacePixels++;
                b.write.start = Mathf.Min(b.write.start, wtF[i]); b.write.end = Mathf.Max(b.write.end, wtF[i]);
                if (utF[i] >= 0) { b.unwrite.start = Mathf.Min(b.unwrite.start, utF[i]); b.unwrite.end = Mathf.Max(b.unwrite.end, utF[i]); }
                bmin[k] = Vector2Int.Min(bmin[k], new Vector2Int(x, y));
                bmax[k] = Vector2Int.Max(bmax[k], new Vector2Int(x, y));
                writeEnd = Mathf.Max(writeEnd, wtF[i]);
                if (utF[i] >= 0) { unwriteStart = Mathf.Min(unwriteStart, utF[i]); unwriteEnd = Mathf.Max(unwriteEnd, utF[i]); }
            }
            for (int k = 0; k < baked.Count; k++)
            {
                var b = baked[k];
                if (b.inkPixels == 0) { b.write = default; b.unwrite = default; b.pixelBounds = default; continue; }
                if (b.unwrite.end < b.unwrite.start) b.unwrite = default;
                b.pixelBounds = new RectInt(bmin[k].x, bmin[k].y, bmax[k].x - bmin[k].x + 1, bmax[k].y - bmin[k].y + 1);
            }
            if (unwriteStart == int.MaxValue) unwriteStart = -1;

            // ---------------------------------------------------------------- crow contact
            var crowInfo = AnalyseContact(contact, s, W, hold, last);

            // ---------------------------------------------------------------- write assets
            string folder = Path.GetDirectoryName(mapsAssetPath).Replace('\\', '/');
            OverlaySceneBuilder.EnsureFolder(folder);
            string baseName = Path.GetFileNameWithoutExtension(mapsAssetPath);

            // 8-bit PNGs, byte-exact (see LetterMaps for the encoding). EXR/half would be simpler to decode, but
            // Unity's importer clamps HDR to 0..1 in this Gamma-space project.
            var cTimes = new Color32[N];
            var cLetter = new Color32[N];
            var cSurf = new Color32[N];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x, u = (H - 1 - y) * W + x;
                int w = inkPx[i] ? wtF[i] + 1 : 0, un = inkPx[i] ? utF[i] + 1 : 0;
                cTimes[u] = new Color32((byte)(w >> 8), (byte)(w & 255), (byte)(un >> 8), (byte)(un & 255));
                cLetter[u] = new Color32(mx[i], (byte)(inkPx[i] ? letterIdx[i] + 1 : 0), (byte)dyBelow[i],
                    isSurface[i] ? LetterMaps.EncodeSigned(nx[i]) : (byte)0);
                cSurf[u] = isSurface[i]
                    ? new Color32(LetterMaps.EncodeSigned(up[i]), (byte)space[i], (byte)distL[i], (byte)distR[i])
                    : new Color32(0, 0, 0, 0);
            }
            var tTimes = WritePng($"{folder}/{baseName}_Times.png", cTimes, W, H);
            var tLetter = WritePng($"{folder}/{baseName}_Letter.png", cLetter, W, H);
            var tSurf = WritePng($"{folder}/{baseName}_Surface.png", cSurf, W, H);
            // What the shaders will sample must match what was baked, byte for byte.
            int errTimes = ReadBackErrors(tTimes, cTimes, W, H);
            int errLetter = ReadBackErrors(tLetter, cLetter, W, H);
            int errSurf = ReadBackErrors(tSurf, cSurf, W, H);
            if (errTimes + errLetter + errSurf > 0)
                throw new Exception($"Baked textures don't read back exactly (wrong pixels: times {errTimes}, letter {errLetter}, surface {errSurf}). Check the import settings.");

            var maps = AssetDatabase.LoadAssetAtPath<LetterMaps>(mapsAssetPath);
            if (!maps)
            {
                maps = ScriptableObject.CreateInstance<LetterMaps>();
                AssetDatabase.CreateAsset(maps, mapsAssetPath);
            }
            maps.width = W; maps.height = H;
            maps.times = tTimes; maps.letter = tLetter; maps.surface = tSurf;
            maps.maxCapHeightPx = s.maxCapHeightPx;
            maps.maxSpaceAbovePx = s.maxSpaceAbovePx;
            maps.minUpwardness = s.minUpwardness;
            maps.solidCoverage = s.solidCoverage;
            maps.letters = baked;
            maps.writeEnd = writeEnd;
            maps.unwriteStart = unwriteStart;
            maps.unwriteEnd = unwriteEnd;
            maps.crowLand = crowInfo.land;
            maps.crowLeave = crowInfo.leave;
            maps.crowFeetPixel = crowInfo.feet;
            maps.sourceFolder = src.Folder;
            maps.framesScanned = last + 1;
            maps.referenceFrame = refFrame;
            maps.bakedAtUtc = DateTime.UtcNow.ToString("u");
            EditorUtility.SetDirty(maps);

            // ---------------------------------------------------------------- profile timing
            UpdateProfile(profile, baked, writeEnd, unwriteStart, crowInfo);
            AssetDatabase.SaveAssets();

            // ---------------------------------------------------------------- debug output
            string debugDir = OverlayProfile.ResolveProjectPath(s.debugFolder);
            WriteDebug(debugDir, W, H, cov, inkPx, letterIdx, cuts.Count, inRun, isSurface, up, dyBelow, wtF, utF,
                validW, validU, writeEnd, unwriteStart, unwriteEnd, crowInfo, contact, s);

            // ---------------------------------------------------------------- summary
            var sb = new StringBuilder();
            sb.AppendLine($"{Log} Letter maps baked: {mapsAssetPath} ({last + 1} frames scanned, letter shape from frame {refFrame})");
            sb.AppendLine("  textures read back byte-exact on the GPU");
            sb.AppendLine($"  write ends {writeEnd}, unwrite {unwriteStart}-{unwriteEnd}; filled from neighbours: write {filledW} px, unwrite {filledU} px");
            sb.AppendLine($"  crow lands {crowInfo.land} at {crowInfo.holdFeet}, leaves {crowInfo.leave} from {crowInfo.feet}");
            foreach (var b in baked)
                sb.AppendLine($"  {b.label,-4} write {b.write,-9} unwrite {b.unwrite,-9} bounds x{b.pixelBounds.xMin}-{b.pixelBounds.xMax} y{b.pixelBounds.yMin}-{b.pixelBounds.yMax}  ink {b.inkPixels,6}  surface {b.surfacePixels,5}");
            sb.Append($"  debug images: {debugDir}");
            Debug.Log(sb.ToString());
            return maps;
        }

        // ==================================================================== helpers

        /// <summary>Multi-source BFS: every domain pixel without a valid value takes the value of the nearest valid
        /// pixel, walking through the domain first (follows the stroke), then across empty space as a fallback.</summary>
        static int[] Fill(int[] values, bool[] valid, bool[] domain, int W, int H, out int filled)
        {
            int N = W * H;
            var outV = new int[N];
            var done = new bool[N];
            var q = new Queue<int>();
            for (int i = 0; i < N; i++)
            {
                outV[i] = -1;
                if (valid[i]) { outV[i] = values[i]; done[i] = true; q.Enqueue(i); }
            }
            filled = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    q.Clear();
                    for (int i = 0; i < N; i++) if (done[i]) q.Enqueue(i);
                }
                while (q.Count > 0)
                {
                    int i = q.Dequeue(), x = i % W, y = i / W;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue;
                        int j = yy * W + xx;
                        if (done[j]) continue;
                        if (pass == 0 && !domain[j]) continue;
                        done[j] = true;
                        outV[j] = outV[i];
                        q.Enqueue(j);
                        if (domain[j]) filled++;
                    }
                }
            }
            for (int i = 0; i < N; i++) if (!domain[i]) outV[i] = -1;
            return outV;
        }

        static float[] Blur5(float[] src, int W, int H)
        {
            float[] k = { 1, 4, 6, 4, 1 };
            var tmp = new float[W * H];
            var dst = new float[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float s = 0;
                for (int t = -2; t <= 2; t++) s += k[t + 2] * src[y * W + Mathf.Clamp(x + t, 0, W - 1)];
                tmp[y * W + x] = s / 16f;
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float s = 0;
                for (int t = -2; t <= 2; t++) s += k[t + 2] * tmp[Mathf.Clamp(y + t, 0, H - 1) * W + x];
                dst[y * W + x] = s / 16f;
            }
            return dst;
        }

        static int RunNeighbour(bool[] inRun, int W, int H, int x, int y)
        {
            if (x < 0 || x >= W) return -1;
            for (int d = 0; d <= 2; d++)
            {
                if (y - d >= 0 && inRun[(y - d) * W + x]) return (y - d) * W + x;
                if (d > 0 && y + d < H && inRun[(y + d) * W + x]) return (y + d) * W + x;
            }
            return -1;
        }

        static Texture2D WritePng(string assetPath, Color32[] pixels, int W, int H)
        {
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            try
            {
                t.SetPixels32(pixels);
                t.Apply(false);
                File.WriteAllBytes(OverlayProfile.ResolveProjectPath(assetPath), t.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(t); }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(assetPath);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Point;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.isReadable = false;
            imp.maxTextureSize = 8192;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            var ps = imp.GetDefaultPlatformTextureSettings();
            ps.format = TextureImporterFormat.RGBA32;
            ps.textureCompression = TextureImporterCompression.Uncompressed;
            ps.maxTextureSize = 8192;
            imp.SetPlatformTextureSettings(ps);
            foreach (var platform in new[] { "Standalone" })
            {
                var pp = imp.GetPlatformTextureSettings(platform);
                pp.overridden = false;
                imp.SetPlatformTextureSettings(pp);
            }
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        /// <summary>Number of pixels where the imported texture, as it sits on the GPU, differs from the source.</summary>
        static int ReadBackErrors(Texture2D tex, Color32[] expected, int W, int H)
        {
            if (!tex || tex.width != W || tex.height != H) return expected.Length;
            if (tex.format != TextureFormat.RGBA32)
            {
                Debug.LogError($"{Log} {tex.name} imported as {tex.format}, expected RGBA32.");
                return expected.Length;
            }
            // Raw GPU copy (no shader, no colour conversion), then read back.
            var rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            rt.Create();
            var prev = RenderTexture.active;
            var read = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            try
            {
                Graphics.CopyTexture(tex, rt);
                RenderTexture.active = rt;
                read.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
                read.Apply(false);
                var got = read.GetPixels32();
                int bad = 0;
                for (int i = 0; i < got.Length; i++)
                {
                    var a = got[i]; var b = expected[i];
                    if (a.r != b.r || a.g != b.g || a.b != b.b || a.a != b.a) bad++;
                }
                return bad;
            }
            finally
            {
                RenderTexture.active = prev;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(read);
            }
        }

        // ==================================================================== crow

        struct CrowInfo
        {
            public int land, leave;
            public Vector2 holdFeet, feet;
        }

        static bool Centroid(List<int> pts, int W, out Vector2 c, Vector2? near = null, float radius = 0f)
        {
            c = default;
            if (pts == null) return false;
            double sx = 0, sy = 0; int n = 0;
            foreach (int p in pts)
            {
                var v = new Vector2(p % W, p / W);
                if (near.HasValue && (v - near.Value).sqrMagnitude > radius * radius) continue;
                sx += v.x; sy += v.y; n++;
            }
            if (n == 0) return false;
            c = new Vector2((float)(sx / n), (float)(sy / n));
            return true;
        }

        static int CountNear(List<int> pts, int W, Vector2 near, float radius)
        {
            if (pts == null) return 0;
            int n = 0;
            foreach (int p in pts)
                if ((new Vector2(p % W, p / W) - near).sqrMagnitude <= radius * radius) n++;
            return n;
        }

        static CrowInfo AnalyseContact(List<int>[] contact, LetterBakeSettings s, int W, int hold, int last)
        {
            var info = new CrowInfo { land = -1, leave = -1 };
            if (hold < 0 || hold > last || contact[hold] == null || contact[hold].Count < s.contactMinPixels) return info;
            Centroid(contact[hold], W, out info.holdFeet);

            // Land: first frame where the contact point then stays put for settleFrames.
            for (int f = 0; f <= hold && info.land < 0; f++)
            {
                if (!Has(contact[f], s) || !Centroid(contact[f], W, out var c0)) continue;
                bool settled = true;
                for (int g = f; g <= Mathf.Min(hold, f + s.settleFrames); g++)
                    if (!Has(contact[g], s) || !Centroid(contact[g], W, out var c) || (c - c0).magnitude > s.settleRadiusPx)
                    { settled = false; break; }
                if (settled) info.land = f;
            }

            // Leave: first frame after the hold with no contact near the hold-frame feet for leaveFrames in a row.
            for (int f = hold + 1; f <= last && info.leave < 0; f++)
            {
                bool clear = true;
                for (int g = f; g < f + s.leaveFrames && g <= last; g++)
                    if (CountNear(contact[g], W, info.holdFeet, s.leaveRadiusPx) >= s.contactMinPixels) { clear = false; break; }
                if (clear) info.leave = f;
            }
            info.feet = info.holdFeet;
            if (info.leave > 0)
                for (int g = info.leave - 1; g > hold; g--)
                    if (CountNear(contact[g], W, info.holdFeet, s.leaveRadiusPx) >= s.contactMinPixels &&
                        Centroid(contact[g], W, out info.feet, info.holdFeet, s.leaveRadiusPx))
                        break;
            return info;
        }

        static bool Has(List<int> pts, LetterBakeSettings s) => pts != null && pts.Count >= s.contactMinPixels;

        // ==================================================================== profile

        static void UpdateProfile(OverlayProfile profile, List<BakedLetter> baked, int writeEnd, int unwriteStart, CrowInfo crow)
        {
            var t = profile.timing;
            t.EnsureBuiltInMarkers();
            const string note = "Measured by Bake Letter Maps.";
            if (writeEnd >= 0) t.SetFrame(OverlayTiming.NameWriteEnd, writeEnd).note = note + " Last letter pixel written.";
            if (unwriteStart >= 0) t.SetFrame(OverlayTiming.NameUnwriteStart, unwriteStart).note = note + " First letter pixel gone.";
            if (crow.land >= 0)
            {
                var m = t.SetFrame(OverlayTiming.CrowLand, crow.land);
                m.hasPosition = true; m.pixel = crow.holdFeet;
                m.note = note + " Feet settle on the letters (position = feet on the hold frame).";
            }
            if (crow.leave >= 0)
            {
                var m = t.SetFrame(OverlayTiming.CrowTakeoff, crow.leave);
                m.hasPosition = true; m.pixel = crow.feet;
                m.note = note + " First frame the feet are off the letters (position = feet just before).";
            }

            // Keep existing letter entries (and anything added to them later) where the label matches.
            var old = t.letters ?? new List<LetterTiming>();
            var list = new List<LetterTiming>();
            for (int k = 0; k < baked.Count; k++)
            {
                var b = baked[k];
                var l = k < old.Count && old[k] != null && old[k].label == b.label ? old[k] : new LetterTiming { label = b.label };
                l.write = b.write;
                l.unwrite = b.unwrite;
                l.hasBounds = b.inkPixels > 0;
                l.pixelBounds = b.pixelBounds;
                list.Add(l);
            }
            t.letters = list;
            EditorUtility.SetDirty(profile);
        }

        // ==================================================================== debug images

        static void WriteDebug(string dir, int W, int H, float[] cov, bool[] inkPx, int[] letterIdx, int letterCount,
            bool[] inRun, bool[] isSurface, float[] up, float[] dyBelow, int[] wtF, int[] utF, bool[] validW, bool[] validU,
            int writeEnd, int unwriteStart, int unwriteEnd, CrowInfo crow, List<int>[] contact, LetterBakeSettings s)
        {
            Directory.CreateDirectory(dir);
            int N = W * H;
            var letters = new Color32[N];
            var write = new Color32[N];
            var unwrite = new Color32[N];
            var filled = new Color32[N];
            var envelope = new Color32[N];
            const float previewCapPx = 14f;

            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                var bg = new Color32(0, 0, 0, 255);
                letters[i] = write[i] = unwrite[i] = filled[i] = envelope[i] = bg;
                if (inkPx[i])
                {
                    float a = cov[i];
                    var lc = Color.HSVToRGB((letterIdx[i] * 0.618034f) % 1f, 0.75f, 1f) * a;
                    letters[i] = (Color)lc;
                    write[i] = Heat(Mathf.InverseLerp(0, Mathf.Max(1, writeEnd), wtF[i]), a);
                    unwrite[i] = Heat(Mathf.InverseLerp(unwriteStart, Mathf.Max(unwriteStart + 1, unwriteEnd), utF[i]), a);
                    filled[i] = new Color32((byte)(validW[i] ? 0 : 255), (byte)(validW[i] && validU[i] ? 90 * a : 0), (byte)(validU[i] ? 0 : 255), 255);
                    envelope[i] = new Color32((byte)(70 * a), (byte)(70 * a), (byte)(80 * a), 255);
                }
                if (isSurface[i])
                    letters[i] = inRun[i] ? (Color32)Color.Lerp(Color.grey, Color.white, up[i]) : new Color32(90, 40, 40, 255);
                else if (!inkPx[i] || cov[i] < s.solidCoverage)
                {
                    // Where a flat-topped cap of previewCapPx would sit (no taper/noise), to eyeball coverage.
                    float d = dyBelow[i];
                    if (d > 0 && d <= previewCapPx)
                    {
                        int si = (y + (int)d) * W + x;
                        if (si < N && inRun[si])
                        {
                            float h = previewCapPx * Mathf.Clamp01((up[si] - s.minUpwardness) / (1f - s.minUpwardness) * 1.5f);
                            if (d <= h) envelope[i] = new Color32(235, 245, 255, 255);
                        }
                    }
                }
            }

            void Mark(Color32[] img, Vector2 p, Color32 c)
            {
                int cx = Mathf.RoundToInt(p.x), cy = Mathf.RoundToInt(p.y);
                for (int d = -6; d <= 6; d++)
                {
                    if (cx + d >= 0 && cx + d < W && cy >= 0 && cy < H) img[cy * W + cx + d] = c;
                    if (cy + d >= 0 && cy + d < H && cx >= 0 && cx < W) img[(cy + d) * W + cx] = c;
                }
            }
            if (crow.land >= 0) { Mark(letters, crow.holdFeet, new Color32(255, 0, 0, 255)); Mark(envelope, crow.holdFeet, new Color32(255, 0, 0, 255)); }
            if (crow.leave >= 0) { Mark(letters, crow.feet, new Color32(255, 160, 0, 255)); }

            SavePng(Path.Combine(dir, "letters.png"), letters, W, H);
            SavePng(Path.Combine(dir, "writeTime.png"), write, W, H);
            SavePng(Path.Combine(dir, "unwriteTime.png"), unwrite, W, H);
            SavePng(Path.Combine(dir, "filled.png"), filled, W, H);
            SavePng(Path.Combine(dir, "capEnvelope.png"), envelope, W, H);

            var csv = new StringBuilder("frame,contactPixels,cx,cy\n");
            for (int f = 0; f < contact.Length; f++)
            {
                int n = contact[f]?.Count ?? 0;
                if (n > 0 && Centroid(contact[f], W, out var c)) csv.AppendLine($"{f},{n},{c.x:F1},{c.y:F1}");
                else csv.AppendLine($"{f},0,,");
            }
            File.WriteAllText(Path.Combine(dir, "crowContact.csv"), csv.ToString());
        }

        static Color32 Heat(float v, float a)
        {
            var c = Color.HSVToRGB(Mathf.Lerp(0.66f, 0f, Mathf.Clamp01(v)), 0.9f, 1f) * a;
            return (Color32)c;
        }

        static void SavePng(string path, Color32[] topDown, int W, int H)
        {
            var flipped = new Color32[topDown.Length];
            for (int y = 0; y < H; y++) Array.Copy(topDown, y * W, flipped, (H - 1 - y) * W, W);
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false, false);
            try
            {
                t.SetPixels32(flipped);
                t.Apply(false);
                File.WriteAllBytes(path, t.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(t); }
        }
    }
}
