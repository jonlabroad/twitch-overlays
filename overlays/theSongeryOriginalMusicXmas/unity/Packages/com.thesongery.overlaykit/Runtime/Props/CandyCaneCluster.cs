using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>One candy cane in a <see cref="CandyCaneCluster"/>. Sizes in px.</summary>
    [Serializable]
    public class CandyCane
    {
        public string name = "Cane";
        [Tooltip("Where the cane comes out of the (fully grown) snow, screen x px.")]
        public float xPx = 1110f;
        [Tooltip("Where the cane comes out of the snow, as a fraction of the pile's depth (0 = front edge). " +
                 "At or behind the pile's crest so the drift in front hides the buried part.")]
        [Range(0f, 1f)] public float depth = 0.4f;
        [Tooltip("Lean in the screen plane, degrees. + = the top leans right.")]
        [Range(-45f, 45f)] public float leanDeg;
        [Tooltip("Lean toward (+) or away from (-) the camera, degrees.")]
        [Range(-30f, 30f)] public float pitchDeg;
        [Tooltip("Which way the hook faces, degrees around the cane: 0 = right, 90 = toward the camera, 180 = left.")]
        [Range(-180f, 180f)] public float hookYawDeg;
        [Tooltip("Straight part, from the ground to where the hook starts, px. Most of the visible length.")]
        public float shaftPx = 170f;
        [Tooltip("Radius of the hook's bend (to the tube's centre), px.")]
        public float hookRadiusPx = 15f;
        [Tooltip("Tube radius, px (thickness = 2x).")]
        public float radiusPx = 5.5f;
        [Tooltip("Pop frame, relative to the cluster's pop marker.")]
        public int popOffset;
        [Tooltip("Sink frame, relative to the cluster's sink marker.")]
        public int sinkOffset;
    }

    /// <summary>
    /// A few 3D candy canes stuck in the snow pile. Lives under the pile's tilted Ground root on the pile's layer, so
    /// the drift in front hides the buried part through the depth test. Procedural mesh (straight shaft + hook,
    /// rounded tip), stripes drawn by OverlayKit/CandyCane, lit with the shared SnowLook.
    ///
    /// Each cane pops up out of the snow along its own axis (springy overshoot + a lean wobble) and sinks back in for
    /// the outro. Everything is a pure function of the frame. The cluster also shapes the pile (a mound under it and a
    /// collar of snow round each cane, via <see cref="ISnowPileShaper"/>) and gives the pop/sink puffs their frame
    /// and position (<see cref="IPuffSource"/>: puff 2i = cane i pops, 2i+1 = cane i sinks).
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class CandyCaneCluster : MonoBehaviour, IOverlayFrameDriven, ISnowPileShaper, IPuffSource
    {
        public OverlayProfile profile;
        public SnowLook look;
        public SnowPile pile;

        public List<CandyCane> canes = new List<CandyCane>();

        [Header("Timing")]
        public string popMarker = "canesPop";
        public int popFrame = 560;
        public string sinkMarker = "canesSink";
        public int sinkFrame = 740;

        [Header("Pop")]
        [Tooltip("Frames from buried to the top of the overshoot.")]
        [Range(2, 40)] public int popRiseFrames = 9;
        [Tooltip("How far past its rest height the cane shoots, px.")]
        [Range(0f, 40f)] public float overshootPx = 12f;
        [Tooltip("Frames between the overshoot and the dip back under rest height.")]
        [Range(2f, 30f)] public float bounceFrames = 7f;
        [Tooltip("How fast the bounce dies out, frames.")]
        [Range(1f, 30f)] public float bounceDecay = 6f;
        [Tooltip("Lean wobble after the pop, degrees.")]
        [Range(0f, 20f)] public float wobbleDeg = 6f;
        [Range(4f, 40f)] public float wobblePeriod = 14f;
        [Range(2f, 40f)] public float wobbleDecay = 12f;
        [Tooltip("Everything is exactly at rest this many frames after the pop.")]
        [Range(20, 120)] public int settleFrames = 70;

        [Header("Sink")]
        [Range(4, 60)] public int sinkFrames = 18;
        [Tooltip("A little hop up before it ducks down, px.")]
        [Range(0f, 20f)] public float sinkAnticipationPx = 5f;
        [Range(0f, 20f)] public float sinkWobbleDeg = 4f;

        [Header("Snow")]
        [Tooltip("Extra snow mounded under the cluster (part of the pile's shape: grows and melts with it), px.")]
        public float moundHeightPx = 60f;
        public float moundRadiusPx = 60f;
        [Tooltip("Mound centre relative to the canes' mean base x, px.")]
        public float moundOffsetPx = 0f;
        [Tooltip("Ring of snow pushed up round each cane while it's out, px.")]
        public float collarHeightPx = 7f;
        public float collarRadiusPx = 14f;
        [Tooltip("Rest position of the cane's bottom end below the ground, px (never visible).")]
        public float buryPx = 12f;

        [Header("Look")]
        public Color red = new Color(0.80f, 0.06f, 0.09f);
        public Color white = new Color(0.98f, 0.96f, 0.93f);
        [Tooltip("Length of one full turn of the stripe along the cane, px.")]
        public float stripePitchPx = 24f;
        [Tooltip("Width of the thick red band, fraction of a turn.")]
        [Range(0f, 0.6f)] public float bandWidth = 0.34f;
        [Tooltip("Width of each thin pinstripe, fraction of a turn.")]
        [Range(0f, 0.15f)] public float pinWidth = 0.07f;
        [Tooltip("Distance of the pinstripes from the band's centre, fraction of a turn.")]
        [Range(0f, 0.5f)] public float pinOffset = 0.32f;
        [Tooltip("+1 / -1: which way the stripes spiral.")]
        public float twist = -1f;
        [Range(0f, 2f)] public float specular = 0.9f;
        [Range(8f, 256f)] public float glossPower = 90f;
        [Range(0f, 1f)] public float sheen = 0.14f;
        [Tooltip("Blue occlusion on the cane where it goes into the snow, px above the snow surface.")]
        public float contactPx = 10f;
        [Range(0.5f, 1.2f)] public float exposure = 0.95f;

        [Header("Mesh")]
        [Range(8, 48)] public int sides = 24;
        [Range(12, 96)] public int hookRings = 40;
        [Range(2, 32)] public int shaftRings = 8;
        [Tooltip("How far round the hook bends, degrees (180 = a closed semicircle).")]
        [Range(120f, 240f)] public float hookArcDeg = 200f;

        // Per-cane mesh in cane space (px, y up the shaft, hook bending toward +x).
        struct CaneMesh
        {
            public Vector3[] pos, nrm;
            public Vector2[] uv;
            public int[] tris;
            public float tipLengthPx; // axis length from the bottom end to the top of the hook
        }

        CaneMesh[] m_Local;
        int m_MeshHash;
        Mesh m_Mesh;
        int m_Frame;
        MaterialPropertyBlock m_Mpb;
        readonly List<Vector3> m_V = new List<Vector3>();
        readonly List<Vector3> m_N = new List<Vector3>();
        readonly List<Vector2> m_UV = new List<Vector2>();
        readonly List<Vector2> m_UV1 = new List<Vector2>();
        readonly List<int> m_T = new List<int>();

        static readonly int k_Frame = Shader.PropertyToID("_CaneFrame");
        static readonly int k_Ppu = Shader.PropertyToID("_CanePPU");
        static readonly int k_Red = Shader.PropertyToID("_CaneRed");
        static readonly int k_White = Shader.PropertyToID("_CaneWhite");
        static readonly int k_Stripe = Shader.PropertyToID("_CaneStripe");   // pitch px, band, pin width, pin offset
        static readonly int k_Shine = Shader.PropertyToID("_CaneShine");     // specular, gloss power, sheen, twist
        static readonly int k_Misc = Shader.PropertyToID("_CaneMisc");       // contact px, exposure

        float Ppu => profile ? profile.pixelsPerUnit : 100f;
        int Marker(string n, int fallback) => profile && !string.IsNullOrEmpty(n) ? profile.timing.GetFrameOr(n, fallback) : fallback;
        public int PopFrame => Marker(popMarker, popFrame);
        public int SinkFrame => Marker(sinkMarker, sinkFrame);

        void OnEnable() { SnowLook.Changed += OnLook; Apply(m_Frame); }
        void OnDisable()
        {
            SnowLook.Changed -= OnLook;
            var r = GetComponent<MeshRenderer>();
            if (r) r.SetPropertyBlock(null);
        }
        void OnDestroy() { if (m_Mesh) { if (Application.isPlaying) Destroy(m_Mesh); else DestroyImmediate(m_Mesh); } }
        void OnLook(SnowLook l) { if (l == look && isActiveAndEnabled) Apply(m_Frame); }

        void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (!this || !isActiveAndEnabled) return;
                m_MeshHash = 0;
                Apply(m_Frame);
                if (pile && pile.isActiveAndEnabled) pile.Apply(m_Frame); // mound/collar changes
            };
#endif
        }

        public void ApplyFrame(in OverlayFrameContext ctx)
        {
            if (!profile) profile = ctx.profile;
            Apply(ctx.frame);
        }

        // ---------------------------------------------------------------- mesh

        int MeshHash()
        {
            unchecked
            {
                int h = 17;
                foreach (var v in new[] { (float)sides, hookRings, shaftRings, hookArcDeg, buryPx })
                    h = h * 31 + v.GetHashCode();
                foreach (var c in canes)
                    h = ((h * 31 + c.shaftPx.GetHashCode()) * 31 + c.hookRadiusPx.GetHashCode()) * 31 + c.radiusPx.GetHashCode();
                return h;
            }
        }

        CaneMesh BuildCane(CandyCane c)
        {
            float r = Mathf.Max(0.5f, c.radiusPx), R = Mathf.Max(r * 1.2f, c.hookRadiusPx);
            float shaftLen = c.shaftPx + buryPx;
            float arc = hookArcDeg * Mathf.Deg2Rad;
            int sd = Mathf.Max(3, sides), ring = sd + 1;
            const int capRings = 6;

            // Path samples: position, tangent, arc length.
            var P = new List<Vector2>(); var T = new List<Vector2>(); var U = new List<float>();
            for (int i = 0; i <= shaftRings; i++)
            {
                float t = i / (float)shaftRings;
                P.Add(new Vector2(0f, -buryPx + shaftLen * t)); T.Add(Vector2.up); U.Add(shaftLen * t);
            }
            var centre = new Vector2(R, c.shaftPx);
            for (int i = 1; i <= hookRings; i++)
            {
                float a = Mathf.PI - arc * i / hookRings;
                P.Add(centre + R * new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
                T.Add(new Vector2(Mathf.Sin(a), -Mathf.Cos(a)));
                U.Add(shaftLen + R * arc * i / hookRings);
            }

            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>();
            var B = Vector3.forward; // the path is planar (xy), so a constant binormal never twists
            void Ring(Vector3 at, Vector3 tan, float rad, float u, float capBlend)
            {
                var N = Vector3.Cross(B, tan).normalized;
                for (int k = 0; k <= sd; k++)
                {
                    float th = 2f * Mathf.PI * k / sd;
                    var radial = Mathf.Cos(th) * N + Mathf.Sin(th) * B;
                    pos.Add(at + radial * rad);
                    nrm.Add((radial * Mathf.Cos(capBlend) + tan * Mathf.Sin(capBlend)).normalized);
                    uv.Add(new Vector2(u, k / (float)sd));
                }
            }
            for (int i = 0; i < P.Count; i++) Ring(P[i], T[i], r, U[i], 0f);
            // Rounded tip: a hemisphere continuing the last ring.
            var endP = (Vector3)P[P.Count - 1]; var endT = (Vector3)T[T.Count - 1];
            float endU = U[U.Count - 1];
            for (int i = 1; i <= capRings; i++)
            {
                float ph = 0.5f * Mathf.PI * i / capRings;
                Ring(endP + endT * (r * Mathf.Sin(ph)), endT, r * Mathf.Cos(ph), endU + r * ph, ph);
            }

            int rings = pos.Count / ring;
            var tris = new List<int>();
            for (int i = 0; i < rings - 1; i++)
                for (int k = 0; k < sd; k++)
                {
                    int a = i * ring + k, b = a + 1, d = a + ring, e = d + 1;
                    // Facing outward (Unity: clockwise front faces).
                    tris.Add(a); tris.Add(b); tris.Add(e);
                    tris.Add(a); tris.Add(e); tris.Add(d);
                }

            float top = 0f;
            foreach (var p in pos) top = Mathf.Max(top, p.y);
            return new CaneMesh { pos = pos.ToArray(), nrm = nrm.ToArray(), uv = uv.ToArray(), tris = tris.ToArray(), tipLengthPx = top + buryPx };
        }

        void EnsureMesh()
        {
            int h = MeshHash();
            if (m_Local != null && m_Local.Length == canes.Count && h == m_MeshHash && m_Mesh) return;
            m_Local = new CaneMesh[canes.Count];
            for (int i = 0; i < canes.Count; i++) m_Local[i] = BuildCane(canes[i]);
            if (!m_Mesh)
            {
                m_Mesh = new Mesh { name = "CandyCanes", hideFlags = HideFlags.HideAndDontSave };
                m_Mesh.MarkDynamic();
            }
            m_MeshHash = h;
        }

        // ---------------------------------------------------------------- motion (pure functions of the frame)

        /// <summary>Travel from fully buried to rest, along the cane's axis, px.</summary>
        float TravelPx(int i)
        {
            EnsureMesh();
            return m_Local[i].tipLengthPx + 4f;
        }

        /// <summary>
        /// How far out of the ground the cane is (0 = fully buried, 1 = rest; above 1 while overshooting) and its extra
        /// lean, degrees. visible = false when it's completely under the ground.
        /// </summary>
        void Motion(int i, float frame, out float extend, out float wobble)
        {
            var c = canes[i];
            float D = TravelPx(i);
            int pop = PopFrame + c.popOffset, sink = SinkFrame + c.sinkOffset;
            extend = 0f; wobble = 0f;
            if (frame < pop) return;

            if (frame >= sink)
            {
                float t = frame - sink;
                float u = t / Mathf.Max(1, sinkFrames);
                if (u >= 1f) return;
                const float hop = 0.2f;
                if (u < hop) extend = 1f + sinkAnticipationPx / D * Mathf.Sin(Mathf.PI * u / hop);
                else { float w = (u - hop) / (1f - hop); extend = 1f - w * w; }
                wobble = sinkWobbleDeg * Mathf.Exp(-t / wobbleDecay) * Mathf.Sin(2f * Mathf.PI * t / wobblePeriod);
                return;
            }

            float tp = frame - pop;
            if (tp >= settleFrames) { extend = 1f; return; }
            // Settle taper: everything is exactly at rest by settleFrames, smoothly.
            float taper = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(settleFrames * 0.6f, settleFrames, tp));
            float o = overshootPx / D;
            float rise = Mathf.Max(1, popRiseFrames);
            if (tp < rise)
            {
                float x = tp / rise;
                extend = (1f + o) * (1f - (1f - x) * (1f - x) * (1f - x)); // ease-out cubic: shoots up, slows into the top
            }
            else
            {
                // Damped bounce from the overshoot, starting with zero velocity.
                float s = tp - rise, lam = 1f / bounceDecay, w = Mathf.PI / bounceFrames;
                extend = 1f + taper * o * Mathf.Exp(-lam * s) * (Mathf.Cos(w * s) + lam / w * Mathf.Sin(w * s));
            }
            wobble = taper * wobbleDeg * Mathf.Exp(-tp / wobbleDecay) * Mathf.Sin(2f * Mathf.PI * tp / wobblePeriod);
        }

        /// <summary>Where cane i goes into the ground (Ground space, px): back down its axis from where it comes out
        /// of the fully grown snow (xPx, depth), so the canes stay bunched at the snow whatever their lean.</summary>
        Vector3 GroundBasePx(int i)
        {
            var c = canes[i];
            float zPx = c.depth * (pile ? pile.DepthPx : 120f);
            float h = pile ? pile.FinalHeightPx(c.xPx, c.depth) : 0f;
            return new Vector3(c.xPx - h * Mathf.Tan(c.leanDeg * Mathf.Deg2Rad), 0f, zPx + h * Mathf.Tan(c.pitchDeg * Mathf.Deg2Rad));
        }

        /// <summary>Cane space (px) to cluster/Ground space (world units).</summary>
        Matrix4x4 CaneMatrix(int i, float extend, float wobble)
        {
            var c = canes[i];
            float ppu = Ppu;
            var basePos = GroundBasePx(i) / ppu;
            var tilt = Quaternion.Euler(0f, 0f, -(c.leanDeg + wobble)) * Quaternion.Euler(-c.pitchDeg, 0f, 0f);
            float slide = -(1f - extend) * TravelPx(i);
            return Matrix4x4.TRS(basePos, tilt, Vector3.one / ppu)
                   * Matrix4x4.Translate(new Vector3(0f, slide, 0f))
                   * Matrix4x4.Rotate(Quaternion.Euler(0f, c.hookYawDeg, 0f));
        }

        /// <summary>Where the cane's axis comes out of the snow (Ground space, px), using the snow height at a frame.</summary>
        Vector3 EmergencePx(int i, int frame, out float snowPx)
        {
            var c = canes[i];
            float depthPx = pile ? pile.DepthPx : 120f;
            float tl = Mathf.Tan(c.leanDeg * Mathf.Deg2Rad), tpch = Mathf.Tan(c.pitchDeg * Mathf.Deg2Rad);
            var b = GroundBasePx(i);
            snowPx = 0f;
            var p = b;
            for (int k = 0; k < 3; k++)
            {
                snowPx = pile ? pile.SampleHeightPx(p.x, Mathf.Clamp01(p.z / depthPx), frame) : 0f;
                p = new Vector3(b.x + snowPx * tl, snowPx, b.z - snowPx * tpch);
            }
            return p;
        }

        /// <summary>Axis length (px) from the bottom end to the snow surface for cane i.</summary>
        float AxisToSurfacePx(int i, float snowPx)
        {
            var c = canes[i];
            float cos = Mathf.Cos(c.leanDeg * Mathf.Deg2Rad) * Mathf.Cos(c.pitchDeg * Mathf.Deg2Rad);
            return buryPx + snowPx / Mathf.Max(0.2f, cos);
        }

        /// <summary>True when the tip of cane i is above the snow at a frame.</summary>
        bool TipOut(int i, int frame)
        {
            Motion(i, frame, out float extend, out _);
            if (extend <= 0f) return false;
            EmergencePx(i, frame, out float snow);
            float tipAxis = m_Local[i].tipLengthPx - (1f - extend) * TravelPx(i);
            return tipAxis > AxisToSurfacePx(i, snow);
        }

        // ---------------------------------------------------------------- ISnowPileShaper

        public void GetMounds(List<PileMound> into)
        {
            if (canes.Count == 0 || moundHeightPx <= 0f) return;
            float mean = 0f;
            foreach (var c in canes) mean += c.xPx;
            mean /= canes.Count;
            into.Add(new PileMound { xPx = mean + moundOffsetPx, radiusPx = moundRadiusPx, heightPx = moundHeightPx });
        }

        public void GetCollars(List<PileCollar> into)
        {
            if (!pile || collarHeightPx <= 0f) return;
            for (int i = 0; i < canes.Count; i++)
            {
                var c = canes[i];
                var e = EmergencePx(i, pile.FullFrame, out _);
                int pop = PopFrame + c.popOffset, sink = SinkFrame + c.sinkOffset;
                into.Add(new PileCollar
                {
                    xPx = e.x, zPx = e.z, radiusPx = collarRadiusPx + c.radiusPx, heightPx = collarHeightPx,
                    inStart = pop + 1, inEnd = pop + popRiseFrames + 4,
                    outStart = sink + sinkFrames * 0.5f, outEnd = sink + sinkFrames + 4,
                });
            }
        }

        // ---------------------------------------------------------------- IPuffSource

        /// <summary>Puff 2i: cane i breaks the surface on its pop. Puff 2i+1: cane i's tip goes under on its sink.</summary>
        public bool TryGetPuff(int index, out int frame, out Vector2 pixel)
        {
            frame = 0; pixel = default;
            int i = index / 2;
            if (!profile || i < 0 || i >= canes.Count) return false;
            EnsureMesh();
            var c = canes[i];
            bool sinking = (index & 1) == 1;
            int start = sinking ? SinkFrame + c.sinkOffset : PopFrame + c.popOffset;
            int span = sinking ? sinkFrames + 2 : popRiseFrames + 2;
            frame = start;
            for (int f = start; f <= start + span; f++)
            {
                bool outNow = TipOut(i, f);
                if (sinking ? !outNow : outNow) { frame = f; break; }
            }
            var e = EmergencePx(i, frame, out _);
            var world = transform.TransformPoint(e / Ppu);
            pixel = profile.Pixels.ToPixel(world);
            return true;
        }

        // ---------------------------------------------------------------- frame

        public void Apply(int frame)
        {
            m_Frame = frame;
            var mr = GetComponent<MeshRenderer>();
            if (!mr) return;
            if (!profile || !look || canes.Count == 0) { mr.enabled = false; return; }
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            EnsureMesh();

            m_V.Clear(); m_N.Clear(); m_UV.Clear(); m_UV1.Clear(); m_T.Clear();
            for (int i = 0; i < canes.Count; i++)
            {
                Motion(i, frame, out float extend, out float wobble);
                if (extend <= 0f) continue;
                EmergencePx(i, frame, out float snow);
                var m = CaneMatrix(i, extend, wobble);
                var cm = m_Local[i];
                int b = m_V.Count;
                for (int k = 0; k < cm.pos.Length; k++)
                {
                    m_V.Add(m.MultiplyPoint3x4(cm.pos[k]));
                    m_N.Add(m.MultiplyVector(cm.nrm[k]).normalized);
                    m_UV.Add(cm.uv[k]);
                    m_UV1.Add(new Vector2(snow, i));
                }
                foreach (var t in cm.tris) m_T.Add(b + t);
            }
            mr.enabled = m_V.Count > 0;
            m_Mesh.Clear();
            if (m_V.Count > 0)
            {
                m_Mesh.indexFormat = m_V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                m_Mesh.SetVertices(m_V);
                m_Mesh.SetNormals(m_N);
                m_Mesh.SetUVs(0, m_UV);
                m_Mesh.SetUVs(1, m_UV1);
                m_Mesh.SetTriangles(m_T, 0);
                m_Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            }
            GetComponent<MeshFilter>().sharedMesh = m_Mesh;

            m_Mpb ??= new MaterialPropertyBlock();
            mr.GetPropertyBlock(m_Mpb);
            look.Apply(m_Mpb);
            m_Mpb.SetFloat(k_Frame, frame);
            m_Mpb.SetFloat(k_Ppu, Ppu);
            m_Mpb.SetColor(k_Red, red);
            m_Mpb.SetColor(k_White, white);
            m_Mpb.SetVector(k_Stripe, new Vector4(Mathf.Max(1f, stripePitchPx), bandWidth, pinWidth, pinOffset));
            m_Mpb.SetVector(k_Shine, new Vector4(specular, glossPower, sheen, Mathf.Sign(twist == 0f ? 1f : twist)));
            m_Mpb.SetVector(k_Misc, new Vector4(Mathf.Max(0.5f, contactPx), exposure, 0f, 0f));
            mr.SetPropertyBlock(m_Mpb);
        }
    }
}
