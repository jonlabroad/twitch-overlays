using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    public enum OverlayPhase { Unknown, Intro, Hold, Outro }

    /// <summary>A frame span. Unset spans are a real state: effects should handle "not known yet".</summary>
    [Serializable]
    public struct FrameRange
    {
        public bool set;
        public int start;
        public int end;

        public FrameRange(int start, int end) { set = true; this.start = start; this.end = end; }

        /// <summary>0 before start, 1 at/after end, linear between. 0 if unset.</summary>
        public float Progress(int frame)
        {
            if (!set) return 0f;
            if (end <= start) return frame >= start ? 1f : 0f;
            return Mathf.Clamp01((frame - start) / (float)(end - start));
        }

        public bool Contains(int frame) => set && frame >= start && frame <= end;
        public override string ToString() => set ? $"{start}-{end}" : "unset";
    }

    /// <summary>A named moment, optionally with a pixel position (top-left origin, base-frame pixels).</summary>
    [Serializable]
    public class FrameMarker
    {
        public string name;
        public bool set;
        public int frame;
        public bool hasPosition;
        public Vector2 pixel;
        [TextArea] public string note;

        public FrameMarker() { }
        public FrameMarker(string name) { this.name = name; }
        public FrameMarker(string name, int frame) { this.name = name; set = true; this.frame = frame; }
    }

    /// <summary>Timing and placement for one glyph of the written name.</summary>
    [Serializable]
    public class LetterTiming
    {
        public string label;
        public FrameRange write;
        public FrameRange unwrite;
        public bool hasBounds;
        [Tooltip("Pixel bounds, top-left origin.")]
        public RectInt pixelBounds;

        public float WriteProgress(int frame) => write.Progress(frame);
        public float UnwriteProgress(int frame) => unwrite.Progress(frame);

        /// <summary>How "present" the letter is: rises with write, falls with unwrite. 1 if neither is set.</summary>
        public float Presence(int frame)
        {
            if (!write.set && !unwrite.set) return 1f;
            float p = write.set ? write.Progress(frame) : 1f;
            if (unwrite.set) p *= 1f - unwrite.Progress(frame);
            return p;
        }

        public bool ContainsPixel(Vector2 px) =>
            hasBounds && px.x >= pixelBounds.xMin && px.x < pixelBounds.xMax &&
            px.y >= pixelBounds.yMin && px.y < pixelBounds.yMax;
    }

    /// <summary>
    /// Named markers + per-letter timings. All values are optional so effects can be built before
    /// the numbers are known; query with TryGet* and fall back gracefully.
    /// </summary>
    [Serializable]
    public class OverlayTiming
    {
        // Built-in marker names.
        public const string NameWriteEnd = "nameWriteEnd";
        public const string CrowLand = "crowLand";
        public const string Hold = "hold";
        public const string OutroStart = "outroStart";
        public const string CrowTakeoff = "crowTakeoff";
        public const string NameUnwriteStart = "nameUnwriteStart";
        /// <summary>The last frame the player shows; it stays on screen after the outro, so effects
        /// must be fully gone by it. Not necessarily the last rendered frame (the base folder can be
        /// one frame longer than what the player plays).</summary>
        public const string LastShown = "lastShown";

        public static readonly string[] BuiltInMarkers =
            { NameWriteEnd, CrowLand, Hold, OutroStart, CrowTakeoff, NameUnwriteStart, LastShown };

        public List<FrameMarker> markers = new List<FrameMarker>();
        public List<LetterTiming> letters = new List<LetterTiming>();

        public IReadOnlyList<LetterTiming> Letters => letters;

        public static OverlayTiming CreateDefault()
        {
            var t = new OverlayTiming();
            t.EnsureBuiltInMarkers();
            return t;
        }

        /// <summary>Adds any missing built-in markers (unset). Never changes existing values.</summary>
        public void EnsureBuiltInMarkers()
        {
            markers ??= new List<FrameMarker>();
            letters ??= new List<LetterTiming>();
            foreach (var n in BuiltInMarkers)
                if (Find(n) == null) markers.Add(new FrameMarker(n));
        }

        public FrameMarker Find(string name)
        {
            if (markers == null) return null;
            foreach (var m in markers)
                if (m != null && string.Equals(m.name, name, StringComparison.Ordinal)) return m;
            return null;
        }

        /// <summary>True only if the marker exists AND is set.</summary>
        public bool TryGetMarker(string name, out FrameMarker marker)
        {
            marker = Find(name);
            return marker != null && marker.set;
        }

        public bool TryGetFrame(string name, out int frame)
        {
            frame = 0;
            if (!TryGetMarker(name, out var m)) return false;
            frame = m.frame;
            return true;
        }

        public int GetFrameOr(string name, int fallback) => TryGetFrame(name, out var f) ? f : fallback;

        public bool TryGetPosition(string name, out Vector2 pixel)
        {
            var m = Find(name);
            pixel = m != null ? m.pixel : default;
            return m != null && m.hasPosition;
        }

        /// <summary>Sets (creating if needed) a marker's frame.</summary>
        public FrameMarker SetFrame(string name, int frame)
        {
            var m = Find(name);
            if (m == null) markers.Add(m = new FrameMarker(name));
            m.set = true;
            m.frame = frame;
            return m;
        }

        /// <summary>The letter whose pixel bounds contain the point, or null.</summary>
        public LetterTiming LetterAt(Vector2 pixel)
        {
            if (letters == null) return null;
            foreach (var l in letters)
                if (l != null && l.ContainsPixel(pixel)) return l;
            return null;
        }

        public OverlayPhase GetPhase(int frame)
        {
            if (!TryGetFrame(Hold, out var hold)) return OverlayPhase.Unknown;
            if (frame < hold) return OverlayPhase.Intro;
            if (frame == hold) return OverlayPhase.Hold;
            return OverlayPhase.Outro;
        }
    }
}
