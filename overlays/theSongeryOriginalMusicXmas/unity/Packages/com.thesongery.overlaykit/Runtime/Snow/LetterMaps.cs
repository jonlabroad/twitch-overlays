using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Data baked from the base sequence by the Letter Map Baker (editor). Snow effects read the textures;
    /// they never look at the base frames themselves.
    ///
    /// All textures are canvas-sized RGBA32 PNGs, imported byte-exact (linear, point, no mips, uncompressed),
    /// in Unity's orientation (row 0 = bottom of the canvas, so uv matches a full-screen quad).
    /// 8-bit because Unity's importer clamps HDR (EXR) to 0..1 in this Gamma-space project.
    /// Bytes (0..255):
    ///   times    R,G  write frame + 1, hi/lo byte   (first frame the pixel is inked; 0 = not ink)
    ///            B,A  unwrite frame + 1, hi/lo byte (last frame the pixel is inked;  0 = not ink)
    ///   letter   R    ink coverage 0..255, taken from the reference frame (the full name, nothing in front)
    ///            G    letter index + 1 into <see cref="letters"/> (0 = not ink)
    ///            B    distance in px from this pixel down to the first solid ink pixel below it
    ///                 (1..maxCapHeightPx; 0 = none in range, or the pixel is solid itself)
    ///            A    outward edge normal x, signed (surface pixels only; 0 elsewhere)
    ///   surface  only on surface pixels (solid ink with empty space directly above); all 0 elsewhere
    ///            R    upwardness of the edge = outward normal y (y up), signed: 1 = flat top, 0 = vertical
    ///            G    free space above the surface in px (up to maxSpaceAbovePx)
    ///            B    distance in px to the left end of this pixel's surface run
    ///            A    distance in px to the right end
    /// Signed values: byte = 1 + round((v * 0.5 + 0.5) * 254), so 0 is free to mean "none".
    /// Write/unwrite frames of pixels the crow hid at the time are filled in from the nearest
    /// trustworthy pixel along the stroke.
    /// </summary>
    [CreateAssetMenu(menuName = "TheSongery/Letter Maps", fileName = "LetterMaps")]
    public class LetterMaps : ScriptableObject
    {
        public int width;
        public int height;

        public Texture2D times;
        public Texture2D letter;
        public Texture2D surface;

        [Header("Bake limits (live settings must stay within these)")]
        public int maxCapHeightPx = 32;
        public int maxSpaceAbovePx = 64;
        [Tooltip("Surface runs break where the edge's upwardness drops below this.")]
        public float minUpwardness = 0.25f;
        [Tooltip("Ink alpha (0..1) at which a pixel counts as solid.")]
        public float solidCoverage = 0.5f;

        [Header("Measured")]
        public List<BakedLetter> letters = new List<BakedLetter>();
        public int writeEnd = -1;
        public int unwriteStart = -1;
        public int unwriteEnd = -1;
        public int crowLand = -1;
        public int crowLeave = -1;
        [Tooltip("Pixel (top-left origin) where the crow's feet are just before they leave the letters.")]
        public Vector2 crowFeetPixel;

        [Header("Provenance")]
        public string sourceFolder;
        public int framesScanned;
        public int referenceFrame;
        public string bakedAtUtc;

        public static readonly int TimesId = Shader.PropertyToID("_LetterTimes");
        public static readonly int LetterId = Shader.PropertyToID("_LetterInfo");
        public static readonly int SurfaceId = Shader.PropertyToID("_LetterSurface");
        public static readonly int TexelId = Shader.PropertyToID("_LetterTexel");

        /// <summary>Binds the textures (and texel size: 1/w, 1/h, w, h) for the snow shaders.</summary>
        public void Bind(MaterialPropertyBlock mpb)
        {
            if (times) mpb.SetTexture(TimesId, times);
            if (letter) mpb.SetTexture(LetterId, letter);
            if (surface) mpb.SetTexture(SurfaceId, surface);
            mpb.SetVector(TexelId, new Vector4(1f / Mathf.Max(1, width), 1f / Mathf.Max(1, height), width, height));
        }

        // ---------------------------------------------------------------- encoding (keep in sync with the shaders)

        public static byte EncodeSigned(float v) =>
            (byte)Mathf.Clamp(1 + Mathf.RoundToInt((Mathf.Clamp(v, -1f, 1f) * 0.5f + 0.5f) * 254f), 1, 255);

        /// <summary>Signed byte back to -1..1 (0 = none, returns 0).</summary>
        public static float DecodeSigned(byte b) => b == 0 ? 0f : ((b - 1) / 254f) * 2f - 1f;

        /// <summary>Frame from a hi/lo byte pair; -1 = none.</summary>
        public static int DecodeFrame(byte hi, byte lo) => ((hi << 8) | lo) - 1;
    }

    [Serializable]
    public class BakedLetter
    {
        public string label;
        public FrameRange write;
        public FrameRange unwrite;
        [Tooltip("Pixel bounds, top-left origin.")]
        public RectInt pixelBounds;
        public int inkPixels;
        [Tooltip("Surface pixels with upwardness >= minUpwardness: how much room this letter has for snow.")]
        public int surfacePixels;
    }
}
