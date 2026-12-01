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
            new OverlayLayer("Pile", "FX_Pile", LayerPlacement.BehindBase),
            new OverlayLayer("Caps", "FX_Caps", LayerPlacement.BehindBase),
            new OverlayLayer("Front", "FX_Front", LayerPlacement.InFrontOfBase),
            new OverlayLayer("Debug", "FX_Debug", LayerPlacement.InFrontOfBase, render: false, showInPreview: false),
        };

        [MenuItem("Tools/Overlay/Xmas/Build Scene", priority = 100)]
        public static void BuildMenu() => Build(false);

        [MenuItem("Tools/Overlay/Xmas/Rebuild Example Snow", priority = 101)]
        public static void RebuildExampleMenu() => Build(true);

        [MenuItem("Tools/Overlay/Xmas/Rebuild Snow Accumulation (reset tuning)", priority = 102)]
        public static void RebuildSnowMenu() => Build(false, resetSnow: true);

        [MenuItem("Tools/Overlay/Xmas/Rebuild Candy Canes (reset tuning)", priority = 103)]
        public static void RebuildCanesMenu() => Build(false, resetCanes: true);

        [MenuItem("Tools/Overlay/Xmas/Balance Snow Caps", priority = 111)]
        public static void BalanceCapsMenu()
        {
            var caps = Object.FindAnyObjectByType<SnowCaps>();
            var rig = OverlayRig.FindInScene();
            if (!caps || !rig) { Debug.LogError("[Xmas] Open the Xmas scene (with snow caps) first."); return; }
            SnowCapsBalancer.Balance(caps, rig);
            EditorSceneManager.MarkSceneDirty(caps.gameObject.scene);
        }

        /// <summary>Pass -resetExample to recreate the example snow, -resetSnow to reset the snow caps and look,
        /// -resetCanes to reset the candy canes.</summary>
        public static void BuildCli() => OverlayCli.Run(() =>
        {
            OverlayProjectSetup.Run();
            Build(OverlayCli.Flag("-resetExample"), OverlayCli.Flag("-resetSnow"), OverlayCli.Flag("-resetCanes"));
        });

        public static void Build(bool resetExample, bool resetSnow = false, bool resetCanes = false)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            OverlaySceneBuilder.EnsureFolder(Root + "/Scenes");
            var profile = EnsureProfile();

            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var rig = OverlaySceneBuilder.BuildOrRepairRig(profile, DefaultLayers, TimelinePath);
            // The pile is a mesh: supersample its layer so the silhouette is anti-aliased.
            var pileLayer = rig.layers.Find(l => l.name == "Pile");
            if (pileLayer != null && pileLayer.supersample < 2) pileLayer.supersample = 3;
            BuildExampleSnow(profile, resetExample);
            var newCaps = BuildSnowCaps(profile, resetSnow);
            BuildSnowPile(profile, resetSnow);
            BuildSnowFalloff(profile, resetSnow);
            BuildCandyCanes(profile, resetCanes);
            BuildDebugPattern(profile);

            rig.Rebuild();
            if (newCaps) SnowCapsBalancer.Balance(newCaps, rig);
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

        // ------------------------------------------------------------------ snow accumulation

        const string SnowFolder = Root + "/Effects/Snow";
        const string SnowLookPath = SnowFolder + "/SnowLook.asset";
        public const string CapsFull = "capsFull";

        static SnowLook EnsureSnowLook()
        {
            var look = AssetDatabase.LoadAssetAtPath<SnowLook>(SnowLookPath);
            if (look) return look;
            OverlaySceneBuilder.EnsureFolder(SnowFolder);
            look = ScriptableObject.CreateInstance<SnowLook>();
            AssetDatabase.CreateAsset(look, SnowLookPath);
            return look;
        }

        static Material EnsureShaderMaterial(string path, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (!shader) throw new System.Exception($"Shader '{shaderName}' not found.");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Snow caps on the letters (layer Caps, behind the base). Needs the letter maps
        /// (Tools > Overlay > Xmas > Bake Letter Maps). Existing settings are kept; only missing pieces are created
        /// and references re-linked. reset = back to the code defaults (SnowCaps/SnowLook field initialisers).
        /// </summary>
        /// <returns>The caps if they were just created (so they need balancing), else null.</returns>
        static SnowCaps BuildSnowCaps(OverlayProfile profile, bool reset)
        {
            var maps = AssetDatabase.LoadAssetAtPath<LetterMaps>(XmasSnowBake.MapsPath);
            if (!maps) { Debug.LogWarning("[Xmas] No letter maps yet: run Bake Letter Maps, then Build Scene again."); return null; }

            if (reset)
            {
                var old = GameObject.Find("Effects/Snow/Caps");
                if (old) Object.DestroyImmediate(old);
                var look = AssetDatabase.LoadAssetAtPath<SnowLook>(SnowLookPath);
                if (look)
                {
                    EditorUtility.CopySerialized(ScriptableObject.CreateInstance<SnowLook>(), look); // keeps the asset's GUID
                    look.name = "SnowLook";
                    EditorUtility.SetDirty(look);
                }
            }

            if (!profile.timing.TryGetMarker(CapsFull, out _))
            {
                profile.timing.SetFrame(CapsFull, 660).note =
                    "Every letter's snow cap is full by this frame (late letters grow faster to catch up).";
                EditorUtility.SetDirty(profile);
            }

            var effects = OverlaySceneBuilder.GetOrCreateChild(null, "Effects");
            var snow = OverlaySceneBuilder.GetOrCreateChild(effects.transform, "Snow");
            bool created = !snow.transform.Find("Caps");
            var go = OverlaySceneBuilder.GetOrCreateChild(snow.transform, "Caps");
            go.GetOrAdd<MeshFilter>();
            var mr = go.GetOrAdd<MeshRenderer>();
            mr.sharedMaterial = EnsureShaderMaterial(SnowFolder + "/SnowCaps.mat", "OverlayKit/SnowCaps");
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var caps = go.GetOrAdd<SnowCaps>();
            caps.profile = profile;
            caps.maps = maps;
            caps.look = EnsureSnowLook();
            caps.fullMarker = CapsFull;
            caps.Push();
            OverlaySceneBuilder.SetLayerRecursive(go, "FX_Caps");
            if (created) Debug.Log("[Xmas] Snow caps created.");
            return created ? caps : null;
        }

        /// <summary>
        /// Outro: the caps fall as clumps and powder (layer Caps), and a puff of snow when the crow takes off
        /// (layer Front, in front of its legs). Settings are kept unless reset.
        /// </summary>
        static void BuildSnowFalloff(OverlayProfile profile, bool reset)
        {
            var snow = GameObject.Find("Effects/Snow");
            var caps = snow ? snow.transform.Find("Caps")?.GetComponent<SnowCaps>() : null;
            if (!caps) return;
            if (reset)
                foreach (var n in new[] { "CapClumps", "CapPowder", "TakeoffPuff" })
                {
                    var t = snow.transform.Find(n);
                    if (t) Object.DestroyImmediate(t.gameObject);
                }

            var powderMat = EnsureShaderMaterial(SnowFolder + "/SnowPowder.mat", "OverlayKit/SnowPowder");

            CapFalloff Make(string name, CapFalloff.Mode mode, Material mat)
            {
                var go = OverlaySceneBuilder.GetOrCreateChild(snow.transform, name);
                go.GetOrAdd<MeshFilter>();
                var mr = go.GetOrAdd<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                var f = go.GetOrAdd<CapFalloff>();
                f.mode = mode;
                f.caps = caps;
                OverlaySceneBuilder.SetLayerRecursive(go, "FX_Caps");
                return f;
            }
            var clumps = Make("CapClumps", CapFalloff.Mode.Clumps, EnsureShaderMaterial(SnowFolder + "/SnowClumps.mat", "OverlayKit/SnowClumps"));
            var powder = Make("CapPowder", CapFalloff.Mode.Powder, powderMat);
            powder.motionSource = clumps;
            clumps.Push();
            powder.Push();

            var puffGo = OverlaySceneBuilder.GetOrCreateChild(snow.transform, "TakeoffPuff");
            puffGo.GetOrAdd<MeshFilter>();
            var pmr = puffGo.GetOrAdd<MeshRenderer>();
            pmr.sharedMaterial = powderMat;
            pmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pmr.receiveShadows = false;
            var puff = puffGo.GetOrAdd<SnowPuff>();
            puff.profile = profile;
            puff.look = EnsureSnowLook();
            puff.marker = OverlayTiming.CrowTakeoff;
            puff.Push();
            OverlaySceneBuilder.SetLayerRecursive(puffGo, "FX_Front");
        }

        public const string PileFull = "pileFull";
        public const string PileGone = "pileGone";

        static void EnsureMarker(OverlayProfile profile, string name, int frame, string note)
        {
            if (profile.timing.TryGetMarker(name, out _)) return;
            profile.timing.SetFrame(name, frame).note = note;
            EditorUtility.SetDirty(profile);
        }

        /// <summary>
        /// Snow pile (layer Pile, behind the base) under a tilted "Ground" root. Future things that sit in the snow
        /// (presents, a tree) go under Ground too, so they share its tilt. reset = back to the code defaults.
        /// </summary>
        static void BuildSnowPile(OverlayProfile profile, bool reset)
        {
            EnsureMarker(profile, PileFull, 690, "The snow pile is fully grown by this frame.");
            EnsureMarker(profile, PileGone, 935, "The snow pile has melted/faded away completely by this frame.");

            var effects = OverlaySceneBuilder.GetOrCreateChild(null, "Effects");
            var snow = OverlaySceneBuilder.GetOrCreateChild(effects.transform, "Snow");
            var ground = OverlaySceneBuilder.GetOrCreateChild(snow.transform, "Ground");
            if (reset)
            {
                var old = ground.transform.Find("Pile");
                if (old) Object.DestroyImmediate(old.gameObject);
            }
            bool created = !ground.transform.Find("Pile");
            var go = OverlaySceneBuilder.GetOrCreateChild(ground.transform, "Pile");
            go.GetOrAdd<MeshFilter>();
            var mr = go.GetOrAdd<MeshRenderer>();
            mr.sharedMaterial = EnsureShaderMaterial(SnowFolder + "/SnowPile.mat", "OverlayKit/SnowPile");
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var pile = go.GetOrAdd<SnowPile>();
            pile.profile = profile;
            pile.look = EnsureSnowLook();
            pile.fullMarker = PileFull;
            pile.goneMarker = PileGone;
            pile.meltStartMarker = OverlayTiming.OutroStart;
            pile.Apply(0);
            OverlaySceneBuilder.SetLayerRecursive(ground, "FX_Pile");
            if (created) Debug.Log("[Xmas] Snow pile created.");
        }

        // ------------------------------------------------------------------ candy canes

        const string PropsFolder = Root + "/Effects/Props";
        public const string CanesPop = "canesPop";
        public const string CanesSink = "canesSink";

        static CandyCane Cane(string name, float x, float depth, float lean, float pitch, float yaw, float shaft,
            float hookR, float r, int pop, int sink) => new CandyCane
        {
            name = name, xPx = x, depth = depth, leanDeg = lean, pitchDeg = pitch, hookYawDeg = yaw, shaftPx = shaft,
            hookRadiusPx = hookR, radiusPx = r, popOffset = pop, sinkOffset = sink,
        };

        /// <summary>
        /// Three candy canes in the pile right of the name (under Ground, layer Pile), popping up after the crow lands
        /// and sinking back in early in the outro, with a puff of snow each time. Settings are kept unless reset.
        /// </summary>
        static void BuildCandyCanes(OverlayProfile profile, bool reset)
        {
            var ground = GameObject.Find("Effects/Snow/Ground");
            var pile = ground ? ground.transform.Find("Pile")?.GetComponent<SnowPile>() : null;
            if (!pile) { Debug.LogWarning("[Xmas] No snow pile: candy canes skipped."); return; }

            EnsureMarker(profile, CanesPop, 560, "The candy canes start popping up out of the snow (staggered after this).");
            int outro = profile.timing.GetFrameOr(OverlayTiming.OutroStart, 727);
            EnsureMarker(profile, CanesSink, outro + 13,
                "The candy canes start sinking back into the snow (staggered after this; gone before the pile melts).");

            if (reset)
            {
                var old = ground.transform.Find("CandyCanes");
                if (old) Object.DestroyImmediate(old.gameObject);
            }
            bool created = !ground.transform.Find("CandyCanes");
            var go = OverlaySceneBuilder.GetOrCreateChild(ground.transform, "CandyCanes");
            go.GetOrAdd<MeshFilter>();
            var mr = go.GetOrAdd<MeshRenderer>();
            OverlaySceneBuilder.EnsureFolder(PropsFolder);
            mr.sharedMaterial = EnsureShaderMaterial(PropsFolder + "/CandyCane.mat", "OverlayKit/CandyCane");
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var cluster = go.GetOrAdd<CandyCaneCluster>();
            cluster.profile = profile;
            cluster.look = EnsureSnowLook();
            cluster.pile = pile;
            cluster.popMarker = CanesPop;
            cluster.sinkMarker = CanesSink;
            if (created || cluster.canes.Count == 0)
            {
                // Coming out of the snow nearly touching; the tall one is first up and last down.
                cluster.canes = new System.Collections.Generic.List<CandyCane>
                {
                    Cane("Tall", 1101f, 0.40f, lean: 4f, pitch: 4f, yaw: 25f, shaft: 175f, hookR: 15f, r: 5.5f, pop: 0, sink: 24),
                    Cane("Mid", 1091f, 0.36f, lean: -12f, pitch: -5f, yaw: 160f, shaft: 155f, hookR: 14f, r: 5.2f, pop: 22, sink: 12),
                    Cane("Short", 1112f, 0.43f, lean: 19f, pitch: 8f, yaw: 70f, shaft: 137f, hookR: 13f, r: 5f, pop: 44, sink: 0),
                };
            }

            // Pop/sink puffs: SnowPuff children fed by the cluster (puff 2i = pop, 2i+1 = sink).
            var powderMat = EnsureShaderMaterial(SnowFolder + "/SnowPowder.mat", "OverlayKit/SnowPowder");
            for (int i = 0; i < cluster.canes.Count * 2; i++)
            {
                bool sink = (i & 1) == 1;
                string n = $"Puff{i / 2}{(sink ? "Sink" : "Pop")}";
                bool newPuff = !go.transform.Find(n);
                var pgo = OverlaySceneBuilder.GetOrCreateChild(go.transform, n);
                pgo.GetOrAdd<MeshFilter>();
                var pmr = pgo.GetOrAdd<MeshRenderer>();
                pmr.sharedMaterial = powderMat;
                pmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pmr.receiveShadows = false;
                var puff = pgo.GetOrAdd<SnowPuff>();
                puff.profile = profile;
                puff.look = EnsureSnowLook();
                puff.source = cluster;
                puff.sourceIndex = i;
                if (newPuff)
                {
                    puff.marker = "";
                    puff.frameOffset = 0;
                    puff.offsetPx = Vector2.zero;
                    puff.sourceSizePx = new Vector2(14f, 4f);
                    puff.puffs = sink ? 16 : 28;
                    puff.chunks = sink ? 5 : 10;
                    puff.emitFrames = 4;
                    puff.speed = sink ? new Vector2(0.3f, 1.0f) : new Vector2(0.4f, 1.6f);
                    puff.directionDegrees = 90f;
                    puff.coneDegrees = 150f;
                    puff.lifeFrames = sink ? new Vector2(18f, 36f) : new Vector2(24f, 46f);
                    puff.sizePx = sink ? new Vector2(4f, 15f) : new Vector2(5f, 20f);
                    puff.opacity = sink ? 0.7f : 0.85f;
                    puff.wind = 0.3f;
                    puff.seed = (uint)(101 + i * 17);
                }
                puff.Push();
            }
            // Drop puffs for canes that no longer exist.
            for (int c = go.transform.childCount - 1; c >= 0; c--)
            {
                var ch = go.transform.GetChild(c).GetComponent<SnowPuff>();
                if (ch && ch.sourceIndex >= cluster.canes.Count * 2) Object.DestroyImmediate(ch.gameObject);
            }

            cluster.Apply(0);
            pile.Apply(0);
            OverlaySceneBuilder.SetLayerRecursive(go, "FX_Pile");
            if (created) Debug.Log("[Xmas] Candy canes created.");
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
