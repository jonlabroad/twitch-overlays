using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Index of a numbered PNG sequence on disk (e.g. TheSongeryOriginalMusic000.png ... 948.png).
    /// Frames are read from disk on demand, never imported into Assets/.
    /// </summary>
    public class BaseFrameSource
    {
        static readonly Dictionary<string, BaseFrameSource> s_Cache = new Dictionary<string, BaseFrameSource>();
        static readonly Regex k_Numbered = new Regex(@"^(?<prefix>.*?)(?<num>\d+)\.png$", RegexOptions.IgnoreCase);

        public string Folder { get; }
        public string Prefix { get; private set; } = "";
        public int Digits { get; private set; }
        public int FirstNumber { get; private set; }
        /// <summary>Number of files found.</summary>
        public int Count => m_Paths.Count;
        /// <summary>Highest frame number + 1 (frames are 0-based).</summary>
        public int FrameCount { get; private set; }
        public string Error { get; private set; }

        readonly Dictionary<int, string> m_Paths = new Dictionary<int, string>();
        DateTime m_ScannedWriteTime;

        BaseFrameSource(string folder) { Folder = folder; Scan(); }

        public static BaseFrameSource Get(string folder)
        {
            folder = Path.GetFullPath(folder);
            if (!s_Cache.TryGetValue(folder, out var src))
                s_Cache[folder] = src = new BaseFrameSource(folder);
            else
                src.RescanIfChanged();
            return src;
        }

        public void RescanIfChanged()
        {
            try
            {
                if (Directory.Exists(Folder) && Directory.GetLastWriteTimeUtc(Folder) != m_ScannedWriteTime) Scan();
            }
            catch { /* keep previous scan */ }
        }

        public void Scan()
        {
            m_Paths.Clear();
            FrameCount = 0;
            Error = null;
            if (!Directory.Exists(Folder))
            {
                Error = $"Base frame folder not found: {Folder}";
                return;
            }

            m_ScannedWriteTime = Directory.GetLastWriteTimeUtc(Folder);
            int min = int.MaxValue, max = -1;
            foreach (var path in Directory.GetFiles(Folder, "*.png"))
            {
                var m = k_Numbered.Match(Path.GetFileName(path));
                if (!m.Success) continue;
                int n = int.Parse(m.Groups["num"].Value);
                m_Paths[n] = path;
                if (n < min) { min = n; Prefix = m.Groups["prefix"].Value; Digits = m.Groups["num"].Value.Length; }
                if (n > max) max = n;
            }

            if (m_Paths.Count == 0) { Error = $"No numbered PNGs in {Folder}"; return; }
            FirstNumber = min;
            FrameCount = max + 1;
            if (min != 0) Debug.LogWarning($"[OverlayKit] Base sequence starts at {min}, not 0. Frame numbers map 1:1 to file numbers.");
            if (m_Paths.Count != max - min + 1) Debug.LogWarning($"[OverlayKit] Base sequence has gaps ({m_Paths.Count} files for {min}..{max}).");
        }

        public bool TryGetPath(int frame, out string path) => m_Paths.TryGetValue(frame, out path);

        /// <summary>ffmpeg-style pattern, e.g. C:\...\TheSongeryOriginalMusic%03d.png</summary>
        public string FfmpegPattern => Path.Combine(Folder, $"{Prefix}%0{Digits}d.png");
    }

    /// <summary>Small LRU cache of decoded base frames for preview (decoding all ~950 frames would need ~2 GB).</summary>
    public class BaseFrameCache : IDisposable
    {
        readonly int m_Capacity;
        readonly Dictionary<string, LinkedListNode<(string path, Texture2D tex)>> m_Map =
            new Dictionary<string, LinkedListNode<(string, Texture2D)>>();
        readonly LinkedList<(string path, Texture2D tex)> m_Lru = new LinkedList<(string, Texture2D)>();

        public BaseFrameCache(int capacity = 48) { m_Capacity = Mathf.Max(1, capacity); }

        public Texture2D Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (m_Map.TryGetValue(path, out var node))
            {
                m_Lru.Remove(node);
                m_Lru.AddFirst(node);
                return node.Value.tex;
            }

            Texture2D tex;
            try
            {
                var bytes = File.ReadAllBytes(path);
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false)
                {
                    name = Path.GetFileName(path),
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point,
                };
                tex.LoadImage(bytes, true);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OverlayKit] Couldn't load base frame {path}: {e.Message}");
                return null;
            }

            node = m_Lru.AddFirst((path, tex));
            m_Map[path] = node;
            while (m_Lru.Count > m_Capacity)
            {
                var last = m_Lru.Last;
                m_Lru.RemoveLast();
                m_Map.Remove(last.Value.path);
                DestroyTex(last.Value.tex);
            }
            return tex;
        }

        public void Dispose()
        {
            foreach (var e in m_Lru) DestroyTex(e.tex);
            m_Lru.Clear();
            m_Map.Clear();
        }

        static void DestroyTex(Texture2D t)
        {
            if (!t) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(t);
            else UnityEngine.Object.DestroyImmediate(t);
        }
    }
}
