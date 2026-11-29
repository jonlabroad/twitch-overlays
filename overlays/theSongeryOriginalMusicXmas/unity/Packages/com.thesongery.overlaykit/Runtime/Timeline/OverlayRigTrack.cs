using System;
using System.ComponentModel;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Binds the Timeline to the OverlayRig so scrubbing / previewing the Timeline (edit or play mode)
    /// drives every IOverlayFrameDriven effect at the exact frame.
    /// </summary>
    [TrackColor(0.35f, 0.75f, 1f)]
    [TrackBindingType(typeof(OverlayRig))]
    [TrackClipType(typeof(OverlayRigClip))]
    [DisplayName("TheSongery/Overlay Rig Track")]
    public class OverlayRigTrack : TrackAsset { }
}
