using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Snow caps on top of the letters, drawn by the OverlayKit/SnowCaps shader from baked <see cref="LetterMaps"/>.
    /// A pure function of the frame (no simulation), so scrubbing, partial and full renders always match.
    ///
    /// Timing per pixel: a cap starts growing <see cref="growDelayFrames"/> after the pen writes the stroke under it,
    /// and every cap is full by the <see cref="fullMarker"/> frame, whenever its letter was written, so all letters
    /// end up with about the same amount (± <see cref="letterVariance"/>).
    /// All shape settings are live; heights can't exceed the bake's maxCapHeightPx.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SnowCaps : MonoBehaviour, IOverlayFrameDriven
    {
        public OverlayProfile profile;
        public LetterMaps maps;
        public SnowLook look;

        [Header("Shape")]
        [Tooltip("Cap height on a flat stroke with nothing above it, px (at 1280 wide).")]
        [Range(0f, 32f)] public float thicknessPx = 16f;
        [Tooltip("Width of each snow lump relative to its height. Higher = smoother, wider overhang at stroke ends.")]
        [Range(0.5f, 3f)] public float widthRatio = 1.3f;
        [Tooltip("How far the cap's base tucks down behind the letter, px.")]
        [Range(0f, 6f)] public float sinkPx = 2.5f;
        [Tooltip("Edges flatter than this (1 = flat top, 0 = vertical) hold no snow.")]
        [Range(0f, 0.95f)] public float minUpwardness = 0.5f;
        [Tooltip(">1 = snow thins out faster on slopes.")]
        [Range(0.25f, 4f)] public float slopePower = 1.6f;
        [Tooltip("A cap fills at most this fraction of the free space up to the stroke above.")]
        [Range(0.1f, 1f)] public float spaceFill = 0.6f;
        [Tooltip("Caps thin out over this many px toward the ends of a surface run.")]
        [Range(0f, 48f)] public float endTaperPx = 10f;
        [Tooltip("Height variation along the caps.")]
        [Range(0f, 1f)] public float noiseAmount = 0.35f;
        [Tooltip("Size of the big lumps, px.")]
        [Range(4f, 200f)] public float noiseScalePx = 34f;
        [Tooltip("Random per-letter amount, ± fraction.")]
        [Range(0f, 0.5f)] public float letterVariance = 0.15f;
        public uint seed = 7;
        [Range(0f, 1f)] public float opacity = 1f;

        [Header("Per letter (optional, by letter index)")]
        public List<LetterOverride> letterOverrides = new List<LetterOverride>();

        [Header("Balance (equal snow per letter)")]
        [Tooltip("How far to even out the letters' average cap thickness. Letter shapes differ (long flat tops vs " +
                 "slanted strokes and tight gaps), so without this some letters end up with far less snow. " +
                 "0 = natural, 1 = fully equal (before the random letterVariance).")]
        [Range(0f, 1f)] public float balanceStrength = 0.8f;
        [Tooltip("Measured by Tools > Overlay > Xmas > Balance Snow Caps: the height scale per letter that makes them " +
                 "equal. Re-run after big shape changes.")]
        public List<float> balanceFactors = new List<float>();

        [Header("Timing")]
        [Tooltip("Frames after the pen writes a stroke before snow starts to settle on it.")]
        public int growDelayFrames = 20;
        [Tooltip("Timing marker by which every cap is full.")]
        public string fullMarker = "capsFull";
        [Tooltip("Used if the marker isn't set.")]
        public int fullFrame = 660;
        [Tooltip("Outro: a piece of cap starts to fall this many frames before the stroke under it unwrites.")]
        public int releaseLeadFrames = 4;
        [Tooltip("Outro: size of the clumps the cap breaks into, px.")]
        [Range(3, 16)] public int clumpCellPx = 6;

        [Serializable]
        public class LetterOverride
        {
            public int letterIndex;
            [Range(0f, 2f)] public float heightScale = 1f;
            [Tooltip("Extra frames before this letter's caps start growing (negative = earlier).")]
            public int growOffsetFrames;
        }

        const int MaxLetters = 32;
        MaterialPropertyBlock m_Mpb;
        int m_Frame;
        readonly Vector4[] m_LetterScale = new Vector4[MaxLetters];

        static readonly int k_Rect = Shader.PropertyToID("_CapRect");
        static readonly int k_Frame = Shader.PropertyToID("_CapFrame");
        static readonly int k_Seed = Shader.PropertyToID("_CapSeed");
        static readonly int k_Thickness = Shader.PropertyToID("_CapThickness");
        static readonly int k_Width = Shader.PropertyToID("_CapWidth");
        static readonly int k_Sink = Shader.PropertyToID("_CapSink");
        static readonly int k_MinUp = Shader.PropertyToID("_CapMinUp");
        static readonly int k_SlopePower = Shader.PropertyToID("_CapSlopePower");
        static readonly int k_SpaceFill = Shader.PropertyToID("_CapSpaceFill");
        static readonly int k_EndTaper = Shader.PropertyToID("_CapEndTaper");
        static readonly int k_Noise = Shader.PropertyToID("_CapNoise");
        static readonly int k_NoiseScale = Shader.PropertyToID("_CapNoiseScale");
        static readonly int k_LetterVar = Shader.PropertyToID("_CapLetterVar");
        static readonly int k_GrowDelay = Shader.PropertyToID("_CapGrowDelay");
        static readonly int k_FullFrame = Shader.PropertyToID("_CapFullFrame");
        static readonly int k_ReleaseLead = Shader.PropertyToID("_CapReleaseLead");
        static readonly int k_Reach = Shader.PropertyToID("_CapReach");
        static readonly int k_Opacity = Shader.PropertyToID("_CapOpacity");
        static readonly int k_LetterScale = Shader.PropertyToID("_CapLetterScale");
        static readonly int k_GrowFrame = Shader.PropertyToID("_CapGrowFrame");
        static readonly int k_ReleaseFrom = Shader.PropertyToID("_CapReleaseFrom");
        static readonly int k_Cell = Shader.PropertyToID("_CapCell");
        static readonly int k_Search = Shader.PropertyToID("_CapSearch");

        public int FullFrame => profile ? profile.timing.GetFrameOr(fullMarker, fullFrame) : fullFrame;

        void OnEnable()
        {
            SnowLook.Changed += OnLookChanged;
            Push();
        }

        void OnDisable()
        {
            SnowLook.Changed -= OnLookChanged;
            var r = GetComponent<MeshRenderer>();
            if (r) r.SetPropertyBlock(null);
        }

        void OnValidate()
        {
#if UNITY_EDITOR
            // Transform/mesh changes aren't allowed inside OnValidate; do it on the next editor tick.
            UnityEditor.EditorApplication.delayCall += () => { if (this && isActiveAndEnabled) Push(); };
#endif
        }
        void OnLookChanged(SnowLook l) { if (l == look && isActiveAndEnabled) Push(); }

        public void ApplyFrame(in OverlayFrameContext ctx)
        {
            if (!profile) profile = ctx.profile;
            m_Frame = ctx.frame;
            Push();
        }

        /// <summary>Pixel rect (y up) the quad must cover: every letter plus room for the tallest, widest caps.</summary>
        RectInt CoverRect()
        {
            int xMin = int.MaxValue, yMin = int.MaxValue, xMax = int.MinValue, yMax = int.MinValue;
            foreach (var l in maps.letters)
            {
                if (l.inkPixels == 0) continue;
                xMin = Mathf.Min(xMin, l.pixelBounds.xMin); xMax = Mathf.Max(xMax, l.pixelBounds.xMax);
                yMin = Mathf.Min(yMin, l.pixelBounds.yMin); yMax = Mathf.Max(yMax, l.pixelBounds.yMax);
            }
            if (xMin == int.MaxValue) return new RectInt(0, 0, maps.width, maps.height);
            int reach = Reach + 2, up = maps.maxCapHeightPx + 4;
            // top-left -> y up
            int x0 = Mathf.Max(0, xMin - reach), x1 = Mathf.Min(maps.width, xMax + reach);
            int y0 = Mathf.Max(0, maps.height - yMax - 4), y1 = Mathf.Min(maps.height, maps.height - yMin + up);
            return new RectInt(x0, y0, x1 - x0, y1 - y0);
        }

        int Reach => Mathf.CeilToInt(Mathf.Min(thicknessPx, maps ? maps.maxCapHeightPx : 32) * widthRatio) + 1;

        public void Push()
        {
            var mr = GetComponent<MeshRenderer>();
            var mf = GetComponent<MeshFilter>();
            if (!mr || !maps || !look) { if (mr) mr.enabled = false; return; }
            mr.enabled = true;
            if (!mf.sharedMesh) mf.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

            // Place the quad over the cover rect (world: canvas bottom-left at origin, y up).
            var rect = CoverRect();
            float ppu = profile ? profile.pixelsPerUnit : 100f;
            transform.SetPositionAndRotation(new Vector3((rect.x + rect.width * 0.5f) / ppu, (rect.y + rect.height * 0.5f) / ppu, 0f), Quaternion.identity);
            transform.localScale = new Vector3(rect.width / ppu, rect.height / ppu, 1f);

            m_Mpb ??= new MaterialPropertyBlock();
            mr.GetPropertyBlock(m_Mpb);
            FillShared(m_Mpb, m_Frame, m_Frame);
            m_Mpb.SetVector(k_Rect, new Vector4(rect.xMin, rect.yMin, rect.xMax, rect.yMax));
            mr.SetPropertyBlock(m_Mpb);
            Pushed?.Invoke(this);
        }

        /// <summary>Raised after every Push, so the falling clumps follow live edits.</summary>
        public event Action<SnowCaps> Pushed;

        public int CurrentFrame => m_Frame;
        public RectInt CoverRectPx => CoverRect();
        public int HoldFrame => profile ? profile.timing.GetFrameOr(OverlayTiming.Hold, FullFrame) : FullFrame;

        /// <summary>
        /// Everything SnowCapField.hlsl needs (letter maps, look, shape, timing), for this or another renderer.
        /// growFrame = the frame the cap's size is evaluated at (the falling clumps use the hold frame).
        /// </summary>
        public void FillShared(MaterialPropertyBlock m, int frame, int growFrame)
        {
            maps.Bind(m);
            look.Apply(m);

            for (int i = 0; i < MaxLetters; i++)
            {
                float b = i < balanceFactors.Count && balanceFactors[i] > 0f ? Mathf.Pow(balanceFactors[i], balanceStrength) : 1f;
                m_LetterScale[i] = new Vector4(b, 0f, 0f, 0f);
            }
            foreach (var o in letterOverrides)
                if (o != null && o.letterIndex >= 0 && o.letterIndex < MaxLetters)
                    m_LetterScale[o.letterIndex] = new Vector4(m_LetterScale[o.letterIndex].x * o.heightScale, o.growOffsetFrames, 0f, 0f);

            m.SetFloat(k_Frame, frame);
            m.SetFloat(k_GrowFrame, growFrame);
            m.SetFloat(k_Seed, seed % 9973);
            m.SetFloat(k_Thickness, Mathf.Min(thicknessPx, maps.maxCapHeightPx));
            m.SetFloat(k_Width, widthRatio);
            m.SetFloat(k_Sink, sinkPx);
            m.SetFloat(k_MinUp, Mathf.Max(minUpwardness, maps.minUpwardness));
            m.SetFloat(k_SlopePower, slopePower);
            m.SetFloat(k_SpaceFill, spaceFill);
            m.SetFloat(k_EndTaper, endTaperPx);
            m.SetFloat(k_Noise, noiseAmount);
            m.SetFloat(k_NoiseScale, noiseScalePx);
            m.SetFloat(k_LetterVar, letterVariance);
            m.SetFloat(k_GrowDelay, growDelayFrames);
            m.SetFloat(k_FullFrame, FullFrame);
            m.SetFloat(k_ReleaseLead, releaseLeadFrames);
            m.SetFloat(k_ReleaseFrom, (maps.unwriteStart >= 0 ? maps.unwriteStart : 0) - releaseLeadFrames - 1);
            m.SetFloat(k_Cell, clumpCellPx);
            m.SetInt(k_Search, maps.maxCapHeightPx + clumpCellPx + 4);
            m.SetInt(k_Reach, Reach);
            m.SetFloat(k_Opacity, opacity);
            m.SetVectorArray(k_LetterScale, m_LetterScale);
        }
    }
}
