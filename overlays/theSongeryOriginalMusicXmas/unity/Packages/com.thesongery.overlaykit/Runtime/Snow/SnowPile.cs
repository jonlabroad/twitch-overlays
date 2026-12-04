using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>A mound added to the pile's final shape (it grows and melts with the pile), e.g. under props.</summary>
    public struct PileMound
    {
        public float xPx;       // centre, screen x px
        public float radiusPx;  // gaussian radius along x
        public float heightPx;  // extra height at the crest
    }

    /// <summary>A small ring of snow pushed up around a point (e.g. where a prop sticks out of the snow), faded in and
    /// out over frame windows. Not part of the final shape: it's added on top each frame.</summary>
    public struct PileCollar
    {
        public float xPx, zPx;      // centre: screen x px, depth into the pile px
        public float radiusPx;      // ring radius
        public float heightPx;
        public float inStart, inEnd, outStart, outEnd; // frames
    }

    /// <summary>
    /// Something under the pile's Ground root that shapes the snow (presents, candy canes, a tree...). Found by the
    /// pile itself every frame, so there's no update-order dependency. Everything returned must be a pure
    /// function of the shaper's settings (frame windows included), never of the current frame.
    /// </summary>
    public interface ISnowPileShaper
    {
        void GetMounds(List<PileMound> into);
        void GetCollars(List<PileCollar> into);
    }

    /// <summary>
    /// The pile's vertex grid for one frame, handed to <see cref="ISnowPileDeformer"/>s to edit in place.
    /// Heights are px along the ground's up axis; vertex (ix, iz) is at heights[iz * Nx + ix].
    /// </summary>
    public class SnowPileField
    {
        public int Nx, Nz;
        public float X0Px, X1Px;   // screen x of the first/last column, px
        public float DepthPx;      // depth of the last row, px (row iz is at DepthPx * iz / (Nz - 1))
        public float[] heights;
        public float XAt(int ix) => Mathf.Lerp(X0Px, X1Px, ix / (float)(Nx - 1));
        public float ZAt(int iz) => DepthPx * iz / (Nz - 1);
    }

    /// <summary>
    /// Something under the pile's Ground root that pushes the snow around per frame (a present's dent, the lip round
    /// it, a ripple). Called after growth, melt and collars, before the shading hints, so dents get the contact
    /// shadow. Must be a pure function of the frame. Not seen by <see cref="SnowPile.SampleHeightPx"/>.
    /// </summary>
    public interface ISnowPileDeformer
    {
        void Deform(int frame, SnowPileField field);
    }

    /// <summary>
    /// Snow pile along the bottom of the canvas: a 3D heightfield mesh under a tilted ground root, so the top of the
    /// snow shows and things put into it later (presents, a tree) are hidden by the drift in front of them.
    /// A pure function of the frame: heights come from a fixed final shape, grown unevenly over the intro and melted
    /// (thin parts first, wet and glossy) in the outro. Pixels are top-left origin like the base frames.
    ///
    /// Mesh space: x = world x, y = snow height, z = depth into the scene (0 = front edge). The ground root (this
    /// object's parent) is tilted toward the camera by <see cref="tiltDegrees"/>.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SnowPile : MonoBehaviour, IOverlayFrameDriven
    {
        public OverlayProfile profile;
        public SnowLook look;

        [Header("Ground")]
        [Tooltip("Tilt of the ground (this object's parent) toward the camera, degrees. Shows the top of the snow.")]
        [Range(0f, 45f)] public float tiltDegrees = 15f;
        [Tooltip("Screen y of the pile's front edge, px (top-left origin). Below 456 = starts below the frame.")]
        public float groundYPx = 470f;
        [Tooltip("Depth of the pile into the scene, px.")]
        public float depthPx = 120f;

        [Header("Extent")]
        public float xStartPx = 110f;
        public float xEndPx = 1170f;
        [Tooltip("The pile thins out over this many px at both ends.")]
        public float endTaperPx = 160f;
        [Tooltip("Shaper mounds (e.g. the one under the candy canes) may reach this far past the pile's ends, px. " +
                 "Keeps a prop's mound from carrying snow out past the edge.")]
        public float moundOverhangPx = 20f;
        [Tooltip("Shaper mounds fade out over this many px before that limit.")]
        public float moundEdgeFadePx = 60f;

        [Header("Shape")]
        [Tooltip("Snow height at the tallest drifts, px.")]
        public float heightPx = 95f;
        [Tooltip("Where across the depth the drift is highest (0 = front, 1 = back).")]
        [Range(0.1f, 0.9f)] public float crestDepth = 0.35f;
        [Tooltip("Size of the big drifts, px.")]
        public float driftScalePx = 260f;
        [Range(0f, 1f)] public float driftAmount = 0.35f;
        [Tooltip("Number of distinct mounds along the pile.")]
        [Range(0, 16)] public int mounds = 7;
        [Range(0f, 1.5f)] public float moundAmount = 0.6f;
        [Tooltip("Peaks are rounded off over this many px below the height limits instead of being cut flat.")]
        public float limitSoftnessPx = 22f;
        [Tooltip("Size of the small lumps, px.")]
        public float detailScalePx = 55f;
        [Range(0f, 0.5f)] public float detailAmount = 0.2f;
        public uint seed = 5;

        [Header("Shading (on top of the shared SnowLook)")]
        [Tooltip("Grazing light that brings out the shape of the drifts.")]
        [Range(0f, 1f)] public float relief = 0.45f;
        [Tooltip("Brightness of the pile. Below 1 keeps the tops from blowing out to flat white.")]
        [Range(0.5f, 1.2f)] public float exposure = 0.88f;

        [Header("Keep the subtitle readable")]
        [Tooltip("Highest screen y the pile may reach anywhere, px (top-left origin).")]
        public float maxTopPx = 352f;
        [Tooltip("Highest screen y under the subtitle, px. The subtitle draws over the pile (it's behind the base), " +
                 "so some overlap is fine; 384 = just nestles its bottom edge.")]
        public float subtitleTopPx = 384f;
        public float subtitleXStartPx = 260f;
        [Tooltip("Right edge of the subtitle's last letter (the G), screen x px.")]
        public float subtitleXEndPx = 718f;
        [Tooltip("Blend between the two limits at the subtitle's left end, px.")]
        public float subtitleBlendPx = 80f;
        [Tooltip("Bottom of the subtitle's letters, screen y px.")]
        public float subtitleBottomPx = 387f;
        [Tooltip("Clear gap kept below and beside the subtitle's last letter, px (no nestling there).")]
        public float subtitleEndGapPx = 10f;
        [Tooltip("How far in from the subtitle's right end the gap applies, px. Further left the pile nestles " +
                 "(subtitleTopPx); it blends between the two over half this distance.")]
        public float subtitleEndGapWidthPx = 90f;
        [Tooltip("Past the gap beside the subtitle's end, the limit climbs back to maxTopPx over this many px.")]
        public float subtitleRampRightPx = 140f;
        [Tooltip("Drifts are scaled by this under the subtitle (keeps their shape instead of being flattened by the limit).")]
        [Range(0.2f, 1f)] public float subtitleHeightScale = 0.65f;

        [Header("Timing")]
        public int growStartFrame = 20;
        [Tooltip("Marker by which the pile is fully grown.")]
        public string fullMarker = "pileFull";
        public int fullFrame = 690;
        [Tooltip("Marker where melting starts (the frame after the hold).")]
        public string meltStartMarker = OverlayTiming.OutroStart;
        public int meltStartFrame = 727;
        [Tooltip("Height is mostly gone by here.")]
        public int meltEndFrame = 905;
        [Tooltip(">1 = the melt starts slowly and speeds up.")]
        [Range(1f, 4f)] public float meltEaseIn = 1.8f;
        [Tooltip("Marker by which the pile is completely gone (fades out after meltEnd).")]
        public string goneMarker = "pileGone";
        public int goneFrame = 935;

        [Header("Mesh")]
        [Range(32, 512)] public int columns = 320;
        [Range(4, 64)] public int rows = 28;
        [Tooltip("Snow thinner than this fades out, px.")]
        public float fadeBelowPx = 6f;

        Mesh m_Mesh;
        Vector3[] m_Verts;
        Color[] m_Colors;
        float[] m_Final;      // final height per vertex (world units, before growth/melt), subtitle limit applied
        float[] m_GrowStart;  // per-vertex growth window
        float[] m_GrowEnd;
        float[] m_MeltBias;
        int m_BuiltHash;
        int m_Frame;
        float m_X0, m_X1;     // mesh extent, px (xStart..xEnd, widened to fit any shaper mounds)
        int m_Cols;
        readonly List<PileMound> m_Mounds = new List<PileMound>();
        readonly List<PileCollar> m_Collars = new List<PileCollar>();
        readonly List<ISnowPileShaper> m_Shapers = new List<ISnowPileShaper>();
        readonly List<ISnowPileDeformer> m_Deformers = new List<ISnowPileDeformer>();
        readonly SnowPileField m_Field = new SnowPileField();
        Texture2D m_HeightTex;
        float[] m_HeightPx;
        MaterialPropertyBlock m_Mpb;

        static readonly int k_Frame = Shader.PropertyToID("_PileFrame");
        static readonly int k_Seed = Shader.PropertyToID("_PileSeed");
        static readonly int k_Wet = Shader.PropertyToID("_PileWet");
        static readonly int k_Opacity = Shader.PropertyToID("_PileOpacity");
        static readonly int k_Ppu = Shader.PropertyToID("_PilePPU");
        static readonly int k_Relief = Shader.PropertyToID("_PileRelief");
        static readonly int k_Exposure = Shader.PropertyToID("_PileExposure");
        static readonly int k_SparkleIntensity = Shader.PropertyToID("_SnowSparkleIntensity");

        float Ppu => profile ? profile.pixelsPerUnit : 100f;
        int CanvasH => profile ? profile.height : 456;
        int Marker(string name, int fallback) => profile && !string.IsNullOrEmpty(name) ? profile.timing.GetFrameOr(name, fallback) : fallback;
        public int FullFrame => Marker(fullMarker, fullFrame);
        public int MeltStart => Marker(meltStartMarker, meltStartFrame);
        public int GoneFrame => Marker(goneMarker, goneFrame);

        void OnEnable()
        {
            SnowLook.Changed += OnLookChanged;
            m_BuiltHash = 0;
            Apply(m_Frame);
        }

        void OnDisable()
        {
            SnowLook.Changed -= OnLookChanged;
            var r = GetComponent<MeshRenderer>();
            if (r) r.SetPropertyBlock(null);
        }

        void OnDestroy()
        {
            if (m_Mesh) { if (Application.isPlaying) Destroy(m_Mesh); else DestroyImmediate(m_Mesh); }
            if (m_HeightTex) { if (Application.isPlaying) Destroy(m_HeightTex); else DestroyImmediate(m_HeightTex); }
        }

        void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () => { if (this && isActiveAndEnabled) { m_BuiltHash = 0; Apply(m_Frame); } };
#endif
        }

        void OnLookChanged(SnowLook l) { if (l == look && isActiveAndEnabled) Apply(m_Frame); }

        public void ApplyFrame(in OverlayFrameContext ctx)
        {
            if (!profile) profile = ctx.profile;
            Apply(ctx.frame);
        }

        // ---------------------------------------------------------------- shape

        static float Hash(float n) { n = Mathf.Repeat(n * 0.1031f, 1f); n *= n + 33.33f; n *= n + n; return Mathf.Repeat(n, 1f); }

        static float Noise1(float x)
        {
            float i = Mathf.Floor(x), f = x - i;
            float u = f * f * (3f - 2f * f);
            return Mathf.Lerp(Hash(i), Hash(i + 1f), u);
        }

        static float Noise2(float x, float y)
        {
            float ix = Mathf.Floor(x), iy = Mathf.Floor(y), fx = x - ix, fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix + iy * 57f), b = Hash(ix + 1f + iy * 57f), c = Hash(ix + (iy + 1f) * 57f), d = Hash(ix + 1f + (iy + 1f) * 57f);
            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        /// <summary>Final snow height (px) at x (px) and depth fraction zf, before the subtitle limit.</summary>
        float ShapePx(float x, float zf)
        {
            float s = seed * 17.13f;
            float t0 = Mathf.Clamp01((x - xStartPx) / Mathf.Max(1f, endTaperPx));
            float t1 = Mathf.Clamp01((xEndPx - x) / Mathf.Max(1f, endTaperPx));
            float taper = Mathf.Pow(Mathf.SmoothStep(0f, 1f, Mathf.Min(t0, t1)), 1.6f);
            float drift = 1f - driftAmount + driftAmount * (0.65f * Noise1(x / driftScalePx + s) + 0.35f * Noise1(x / (driftScalePx * 0.45f) + s * 1.7f));
            // Distinct mounds (seeded positions/widths/heights) so the top rolls instead of running level.
            float span = xEndPx - xStartPx;
            for (int k = 0; k < mounds; k++)
            {
                float cx = xStartPx + span * (k + 0.2f + 0.6f * Hash(k * 3.1f + s)) / mounds;
                float wx = Mathf.Lerp(70f, 190f, Hash(k * 5.7f + s * 1.3f));
                float amp = moundAmount * Mathf.Lerp(0.35f, 1f, Hash(k * 9.3f + s * 2.1f));
                float d = (x - cx) / wx;
                drift += amp * Mathf.Exp(-d * d);
            }
            drift /= 1f + moundAmount * 0.6f;
            // Across the depth: rises from the front edge to the crest, falls away to the back.
            float profileZ = zf <= crestDepth
                ? Mathf.Sin(0.5f * Mathf.PI * zf / crestDepth)
                : Mathf.Cos(0.5f * Mathf.PI * (zf - crestDepth) / (1f - crestDepth));
            profileZ = Mathf.Pow(Mathf.Max(0f, profileZ), 0.8f);
            float detail = 1f + detailAmount * 2f * (Noise2(x / detailScalePx + s, zf * 3f + s) - 0.5f);
            float extra = 0f;
            foreach (var m in m_Mounds)
            {
                float d = (x - m.xPx) / Mathf.Max(1f, m.radiusPx);
                extra += m.heightPx * Mathf.Exp(-d * d);
            }
            extra *= MoundEdgeFade(x);
            return (heightPx * taper * drift * Mathf.Lerp(1f, subtitleHeightScale, SubtitleWeight(x)) + extra) * profileZ * detail;
        }

        void GatherShapers()
        {
            m_Shapers.Clear();
            m_Mounds.Clear();
            m_Deformers.Clear();
            var root = transform.parent ? transform.parent : transform;
            foreach (var b in root.GetComponentsInChildren<MonoBehaviour>())
            {
                if (!b.isActiveAndEnabled) continue;
                if (b is ISnowPileShaper sh) { m_Shapers.Add(sh); sh.GetMounds(m_Mounds); }
                if (b is ISnowPileDeformer de) m_Deformers.Add(de);
            }
        }

        /// <summary>1 inside the pile's span (mound overhang included), fading to 0 at its limits.</summary>
        float MoundEdgeFade(float x)
        {
            float f = Mathf.Max(1f, moundEdgeFadePx);
            float a = (x - (xStartPx - moundOverhangPx)) / f, b = (xEndPx + moundOverhangPx - x) / f;
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(a, b)));
        }

        /// <summary>Highest allowed screen y (px, top-left) at x.</summary>
        float LimitPx(float x) => Mathf.Lerp(maxTopPx, SubtitleTopAt(x), SubtitleWeight(x));

        /// <summary>The limit under the subtitle: nestled (subtitleTopPx), with a clear gap under and beside its end.</summary>
        float SubtitleTopAt(float x)
        {
            float w = Mathf.Max(1f, subtitleEndGapWidthPx);
            float g = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((x - (subtitleXEndPx - w)) / (0.5f * w)));
            return Mathf.Lerp(subtitleTopPx, Mathf.Max(subtitleTopPx, subtitleBottomPx + subtitleEndGapPx), g);
        }

        /// <summary>0 away from the subtitle, 1 under it. Blended over subtitleBlendPx on the left (centred on the
        /// edge); on the right it stays 1 through the end gap, then eases off over subtitleRampRightPx.</summary>
        float SubtitleWeight(float x)
        {
            float left = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(0.5f + (x - subtitleXStartPx) / Mathf.Max(1f, subtitleBlendPx)));
            float right = 1f - Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01((x - subtitleXEndPx - subtitleEndGapPx) / Mathf.Max(1f, subtitleRampRightPx)));
            return Mathf.Min(left, right);
        }

        int ShapeHash()
        {
            unchecked
            {
                int h = 17;
                foreach (var v in new[] { tiltDegrees, (float)mounds, moundAmount, limitSoftnessPx, groundYPx, depthPx, xStartPx, xEndPx, endTaperPx, heightPx, crestDepth,
                             driftScalePx, driftAmount, detailScalePx, detailAmount, maxTopPx, subtitleTopPx,
                             subtitleXStartPx, subtitleXEndPx, subtitleBlendPx, subtitleHeightScale, Ppu, CanvasH, (float)seed,
                             subtitleBottomPx, subtitleEndGapPx, subtitleEndGapWidthPx, subtitleRampRightPx,
                             moundOverhangPx, moundEdgeFadePx,
                             (float)columns, (float)rows, (float)growStartFrame, (float)FullFrame })
                    h = h * 31 + v.GetHashCode();
                GatherShapers();
                foreach (var m in m_Mounds)
                    h = ((h * 31 + m.xPx.GetHashCode()) * 31 + m.radiusPx.GetHashCode()) * 31 + m.heightPx.GetHashCode();
                return h;
            }
        }

        void Build()
        {
            float ppu = Ppu;
            var ground = transform.parent;
            if (ground)
            {
                ground.localPosition = new Vector3(0f, (CanvasH - groundYPx) / ppu, 0f);
                ground.localRotation = Quaternion.Euler(-tiltDegrees, 0f, 0f);
                ground.localScale = Vector3.one;
            }
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            // Mesh extent: the pile's own span, widened (up to the mound overhang) so shaper mounds near the ends
            // aren't cut off.
            m_X0 = xStartPx; m_X1 = xEndPx;
            float maxMound = 0f;
            foreach (var mo in m_Mounds)
            {
                m_X0 = Mathf.Min(m_X0, Mathf.Max(mo.xPx - 2.5f * mo.radiusPx, xStartPx - moundOverhangPx));
                m_X1 = Mathf.Max(m_X1, Mathf.Min(mo.xPx + 2.5f * mo.radiusPx, xEndPx + moundOverhangPx));
                maxMound = Mathf.Max(maxMound, mo.heightPx);
            }
            m_Cols = Mathf.Max(columns, Mathf.RoundToInt(columns * (m_X1 - m_X0) / Mathf.Max(1f, xEndPx - xStartPx)));
            int cols = m_Cols;

            int nx = cols + 1, nz = rows + 1, n = nx * nz;
            m_Verts = new Vector3[n];
            m_Colors = new Color[n];
            m_Final = new float[n];
            m_GrowStart = new float[n];
            m_GrowEnd = new float[n];
            m_MeltBias = new float[n];

            // Screen y (world) of a mesh point is linear in height and depth: y = base + ky * h + kz * z.
            var m = transform.localToWorldMatrix;
            float ky = m.m11, kz = m.m12, baseY = m.m13;
            float depth = depthPx / ppu;
            float span = Mathf.Max(1, FullFrame - growStartFrame);
            float s = seed * 7.77f;

            for (int ix = 0; ix < nx; ix++)
            {
                float xPx = Mathf.Lerp(m_X0, m_X1, ix / (float)cols);
                // Scale the whole column so its highest point on screen stays under the limit.
                // Soft limit: find the column's natural top on screen, compress it smoothly into the limit
                // (peaks round off over limitSoftnessPx instead of being cut flat), and scale the column to match.
                float limitY = (CanvasH - LimitPx(xPx)) / ppu;
                float topY = float.NegativeInfinity, topBase = 0f;
                for (int iz = 0; iz < nz; iz++)
                {
                    float zf = iz / (float)rows;
                    float h = ShapePx(xPx, zf) / ppu;
                    float y = baseY + kz * zf * depth + ky * h;
                    if (y > topY) { topY = y; topBase = baseY + kz * zf * depth; }
                }
                float soft = Mathf.Max(1f, limitSoftnessPx) / ppu;
                float knee = limitY - soft;
                float target = topY <= knee ? topY : limitY - soft * Mathf.Exp(-(topY - knee) / soft);
                float scale = topY > topBase + 1e-5f ? Mathf.Clamp01((target - topBase) / (topY - topBase)) : 1f;
                for (int iz = 0; iz < nz; iz++)
                {
                    int i = iz * nx + ix;
                    float zf = iz / (float)rows;
                    m_Final[i] = ShapePx(xPx, zf) / ppu * scale;
                    m_Verts[i] = new Vector3(xPx / ppu, 0f, zf * depth);
                    // Uneven growth: each spot starts and finishes at its own time inside [growStart, full].
                    float g0 = Noise2(xPx / 140f + s, zf * 2.5f + s), g1 = Noise2(xPx / 90f + s * 2.1f, zf * 3.1f);
                    m_GrowStart[i] = growStartFrame + span * 0.45f * g0;
                    m_GrowEnd[i] = FullFrame - span * 0.2f * g1;
                    m_MeltBias[i] = Noise2(xPx / 70f + s * 3.3f, zf * 4f + s);
                }
            }

            var tris = new int[cols * rows * 6];
            int t = 0;
            for (int iz = 0; iz < rows; iz++) // front rows first: nearer snow wins the depth test
                for (int ix = 0; ix < cols; ix++)
                {
                    int a = iz * nx + ix, b = a + 1, c = a + nx, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }

            if (!m_Mesh)
            {
                m_Mesh = new Mesh { name = "SnowPile", hideFlags = HideFlags.HideAndDontSave };
                m_Mesh.MarkDynamic();
            }
            m_Mesh.Clear();
            m_Mesh.indexFormat = n > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m_Mesh.vertices = m_Verts;
            m_Mesh.colors = m_Colors;
            m_Mesh.triangles = tris;
            float maxH = (heightPx + maxMound) / ppu;
            m_Mesh.bounds = new Bounds(new Vector3((m_X0 + m_X1) * 0.5f / ppu, maxH * 0.5f, depth * 0.5f),
                new Vector3((m_X1 - m_X0) / ppu + 1f, maxH * 2f + 1f, depth + 1f));
            GetComponent<MeshFilter>().sharedMesh = m_Mesh;
            m_BuiltHash = ShapeHash();
        }

        void EnsureBuilt()
        {
            if (!m_Mesh || m_Verts == null || m_BuiltHash != ShapeHash()) Build();
        }

        float MeltAt(int frame) =>
            Mathf.Pow(Mathf.Clamp01((frame - MeltStart) / (float)Mathf.Max(1, meltEndFrame - MeltStart)), meltEaseIn);

        /// <summary>Snow height of vertex i at a frame (world units), without collars.</summary>
        float HeightAt(int i, int frame, float melt)
        {
            float g = Mathf.Clamp01((frame - m_GrowStart[i]) / Mathf.Max(1f, m_GrowEnd[i] - m_GrowStart[i]));
            g = g * g * (3f - 2f * g);
            float h = m_Final[i] * g;
            if (melt > 0f)
            {
                // Subtractive melt: everything sinks, unevenly, so thin parts disappear first.
                h = h * (1f - 0.55f * melt) - melt * heightPx / Ppu * (0.25f + 0.5f * m_MeltBias[i]);
                h = Mathf.Max(0f, h);
            }
            return h;
        }

        static float Window(int frame, float a, float b) =>
            b <= a ? (frame >= a ? 1f : 0f) : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((frame - a) / (b - a)));

        /// <summary>Height of all collars at a point (px) at a frame (world units).</summary>
        float CollarsAt(float xPx, float zPx, int frame)
        {
            float sum = 0f;
            foreach (var c in m_Collars)
            {
                float amt = Window(frame, c.inStart, c.inEnd) * (1f - Window(frame, c.outStart, c.outEnd));
                if (amt <= 0f) continue;
                float r = Mathf.Max(1f, c.radiusPx);
                float dx = xPx - c.xPx, dz = zPx - c.zPx;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float ring = (d - 0.55f * r) / (0.55f * r);
                sum += amt * c.heightPx * Mathf.Exp(-ring * ring);
            }
            return sum / Ppu;
        }

        /// <summary>
        /// Snow height (px, along the ground's up axis) at screen x and depth fraction zf at a frame, with growth and
        /// melt (collars excluded). Pure: safe to call from other effects in any order.
        /// </summary>
        public float SampleHeightPx(float xPx, float zf, int frame)
        {
            EnsureBuilt();
            int cols = m_Cols, nx = cols + 1;
            float fx = Mathf.Clamp((xPx - m_X0) / Mathf.Max(1f, m_X1 - m_X0) * cols, 0f, cols - 1e-4f);
            float fz = Mathf.Clamp(zf * rows, 0f, rows - 1e-4f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            float melt = MeltAt(frame);
            int i = iz * nx + ix;
            float h00 = HeightAt(i, frame, melt), h10 = HeightAt(i + 1, frame, melt);
            float h01 = HeightAt(i + nx, frame, melt), h11 = HeightAt(i + nx + 1, frame, melt);
            return Mathf.Lerp(Mathf.Lerp(h00, h10, tx), Mathf.Lerp(h01, h11, tx), tz) * Ppu;
        }

        /// <summary>Fully grown snow height (px) at screen x and depth fraction zf.</summary>
        public float FinalHeightPx(float xPx, float zf) => SampleHeightPx(xPx, zf, FullFrame);

        /// <summary>Depth of the pile into the scene, px (a depth fraction zf is zf * DepthPx in).</summary>
        public float DepthPx => depthPx;

        /// <summary>
        /// This frame's snow height (px, deformers and collars included) as a float texture, one texel per vertex:
        /// texel (ix, iz) = column ix, row iz. Updated in Apply. Map a Ground-space point with
        /// <see cref="HeightTextureST"/>: u = (xPx - x) * y, v = zPx * z, then texel = (u * cols + 0.5) / (cols + 1) etc.
        /// Lets props clip whatever is under the snow surface per pixel.
        /// </summary>
        public Texture HeightTexture { get { EnsureBuilt(); EnsureHeightTex(); return m_HeightTex; } }
        /// <summary>(x0 px, 1 / (x1 - x0) px, 1 / depth px, 0) for <see cref="HeightTexture"/>.</summary>
        public Vector4 HeightTextureST => new Vector4(m_X0, 1f / Mathf.Max(1f, m_X1 - m_X0), 1f / Mathf.Max(1f, depthPx), 0f);

        void EnsureHeightTex()
        {
            int nx = m_Cols + 1, nz = rows + 1;
            if (m_HeightTex && m_HeightTex.width == nx && m_HeightTex.height == nz) return;
            if (m_HeightTex) DestroyImmediate(m_HeightTex);
            m_HeightTex = new Texture2D(nx, nz, TextureFormat.RFloat, false, true)
            {
                name = "SnowPileHeight", hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            };
            m_HeightPx = new float[nx * nz];
        }

        // ---------------------------------------------------------------- frame

        public void Apply(int frame)
        {
            m_Frame = frame;
            var mr = GetComponent<MeshRenderer>();
            if (!mr || !look) { if (mr) mr.enabled = false; return; }
            mr.enabled = true;
            EnsureBuilt();

            float ppu = Ppu;
            int meltStart = MeltStart, gone = GoneFrame;
            // Eased in: the pile mostly holds while the letters lose their snow, then melts away.
            float melt = MeltAt(frame);
            float wet = frame < meltStart ? 0f : Mathf.SmoothStep(0f, 1f, (frame - meltStart) / 40f);
            float opacity = 1f - Mathf.Clamp01((frame - meltEndFrame) / (float)Mathf.Max(1, gone - meltEndFrame));
            if (frame >= gone) opacity = 0f;
            float maxH = heightPx / ppu;
            float fade = Mathf.Max(0.5f, fadeBelowPx) / ppu;

            m_Collars.Clear();
            // A copy: shapers may sample this pile, which re-gathers m_Shapers.
            foreach (var sh in m_Shapers.ToArray()) sh.GetCollars(m_Collars);

            int cols = m_Cols;
            for (int i = 0; i < m_Verts.Length; i++)
            {
                float h = HeightAt(i, frame, melt);
                var v = m_Verts[i];
                // Collars sit on the snow: never taller than the snow under them.
                if (m_Collars.Count > 0 && h > 0f)
                    h += Mathf.Min(CollarsAt(v.x * ppu, v.z * ppu, frame) * (1f - melt), h);
                v.y = h;
                m_Verts[i] = v;
            }

            // Deformers (presents pushing into the snow...), in px.
            if (m_Deformers.Count > 0)
            {
                var fld = m_Field;
                fld.Nx = cols + 1; fld.Nz = rows + 1; fld.X0Px = m_X0; fld.X1Px = m_X1; fld.DepthPx = depthPx;
                if (fld.heights == null || fld.heights.Length != m_Verts.Length) fld.heights = new float[m_Verts.Length];
                for (int i = 0; i < m_Verts.Length; i++) fld.heights[i] = m_Verts[i].y * ppu;
                foreach (var d in m_Deformers.ToArray()) d.Deform(frame, fld);
                for (int i = 0; i < m_Verts.Length; i++) m_Verts[i].y = Mathf.Max(0f, fld.heights[i]) / ppu;
            }
            if (m_HeightTex || m_Deformers.Count > 0)
            {
                EnsureHeightTex();
                for (int i = 0; i < m_Verts.Length; i++) m_HeightPx[i] = m_Verts[i].y * ppu;
                m_HeightTex.SetPixelData(m_HeightPx, 0);
                m_HeightTex.Apply(false);
            }

            // Shading hints: contact shadow in low snow and in dents (lower than the snow around it).
            int nx = cols + 1, nz = rows + 1;
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    int i = iz * nx + ix;
                    float h = m_Verts[i].y, sum = 0f; int cnt = 0;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -4; dx <= 4; dx += 2)
                        {
                            int jx = ix + dx, jz = iz + dz;
                            if (jx < 0 || jz < 0 || jx >= nx || jz >= nz) continue;
                            sum += m_Verts[jz * nx + jx].y; cnt++;
                        }
                    float cavity = Mathf.Max(0f, sum / cnt - h);
                    float contact = Mathf.Min(Mathf.Clamp01(h / (0.3f * maxH)), 1f - Mathf.Clamp01(cavity / (0.05f * maxH)));
                    m_Colors[i] = new Color(contact, 0f, 0f, Mathf.SmoothStep(0f, 1f, h / fade));
                }
            m_Mesh.vertices = m_Verts;
            m_Mesh.colors = m_Colors;
            m_Mesh.RecalculateNormals();

            m_Mpb ??= new MaterialPropertyBlock();
            mr.GetPropertyBlock(m_Mpb);
            look.Apply(m_Mpb);
            m_Mpb.SetFloat(k_SparkleIntensity, look.sparkleIntensity * (1f - wet));
            m_Mpb.SetFloat(k_Frame, frame);
            m_Mpb.SetFloat(k_Seed, seed % 9973);
            m_Mpb.SetFloat(k_Wet, wet);
            m_Mpb.SetFloat(k_Opacity, opacity);
            m_Mpb.SetFloat(k_Ppu, ppu);
            m_Mpb.SetFloat(k_Relief, relief);
            m_Mpb.SetFloat(k_Exposure, exposure);
            mr.SetPropertyBlock(m_Mpb);
        }
    }
}
