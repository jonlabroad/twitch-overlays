using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>One present in a <see cref="GiftDrop"/>. Sizes in px.</summary>
    [Serializable]
    public class Gift
    {
        public string name = "Gift";
        [Tooltip("Where it comes to rest, screen x px (centre of the box).")]
        public float xPx = 885f;
        [Tooltip("Where it comes to rest, as a fraction of the pile's depth (0 = front edge). Around the crest, so the " +
                 "drift in front hides the buried part.")]
        [Range(0f, 1f)] public float depth = 0.4f;
        [Tooltip("Turn about its up axis, degrees (0 = front face to the camera).")]
        [Range(-90f, 90f)] public float yawDeg;
        [Tooltip("Lean of the top toward the camera, degrees (shows more of the top and the bow).")]
        [Range(-20f, 30f)] public float pitchDeg = 6f;
        [Tooltip("Lean in the screen plane, degrees (+ = top to the right).")]
        [Range(-20f, 20f)] public float rollDeg;
        [Tooltip("How far the bottom ends up under the fully grown snow, px.")]
        public float buryPx = 12f;
        [Tooltip("Width (x), height (y), depth (z), px.")]
        public Vector3 sizePx = new Vector3(56f, 46f, 46f);
        public Color paper = new Color(0.72f, 0.04f, 0.06f);
        public Color ribbon = new Color(0.05f, 0.42f, 0.16f);
        [Tooltip("Scales the bow (loops, tails, knot) and the ribbon width.")]
        [Range(0.4f, 2f)] public float bowScale = 1f;
        [Tooltip("Lands this many frames after the drop marker.")]
        public int dropOffset;
        [Tooltip("Falls out this many frames after the exit marker.")]
        public int exitOffset;
        [Tooltip("Sideways drift over the fall, px (+ = comes in from the right).")]
        public float driftPx = 24f;
        [Tooltip("How far it tumbles on the way down, degrees.")]
        public float tumbleDeg = 150f;
        public uint seed = 1;
    }

    /// <summary>
    /// Presents that drop out of the sky into the snow pile during the intro and fall away in the outro. Lives under
    /// the pile's tilted Ground root on the pile's layer (like the candy canes), so the drift in front hides the
    /// buried part. Procedural mesh (<see cref="GiftMesh"/>), drawn by OverlayKit/Gift (foil paper, satin ribbon),
    /// lit with the shared SnowLook.
    ///
    /// Motion is closed form, worked out backwards from each gift's rest pose: a gravity fall with a tumble that
    /// unwinds to a small tilt at impact, a springy plop into the snow and a rock onto its base, then rest. They land
    /// once the pile has about finished growing, so they sit still from then on. In the outro they ride the melting
    /// snow down, then drop off the bottom of the frame. Everything is a pure function of the frame.
    ///
    /// It also pushes the snow about (<see cref="ISnowPileDeformer"/>: a dent under the box, a lip round it and a
    /// ripple on impact) and gives the impact/exit puffs their frame and position (<see cref="IPuffSource"/>: puff 2i =
    /// gift i lands, 2i+1 = gift i breaks free).
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class GiftDrop : MonoBehaviour, IOverlayFrameDriven, ISnowPileDeformer, IPuffSource
    {
        public OverlayProfile profile;
        public SnowLook look;
        public SnowPile pile;

        public List<Gift> gifts = new List<Gift>();

        [Header("Timing")]
        [Tooltip("The first gift lands here; each gift's dropOffset is relative to it.")]
        public string dropMarker = "giftsDrop";
        public int dropFrame = 620;
        [Tooltip("The first gift falls out here; each gift's exitOffset is relative to it.")]
        public string exitMarker = "giftsExit";
        public int exitFrame = 877;

        [Header("Fall")]
        [Tooltip("px / frame^2.")]
        [Range(0.1f, 2f)] public float gravityPx = 0.5f;
        [Tooltip("Speed it's already falling at as it comes in at the top of the frame, px / frame.")]
        [Range(0f, 20f)] public float entrySpeedPx = 4f;
        [Tooltip("Tilt left over from the tumble when it hits the snow, degrees (it rocks this out).")]
        [Range(0f, 30f)] public float landTiltDeg = 11f;
        [Tooltip("Spin about its up axis over the fall, degrees.")]
        public float fallYawDeg = 70f;

        [Header("Plop")]
        [Tooltip("How far past its resting depth it punches into the snow, px.")]
        [Range(0f, 30f)] public float plopPx = 9f;
        [Tooltip("Frames from impact to the bottom of the plop (half a bounce).")]
        [Range(2f, 20f)] public float plopFrames = 6f;
        [Range(1f, 30f)] public float plopDecay = 6f;
        [Range(4f, 40f)] public float rockPeriod = 13f;
        [Range(2f, 40f)] public float rockDecay = 7f;
        [Tooltip("Everything is exactly at rest this many frames after impact.")]
        [Range(20, 120)] public int settleFrames = 45;
        [Tooltip("How much it tilts to follow the slope of the snow under it (1 = sits flush).")]
        [Range(0f, 1f)] public float followSlope = 0.6f;
        [Tooltip("Of that, how much front to back.")]
        [Range(0f, 1f)] public float followSlopeDepth = 0.1f;

        [Header("Exit")]
        [Range(0.1f, 2f)] public float exitGravityPx = 0.45f;
        [Tooltip("It tips forward this far as it falls away, degrees.")]
        public float exitTipDeg = 28f;
        [Tooltip("Frames after its exit frame by which it's off the bottom of the frame (not drawn after).")]
        public int exitFrames = 40;

        [Header("Snow")]
        [Tooltip("The dent under the box is this much smaller than the box, px, so the step at its edge (one pile cell " +
                 "wide) is hidden inside the box.")]
        public float carveInsetPx = 4f;
        [Tooltip("Snow pushed up round the box, px.")]
        public float lipHeightPx = 2.5f;
        public float lipWidthPx = 16f;
        [Tooltip("Ripple that runs out through the snow on impact, px.")]
        public float rippleHeightPx = 3f;
        public float rippleWavelengthPx = 16f;
        [Tooltip("px / frame.")]
        public float rippleSpeedPx = 2.2f;
        [Tooltip("Frames for the ripple to die down.")]
        public float rippleDecay = 8f;

        [Header("Look")]
        [Range(0f, 3f)] public float specular = 1.3f;
        [Range(8f, 512f)] public float glossPower = 140f;
        [Range(0f, 1f)] public float sheen = 0.25f;
        [Tooltip("Fake reflection of the sky and snow in the foil.")]
        [Range(0f, 2f)] public float reflection = 0.75f;
        [Tooltip("Crinkle in the foil (breaks the highlight into glints).")]
        [Range(0f, 1f)] public float crinkle = 0.35f;
        public float crinkleScalePx = 4.5f;
        [Tooltip("Satin highlight along the ribbon.")]
        [Range(0f, 2f)] public float satin = 0.7f;
        [Range(2f, 128f)] public float satinPower = 18f;
        [Tooltip("Blue occlusion on the box just above the snow, px.")]
        public float contactPx = 9f;
        [Range(0.5f, 1.2f)] public float exposure = 0.95f;

        [Header("Mesh")]
        public float bevelPx = 2.2f;
        [Range(1, 6)] public int bevelSteps = 3;
        [Tooltip("Ribbon width as a fraction of the box's smaller side (before bowScale).")]
        [Range(0.05f, 0.4f)] public float ribbonWidth = 0.16f;
        public float ribbonThickPx = 1f;
        [Range(0, 6)] public int bowLoops = 2;
        [Tooltip("Loop length as a fraction of the box width.")]
        [Range(0.1f, 0.6f)] public float loopLength = 0.3f;
        [Range(0.1f, 1f)] public float loopFat = 0.42f;
        [Range(0f, 80f)] public float loopRiseDeg = 32f;
        public float loopDroopPx = 2.5f;
        public float loopCurlPx = 4f;
        [Tooltip("Tail length down the front face, as a fraction of the box height.")]
        [Range(0f, 0.8f)] public float tailLength = 0.3f;
        [Range(0f, 60f)] public float tailSpreadDeg = 28f;
        public float notchPx = 3.5f;
        [Range(6, 40)] public int bowSegments = 18;

        GiftMesh.Data[] m_Local;
        int m_MeshHash;
        Mesh m_Mesh;
        int m_Frame;
        MaterialPropertyBlock m_Mpb;
        readonly List<Vector3> m_V = new List<Vector3>(), m_N = new List<Vector3>();
        readonly List<Vector4> m_Tan = new List<Vector4>();
        readonly List<Vector4> m_U0 = new List<Vector4>(), m_U1 = new List<Vector4>(), m_U2 = new List<Vector4>(),
            m_U3 = new List<Vector4>(), m_U4 = new List<Vector4>(), m_U5 = new List<Vector4>();
        readonly List<int> m_T = new List<int>();

        static readonly int k_Ppu = Shader.PropertyToID("_GiftPPU");
        static readonly int k_HeightTex = Shader.PropertyToID("_GiftHeightTex");
        static readonly int k_HeightST = Shader.PropertyToID("_GiftHeightST");
        static readonly int k_HeightSize = Shader.PropertyToID("_GiftHeightSize");
        static readonly int k_Shine = Shader.PropertyToID("_GiftShine");   // specular, gloss, sheen, reflection
        static readonly int k_Foil = Shader.PropertyToID("_GiftFoil");     // crinkle, crinkle px, satin, satin power
        static readonly int k_Misc = Shader.PropertyToID("_GiftMisc");     // contact px, exposure

        float Ppu => profile ? profile.pixelsPerUnit : 100f;
        int Marker(string n, int fallback) => profile && !string.IsNullOrEmpty(n) ? profile.timing.GetFrameOr(n, fallback) : fallback;
        public int DropFrame => Marker(dropMarker, dropFrame);
        public int ExitFrame => Marker(exitMarker, exitFrame);
        int ImpactOf(int i) => DropFrame + gifts[i].dropOffset;
        int ExitOf(int i) => ExitFrame + gifts[i].exitOffset;
        int MeltStart => pile ? pile.MeltStart : 727;
        int FullFrame => pile ? pile.FullFrame : 690;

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
                if (pile && pile.isActiveAndEnabled) pile.Apply(m_Frame); // dents
            };
#endif
        }

        public void ApplyFrame(in OverlayFrameContext ctx)
        {
            if (!profile) profile = ctx.profile;
            Apply(ctx.frame);
        }

        // ---------------------------------------------------------------- mesh

        GiftMesh.Settings MeshSettings(Gift g)
        {
            float s = Mathf.Max(0.1f, g.bowScale);
            float small = Mathf.Min(g.sizePx.x, g.sizePx.z);
            return new GiftMesh.Settings
            {
                sizePx = g.sizePx, bevelPx = bevelPx, bevelSteps = bevelSteps,
                ribbonHalfPx = 0.5f * ribbonWidth * small * s, ribbonThickPx = ribbonThickPx,
                loops = bowLoops, loopLenPx = loopLength * g.sizePx.x * s, loopFat = loopFat, loopRiseDeg = loopRiseDeg,
                loopDroopPx = loopDroopPx * s, loopCurlPx = loopCurlPx * s,
                tailLenPx = tailLength * g.sizePx.y * s, tailSpreadDeg = tailSpreadDeg, notchPx = notchPx * s,
                segments = bowSegments,
            };
        }

        int MeshHash()
        {
            unchecked
            {
                int h = 17;
                foreach (var v in new[] { bevelPx, bevelSteps, ribbonWidth, ribbonThickPx, bowLoops, loopLength, loopFat,
                             loopRiseDeg, loopDroopPx, loopCurlPx, tailLength, tailSpreadDeg, notchPx, bowSegments })
                    h = h * 31 + v.GetHashCode();
                foreach (var g in gifts) h = (h * 31 + g.sizePx.GetHashCode()) * 31 + g.bowScale.GetHashCode();
                return h;
            }
        }

        void EnsureMesh()
        {
            int h = MeshHash();
            if (m_Local != null && m_Local.Length == gifts.Count && h == m_MeshHash && m_Mesh) return;
            m_Local = new GiftMesh.Data[gifts.Count];
            for (int i = 0; i < gifts.Count; i++) m_Local[i] = GiftMesh.Build(MeshSettings(gifts[i]));
            if (!m_Mesh)
            {
                m_Mesh = new Mesh { name = "Gifts", hideFlags = HideFlags.HideAndDontSave };
                m_Mesh.MarkDynamic();
            }
            m_MeshHash = h;
        }

        // ---------------------------------------------------------------- the snow under a gift

        Quaternion Yaw(Gift g) => Quaternion.Euler(0f, g.yawDeg, 0f);

        /// <summary>Mean snow height (px) under the box's footprint at a frame (pile growth/melt, no dents).</summary>
        float SurfacePx(Gift g, int frame, out Vector3 normal)
        {
            normal = Vector3.up;
            if (!pile) return 0f;
            float d = pile.DepthPx;
            float z = g.depth * d;
            var yaw = Yaw(g);
            var ax = yaw * new Vector3(0.35f * g.sizePx.x, 0f, 0f);
            var az = yaw * new Vector3(0f, 0f, 0.35f * g.sizePx.z);
            float H(Vector3 o) => pile.SampleHeightPx(g.xPx + o.x, Mathf.Clamp01((z + o.z) / d), frame);
            float c = H(Vector3.zero), xp = H(ax), xn = H(-ax), zp = H(az), zn = H(-az);
            // Surface normal from the slopes along the box's own axes, in Ground space.
            var gx = ax.normalized * (2f * ax.magnitude) + Vector3.up * (xp - xn);
            var gz = az.normalized * (2f * az.magnitude) + Vector3.up * (zp - zn);
            normal = Vector3.Cross(gz, gx).normalized;
            if (normal.y < 0f) normal = -normal;
            return (2f * c + xp + xn + zp + zn) / 6f;
        }

        /// <summary>Height of the gift's bottom (px, Ground space) when it's at rest (no plop) at a frame, and the
        /// surface normal it settles to. Before the melt it's fixed: buryPx under the fully grown snow (the gifts land
        /// once the pile has about finished growing, so they never ride it up). In the melt it rides the snow down.</summary>
        float RestBottomPx(int i, int frame, out Vector3 normal)
        {
            var g = gifts[i];
            if (frame >= MeltStart)
            {
                // Buried as deep as before while there's snow, sitting on the ground when not.
                float s = SeatPx(g, frame, out normal);
                float bury = g.buryPx * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s / Mathf.Max(1f, 2.5f * g.buryPx)));
                return s - bury;
            }
            return SeatPx(g, FullFrame, out normal) - g.buryPx;
        }

        /// <summary>The snow height the gift sits at: along its front face (just inside it). The front face is what's
        /// seen, so it's tucked into the snow there; place the gift so the front face is on the drift's crest, where
        /// the snow is flattest, and nothing in front hides it.</summary>
        float SeatPx(Gift g, int frame, out Vector3 normal)
        {
            SurfacePx(g, frame, out normal);
            if (!pile) return 0f;
            float d = pile.DepthPx;
            var yaw = Yaw(g);
            float sum = 0f;
            for (int k = -1; k <= 1; k++)
            {
                var o = yaw * new Vector3(0.35f * k * g.sizePx.x, 0f, -0.5f * g.sizePx.z + 3f);
                sum += pile.SampleHeightPx(g.xPx + o.x, Mathf.Clamp01((g.depth * d + o.z) / d), frame);
            }
            return sum / 3f;
        }

        // ---------------------------------------------------------------- motion (pure functions of the frame)

        static float Hash(uint s, float k) { float n = Mathf.Sin(s * 12.9898f + k * 78.233f) * 43758.5453f; return n - Mathf.Floor(n); }

        Vector3 GroundDown => transform.parent ? transform.parent.InverseTransformDirection(Vector3.down).normalized : Vector3.down;
        Vector3 GroundRight => transform.parent ? transform.parent.InverseTransformDirection(Vector3.right).normalized : Vector3.right;

        /// <summary>Screen y (px, top-left) of a Ground-space point (px).</summary>
        float ScreenY(Vector3 groundPx)
        {
            var w = transform.TransformPoint(groundPx / Ppu);
            return profile ? profile.Pixels.ToPixel(w).y : 0f;
        }

        /// <summary>How far (px) gift i falls, from just above the top of the frame to its impact.</summary>
        float FallDistPx(int i)
        {
            var g = gifts[i];
            var basePos = new Vector3(g.xPx, RestBottomPx(i, ImpactOf(i), out _), g.depth * (pile ? pile.DepthPx : 120f));
            return Mathf.Max(10f, ScreenY(basePos) + g.sizePx.magnitude + 30f);
        }

        /// <summary>Frames gift i is in the air: it enters at entrySpeedPx and speeds up under gravity.</summary>
        float FallFrames(int i)
        {
            float g = Mathf.Max(0.05f, gravityPx), v0 = Mathf.Max(0f, entrySpeedPx), h = FallDistPx(i);
            return (-v0 + Mathf.Sqrt(v0 * v0 + 2f * g * h)) / g;
        }

        /// <summary>
        /// Gift space (px) to Ground space (px) at a frame. visible = false before it enters the frame and after it
        /// has fallen out. landed: it's touching the snow (dents apply). tImpact: frames since impact.
        /// </summary>
        Matrix4x4 Pose(int i, int frame, out bool visible, out bool landed, out float sinceImpact, out float sinceExit)
        {
            var g = gifts[i];
            int impact = ImpactOf(i), exit = ExitOf(i);
            sinceImpact = frame - impact;
            sinceExit = frame - exit;
            visible = true; landed = frame >= impact && frame < exit + exitFrames;
            float depthPx = pile ? pile.DepthPx : 120f;

            int poseFrame = Mathf.Min(frame, exit);
            float bottom = RestBottomPx(i, Mathf.Max(poseFrame, impact), out var surfN);
            // Follows the snow's slope along the pile, much less front to back (behind the crest the snow falls away
            // and would tip the top out of sight).
            var follow = new Vector3(surfN.x * followSlope, surfN.y, surfN.z * followSlope * followSlopeDepth).normalized;
            var restTilt = Quaternion.FromToRotation(Vector3.up, follow);
            var rest = restTilt * Quaternion.Euler(-g.pitchDeg, 0f, -g.rollDeg) * Yaw(g);
            var pos = new Vector3(g.xPx, bottom, g.depth * depthPx);

            // Rock axis: horizontal, seeded per gift.
            float ra = Hash(g.seed, 1f) * Mathf.PI * 2f;
            var rockAxis = new Vector3(Mathf.Cos(ra), 0f, Mathf.Sin(ra));
            float tilt = 0f, spinY = 0f, pivotY = 0f;
            var offset = Vector3.zero;

            if (frame < impact)
            {
                // Falling: gravity from above the frame, tumbling about the rock axis, unwinding to landTilt at impact.
                // Height above the impact point: it enters the top at entrySpeed and accelerates all the way down.
                float fall = FallFrames(i);
                float tau = impact - frame;
                if (tau > fall) { visible = false; return Matrix4x4.identity; }
                float u = tau / fall;
                float t = fall - tau; // frames since it entered
                float above = FallDistPx(i) - entrySpeedPx * t - 0.5f * gravityPx * t * t;
                offset = -GroundDown * Mathf.Max(0f, above) + GroundRight * (g.driftPx * u);
                tilt = landTiltDeg + g.tumbleDeg * u;
                spinY = fallYawDeg * u * (Hash(g.seed, 2f) < 0.5f ? -1f : 1f);
                pivotY = g.sizePx.y * 0.5f * Mathf.Clamp01(tau / 6f); // spins about its middle in the air
            }
            else if (frame < exit)
            {
                float t = frame - impact;
                if (t < settleFrames)
                {
                    float taper = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(settleFrames * 0.55f, settleFrames, t));
                    // Plop: punches into the snow, springs back a little over rest, settles.
                    float w = Mathf.PI / Mathf.Max(1f, plopFrames);
                    float peak = PlopPeak(w);
                    float sink = plopPx * Mathf.Exp(-t / plopDecay) * Mathf.Sin(w * t) / peak;
                    offset = Vector3.down * (sink * taper);
                    // Rocks the leftover tilt out onto its base.
                    tilt = landTiltDeg * Mathf.Exp(-t / rockDecay) * Mathf.Cos(2f * Mathf.PI * t / rockPeriod) * taper;
                }
            }
            else
            {
                // Falls away: from its pose at the exit frame, tipping forward.
                float tau = frame - exit;
                if (tau >= exitFrames) { visible = false; return Matrix4x4.identity; }
                offset = GroundDown * (0.5f * exitGravityPx * tau * tau);
                tilt = 0f;
                var tip = Quaternion.AngleAxis(exitTipDeg * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tau / 18f)), Vector3.left);
                var pv = new Vector3(0f, 0f, -0.5f * g.sizePx.z); // front-bottom edge
                return Matrix4x4.Translate(pos + offset) * Matrix4x4.Rotate(rest)
                       * Matrix4x4.Translate(pv) * Matrix4x4.Rotate(tip) * Matrix4x4.Translate(-pv);
            }

            var dyn = Quaternion.AngleAxis(tilt, rockAxis) * Quaternion.AngleAxis(spinY, Vector3.up);
            var pivot = rest * new Vector3(0f, pivotY, 0f);
            return Matrix4x4.Translate(pos + offset + pivot) * Matrix4x4.Rotate(dyn) * Matrix4x4.Translate(-pivot) * Matrix4x4.Rotate(rest);
        }

        float PlopPeak(float w)
        {
            float best = 1e-3f;
            for (float t = 0f; t <= Mathf.PI / w; t += 0.05f) best = Mathf.Max(best, Mathf.Exp(-t / plopDecay) * Mathf.Sin(w * t));
            return best;
        }

        // ---------------------------------------------------------------- ISnowPileDeformer

        public void Deform(int frame, SnowPileField f)
        {
            if (!isActiveAndEnabled || gifts.Count == 0) return;
            for (int i = 0; i < gifts.Count; i++)
            {
                var g = gifts[i];
                var m = Pose(i, frame, out bool visible, out bool landed, out float tImp, out float tExit);
                if (!visible || !landed) continue;
                var inv = m.inverse;
                var p0 = m.MultiplyPoint3x4(Vector3.zero);
                var up = m.MultiplyVector(Vector3.up).normalized;
                if (up.y < 0.2f) continue;
                float hw = 0.5f * g.sizePx.x - carveInsetPx, hd = 0.5f * g.sizePx.z - carveInsetPx;
                float cr = Mathf.Min(bevelPx, Mathf.Min(hw, hd));
                float reach = Mathf.Sqrt(hw * hw + hd * hd) + lipWidthPx + rippleSpeedPx * rippleDecay * 3f;

                float lipAmt = lipHeightPx * Mathf.SmoothStep(0f, 1f, tImp / 4f) * (1f - Mathf.SmoothStep(0f, 1f, tExit / 10f));
                float ripAmp = tImp < rippleDecay * 5f ? rippleHeightPx * Mathf.Exp(-tImp / rippleDecay) : 0f;
                float front = rippleSpeedPx * tImp;

                int ix0 = Mathf.Max(0, Mathf.FloorToInt((p0.x - reach - f.X0Px) / (f.X1Px - f.X0Px) * (f.Nx - 1)));
                int ix1 = Mathf.Min(f.Nx - 1, Mathf.CeilToInt((p0.x + reach - f.X0Px) / (f.X1Px - f.X0Px) * (f.Nx - 1)));
                for (int iz = 0; iz < f.Nz; iz++)
                {
                    float z = f.ZAt(iz);
                    if (Mathf.Abs(z - p0.z) > reach) continue;
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        int k = iz * f.Nx + ix;
                        float h = f.heights[k];
                        if (h <= 0f) continue;
                        float x = f.XAt(ix);
                        // The box's bottom plane over this point, and where that is in the box's own space.
                        float yb = p0.y - (up.x * (x - p0.x) + up.z * (z - p0.z)) / up.y;
                        var lp = inv.MultiplyPoint3x4(new Vector3(x, yb, z));
                        float qx = Mathf.Abs(lp.x) - (hw - cr), qz = Mathf.Abs(lp.z) - (hd - cr);
                        float sd = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qz, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qz), 0f) - cr;
                        if (sd < 0f)
                        {
                            h = Mathf.Min(h, yb); // no snow inside the box
                        }
                        else
                        {
                            float thin = Mathf.Clamp01(h / 15f); // only where there's snow to push about
                            float u = sd / Mathf.Max(1f, lipWidthPx);
                            float bump = Mathf.Exp(-((u - 0.35f) / 0.4f) * ((u - 0.35f) / 0.4f));
                            h += lipAmt * bump * thin;
                            if (ripAmp > 0.01f && sd < front)
                            {
                                float wv = Mathf.Sin(2f * Mathf.PI * (front - sd) / Mathf.Max(2f, rippleWavelengthPx));
                                float env = Mathf.Exp(-sd / 40f) * Mathf.SmoothStep(0f, 1f, (front - sd) / 4f);
                                h += ripAmp * wv * env * thin;
                            }
                        }
                        f.heights[k] = h;
                    }
                }
            }
        }

        // ---------------------------------------------------------------- IPuffSource

        /// <summary>Puff 2i: gift i lands. Puff 2i+1: gift i breaks free in the outro.</summary>
        public bool TryGetPuff(int index, out int frame, out Vector2 pixel)
        {
            frame = 0; pixel = default;
            int i = index / 2;
            if (!profile || i < 0 || i >= gifts.Count) return false;
            var g = gifts[i];
            bool exit = (index & 1) == 1;
            frame = exit ? ExitOf(i) : ImpactOf(i);
            float s = SurfacePx(g, frame, out _);
            var p = new Vector3(g.xPx, s, g.depth * (pile ? pile.DepthPx : 120f) - 0.5f * g.sizePx.z);
            pixel = profile.Pixels.ToPixel(transform.TransformPoint(p / Ppu));
            return true;
        }

        // ---------------------------------------------------------------- frame

        public void Apply(int frame)
        {
            m_Frame = frame;
            var mr = GetComponent<MeshRenderer>();
            if (!mr) return;
            if (!profile || !look || gifts.Count == 0) { mr.enabled = false; return; }
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            EnsureMesh();

            float ppu = Ppu;
            m_V.Clear(); m_N.Clear(); m_Tan.Clear(); m_T.Clear();
            m_U0.Clear(); m_U1.Clear(); m_U2.Clear(); m_U3.Clear(); m_U4.Clear(); m_U5.Clear();
            for (int i = 0; i < gifts.Count; i++)
            {
                var g = gifts[i];
                var m = Pose(i, frame, out bool visible, out _, out _, out _);
                if (!visible) continue;
                var d = m_Local[i];
                var zAxis = m.MultiplyVector(Vector3.forward).normalized;
                float rw = MeshSettings(g).ribbonHalfPx;
                int b = m_V.Count;
                for (int k = 0; k < d.pos.Length; k++)
                {
                    m_V.Add(m.MultiplyPoint3x4(d.pos[k]) / ppu);
                    m_N.Add(m.MultiplyVector(d.nrm[k]).normalized);
                    var t = m.MultiplyVector(d.tan[k]).normalized;
                    m_Tan.Add(new Vector4(t.x, t.y, t.z, 1f));
                    m_U0.Add(d.uv0[k]);
                    m_U1.Add(new Vector4(zAxis.x, zAxis.y, zAxis.z, rw));
                    m_U2.Add(new Vector4(g.paper.r, g.paper.g, g.paper.b, i));
                    m_U3.Add(new Vector4(g.ribbon.r, g.ribbon.g, g.ribbon.b, g.seed % 97));
                    m_U4.Add(new Vector4(0.5f * g.sizePx.x, 0.5f * g.sizePx.z, g.sizePx.y, 2.2f * rw));
                    m_U5.Add(d.nrm[k]);
                }
                foreach (var t in d.tris) m_T.Add(b + t);
            }
            mr.enabled = m_V.Count > 0;
            m_Mesh.Clear();
            if (m_V.Count > 0)
            {
                m_Mesh.indexFormat = m_V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                m_Mesh.SetVertices(m_V);
                m_Mesh.SetNormals(m_N);
                m_Mesh.SetTangents(m_Tan);
                m_Mesh.SetUVs(0, m_U0);
                m_Mesh.SetUVs(1, m_U1);
                m_Mesh.SetUVs(2, m_U2);
                m_Mesh.SetUVs(3, m_U3);
                m_Mesh.SetUVs(4, m_U4);
                m_Mesh.SetUVs(5, m_U5);
                m_Mesh.SetTriangles(m_T, 0);
                m_Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            }
            GetComponent<MeshFilter>().sharedMesh = m_Mesh;

            m_Mpb ??= new MaterialPropertyBlock();
            mr.GetPropertyBlock(m_Mpb);
            look.Apply(m_Mpb);
            m_Mpb.SetFloat(k_Ppu, ppu);
            if (pile)
            {
                m_Mpb.SetTexture(k_HeightTex, pile.HeightTexture);
                m_Mpb.SetVector(k_HeightST, pile.HeightTextureST);
                var tex = pile.HeightTexture;
                m_Mpb.SetVector(k_HeightSize, new Vector4(tex.width, tex.height, 1f, 0f));
            }
            else m_Mpb.SetVector(k_HeightSize, Vector4.zero);
            m_Mpb.SetVector(k_Shine, new Vector4(specular, glossPower, sheen, reflection));
            m_Mpb.SetVector(k_Foil, new Vector4(crinkle, Mathf.Max(1f, crinkleScalePx), satin, satinPower));
            m_Mpb.SetVector(k_Misc, new Vector4(Mathf.Max(0.5f, contactPx), exposure, 0f, 0f));
            mr.SetPropertyBlock(m_Mpb);
        }
    }
}
