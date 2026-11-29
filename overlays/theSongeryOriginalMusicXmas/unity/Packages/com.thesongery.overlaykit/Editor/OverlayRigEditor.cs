using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Timeline;

namespace TheSongery.OverlayKit.Editor
{
    [CustomEditor(typeof(OverlayRig))]
    public class OverlayRigEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var rig = (OverlayRig)target;
            if (rig.profile)
            {
                var p = rig.profile;
                EditorGUILayout.LabelField($"{p.width}x{p.height} @ {p.fps} fps, frames 0-{p.LastFrame}", EditorStyles.miniBoldLabel);
                var src = p.BaseFrames;
                if (!string.IsNullOrEmpty(src.Error)) EditorGUILayout.HelpBox(src.Error, MessageType.Warning);

                EditorGUI.BeginChangeCheck();
                int f = EditorGUILayout.IntSlider("Frame", Mathf.Max(0, rig.CurrentFrame), 0, p.LastFrame);
                if (EditorGUI.EndChangeCheck())
                {
                    rig.SetFrame(f);
                    try { TimelineEditor.Refresh(RefreshReason.WindowNeedsRedraw); } catch { }
                    SceneView.RepaintAll();
                }
                EditorGUILayout.LabelField("Phase", p.timing.GetPhase(rig.CurrentFrame).ToString());
            }

            EditorGUILayout.Space();
            DrawDefaultInspector();

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Rebuild preview")) rig.Rebuild();
                if (GUILayout.Button("Repair cameras") && rig.profile)
                {
                    var path = rig.director && rig.director.playableAsset ? AssetDatabase.GetAssetPath(rig.director.playableAsset) : "Assets/Overlay.playable";
                    OverlaySceneBuilder.BuildOrRepairRig(rig.profile, null, path);
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Sync markers to Timeline")) OverlaySceneBuilder.SyncMarkers(rig);
                if (GUILayout.Button("Render...")) OverlayRenderWindow.Open();
            }
        }
    }

    /// <summary>Scene view: canvas outline, marker positions and letter bounds with their write progress.</summary>
    [InitializeOnLoad]
    static class OverlaySceneGui
    {
        static OverlaySceneGui() { SceneView.duringSceneGui += OnSceneGui; }

        static void OnSceneGui(SceneView view)
        {
            var rig = OverlayRig.FindInScene();
            if (!rig || !rig.profile) return;
            var p = rig.profile;
            var px = p.Pixels;
            int frame = Mathf.Max(0, rig.CurrentFrame);

            var size = px.WorldSize;
            var corners = new Vector3[] { Vector3.zero, new Vector3(size.x, 0), new Vector3(size.x, size.y), new Vector3(0, size.y) };
            Handles.DrawSolidRectangleWithOutline(corners, Color.clear, new Color(0.3f, 0.8f, 1f, 0.8f));
            Handles.Label(px.ToWorld(4, -6), $"frame {frame}  {p.timing.GetPhase(frame)}", EditorStyles.whiteMiniLabel);

            foreach (var m in p.timing.markers)
            {
                if (!m.hasPosition) continue;
                var w = px.ToWorld(m.pixel);
                Handles.color = m.set && frame >= m.frame ? Color.yellow : new Color(1, 1, 0, 0.4f);
                Handles.DrawWireDisc(w, Vector3.forward, px.ToUnits(6));
                Handles.Label(w + new Vector3(px.ToUnits(8), 0), m.set ? $"{m.name} @{m.frame}" : $"{m.name} (frame unset)", EditorStyles.whiteMiniLabel);
            }

            foreach (var l in p.timing.letters)
            {
                if (!l.hasBounds) continue;
                var r = px.ToWorldRect(l.pixelBounds);
                float presence = l.Presence(frame);
                var rc = new[] { new Vector3(r.xMin, r.yMin), new Vector3(r.xMax, r.yMin), new Vector3(r.xMax, r.yMax), new Vector3(r.xMin, r.yMax) };
                Handles.DrawSolidRectangleWithOutline(rc, new Color(1f, 0.5f, 0.2f, 0.08f * presence), new Color(1f, 0.6f, 0.2f, 0.3f + 0.6f * presence));
                Handles.Label(new Vector3(r.xMin, r.yMax + px.ToUnits(10)), $"{l.label} {presence:0.00}", EditorStyles.whiteMiniLabel);
            }
        }
    }

    [CustomTimelineEditor(typeof(OverlayMarker))]
    public class OverlayMarkerEditor : MarkerEditor
    {
        public override MarkerDrawOptions GetMarkerOptions(IMarker marker)
        {
            var m = (OverlayMarker)marker;
            var fps = TimelineEditor.inspectedAsset ? TimelineEditor.inspectedAsset.editorSettings.frameRate : 60.0;
            return new MarkerDrawOptions { tooltip = $"{m.label}  (frame {System.Math.Round(m.time * fps)})" };
        }

        public override void DrawOverlay(IMarker marker, MarkerUIStates uiState, MarkerOverlayRegion region)
        {
            var m = (OverlayMarker)marker;
            var r = region.markerRegion;
            GUI.Label(new Rect(r.xMax + 1, r.y - 2, 160, r.height + 4), m.label, EditorStyles.miniLabel);
        }
    }
}
