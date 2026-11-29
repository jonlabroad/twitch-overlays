using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>Tools > Overlay > Render... : frame range, layer selection, movies.</summary>
    public class OverlayRenderWindow : EditorWindow
    {
        int m_Start;
        int m_End = -1;
        bool m_Movies = true;
        bool m_Composite = true;
        bool m_Clean = true;
        readonly Dictionary<string, bool> m_Selected = new Dictionary<string, bool>();
        string m_LastResult;

        [MenuItem("Tools/Overlay/Render...", priority = 10)]
        public static void Open() => GetWindow<OverlayRenderWindow>("Overlay Render").Show();

        [MenuItem("Tools/Overlay/Render All Layers", priority = 11)]
        public static void RenderAllMenu()
        {
            var rig = OverlayRig.FindInScene();
            if (!rig) { Debug.LogError("[OverlayKit] No OverlayRig in the open scene."); return; }
            OverlayFrameRenderer.Render(rig, new OverlayFrameRenderer.Options());
        }

        [MenuItem("Tools/Overlay/Open Output Folder", priority = 12)]
        public static void OpenOutput()
        {
            var rig = OverlayRig.FindInScene();
            if (!rig || !rig.profile) return;
            Directory.CreateDirectory(rig.profile.OutputFullPath);
            EditorUtility.RevealInFinder(rig.profile.OutputFullPath + Path.DirectorySeparatorChar);
        }

        void OnGUI()
        {
            var rig = OverlayRig.FindInScene();
            if (!rig || !rig.profile)
            {
                EditorGUILayout.HelpBox("Open a scene with an OverlayRig (e.g. Tools > Overlay > Xmas > Build Scene).", MessageType.Info);
                return;
            }
            var p = rig.profile;
            EditorGUILayout.LabelField("Canvas", $"{p.width}x{p.height} @ {p.fps} fps, {p.FrameCount} frames");
            EditorGUILayout.LabelField("Output", p.OutputFullPath);

            EditorGUILayout.Space();
            if (m_End < 0) m_End = p.LastFrame;
            m_Start = EditorGUILayout.IntSlider("Start frame", m_Start, 0, p.LastFrame);
            m_End = EditorGUILayout.IntSlider("End frame", Mathf.Max(m_End, m_Start), 0, p.LastFrame);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("All")) { m_Start = 0; m_End = p.LastFrame; }
                if (GUILayout.Button("Current frame")) m_Start = m_End = Mathf.Max(0, rig.CurrentFrame);
                if (p.timing.TryGetFrame(OverlayTiming.Hold, out var hold) && GUILayout.Button($"Hold ({hold})")) m_Start = m_End = hold;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Layers", EditorStyles.boldLabel);
            foreach (var l in rig.layers)
            {
                if (!m_Selected.ContainsKey(l.name)) m_Selected[l.name] = l.render;
                m_Selected[l.name] = EditorGUILayout.ToggleLeft($"{l.name}   ({l.unityLayer}, {l.placement})", m_Selected[l.name]);
            }

            EditorGUILayout.Space();
            m_Movies = EditorGUILayout.ToggleLeft("ProRes 4444 .mov per layer (ffmpeg)", m_Movies);
            m_Composite = EditorGUILayout.ToggleLeft("preview_composite.mp4 (base + layers)", m_Composite);
            m_Clean = EditorGUILayout.ToggleLeft("Delete old PNGs first (full-range renders only)", m_Clean);
            if (MovieExporter.FindFfmpeg(p) == null && (m_Movies || m_Composite))
                EditorGUILayout.HelpBox("ffmpeg not found on PATH; set the profile's ffmpegPath.", MessageType.Warning);

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Render", GUILayout.Height(28)))
                {
                    var r = OverlayFrameRenderer.Render(rig, new OverlayFrameRenderer.Options
                    {
                        start = m_Start,
                        end = m_End,
                        layers = m_Selected.Where(kv => kv.Value).Select(kv => kv.Key).ToList(),
                        movies = m_Movies,
                        compositePreview = m_Composite,
                        cleanLayerFolders = m_Clean,
                    });
                    m_LastResult = r.message;
                }
                if (GUILayout.Button("Open folder", GUILayout.Height(28))) OpenOutput();
            }
            if (!string.IsNullOrEmpty(m_LastResult)) EditorGUILayout.HelpBox(m_LastResult, MessageType.None);
        }
    }
}
