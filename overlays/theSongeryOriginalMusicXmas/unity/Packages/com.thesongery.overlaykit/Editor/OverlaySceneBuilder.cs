using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering.Universal;
using UnityEngine.Timeline;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>
    /// Builds or repairs the generic parts of an overlay scene: rig, director + timeline, one camera per layer,
    /// the preview camera. Theme builders (e.g. XmasSceneBuilder) call this, then add their own effects.
    /// Re-running is safe: existing objects are reconfigured, missing ones created, user effects untouched.
    /// </summary>
    public static class OverlaySceneBuilder
    {
        public const string ShaderName = OverlayRig.PremultipliedShaderName;
        public const string SoftDotPath = "Packages/com.thesongery.overlaykit/Runtime/Textures/SoftDot.png";

        public static OverlayRig BuildOrRepairRig(OverlayProfile profile, IList<OverlayLayer> defaultLayers, string timelinePath)
        {
            var rig = Object.FindAnyObjectByType<OverlayRig>();
            if (!rig) rig = new GameObject("OverlayRig").AddComponent<OverlayRig>();
            rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            rig.profile = profile;

            rig.layers ??= new List<OverlayLayer>();
            if (defaultLayers != null)
            {
                // Missing defaults go in right after the previous default that exists, so stack order follows the
                // defaults (e.g. a new "Caps" lands between "Back" and the base, not at the end of its group).
                int insertAt = 0;
                foreach (var d in defaultLayers)
                {
                    int existing = rig.layers.FindIndex(l => l.name == d.name);
                    if (existing >= 0) { insertAt = existing + 1; continue; }
                    rig.layers.Insert(Mathf.Min(insertAt, rig.layers.Count),
                        new OverlayLayer(d.name, d.unityLayer, d.placement, d.render, d.showInPreview));
                    insertAt++;
                }
            }

            // Clock
            var director = rig.GetComponent<PlayableDirector>();
            if (!director) director = rig.gameObject.AddComponent<PlayableDirector>();
            director.playOnAwake = false;
            director.extrapolationMode = DirectorWrapMode.Hold;
            director.timeUpdateMode = DirectorUpdateMode.GameTime;
            var timeline = EnsureTimeline(timelinePath, profile);
            director.playableAsset = timeline;
            var track = timeline.GetOutputTracks().OfType<OverlayRigTrack>().FirstOrDefault()
                        ?? timeline.CreateTrack<OverlayRigTrack>(null, "Overlay Clock");
            var clip = track.GetClips().FirstOrDefault() ?? track.CreateClip<OverlayRigClip>();
            clip.start = 0;
            clip.duration = profile.DurationSeconds;
            clip.displayName = "Overlay Clock";
            director.SetGenericBinding(track, rig);
            rig.director = director;
            EditorUtility.SetDirty(timeline);

            // Layer cameras
            int order = 0;
            var wanted = new HashSet<string>();
            foreach (var layer in rig.LayersInStackOrder)
            {
                wanted.Add(layer.CameraObjectName);
                if (layer.UnityLayerIndex < 0)
                    Debug.LogError($"[OverlayKit] Unity layer '{layer.unityLayer}' for output '{layer.name}' doesn't exist. Run Tools > Overlay > Project Setup.");
                var cam = GetOrCreateChild(rig.transform, layer.CameraObjectName).GetOrAdd<Camera>();
                OverlayRig.ConfigureLayerCamera(cam, profile, layer.UnityLayerIndex, order++);
                ConfigureUrpCamera(cam);
                cam.tag = "Untagged";
                layer.camera = cam;
            }
            foreach (Transform child in rig.transform.Cast<Transform>().ToList())
                if (child.name.StartsWith("Cam_") && !wanted.Contains(child.name))
                    Object.DestroyImmediate(child.gameObject);

            // Preview camera (Game view)
            var preview = GetOrCreateChild(rig.transform, "PreviewCamera").GetOrAdd<Camera>();
            OverlayRig.ConfigurePreviewCamera(preview, profile);
            ConfigureUrpCamera(preview);
            preview.tag = "MainCamera";
            rig.previewCamera = preview;

            EditorUtility.SetDirty(rig);
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
            AssetDatabase.SaveAssets();
            rig.Rebuild();
            return rig;
        }

        public static TimelineAsset EnsureTimeline(string path, OverlayProfile profile)
        {
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
            if (!timeline)
            {
                EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
                timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                AssetDatabase.CreateAsset(timeline, path);
            }
            timeline.editorSettings.frameRate = profile.fps;
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = profile.DurationSeconds;
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        static void ConfigureUrpCamera(Camera cam)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (!data) return;
            data.renderType = CameraRenderType.Base;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.stopNaN = false;
            data.dithering = false;
        }

        /// <summary>Mirrors profile timing into Timeline markers so they're visible while scrubbing. One-way.</summary>
        [MenuItem("Tools/Overlay/Sync Markers to Timeline", priority = 30)]
        public static void SyncMarkersMenu()
        {
            var rig = OverlayRig.FindInScene();
            if (!rig) { Debug.LogError("[OverlayKit] No OverlayRig in the open scene."); return; }
            SyncMarkers(rig);
        }

        public static void SyncMarkers(OverlayRig rig)
        {
            if (!rig.director || !(rig.director.playableAsset is TimelineAsset timeline) || !rig.profile) return;
            timeline.CreateMarkerTrack();
            var track = timeline.markerTrack;
            foreach (var m in track.GetMarkers().OfType<OverlayMarker>().ToList()) track.DeleteMarker(m);

            var p = rig.profile;
            void Add(int frame, string label) => track.CreateMarker<OverlayMarker>(p.FrameToTime(frame)).label = label;

            foreach (var m in p.timing.markers.Where(m => m.set)) Add(m.frame, m.name);
            foreach (var l in p.timing.letters)
            {
                if (l.write.set) Add(l.write.start, $"{l.label} write");
                if (l.unwrite.set) Add(l.unwrite.start, $"{l.label} unwrite");
            }
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssets();
            try { TimelineEditor.Refresh(RefreshReason.ContentsAddedOrRemoved); } catch { /* window not open */ }
        }

        // ---------------------------------------------------------------- helpers for theme builders

        public static Material EnsureMaterial(string path, Texture texture, bool additive = false, Color? tint = null)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
                mat = new Material(Shader.Find(ShaderName));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = Shader.Find(ShaderName);
            mat.mainTexture = texture;
            mat.SetFloat("_Additive", additive ? 1f : 0f);
            mat.SetFloat("_SourcePremultiplied", 0f);
            mat.SetColor("_Color", tint ?? Color.white);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static Texture2D SoftDot => AssetDatabase.LoadAssetAtPath<Texture2D>(SoftDotPath);

        public static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static GameObject GetOrCreateChild(Transform parent, string name)
        {
            var t = parent ? parent.Find(name) : GameObject.Find(name)?.transform;
            if (t) return t.gameObject;
            var go = new GameObject(name);
            if (parent) go.transform.SetParent(parent, false);
            return go;
        }

        public static T GetOrAdd<T>(this GameObject go) where T : Component =>
            go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();

        public static void SetLayerRecursive(GameObject go, string layer)
        {
            int idx = LayerMask.NameToLayer(layer);
            if (idx < 0) { Debug.LogError($"[OverlayKit] Unity layer '{layer}' missing."); return; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = idx;
        }

        public static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == scenePath)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
