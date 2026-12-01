using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Playables;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Root of an overlay scene. Owns the clock (via the PlayableDirector), the output layers and their cameras,
    /// and the preview: the Game view shows back layers, then the base logo, then front layers, which is exactly
    /// how the PNG layers stack in Resolve.
    ///
    /// World space: canvas bottom-left at (0,0), 1 unit = profile.pixelsPerUnit pixels. Use PixelSpace for pixel coords.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public class OverlayRig : MonoBehaviour
    {
        public const string BaseGuideLayer = "BaseGuide";
        public const string CompositeLayer = "Composite";
        public const string PremultipliedShaderName = "OverlayKit/Premultiplied";

        /// <summary>The preview composite is built far away from the effects so the Scene view stays clean.</summary>
        public static readonly Vector3 PreviewStageOrigin = new Vector3(0f, -1000f, 0f);

        public OverlayProfile profile;
        public PlayableDirector director;
        public List<OverlayLayer> layers = new List<OverlayLayer>();
        public Camera previewCamera;

        [Header("Preview")]
        public bool showBaseInPreview = true;
        public bool showBaseGuideInSceneView = true;
        public bool showHud = true;

        public int CurrentFrame { get; private set; } = -1;
        public bool IsRendering { get; set; }

        readonly List<IOverlayFrameDriven> m_Drivers = new List<IOverlayFrameDriven>();
        BaseFrameCache m_BaseCache;
        GameObject m_Stage;
        MeshRenderer m_BaseCompositeQuad;
        MeshRenderer m_GuideQuad;
        Mesh m_QuadMesh;
        readonly List<Material> m_Materials = new List<Material>();
        static readonly int k_MainTex = Shader.PropertyToID("_MainTex");

        public static OverlayRig FindInScene() => FindAnyObjectByType<OverlayRig>();

        public IEnumerable<OverlayLayer> LayersInStackOrder =>
            layers.Where(l => l.placement == LayerPlacement.BehindBase)
                .Concat(layers.Where(l => l.placement == LayerPlacement.InFrontOfBase));

        void OnEnable()
        {
#if UNITY_EDITOR
            EditorApplication.update += EditorPoll;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            EditorSceneManager.sceneSaved += OnSceneSaved;
#endif
            Rebuild();
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            EditorApplication.update -= EditorPoll;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            EditorSceneManager.sceneSaved -= OnSceneSaved;
#endif
            Teardown();
        }

        /// <summary>Re-creates render targets, the preview stage and the driver list. Safe to call any time.</summary>
        public void Rebuild()
        {
            Teardown();
            if (!profile) return;
            EnsureRenderTextures();
            BuildPreviewStage();
            RefreshDrivers();
            CurrentFrame = -1;
            ApplyFrame(director ? profile.TimeToFrame(director.time) : 0, true);
        }

        void Teardown()
        {
            foreach (var l in layers)
            {
                if (l.camera && l.camera.targetTexture == l.texture) l.camera.targetTexture = null;
                if (l.texture)
                {
                    l.texture.Release();
                    DestroySafe(l.texture);
                }
                l.texture = null;
            }
            if (m_Stage) DestroySafe(m_Stage);
            if (m_GuideQuad) DestroySafe(m_GuideQuad.gameObject);
            if (m_QuadMesh) DestroySafe(m_QuadMesh);
            foreach (var m in m_Materials) DestroySafe(m);
            m_Materials.Clear();
            m_Stage = null;
            m_GuideQuad = null;
            m_BaseCompositeQuad = null;
            m_BaseCache?.Dispose();
            m_BaseCache = null;
        }

        void EnsureRenderTextures()
        {
            foreach (var l in layers)
            {
                int ss = Mathf.Clamp(l.supersample, 1, 4);
                int w = profile.width * ss, h = profile.height * ss;
                if (!l.texture || l.texture.width != w || l.texture.height != h)
                {
                    if (l.texture) { l.texture.Release(); DestroySafe(l.texture); }
                    // Half float keeps exact premultiplied values (and additive values > alpha) for export.
                    // Supersampled layers are box-filtered down to the canvas size by the renderer.
                    l.texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                    {
                        name = $"Overlay_{l.name}",
                        hideFlags = HideFlags.HideAndDontSave,
                        filterMode = ss > 1 ? FilterMode.Bilinear : FilterMode.Point,
                        antiAliasing = 1,
                        useMipMap = false,
                    };
                    l.texture.Create();
                }
                if (l.camera) l.camera.targetTexture = l.texture;
            }
        }

        public RenderTexture GetTexture(OverlayLayer layer)
        {
            int ss = Mathf.Clamp(layer.supersample, 1, 4);
            if (!layer.texture || layer.texture.width != profile.width * ss || layer.texture.height != profile.height * ss) EnsureRenderTextures();
            return layer.texture;
        }

        // ---------------------------------------------------------------- clock

        public void RefreshDrivers()
        {
            m_Drivers.Clear();
            var found = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(b => b is IOverlayFrameDriven && b.gameObject.scene == gameObject.scene)
                .OrderBy(HierarchyPath, System.StringComparer.Ordinal);
            foreach (var b in found) m_Drivers.Add((IOverlayFrameDriven)b);
        }

        static string HierarchyPath(Component c)
        {
            var t = c.transform;
            var path = t.name + "#" + t.GetSiblingIndex();
            while (t.parent) { t = t.parent; path = t.name + "#" + t.GetSiblingIndex() + "/" + path; }
            return path + ":" + c.GetType().FullName;
        }

        public void ApplyTime(double time, bool force = false)
        {
            if (profile) ApplyFrame(profile.TimeToFrame(time), force);
        }

        /// <summary>Tells every driver about the frame. Drivers are idempotent, so forcing is cheap.</summary>
        public void ApplyFrame(int frame, bool force = false)
        {
            if (!profile) return;
            frame = Mathf.Clamp(frame, 0, profile.LastFrame);
            if (!force && frame == CurrentFrame) return;
            CurrentFrame = frame;

            var ctx = new OverlayFrameContext(profile, frame, IsRendering);
            for (int i = 0; i < m_Drivers.Count; i++)
            {
                var d = m_Drivers[i];
                if (d is Object o && !o) continue;
                d.ApplyFrame(ctx);
            }

            UpdateBaseTexture(frame);
        }

        /// <summary>Moves the Timeline to the frame, evaluates it, and drives all effects. Used by the renderer.</summary>
        public void SetFrame(int frame)
        {
            if (!profile) return;
            frame = Mathf.Clamp(frame, 0, profile.LastFrame);
            if (director && director.playableAsset)
            {
                director.time = profile.FrameToTime(frame);
                director.Evaluate();
            }
            ApplyFrame(frame, true);
        }

        void Update()
        {
            if (Application.isPlaying && director) ApplyTime(director.time);
        }

#if UNITY_EDITOR
        void EditorPoll()
        {
            if (this == null || Application.isPlaying || IsRendering || !profile || !director) return;
            int f = profile.TimeToFrame(director.time);
            if (f != CurrentFrame) ApplyFrame(f);
        }

        void OnSceneSaving(UnityEngine.SceneManagement.Scene scene, string path)
        {
            if (scene != gameObject.scene) return;
            foreach (var l in layers) if (l.camera) l.camera.targetTexture = null;
        }

        void OnSceneSaved(UnityEngine.SceneManagement.Scene scene)
        {
            if (scene != gameObject.scene) return;
            foreach (var l in layers) if (l.camera) l.camera.targetTexture = l.texture;
        }
#endif

        // ---------------------------------------------------------------- preview

        void BuildPreviewStage()
        {
            var shader = Shader.Find(PremultipliedShaderName);
            if (!shader)
            {
                Debug.LogError($"[OverlayKit] Shader '{PremultipliedShaderName}' not found.");
                return;
            }

            m_QuadMesh = BuildQuadMesh();
            var px = profile.Pixels;

            // Base guide in the Scene view (behind the effects, at the canvas position). Not seen by any output camera.
            if (showBaseGuideInSceneView && LayerMask.NameToLayer(BaseGuideLayer) >= 0)
            {
                m_GuideQuad = MakeQuad("~OverlayBaseGuide", null, BaseGuideLayer, shader, false, 2990,
                    px.WorldCenter + new Vector3(0, 0, 20f), px.WorldSize, profile.sceneGuideOpacity);
            }

            if (Application.isBatchMode || !previewCamera) return;
            int compositeLayer = LayerMask.NameToLayer(CompositeLayer);
            if (compositeLayer < 0)
            {
                Debug.LogWarning("[OverlayKit] 'Composite' layer missing; run Tools > Overlay > Project Setup.");
                return;
            }

            m_Stage = new GameObject("~OverlayPreviewStage") { hideFlags = HideFlags.HideAndDontSave };
            m_Stage.transform.position = PreviewStageOrigin;
            var center = PreviewStageOrigin + px.WorldCenter;
            int queue = 3000;
            foreach (var l in layers.Where(l => l.placement == LayerPlacement.BehindBase))
                if (l.showInPreview) MakeQuad("~" + l.name, m_Stage.transform, CompositeLayer, shader, true, queue++, center, px.WorldSize, 1f).sharedMaterial.mainTexture = l.texture;
            if (showBaseInPreview)
                m_BaseCompositeQuad = MakeQuad("~Base", m_Stage.transform, CompositeLayer, shader, false, queue++, center, px.WorldSize, 1f);
            foreach (var l in layers.Where(l => l.placement == LayerPlacement.InFrontOfBase))
                if (l.showInPreview) MakeQuad("~" + l.name, m_Stage.transform, CompositeLayer, shader, true, queue++, center, px.WorldSize, 1f).sharedMaterial.mainTexture = l.texture;

            ConfigurePreviewCamera(previewCamera, profile);
        }

        public static void ConfigurePreviewCamera(Camera cam, OverlayProfile profile)
        {
            var px = profile.Pixels;
            cam.transform.SetPositionAndRotation(PreviewStageOrigin + px.WorldCenter + new Vector3(0, 0, -10f), Quaternion.identity);
            cam.orthographic = true;
            cam.orthographicSize = px.OrthographicSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = profile.previewBackground;
            cam.cullingMask = 1 << LayerMask.NameToLayer(CompositeLayer);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;
            cam.depth = 100;
            cam.targetTexture = null;
        }

        public static void ConfigureLayerCamera(Camera cam, OverlayProfile profile, int unityLayer, int order)
        {
            var px = profile.Pixels;
            cam.transform.SetPositionAndRotation(px.WorldCenter + new Vector3(0, 0, -10f), Quaternion.identity);
            cam.orthographic = true;
            cam.orthographicSize = px.OrthographicSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.cullingMask = unityLayer >= 0 ? 1 << unityLayer : 0;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.depth = -50 + order;
            cam.allowMSAA = false;
            cam.allowHDR = true;
            cam.useOcclusionCulling = false;
        }

        MeshRenderer MakeQuad(string name, Transform parent, string layer, Shader shader, bool premultipliedSource,
            int queue, Vector3 position, Vector2 size, float opacity)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave, layer = LayerMask.NameToLayer(layer) };
            if (parent) go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = m_QuadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue };
            mat.SetFloat("_SourcePremultiplied", premultipliedSource ? 1f : 0f);
            mat.SetFloat("_Opacity", opacity);
            m_Materials.Add(mat);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sortingOrder = queue - 3000;
            return mr;
        }

        static Mesh BuildQuadMesh()
        {
            var m = new Mesh { name = "OverlayQuad", hideFlags = HideFlags.HideAndDontSave };
            m.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        void UpdateBaseTexture(int frame)
        {
            if (Application.isBatchMode || IsRendering) return;
            if (!m_BaseCompositeQuad && !m_GuideQuad) return;
            m_BaseCache ??= new BaseFrameCache();
            Texture2D tex = null;
            if (profile.BaseFrames.TryGetPath(frame, out var path)) tex = m_BaseCache.Get(path);
            if (m_BaseCompositeQuad) m_BaseCompositeQuad.sharedMaterial.mainTexture = tex ? tex : Texture2D.blackTexture;
            if (m_GuideQuad) m_GuideQuad.sharedMaterial.mainTexture = tex ? tex : Texture2D.blackTexture;
        }

        void OnGUI()
        {
            if (!showHud || !profile || IsRendering || Application.isBatchMode) return;
            var t = profile.timing;
            string next = "";
            int best = int.MaxValue;
            foreach (var m in t.markers)
                if (m.set && m.frame > CurrentFrame && m.frame < best) { best = m.frame; next = $"   next: {m.name} @ {m.frame}"; }
            var text = $"frame {CurrentFrame} / {profile.LastFrame}   {t.GetPhase(CurrentFrame)}{next}";
            var style = new GUIStyle(GUI.skin.label) { fontSize = 11 };
            style.normal.textColor = new Color(1, 1, 1, 0.85f);
            var size = style.CalcSize(new GUIContent(text));
            GUI.color = new Color(0, 0, 0, 0.5f);
            GUI.DrawTexture(new Rect(4, 4, size.x + 8, size.y + 2), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(8, 4, size.x + 4, size.y + 2), text, style);
        }

        static void DestroySafe(Object o)
        {
            if (!o) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
