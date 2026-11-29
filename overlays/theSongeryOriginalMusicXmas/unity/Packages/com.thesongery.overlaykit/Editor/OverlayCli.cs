using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>
    /// Command-line entry points (run with the editor closed on this project):
    ///   Unity.exe -batchmode -projectPath &lt;unity&gt; -executeMethod TheSongery.OverlayKit.Editor.OverlayCli.RenderAll -logFile -
    /// Options:
    ///   -overlayScene Assets/Xmas/Scenes/Xmas.unity   (default: first scene in Build Settings)
    ///   -overlayStart 0 -overlayEnd 948               (inclusive; default: all frames)
    ///   -overlayLayers Back,Front                     (default: layers with render = true)
    ///   -overlayNoMovie  -overlayNoComposite
    /// Don't pass -nographics: rendering needs the GPU. Exit code 0 = success.
    /// </summary>
    public static class OverlayCli
    {
        public static void ProjectSetup() => Run(OverlayProjectSetup.Run);

        public static void RenderAll() => Run(() =>
        {
            var scene = Arg("-overlayScene") ?? EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled)?.path;
            if (string.IsNullOrEmpty(scene)) throw new Exception("No scene: pass -overlayScene or add one to Build Settings.");
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);

            var rig = OverlayRig.FindInScene();
            if (!rig) throw new Exception($"No OverlayRig in {scene}.");

            var o = new OverlayFrameRenderer.Options
            {
                start = int.TryParse(Arg("-overlayStart"), out var s) ? s : 0,
                end = int.TryParse(Arg("-overlayEnd"), out var e) ? e : -1,
                layers = Arg("-overlayLayers")?.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(),
                movies = !Flag("-overlayNoMovie"),
                compositePreview = !Flag("-overlayNoComposite"),
                showProgress = false,
            };
            var r = OverlayFrameRenderer.Render(rig, o);
            if (!r.ok) throw new Exception("Render failed: " + r.message);
        });

        public static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        public static bool Flag(string name) =>
            Environment.GetCommandLineArgs().Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

        public static void Run(Action action)
        {
            try
            {
                action();
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }
    }
}
