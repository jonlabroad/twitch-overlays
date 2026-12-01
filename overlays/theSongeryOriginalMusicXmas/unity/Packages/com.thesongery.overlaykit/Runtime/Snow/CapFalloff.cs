using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Outro: the snow caps break into clumps that fall when the stroke under them unwrites, crumble, and drift away
    /// as powder on the breeze, all gone before reaching the pile. Two of these sit next to the caps: one in
    /// <see cref="Mode.Clumps"/> (shader OverlayKit/SnowClumps), one in <see cref="Mode.Powder"/> (OverlayKit/SnowPowder).
    /// Release frames, which cells hold snow, and the clump pixels themselves are all computed on the GPU from the
    /// same cap field as <see cref="SnowCaps"/>, so the handoff is seamless and follows every cap setting.
    /// The motion settings live on the Clumps one; the Powder one reads them from <see cref="motionSource"/>.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class CapFalloff : MonoBehaviour, IOverlayFrameDriven
    {
        public enum Mode { Clumps, Powder }

        public Mode mode = Mode.Clumps;
        public SnowCaps caps;
        [Tooltip("Powder: the Clumps component whose motion it continues.")]
        public CapFalloff motionSource;

        [Header("Fall (Clumps)")]
        [Tooltip("px / frame^2")]
        public float gravity = 0.11f;
        [Tooltip("Max sideways speed when a clump drops, px / frame.")]
        public float spread = 0.6f;
        [Tooltip("Max upward kick when a clump lets go, px / frame.")]
        public float pop = 0.35f;
        [Tooltip("Max spin, degrees / frame.")]
        public float spinDegrees = 4f;
        [Tooltip("Frames a clump lasts before it has crumbled to powder (it also always crumbles before the pile).")]
        public Vector2 crumbleFrames = new Vector2(16f, 32f);
        [Tooltip("Breeze, px / frame (+ = right). Carries the powder away.")]
        public float wind = 0.9f;
        [Tooltip("Screen y (px, top-left) the falling snow must be gone above: the pile's top, plus a margin.")]
        public float pileTopPx = 362f;

        [Header("Powder")]
        [Range(0, 6)] public int puffsPerClump = 3;
        public Vector2 lifeFrames = new Vector2(34f, 64f);
        [Tooltip("Puff diameter at the end of its life, px.")]
        public Vector2 sizePx = new Vector2(9f, 18f);
        [Range(0f, 1f)] public float opacity = 0.3f;
        [Tooltip("How quickly the puffs slow down into the breeze.")]
        public float drag = 0.05f;
        [Tooltip("Settling speed in the breeze, px / frame.")]
        public float settle = 0.12f;
        [Tooltip("Puffs fade out over this many px above the pile top.")]
        public float fadeAbovePilePx = 16f;

        [Header("End")]
        [Tooltip("Marker: nothing may be visible from this frame on.")]
        public string goneMarker = OverlayTiming.LastShown;

        Mesh m_Mesh;
        int m_MeshHash;
        int m_Frame;
        MaterialPropertyBlock m_Mpb;
        SnowCaps m_Subscribed;

        static readonly int k_FallFrame = Shader.PropertyToID("_FallFrame");
        static readonly int k_Gravity = Shader.PropertyToID("_FallGravity");
        static readonly int k_Spread = Shader.PropertyToID("_FallSpread");
        static readonly int k_Pop = Shader.PropertyToID("_FallPop");
        static readonly int k_Spin = Shader.PropertyToID("_FallSpin");
        static readonly int k_DissolveMin = Shader.PropertyToID("_FallDissolveMin");
        static readonly int k_DissolveMax = Shader.PropertyToID("_FallDissolveMax");
        static readonly int k_Wind = Shader.PropertyToID("_FallWind");
        static readonly int k_PileTop = Shader.PropertyToID("_FallPileTop");
        static readonly int k_Gone = Shader.PropertyToID("_FallGone");
        static readonly int k_Ppu = Shader.PropertyToID("_FallPPU");
        static readonly int k_Mode = Shader.PropertyToID("_PowderMode");
        static readonly int k_LifeMin = Shader.PropertyToID("_PowderLifeMin");
        static readonly int k_LifeMax = Shader.PropertyToID("_PowderLifeMax");
        static readonly int k_SizeMin = Shader.PropertyToID("_PowderSizeMin");
        static readonly int k_SizeMax = Shader.PropertyToID("_PowderSizeMax");
        static readonly int k_Opacity = Shader.PropertyToID("_PowderOpacity");
        static readonly int k_Drag = Shader.PropertyToID("_PowderDrag");
        static readonly int k_Fall = Shader.PropertyToID("_PowderFall");
        static readonly int k_FadeAbove = Shader.PropertyToID("_PowderFadeAbovePile");

        CapFalloff Motion => mode == Mode.Powder && motionSource ? motionSource : this;

        void OnEnable() { Subscribe(); Push(); }

        void OnDisable()
        {
            if (m_Subscribed) m_Subscribed.Pushed -= OnCapsPushed;
            m_Subscribed = null;
            var r = GetComponent<MeshRenderer>();
            if (r) r.SetPropertyBlock(null);
        }

        void OnDestroy()
        {
            if (m_Mesh) { if (Application.isPlaying) Destroy(m_Mesh); else DestroyImmediate(m_Mesh); }
        }

        void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () => { if (this && isActiveAndEnabled) { Subscribe(); Push(); } };
#endif
        }

        void Subscribe()
        {
            if (m_Subscribed == caps) return;
            if (m_Subscribed) m_Subscribed.Pushed -= OnCapsPushed;
            m_Subscribed = caps;
            if (caps) caps.Pushed += OnCapsPushed;
        }

        void OnCapsPushed(SnowCaps c) { if (isActiveAndEnabled) Push(); }

        public void ApplyFrame(in OverlayFrameContext ctx)
        {
            m_Frame = ctx.frame;
            Push();
        }

        void EnsureMesh()
        {
            var rect = caps.CoverRectPx;
            int cs = Mathf.Max(1, caps.clumpCellPx);
            int per = mode == Mode.Powder ? Mathf.Max(0, puffsPerClump) : 1;
            int hash = rect.GetHashCode() * 31 + cs * 7 + per * 13 + (int)mode;
            if (m_Mesh && hash == m_MeshHash) return;

            int cx0 = Mathf.FloorToInt((rect.xMin - cs) / (float)cs), cx1 = Mathf.CeilToInt((rect.xMax + cs) / (float)cs);
            int cy0 = Mathf.FloorToInt(rect.yMin / (float)cs), cy1 = Mathf.CeilToInt(rect.yMax / (float)cs);
            var verts = new List<Vector3>();
            var corner = new List<Vector2>();
            var cell = new List<Vector2>();
            var extra = new List<Vector2>();
            var tris = new List<int>();
            for (int cy = cy0; cy <= cy1; cy++)
            for (int cx = cx0; cx <= cx1; cx++)
            for (int k = 0; k < per; k++)
            {
                int i = verts.Count;
                foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) })
                {
                    verts.Add(Vector3.zero);
                    corner.Add(c);
                    cell.Add(new Vector2(cx, cy));
                    extra.Add(new Vector2(k, 0));
                }
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }

            if (!m_Mesh) m_Mesh = new Mesh { name = "CapFalloff_" + mode, hideFlags = HideFlags.HideAndDontSave };
            m_Mesh.Clear();
            m_Mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m_Mesh.SetVertices(verts);
            m_Mesh.SetUVs(0, corner);
            m_Mesh.SetUVs(1, cell);
            m_Mesh.SetUVs(2, extra);
            m_Mesh.SetTriangles(tris, 0);
            // Vertices are placed in the vertex shader; keep it from ever being culled.
            m_Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            GetComponent<MeshFilter>().sharedMesh = m_Mesh;
            m_MeshHash = hash;
        }

        public void Push()
        {
            var mr = GetComponent<MeshRenderer>();
            if (!mr) return;
            if (!caps || !caps.maps || !caps.look || !caps.profile) { mr.enabled = false; return; }
            mr.enabled = true;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
            EnsureMesh();

            var p = caps.profile;
            var m = Motion;
            m_Mpb ??= new MaterialPropertyBlock();
            mr.GetPropertyBlock(m_Mpb);
            caps.FillShared(m_Mpb, m_Frame, caps.HoldFrame);
            m_Mpb.SetFloat(k_FallFrame, m_Frame);
            m_Mpb.SetFloat(k_Gravity, m.gravity);
            m_Mpb.SetFloat(k_Spread, m.spread);
            m_Mpb.SetFloat(k_Pop, m.pop);
            m_Mpb.SetFloat(k_Spin, m.spinDegrees * Mathf.Deg2Rad);
            m_Mpb.SetFloat(k_DissolveMin, Mathf.Min(m.crumbleFrames.x, m.crumbleFrames.y));
            m_Mpb.SetFloat(k_DissolveMax, Mathf.Max(m.crumbleFrames.x, m.crumbleFrames.y));
            m_Mpb.SetFloat(k_Wind, m.wind);
            m_Mpb.SetFloat(k_PileTop, p.height - m.pileTopPx);
            m_Mpb.SetFloat(k_Gone, p.timing.GetFrameOr(goneMarker, p.LastFrame));
            m_Mpb.SetFloat(k_Ppu, p.pixelsPerUnit);
            m_Mpb.SetFloat(k_Mode, 0f);
            m_Mpb.SetFloat(k_LifeMin, Mathf.Min(lifeFrames.x, lifeFrames.y));
            m_Mpb.SetFloat(k_LifeMax, Mathf.Max(lifeFrames.x, lifeFrames.y));
            m_Mpb.SetFloat(k_SizeMin, Mathf.Min(sizePx.x, sizePx.y));
            m_Mpb.SetFloat(k_SizeMax, Mathf.Max(sizePx.x, sizePx.y));
            m_Mpb.SetFloat(k_Opacity, opacity);
            m_Mpb.SetFloat(k_Drag, drag);
            m_Mpb.SetFloat(k_Fall, settle);
            m_Mpb.SetFloat(k_FadeAbove, fadeAbovePilePx);
            mr.SetPropertyBlock(m_Mpb);
        }
    }
}
