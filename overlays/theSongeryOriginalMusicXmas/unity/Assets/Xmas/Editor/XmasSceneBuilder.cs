using TheSongery.OverlayKit;
using TheSongery.OverlayKit.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TheSongery.Xmas.Editor
{
    /// <summary>
    /// Builds the Christmas overlay scene: Tools > Overlay > Xmas > Build Scene.
    /// Safe to re-run: repairs the rig/cameras/timeline, creates missing effects, leaves existing effects alone
    /// (use "Rebuild Example Snow" to reset the example).
    /// CLI: -executeMethod TheSongery.Xmas.Editor.XmasSceneBuilder.BuildCli
    /// </summary>
    public static class XmasSceneBuilder
    {
        const string Root = "Assets/Xmas";
        const string ProfilePath = Root + "/XmasProfile.asset";
        const string ScenePath = Root + "/Scenes/Xmas.unity";
        const string TimelinePath = Root + "/Timeline/Xmas.playable";
        const string ExampleFolder = Root + "/Effects/ExampleSnow";
        const string DebugFolder = Root + "/Effects/Debug";

        static OverlayLayer[] DefaultLayers => new[]
        {
            new OverlayLayer("Back", "FX_Back", LayerPlacement.BehindBase),
            new OverlayLayer("Front", "FX_Front", LayerPlacement.InFrontOfBase),
            new OverlayLayer("Debug", "FX_Debug", LayerPlacement.InFrontOfBase, render: false, showInPreview: false),
        };

        [MenuItem("Tools/Overlay/Xmas/Build Scene", priority = 100)]
        public static void BuildMenu() => Build(false);

        [MenuItem("Tools/Overlay/Xmas/Rebuild Example Snow", priority = 101)]
        public static void RebuildExampleMenu() => Build(true);

        /// <summary>Pass -resetExample to recreate the example snow.</summary>
        public static void BuildCli() => OverlayCli.Run(() =>
        {
            OverlayProjectSetup.Run();
            Build(OverlayCli.Flag("-resetExample"));
        });

        public static void Build(bool resetExample)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            OverlaySceneBuilder.EnsureFolder(Root + "/Scenes");
            var profile = EnsureProfile();

            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var rig = OverlaySceneBuilder.BuildOrRepairRig(profile, DefaultLayers, TimelinePath);
            BuildExampleSnow(profile, resetExample);
            BuildDebugPattern(profile);

            rig.Rebuild();
            OverlaySceneBuilder.SyncMarkers(rig);
            EditorSceneManager.SaveScene(scene, ScenePath);
            OverlaySceneBuilder.AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Xmas] Scene built: {ScenePath}");
        }

        static OverlayProfile EnsureProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<OverlayProfile>(ProfilePath);
            if (profile)
            {
                if (EnsureLastShown(profile)) { EditorUtility.SetDirty(profile); AssetDatabase.SaveAssets(); }
                return profile;
            }

            profile = ScriptableObject.CreateInstance<OverlayProfile>();
            profile.outputPrefix = "Xmas";
            profile.timing = OverlayTiming.CreateDefault();
            profile.timing.SetFrame(OverlayTiming.Hold, 726).note = "React: playToFrame(726), pauses here for the song.";
            profile.timing.SetFrame(OverlayTiming.OutroStart, 727).note = "React: setFrame(727) + play() when the song ends.";
            EnsureLastShown(profile);
            AssetDatabase.CreateAsset(profile, ProfilePath);
            return profile;
        }

        /// <summary>React plays frames 0..947 (948 frames, like the St Paddy's export) and leaves 947 up;
        /// the base folder has 949. Sets the marker if it isn't set yet. Returns true if it changed.</summary>
        static bool EnsureLastShown(OverlayProfile profile)
        {
            profile.timing.EnsureBuiltInMarkers();
            if (profile.timing.TryGetMarker(OverlayTiming.LastShown, out _)) return false;
            profile.timing.SetFrame(OverlayTiming.LastShown, 947).note =
                "React: last frame played (948 frames, 0..947); stays on screen after the outro.";
            return true;
        }

        // ------------------------------------------------------------------ example effect

        /// <summary>
        /// Deliberately trivial: far flakes behind the logo, a few big soft flakes in front, in two windows:
        ///  - intro: frame 0 until the "hold" marker (gone by the frozen frame);
        ///  - outro: "outroStart" until the "lastShown" marker (947, the frame React leaves up).
        /// Each is prewarmed (canvas already covered) and fades in/out, so snow comes and goes quickly.
        /// The hold frame itself has no snow.
        /// Existing systems are left alone; missing ones are created (use "Rebuild Example Snow" to reset all).
        /// </summary>
        static void BuildExampleSnow(OverlayProfile profile, bool reset)
        {
            var effects = OverlaySceneBuilder.GetOrCreateChild(null, "Effects");
            var example = effects.transform.Find("ExampleSnow");
            if (example && reset) Object.DestroyImmediate(example.gameObject);

            var root = OverlaySceneBuilder.GetOrCreateChild(effects.transform, "ExampleSnow").transform;
            var mat = OverlaySceneBuilder.EnsureMaterial(ExampleFolder + "/SnowFlake.mat", OverlaySceneBuilder.SoftDot);

            foreach (var outro in new[] { false, true })
            {
                string prefix = outro ? "Outro" : "";
                if (!root.Find(prefix + "BackFlakes"))
                    MakeSnow(root, prefix + "BackFlakes", "FX_Back", profile, mat, seed: outro ? 31u : 11u, outro,
                        rate: 45f, sizePx: new Vector2(7, 12), speed: new Vector2(0.9f, 1.3f), drift: 0.12f,
                        lifetime: 6f, alpha: 0.65f, noise: 0.12f);
                if (!root.Find(prefix + "FrontFlakes"))
                    MakeSnow(root, prefix + "FrontFlakes", "FX_Front", profile, mat, seed: outro ? 43u : 23u, outro,
                        rate: 3f, sizePx: new Vector2(40, 70), speed: new Vector2(1.6f, 2.2f), drift: 0.25f,
                        lifetime: 3.5f, alpha: 0.55f, noise: 0.3f);
            }
        }

        static void MakeSnow(Transform parent, string name, string layer, OverlayProfile profile, Material mat, uint seed, bool outro,
            float rate, Vector2 sizePx, Vector2 speed, float drift, float lifetime, float alpha, float noise)
        {
            var px = profile.Pixels;
            var go = OverlaySceneBuilder.GetOrCreateChild(parent, name);
            go.transform.position = px.ToWorld(profile.width * 0.5f, -30f);
            var ps = go.GetOrAdd<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = lifetime;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(px.ToUnits(sizePx.x), px.ToUnits(sizePx.y));
            main.startColor = new Color(0.93f, 0.96f, 1f, alpha);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 4000;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(px.WorldSize.x + 1f, 0.05f, 0.05f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-drift, drift);
            vel.y = new ParticleSystem.MinMaxCurve(-speed.y, -speed.x);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var nz = ps.noise;
            nz.enabled = true;
            nz.strength = noise;
            nz.frequency = 0.6f;
            nz.scrollSpeed = 0.25f;
            nz.damping = true;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.04f), new GradientAlphaKey(1f, 0.9f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.alignment = ParticleSystemRenderSpace.View;
            r.maxParticleSize = 1f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            var det = go.GetOrAdd<DeterministicParticles>();
            det.seed = seed;
            // Prewarm a full lifetime so the canvas is already covered, then fade in/out quickly.
            det.prewarmFrames = Mathf.CeilToInt(lifetime * profile.fps);
            det.fadeInFrames = 30;
            det.endMode = DeterministicParticles.EndMode.FadeOut;
            det.fadeOutFrames = 45;
            if (outro)
            {
                det.startMarker = OverlayTiming.OutroStart; // 727: fresh after the frozen frame
                det.endMarker = OverlayTiming.LastShown;    // gone by 947, the frame React leaves up
                det.endFrame = -1;                         // (fallback if the marker is unset: last frame)
            }
            else
            {
                det.startMarker = "";
                det.startFrame = 0;
                det.endMarker = OverlayTiming.Hold;        // gone by the frozen frame (726)
            }
            det.Invalidate();

            OverlaySceneBuilder.SetLayerRecursive(go, layer);
        }

        // ------------------------------------------------------------------ debug

        static void BuildDebugPattern(OverlayProfile profile)
        {
            var effects = OverlaySceneBuilder.GetOrCreateChild(null, "Effects");
            var dbg = OverlaySceneBuilder.GetOrCreateChild(effects.transform, "Debug");
            if (dbg.transform.Find("Registration")) return;

            var go = OverlaySceneBuilder.GetOrCreateChild(dbg.transform, "Registration");
            go.GetOrAdd<MeshFilter>();
            var mr = go.GetOrAdd<MeshRenderer>();
            mr.sharedMaterials = new[]
            {
                OverlaySceneBuilder.EnsureMaterial(DebugFolder + "/DebugSolid.mat", null),
                OverlaySceneBuilder.EnsureMaterial(DebugFolder + "/DebugAdditive.mat", null, additive: true),
            };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var pattern = go.GetOrAdd<RegistrationPattern>();
            pattern.profile = profile;
            pattern.Rebuild();
            OverlaySceneBuilder.SetLayerRecursive(go, "FX_Debug");
        }
    }
}
