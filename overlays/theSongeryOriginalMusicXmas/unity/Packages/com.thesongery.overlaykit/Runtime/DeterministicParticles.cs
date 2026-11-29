using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Drives a ParticleSystem from the overlay clock instead of real time.
    /// The state at frame F is always: restart with a fixed seed at startFrame, then (F - startFrame) steps of 1/fps.
    /// Scrubbing, Timeline playback and the renderer all take exactly that path, so re-renders are identical.
    ///
    /// Emission can be tied to a timing marker: e.g. stop emitting early enough that every particle has
    /// died (or left the canvas) before the "hold" frame, so nothing is frozen mid-air during the song.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(ParticleSystem))]
    public class DeterministicParticles : MonoBehaviour, IOverlayFrameDriven
    {
        public uint seed = 1;
        [Tooltip("Frame at which the system starts (restarts) simulating.")]
        public int startFrame = 0;

        [Header("Emission window")]
        [Tooltip("If >= 0, emission stops at this frame. Overrides the marker.")]
        public int emitEndFrame = -1;
        [Tooltip("Timing marker to finish before (e.g. 'hold'). Empty = emit for the whole sequence.")]
        public string finishBeforeMarker = OverlayTiming.Hold;
        [Tooltip("Stop emitting early enough that the longest-lived particle dies before the marker.")]
        public bool clearBeforeMarker = true;
        public int marginFrames = 6;

        ParticleSystem m_Ps;
        int m_LastFrame = int.MinValue;
        int m_ConfiguredEmitEnd = int.MinValue;

        public ParticleSystem System => m_Ps ? m_Ps : m_Ps = GetComponent<ParticleSystem>();

        void OnEnable() { Invalidate(); }
        void OnValidate() { Invalidate(); }

        public void Invalidate()
        {
            m_LastFrame = int.MinValue;
            m_ConfiguredEmitEnd = int.MinValue;
        }

        /// <summary>The last frame that emits, given the current profile timing.</summary>
        public int ComputeEmitEndFrame(OverlayProfile profile)
        {
            if (emitEndFrame >= 0) return emitEndFrame;
            if (string.IsNullOrEmpty(finishBeforeMarker) || !profile.timing.TryGetFrame(finishBeforeMarker, out var marker))
                return profile.LastFrame;
            if (!clearBeforeMarker) return marker;
            int lifeFrames = Mathf.CeilToInt(System.main.startLifetime.constantMax * profile.fps);
            return Mathf.Max(startFrame, marker - lifeFrames - marginFrames);
        }

        void Configure(OverlayProfile profile, int emitEnd)
        {
            var ps = System;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = seed;
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = Mathf.Clamp((emitEnd - startFrame + 1) / (float)profile.fps, 0.05f, 100000f);
            m_ConfiguredEmitEnd = emitEnd;
            m_LastFrame = int.MinValue;
        }

        public void ApplyFrame(in OverlayFrameContext ctx)
        {
            var ps = System;
            if (!ps) return;

            int emitEnd = ComputeEmitEndFrame(ctx.profile);
            if (emitEnd != m_ConfiguredEmitEnd) Configure(ctx.profile, emitEnd);

            int f = ctx.frame;
            if (f == m_LastFrame) return;
            float dt = ctx.DeltaTime;

            if (f < startFrame)
            {
                ps.Simulate(0f, true, true, false);
                ps.Clear(true);
                m_LastFrame = f;
                return;
            }

            if (m_LastFrame < startFrame || f < m_LastFrame)
            {
                // Restart from the seed and step forward one frame at a time.
                ps.Simulate(0f, true, true, false);
                m_LastFrame = startFrame;
            }

            for (int i = m_LastFrame; i < f; i++)
                ps.Simulate(dt, true, false, false);
            m_LastFrame = f;
        }
    }
}
