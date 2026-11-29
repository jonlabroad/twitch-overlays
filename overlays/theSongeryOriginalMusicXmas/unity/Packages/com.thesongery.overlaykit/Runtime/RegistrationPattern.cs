using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// Debug/test content for a layer: a 1 px border on the canvas edges, crosshairs at pixel positions
    /// (plus every timing marker that has a position), and alpha test patches with known expected PNG values:
    ///   - red at 50% opacity        -> PNG (255, 0, 0, 128)
    ///   - white, alpha ramp 0..1    -> PNG alpha ramps left to right
    ///   - additive grey 0.5         -> PNG (255, 255, 255, 128)  (additive light mapped to alpha)
    /// Render once and drop into Resolve to confirm alignment, orientation and alpha handling.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class RegistrationPattern : MonoBehaviour
    {
        public OverlayProfile profile;
        public bool border = true;
        public bool markerCrosshairs = true;
        public bool alphaPatches = true;
        public List<Vector2> crosshairs = new List<Vector2> { new Vector2(640, 228) };
        public int crosshairSize = 21;
        public Color color = Color.white;

        Mesh m_Mesh;

        void OnEnable() { Rebuild(); }
        void OnValidate() { if (isActiveAndEnabled) Rebuild(); }

        void OnDisable()
        {
            if (m_Mesh) { if (Application.isPlaying) Destroy(m_Mesh); else DestroyImmediate(m_Mesh); }
        }

        public void Rebuild()
        {
            if (!profile) return;
            var px = profile.Pixels;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;

            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var normal = new List<int>();
            var additive = new List<int>();

            void Rect(List<int> tris, float x, float y, float w, float h, Color cl, Color cr)
            {
                int i = verts.Count;
                verts.Add(px.ToWorld(x, y + h)); cols.Add(cl);
                verts.Add(px.ToWorld(x + w, y + h)); cols.Add(cr);
                verts.Add(px.ToWorld(x + w, y)); cols.Add(cr);
                verts.Add(px.ToWorld(x, y)); cols.Add(cl);
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }

            void Cross(Vector2 c)
            {
                int half = crosshairSize / 2;
                int cx = Mathf.FloorToInt(c.x), cy = Mathf.FloorToInt(c.y);
                Rect(normal, cx - half, cy, half, 1, color, color);         // left arm
                Rect(normal, cx + 1, cy, half, 1, color, color);            // right arm
                Rect(normal, cx, cy - half, 1, crosshairSize, color, color); // vertical incl. center
            }

            if (border)
            {
                int w = profile.width, h = profile.height;
                Rect(normal, 0, 0, w, 1, color, color);
                Rect(normal, 0, h - 1, w, 1, color, color);
                Rect(normal, 0, 1, 1, h - 2, color, color);
                Rect(normal, w - 1, 1, 1, h - 2, color, color);
            }

            foreach (var c in crosshairs) Cross(c);
            if (markerCrosshairs)
                foreach (var m in profile.timing.markers)
                    if (m.hasPosition) Cross(m.pixel);

            if (alphaPatches)
            {
                Rect(normal, 16, 16, 48, 48, new Color(1, 0, 0, 0.5f), new Color(1, 0, 0, 0.5f));
                Rect(normal, 80, 16, 256, 16, new Color(1, 1, 1, 0), new Color(1, 1, 1, 1));
                Rect(additive, 352, 16, 48, 48, new Color(0.5f, 0.5f, 0.5f, 1), new Color(0.5f, 0.5f, 0.5f, 1));
            }

            if (!m_Mesh) m_Mesh = new Mesh { name = "RegistrationPattern", hideFlags = HideFlags.HideAndDontSave };
            m_Mesh.Clear();
            m_Mesh.SetVertices(verts);
            m_Mesh.SetColors(cols);
            m_Mesh.subMeshCount = 2;
            m_Mesh.SetTriangles(normal, 0);
            m_Mesh.SetTriangles(additive, 1);
            m_Mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = m_Mesh;
        }
    }
}
