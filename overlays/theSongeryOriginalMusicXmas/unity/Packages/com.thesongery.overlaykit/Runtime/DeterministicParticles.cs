using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Drives a ParticleSystem from the overlay clock instead of real time.
    /// The state at frame F is always: restart with a fixed seed at the start frame, simulate the prewarm,
    /// then (F - start) steps of 1/fps. Scrubbing, Timeline playback and the renderer all take exactly that path,
    /// so re-renders are identical.
    ///
    /// Window [start, end): nothing is visible before start or at/after end.
    ///  - Start: a frame, or a timing marker (e.g. "outroStart") + offset.
    ///  - Prewarm: simulate this many frames before start, so the effect is already in full swing
    ///    (e.g. snow covering the whole canvas instead of trickling in from the top).
    ///  - Fade in over N frames from start.
    ///  - End: a frame or a timing marker (e.g. "hold" = gone by the hold frame); default the last frame.
    ///      FadeOut: keep emitting, then fade everything to 0 opacity over N frames, reaching 0 at end.
    ///      LetClear: stop emitting early enough that the longest-lived particle has died by end.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(ParticleSystem))]
    public class DeterministicParticles : MonoBehaviour, IOverlayFrameDriven
    {
        public enum EndMode { FadeOut, LetClear }

        public uint seed = 1;

        [Header("Start")]
        [Tooltip("Frame at which the effect starts (used when no start marker is set).")]
        public int startFrame = 0;
        [Tooltip("Optional timing marker to start at (e.g. 'outroStart'). Falls back to startFrame if unset.")]
        public string startMarker = "";
        public int startOffsetFrames = 0;
        [Tooltip("Frames simulated before the start frame so the effect is already in full swing when it appears.")]
        public int prewarmFrames = 0;
        [Tooltip("Fade in over this many frames: opacity is 0 on the start frame and 1 this many frames later. 0 = pop in.")]
        public int fadeInFrames = 0;

        [Header("End")]
        [Tooltip("Optional timing marker the effect must be gone by (e.g. 'hold'). Falls back to endFrame if unset.")]
        public string endMarker = "";
        public int endOffsetFrames = 0;
        [Tooltip("First frame with nothing visible (used when no end marker is set). -1 = last frame of the sequence.")]
        public int endFrame = -1;
        public EndMode endMode = EndMode.FadeOut;
        [Tooltip("FadeOut: opacity goes 1 -> 0 over this many frames, reaching 0 at the end frame.")]
        public int fadeOutFrames = 30;
        [Tooltip("LetClear: extra frames of safety after the longest particle lifetime.")]
        public int marginFrames = 6;

        ParticleSystem m_Ps;
        ParticleSystemRenderer m_Renderer;
        MaterialPropertyBlock m_Mpb;
        int m_LastFrame = int.MinValue;
        int m_ConfiguredStart = int.MinValue;
        int m_ConfiguredEmitEnd = int.MinValue;
        static readonly int k_Opacity = Shader.PropertyToID("_Opacity");

        public ParticleSystem System => m_Ps ? m_Ps : m_Ps = GetComponent<ParticleSystem>();

        void OnEnable() { Invalidate(); }
        void OnValidate() { Invalidate(); }

        void OnDisable()
        {
            if (m_Renderer) m_Renderer.SetPropertyBlock(null);
        }

        public void Invalidate()
        {
            m_LastFrame = int.MinValue;
            m_ConfiguredStart = int.MinValue;
            m_ConfiguredEmitEnd = int.MinValue;
        }

        // ------------------------------------------------------------ window

        public int ComputeStartFrame(OverlayProfile profile)
        {
            if (!string.IsNullOrEmpty(startMarker) && profile.timing.TryGetFrame(startMarker, out var m))
                return m + startOffsetFrames;
            return startFrame;
        }

        /// <summary>First frame where nothing is visible.</summary>
        public int ComputeEndFrame(OverlayProfile profile)
        {
            if (!string.IsNullOrEmpty(endMarker) && profile.timing.TryGetFrame(endMarker, out var m))
                return m + endOffsetFrames;
            return endFrame >= 0 ? endFrame : profile.LastFrame;
        }

        /// <summary>Last frame that emits.</summary>
        public int ComputeEmitEndFrame(OverlayProfile profile)
        {
            int start = ComputeStartFrame(profile);
            int end = ComputeEndFrame(profile);
            if (endMode == EndMode.FadeOut) return Mathf.Max(start, end - 1);
            int lifeFrames = Mathf.CeilToInt(System.main.startLifetime.constantMax * profile.fps);
            return Mathf.Max(start, end - lifeFrames - marginFrames);
        }

        /// <summary>Overall opacity at a frame (fade in x fade out; 0 outside the window).</summary>
        public float OpacityAt(OverlayProfile profile, int frame)
        {
            int start = ComputeStartFrame(profile);
            int end = ComputeEndFrame(profile);
            if (frame < start || frame >= end) return 0f;
            float a = 1f;
            // Fade in: exactly 0 on the start frame (so an idle frame 0 is blank), 1 after fadeInFrames.
            if (fadeInFrames > 0) a *= Mathf.Clamp01((frame - start) / (float)fadeInFrames);
            if (endMode == EndMode.FadeOut && fadeOutFrames > 0) a *= Mathf.Clamp01((end - frame) / (float)(fadeOutFrames + 1));
            return a;
        }

        // ------------------------------------------------------------ simulation

        void Configure(OverlayProfile profile, int start, int emitEnd)
        {
            var ps = System;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = seed;
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            // Emission runs from (start - prewarm) through emitEnd.
            main.duration = Mathf.Clamp((emitEnd - start + 1 + Mathf.Max(0, prewarmFrames)) / (float)profile.fps, 0.05f, 100000f);
            m_ConfiguredStart = start;
            m_ConfiguredEmitEnd = emitEnd;
            m_LastFrame = int.MinValue;
        }

        public void ApplyFrame(in OverlayFrameContext ctx)
        {
            var ps = System;
            if (!ps) return;

            int start = ComputeStartFrame(ctx.profile);
            int emitEnd = ComputeEmitEndFrame(ctx.profile);
            if (start != m_ConfiguredStart || emitEnd != m_ConfiguredEmitEnd) Configure(ctx.profile, start, emitEnd);

            ApplyOpacity(OpacityAt(ctx.profile, ctx.frame));

            int f = ctx.frame;
            if (f == m_LastFrame) return;
            float dt = ctx.DeltaTime;

            if (f < start)
            {
                ps.Simulate(0f, true, true, false);
                ps.Clear(true);
                m_LastFrame = f;
                return;
            }

            if (m_LastFrame < start || f < m_LastFrame)
            {
                // Restart from the seed, prewarm, then step forward one frame at a time.
                ps.Simulate(0f, true, true, false);
                for (int i = 0; i < prewarmFrames; i++) ps.Simulate(dt, true, false, false);
                m_LastFrame = start;
            }

            for (int i = m_LastFrame; i < f; i++)
                ps.Simulate(dt, true, false, false);
            m_LastFrame = f;
        }

        void ApplyOpacity(float opacity)
        {
            if (!m_Renderer) m_Renderer = GetComponent<ParticleSystemRenderer>();
            if (!m_Renderer) return;
            m_Mpb ??= new MaterialPropertyBlock();
            m_Renderer.GetPropertyBlock(m_Mpb);
            m_Mpb.SetFloat(k_Opacity, opacity);
            m_Renderer.SetPropertyBlock(m_Mpb); // opacity 0 renders exactly (0,0,0,0)
        }
    }
}
