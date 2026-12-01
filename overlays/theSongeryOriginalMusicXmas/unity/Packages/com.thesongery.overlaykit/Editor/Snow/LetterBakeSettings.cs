using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>Inputs for <see cref="LetterMapBaker"/>. One asset per themed overlay.</summary>
    [CreateAssetMenu(menuName = "TheSongery/Letter Bake Settings", fileName = "LetterBake")]
    public class LetterBakeSettings : ScriptableObject
    {
        [Header("Ink classification")]
        [Tooltip("Colour of the written name in the base frames.")]
        public Color32 inkColor = new Color32(228, 225, 181, 255);
        [Tooltip("Max per-channel difference (0-255) from inkColor for a pixel to count as ink.")]
        [Range(0, 128)] public int colorTolerance = 40;
        [Tooltip("A pixel counts as written once its ink alpha reaches this (0-255).")]
        [Range(1, 255)] public int onAlpha = 128;
        [Tooltip("Non-ink pixels with at least this alpha count as an occluder (the crow).")]
        [Range(1, 255)] public int occluderAlpha = 32;
        [Tooltip("Occluder mask is grown by this many pixels before deciding which ink timings to distrust.")]
        [Range(0, 8)] public int occluderDilatePx = 2;

        [Header("Region")]
        [Tooltip("Pixel rects (top-left origin) that are never ink, e.g. a subtitle that shouldn't get snow.")]
        public List<RectInt> excludeRects = new List<RectInt>();
        [Tooltip("Last frame scanned (inclusive). -1 = the profile's 'lastShown' marker, else its last frame.")]
        public int lastFrame = -1;
        [Tooltip("Frame showing the whole name with nothing in front of it; the letter shape and coverage come from it. " +
                 "-1 = auto: the frame up to the hold with the most ink and no occluder touching the letters. " +
                 "(The crow's light matte fringe makes edge pixels look inked while it passes, so a max over all frames is wrong.)")]
        public int referenceFrame = -1;

        [Header("Letters")]
        [Tooltip("The pen writes one letter after another, so letters are split by write frame, not position " +
                 "(cursive joins letters, and tails like the 'y' sweep back under earlier ones). " +
                 "A pixel belongs to the last letter whose writeStartFrame is <= its write frame. Keep sorted.")]
        public List<LetterCut> letters = new List<LetterCut>();

        [Header("Surfaces")]
        [Tooltip("Upper limit for cap height (px). Live cap settings can't exceed this without a re-bake.")]
        [Range(4, 64)] public int maxCapHeightPx = 32;
        [Range(8, 128)] public int maxSpaceAbovePx = 64;
        [Tooltip("Surface runs break where the edge's upwardness (1 = flat top, 0 = vertical) drops below this.")]
        [Range(0f, 1f)] public float minUpwardness = 0.25f;
        [Tooltip("Ink alpha (0..1) at which a pixel counts as solid.")]
        [Range(0.05f, 0.95f)] public float solidCoverage = 0.5f;

        [Header("Crow contact")]
        [Tooltip("An occluder pixel within this many px of ink counts as touching the letters.")]
        [Range(1, 8)] public int contactRadiusPx = 3;
        [Tooltip("Fewer touching pixels than this counts as no contact.")]
        public int contactMinPixels = 8;
        [Tooltip("Landed = the contact point stays within settleRadiusPx for settleFrames.")]
        public int settleFrames = 20;
        public float settleRadiusPx = 15f;
        [Tooltip("After the hold, only contact within this distance of the hold-frame feet counts (ignores wing tips).")]
        public float leaveRadiusPx = 50f;
        [Tooltip("Left = no contact near the feet for this many frames in a row.")]
        public int leaveFrames = 3;

        [Header("Output")]
        [Tooltip("Debug images, relative to the Unity project root.")]
        public string debugFolder = "../renders/_bake";
    }

    [Serializable]
    public class LetterCut
    {
        public string label;
        public int writeStartFrame;

        public LetterCut() { }
        public LetterCut(string label, int writeStartFrame) { this.label = label; this.writeStartFrame = writeStartFrame; }
    }
}
