using System;
using System.ComponentModel;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TheSongery.OverlayKit
{
    [Serializable]
    [DisplayName("Overlay Clock")]
    public class OverlayRigClip : PlayableAsset, ITimelineClipAsset
    {
        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner) =>
            ScriptPlayable<OverlayRigBehaviour>.Create(graph);
    }

    public class OverlayRigBehaviour : PlayableBehaviour
    {
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var rig = playerData as OverlayRig;
            if (!rig || rig.IsRendering) return;
            rig.ApplyTime(rig.director ? rig.director.time : playable.GetTime());
        }
    }
}
