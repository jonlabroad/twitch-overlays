using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Converts between base-frame pixels (top-left origin, y down, like Resolve / image editors)
    /// and Unity world space (bottom-left of the canvas at world origin, y up).
    /// Pixel (0,0) is the top-left corner of the top-left pixel; its center is (0.5, 0.5).
    /// </summary>
    public readonly struct PixelSpace
    {
        public readonly int width;
        public readonly int height;
        public readonly float pixelsPerUnit;

        public PixelSpace(int width, int height, float pixelsPerUnit)
        {
            this.width = width;
            this.height = height;
            this.pixelsPerUnit = pixelsPerUnit;
        }

        public float UnitsPerPixel => 1f / pixelsPerUnit;
        public Vector2 WorldSize => new Vector2(width / pixelsPerUnit, height / pixelsPerUnit);
        public Vector3 WorldCenter => new Vector3(width * 0.5f / pixelsPerUnit, height * 0.5f / pixelsPerUnit, 0f);
        public float OrthographicSize => height * 0.5f / pixelsPerUnit;

        public Vector3 ToWorld(Vector2 pixel, float z = 0f) =>
            new Vector3(pixel.x / pixelsPerUnit, (height - pixel.y) / pixelsPerUnit, z);

        public Vector3 ToWorld(float px, float py, float z = 0f) => ToWorld(new Vector2(px, py), z);

        public Vector2 ToPixel(Vector3 world) =>
            new Vector2(world.x * pixelsPerUnit, height - world.y * pixelsPerUnit);

        public float ToUnits(float pixels) => pixels / pixelsPerUnit;
        public float ToPixels(float units) => units * pixelsPerUnit;

        /// <summary>World-space rect (y up) for a pixel rect (top-left origin).</summary>
        public Rect ToWorldRect(Rect pixelRect)
        {
            var min = ToWorld(new Vector2(pixelRect.xMin, pixelRect.yMax));
            return new Rect(min.x, min.y, pixelRect.width / pixelsPerUnit, pixelRect.height / pixelsPerUnit);
        }

        public Rect ToWorldRect(RectInt r) => ToWorldRect(new Rect(r.x, r.y, r.width, r.height));
    }
}
