using System;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    public enum LayerPlacement
    {
        /// <summary>Composited under the base logo (e.g. distant snow behind the name and crow).</summary>
        BehindBase,
        /// <summary>Composited over the base logo (e.g. snow caps, foreground flakes).</summary>
        InFrontOfBase,
    }

    /// <summary>
    /// One output layer: a Unity layer, a dedicated camera that sees only that layer,
    /// and a PNG sequence / movie on disk. Order within a placement group is bottom-to-top.
    /// </summary>
    [Serializable]
    public class OverlayLayer
    {
        [Tooltip("Output name: renders/<name>/<prefix>_<name>_0000.png")]
        public string name = "Front";
        [Tooltip("Unity layer (Project Settings > Tags and Layers) whose objects belong to this output.")]
        public string unityLayer = "FX_Front";
        public LayerPlacement placement = LayerPlacement.InFrontOfBase;
        [Tooltip("Included in 'Render All'.")]
        public bool render = true;
        [Tooltip("Shown in the Game view composite preview.")]
        public bool showInPreview = true;
        [Tooltip("Render at N x the canvas size and box-filter down on export: anti-aliases mesh silhouettes " +
                 "(e.g. a 3D snow pile). 1 = off. Effects that anti-alias themselves don't need it.")]
        [Range(1, 4)] public int supersample = 1;
        public Camera camera;

        [NonSerialized] public RenderTexture texture;

        public int UnityLayerIndex => LayerMask.NameToLayer(unityLayer);
        public string CameraObjectName => "Cam_" + name;

        public OverlayLayer() { }

        public OverlayLayer(string name, string unityLayer, LayerPlacement placement, bool render = true, bool showInPreview = true)
        {
            this.name = name;
            this.unityLayer = unityLayer;
            this.placement = placement;
            this.render = render;
            this.showInPreview = showInPreview;
        }
    }

    /// <summary>What a frame-driven effect gets told on every frame change.</summary>
    public readonly struct OverlayFrameContext
    {
        public readonly OverlayProfile profile;
        public readonly int frame;
        public readonly bool isRendering;

        public OverlayFrameContext(OverlayProfile profile, int frame, bool isRendering)
        {
            this.profile = profile;
            this.frame = frame;
            this.isRendering = isRendering;
        }

        public int Fps => profile.fps;
        public float Time => frame / (float)profile.fps;
        public float DeltaTime => 1f / profile.fps;
        public OverlayTiming Timing => profile.timing;
        public PixelSpace Pixels => profile.Pixels;
        public OverlayPhase Phase => profile.timing.GetPhase(frame);
    }

    /// <summary>
    /// Implement on a MonoBehaviour to be driven by the overlay clock (Timeline scrub, playback and the renderer).
    /// ApplyFrame must be deterministic: the same frame sequence must always give the same result,
    /// and calling it twice with the same frame must be a no-op.
    /// </summary>
    public interface IOverlayFrameDriven
    {
        void ApplyFrame(in OverlayFrameContext context);
    }
}
