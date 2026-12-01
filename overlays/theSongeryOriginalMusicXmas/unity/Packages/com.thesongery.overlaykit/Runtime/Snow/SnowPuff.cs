using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>Supplies a puff's frame and position (pixel, top-left origin) instead of a timing marker.
    /// Must be a pure function of the source's settings, never of the current frame.</summary>
    public interface IPuffSource
    {
        bool TryGetPuff(int index, out int frame, out Vector2 pixel);
    }

    /// <summary>
    /// A one-off burst of powdery snow at a marker's frame and position (e.g. the crow's feet as it takes off).
    /// Seeded, closed-form motion drawn by OverlayKit/SnowPowder in explicit mode, so it scrubs and re-renders exactly.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SnowPuff : MonoBehaviour, IOverlayFrameDriven
    {
        public OverlayProfile profile;
        public SnowLook look;

        [Header("When / where")]
        [Tooltip("Timing marker with a position (pixel, top-left origin), e.g. crowTakeoff.")]
        public string marker = OverlayTiming.CrowTakeoff;
        [Tooltip("Frames relative to the marker (negative = before: the feet push off before they're clear).")]
        public int frameOffset = -4;
        public Vector2 offsetPx = new Vector2(0f, 2f);
        [Tooltip("Spread of the starting points, px.")]
        public Vector2 sourceSizePx = new Vector2(36f, 6f);
        [Tooltip("Optional: a component implementing IPuffSource that gives the frame and position instead of the marker.")]
        public MonoBehaviour source;
        [Tooltip("Which of the source's puffs this is.")]
        public int sourceIndex;

        [Header("Burst")]
        [Range(0, 200)] public int puffs = 70;
        [Range(0, 60)] public int chunks = 22;
        [Tooltip("Frames over which the burst is emitted.")]
        public int emitFrames = 8;
        [Tooltip("Initial speed, px / frame.")]
        public Vector2 speed = new Vector2(0.6f, 2.2f);
        [Tooltip("Main direction, degrees (0 = right, 90 = up). The crow pushes off down and back.")]
        public float directionDegrees = 250f;
        [Tooltip("Spread around the main direction, degrees.")]
        public float coneDegrees = 120f;
        public Vector2 lifeFrames = new Vector2(30f, 60f);
        [Tooltip("Puff diameter at start and end, px.")]
        public Vector2 sizePx = new Vector2(6f, 28f);
        [Range(0f, 1f)] public float opacity = 0.9f;
        public float drag = 0.09f;
        [Tooltip("Breeze, px / frame.")]
        public float wind = 0.45f;
        public float settle = 0.15f;
        public float gravity = 0.11f;
        public uint seed = 3;

        Mesh m_Mesh;
        int m_Hash;
        int m_Frame;
        MaterialPropertyBlock m_Mpb;

        static readonly int k_FallFrame = Shader.PropertyToID("_FallFrame");
        static readonly int k_Gravity = Shader.PropertyToID("_FallGravity");
        static readonly int k_Wind = Shader.PropertyToID("_FallWind");
        static readonly int k_Gone = Shader.PropertyToID("_FallGone");
        static readonly int k_Ppu = Shader.PropertyToID("_FallPPU");
        static readonly int k_Mode = Shader.PropertyToID("_PowderMode");
        static readonly int k_Fall = Shader.PropertyToID("_PowderFall");

        void OnEnable() { SnowLook.Changed += OnLook; Push(); }
        void OnDisable()
        {
            SnowLook.Changed -= OnLook;
            var r = GetComponent<MeshRenderer>();
            if (r) r.SetPropertyBlock(null);
        }
        void OnDestroy() { if (m_Mesh) { if (Application.isPlaying) Destroy(m_Mesh); else DestroyImmediate(m_Mesh); } }
        void OnLook(SnowLook l) { if (l == look && isActiveAndEnabled) Push(); }

        void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () => { if (this && isActiveAndEnabled) { m_Hash = 0; Push(); } };
#endif
        }

        public void ApplyFrame(in OverlayFrameContext ctx)
        {
            if (!profile) profile = ctx.profile;
            m_Frame = ctx.frame;
            Push();
        }

        bool TryGetSource(out int frame, out Vector2 pixel)
        {
            if (source is IPuffSource src) return src.TryGetPuff(sourceIndex, out frame, out pixel);
            frame = 0; pixel = default;
            if (!profile.timing.TryGetMarker(marker, out var mk) || !mk.hasPosition) return false;
            frame = mk.frame;
            pixel = mk.pixel;
            return true;
        }

        int Hash(int frame, Vector2 pixel)
        {
            unchecked
            {
                int h = 17;
                foreach (var v in new[] { frame, pixel.x, pixel.y, frameOffset, offsetPx.x, offsetPx.y,
                             sourceSizePx.x, sourceSizePx.y, puffs, chunks, emitFrames, speed.x, speed.y, directionDegrees,
                             coneDegrees, lifeFrames.x, lifeFrames.y, sizePx.x, sizePx.y, opacity, drag, seed, profile.height })
                    h = h * 31 + v.GetHashCode();
                return h;
            }
        }

        void Build(int frame, Vector2 pixel)
        {
            var rng = new System.Random((int)seed);
            float R() => (float)rng.NextDouble();
            var center = pixel + offsetPx;
            float start = frame + frameOffset;

            var verts = new List<Vector3>();
            var corner = new List<Vector2>();
            var a = new List<Vector2>();
            var b = new List<Vector2>();
            var c = new List<Vector4>();
            var d = new List<Vector4>();
            var tris = new List<int>();

            void Add(bool chunk)
            {
                var p = center + new Vector2((R() - 0.5f) * sourceSizePx.x, (R() - 0.5f) * sourceSizePx.y);
                float ang = (directionDegrees + (R() - 0.5f) * coneDegrees) * Mathf.Deg2Rad;
                float spd = Mathf.Lerp(speed.x, speed.y, R()) * (chunk ? 0.8f : 1f);
                var v = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd; // y up
                float t0 = start + R() * Mathf.Max(1, emitFrames);
                float life = Mathf.Lerp(lifeFrames.x, lifeFrames.y, R()) * (chunk ? 0.6f : 1f);
                var size = chunk ? new Vector2(3f + 2f * R(), 2f + 2f * R()) : new Vector2(sizePx.x, Mathf.Lerp(sizePx.x, sizePx.y, 0.5f + 0.5f * R()));
                var info = new Vector4(size.x, size.y, chunk ? Mathf.Min(1f, opacity * 1.8f) : opacity * (0.6f + 0.4f * R()), R());
                var motion = new Vector4(v.x, v.y, chunk ? 1f : 0.25f, chunk ? drag * 0.3f : drag);

                int i = verts.Count;
                foreach (var k in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) })
                {
                    verts.Add(Vector3.zero);
                    corner.Add(k);
                    a.Add(new Vector2(p.x, profile.height - p.y)); // y up
                    b.Add(new Vector2(t0, life));
                    c.Add(motion);
                    d.Add(info);
                }
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            for (int i = 0; i < puffs; i++) Add(false);
            for (int i = 0; i < chunks; i++) Add(true);

            if (!m_Mesh) m_Mesh = new Mesh { name = "SnowPuff", hideFlags = HideFlags.HideAndDontSave };
            m_Mesh.Clear();
            m_Mesh.SetVertices(verts);
            m_Mesh.SetUVs(0, corner);
            m_Mesh.SetUVs(1, a);
            m_Mesh.SetUVs(2, b);
            m_Mesh.SetUVs(3, c);
            m_Mesh.SetUVs(4, d);
            m_Mesh.SetTriangles(tris, 0);
            m_Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            GetComponent<MeshFilter>().sharedMesh = m_Mesh;
        }

        public void Push()
        {
            var mr = GetComponent<MeshRenderer>();
            if (!mr) return;
            if (!profile || !look || !TryGetSource(out int frame, out var pixel)) { mr.enabled = false; return; }
            mr.enabled = true;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
            int h = Hash(frame, pixel);
            if (!m_Mesh || h != m_Hash) { Build(frame, pixel); m_Hash = h; }

            m_Mpb ??= new MaterialPropertyBlock();
            mr.GetPropertyBlock(m_Mpb);
            look.Apply(m_Mpb);
            m_Mpb.SetFloat(k_FallFrame, m_Frame);
            m_Mpb.SetFloat(k_Gravity, gravity);
            m_Mpb.SetFloat(k_Wind, wind);
            m_Mpb.SetFloat(k_Gone, profile.timing.GetFrameOr(OverlayTiming.LastShown, profile.LastFrame));
            m_Mpb.SetFloat(k_Ppu, profile.pixelsPerUnit);
            m_Mpb.SetFloat(k_Mode, 1f);
            m_Mpb.SetFloat(k_Fall, settle);
            mr.SetPropertyBlock(m_Mpb);
        }
    }
}
