using System;
using System.ComponentModel;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TheSongery.OverlayKit
{
    /// <summary>Timeline marker mirroring a timing marker / letter event. The profile is the source of truth.</summary>
    [Serializable]
    [DisplayName("TheSongery/Overlay Marker")]
    public class OverlayMarker : Marker
    {
        public string label;
    }
}
