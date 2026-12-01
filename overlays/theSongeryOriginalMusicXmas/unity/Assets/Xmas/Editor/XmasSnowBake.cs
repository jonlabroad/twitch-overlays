using System.Collections.Generic;
using TheSongery.OverlayKit;
using TheSongery.OverlayKit.Editor;
using UnityEditor;
using UnityEngine;

namespace TheSongery.Xmas.Editor
{
    /// <summary>
    /// Tools > Overlay > Xmas > Bake Letter Maps. Scans the base frames and writes
    /// Assets/Xmas/Effects/Snow/Baked/LetterMaps*.{asset,exr}, the letter timings and crow markers in XmasProfile,
    /// and debug images in renders/_bake/. Re-run after the base animation changes.
    /// Tune the inputs in Assets/Xmas/Effects/Snow/LetterBake.asset (created with defaults on first run).
    /// CLI: -executeMethod TheSongery.Xmas.Editor.XmasSnowBake.BakeCli   (render.ps1 -Bake)
    /// </summary>
    public static class XmasSnowBake
    {
        const string ProfilePath = "Assets/Xmas/XmasProfile.asset";
        const string SnowFolder = "Assets/Xmas/Effects/Snow";
        const string SettingsPath = SnowFolder + "/LetterBake.asset";
        public const string MapsPath = SnowFolder + "/Baked/LetterMaps.asset";

        [MenuItem("Tools/Overlay/Xmas/Bake Letter Maps", priority = 110)]
        public static void BakeMenu()
        {
            Bake(showProgress: true);
            var rig = OverlayRig.FindInScene();
            if (rig && rig.profile) OverlaySceneBuilder.SyncMarkers(rig);
        }

        public static void BakeCli() => OverlayCli.Run(() => Bake(showProgress: false));

        public static LetterMaps Bake(bool showProgress)
        {
            var profile = AssetDatabase.LoadAssetAtPath<OverlayProfile>(ProfilePath);
            if (!profile) throw new System.Exception($"No profile at {ProfilePath}: run Build Scene first.");
            return LetterMapBaker.Bake(EnsureSettings(), profile, MapsPath, showProgress);
        }

        static LetterBakeSettings EnsureSettings()
        {
            var s = AssetDatabase.LoadAssetAtPath<LetterBakeSettings>(SettingsPath);
            if (s) return s;
            OverlaySceneBuilder.EnsureFolder(SnowFolder);
            s = ScriptableObject.CreateInstance<LetterBakeSettings>();
            // "ORIGINAL SONG" sits entirely below y 340; the name's lowest pixel is at 333. No snow on the subtitle.
            s.excludeRects = new List<RectInt> { new RectInt(0, 340, 1280, 116) };
            // Write-start frame of each letter, from the pen path (the 'y' tail sweeps back left until ~180).
            s.letters = new List<LetterCut>
            {
                new LetterCut("T", 0), new LetterCut("h", 25), new LetterCut("e", 37),
                new LetterCut("S", 50), new LetterCut("o", 85),
                new LetterCut("n", 98), new LetterCut("g", 111), new LetterCut("e", 138),
                new LetterCut("r", 148), new LetterCut("y", 156),
            };
            AssetDatabase.CreateAsset(s, SettingsPath);
            AssetDatabase.SaveAssets();
            return s;
        }
    }
}
