using System;
using System.IO;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Everything that defines an overlay's canvas and clock. One asset per themed overlay.
    /// Frame N of the base sequence, frame N of the Unity timeline and output frame N are the same moment.
    /// </summary>
    [CreateAssetMenu(menuName = "TheSongery/Overlay Profile", fileName = "OverlayProfile")]
    public class OverlayProfile : ScriptableObject
    {
        [Header("Canvas (must match the base sequence pixel-for-pixel)")]
        public int width = 1280;
        public int height = 456;
        [Tooltip("World units are 1 per this many pixels. Keeps physics at sane scales.")]
        public float pixelsPerUnit = 100f;

        [Header("Clock")]
        public int fps = 60;
        [Tooltip("0 = use the number of frames found in the base folder.")]
        public int frameCountOverride = 0;
        [Tooltip("Used when the base folder can't be read and no override is set.")]
        public int fallbackFrameCount = 949;

        [Header("Base sequence (preview guide only, never rendered into outputs)")]
        [Tooltip("Relative to the Unity project root (the folder that contains Assets/).")]
        public string baseFramesFolder = "../../baseRavenAnimation/images";

        [Header("Output")]
        [Tooltip("Relative to the Unity project root.")]
        public string outputFolder = "../renders";
        public string outputPrefix = "Overlay";
        [Tooltip("Path to ffmpeg.exe. Empty = find it on PATH.")]
        public string ffmpegPath = "";

        [Header("Preview")]
        public Color previewBackground = new Color(0.12f, 0.12f, 0.14f, 1f);
        [Range(0f, 1f)] public float sceneGuideOpacity = 0.6f;

        [Header("Timing (all optional)")]
        public OverlayTiming timing = OverlayTiming.CreateDefault();

        public PixelSpace Pixels => new PixelSpace(width, height, pixelsPerUnit);

        public int FrameCount
        {
            get
            {
                if (frameCountOverride > 0) return frameCountOverride;
                var src = BaseFrameSource.Get(BaseFramesFullPath);
                return src.Count > 0 ? src.FrameCount : fallbackFrameCount;
            }
        }

        public int LastFrame => FrameCount - 1;
        public double DurationSeconds => (double)FrameCount / fps;

        public double FrameToTime(int frame) => (double)frame / fps;
        public int TimeToFrame(double time) => Mathf.Clamp((int)Math.Round(time * fps), 0, LastFrame);

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        public static string ResolveProjectPath(string relativeOrAbsolute) =>
            Path.GetFullPath(Path.IsPathRooted(relativeOrAbsolute)
                ? relativeOrAbsolute
                : Path.Combine(ProjectRoot, relativeOrAbsolute));

        public string BaseFramesFullPath => ResolveProjectPath(baseFramesFolder);
        public string OutputFullPath => ResolveProjectPath(outputFolder);
        public BaseFrameSource BaseFrames => BaseFrameSource.Get(BaseFramesFullPath);

        void OnValidate()
        {
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);
            fps = Mathf.Max(1, fps);
            pixelsPerUnit = Mathf.Max(0.0001f, pixelsPerUnit);
            timing ??= OverlayTiming.CreateDefault();
            timing.EnsureBuiltInMarkers();
        }
    }
}
