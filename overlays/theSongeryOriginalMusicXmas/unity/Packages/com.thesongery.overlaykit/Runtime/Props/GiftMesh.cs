using System.Collections.Generic;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// A wrapped present built in code, in its own space: px, y up, bottom face on y = 0, centred on x = z = 0.
    ///  - box: a softly bevelled box (material 0). The ribbon bands round it are painted by the shader from the local
    ///    position (|x| or |z| under the ribbon's half-width), so they stay crisp at any size;
    ///  - bow: loops, tails with V-notched ends and a knot, swept from a flat ribbon strip (materials 1 and 2).
    /// uv0 = (local x, y, z, material). Tangent = the ribbon's direction (box: local +x, the shader works the bands
    /// out itself).
    /// </summary>
    public static class GiftMesh
    {
        public struct Settings
        {
            public Vector3 sizePx;          // width (x), height (y), depth (z)
            public float bevelPx;
            public int bevelSteps;
            public float ribbonHalfPx;      // half the ribbon's width
            public float ribbonThickPx;
            public int loops;
            public float loopLenPx;         // how far a loop reaches out from the knot
            public float loopFat;           // loop thickness as a fraction of its length
            public float loopRiseDeg;       // loop axis above horizontal
            public float loopDroopPx;
            public float loopCurlPx;        // loops lean toward the front by this much at their tip
            public float tailLenPx;         // how far a tail hangs down the front face
            public float tailSpreadDeg;     // tails splay this far either side of straight to the front
            public float notchPx;
            public int segments;            // samples per loop / tail
        }

        public class Data
        {
            public Vector3[] pos, nrm, tan;
            public Vector4[] uv0;
            public int[] tris;
            public float topPx; // highest point (bow included)
        }

        class Builder
        {
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>(), T = new List<Vector3>();
            public readonly List<Vector4> U = new List<Vector4>();
            public readonly List<int> I = new List<int>();

            public int Add(Vector3 p, Vector3 n, Vector3 t, float mat)
            {
                P.Add(p); N.Add(n); T.Add(t); U.Add(new Vector4(p.x, p.y, p.z, mat));
                return P.Count - 1;
            }

            /// <summary>Quad a-b-c-d (in order round its edge), wound so it faces along `facing`.</summary>
            public void Quad(int a, int b, int c, int d, Vector3 facing)
            {
                var n = Vector3.Cross(P[b] - P[a], P[c] - P[a]);
                if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(P[c] - P[a], P[d] - P[a]);
                if (Vector3.Dot(n, facing) >= 0f) { I.Add(a); I.Add(b); I.Add(c); I.Add(a); I.Add(c); I.Add(d); }
                else { I.Add(a); I.Add(c); I.Add(b); I.Add(a); I.Add(d); I.Add(c); }
            }
        }

        public static Data Build(in Settings s)
        {
            var b = new Builder();
            var size = new Vector3(Mathf.Max(4f, s.sizePx.x), Mathf.Max(4f, s.sizePx.y), Mathf.Max(4f, s.sizePx.z));
            float bevel = Mathf.Clamp(s.bevelPx, 0.2f, 0.45f * Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
            RoundedBox(b, new Vector3(0f, size.y * 0.5f, 0f), size * 0.5f, bevel, Mathf.Max(1, s.bevelSteps), 0f, Vector3.right);

            float top = size.y;
            float rw = Mathf.Max(0.5f, s.ribbonHalfPx), th = Mathf.Max(0.2f, s.ribbonThickPx);
            int seg = Mathf.Max(6, s.segments);
            var knot = new Vector3(0f, top + th, 0f);

            // Loops: teardrops out from the knot, spread evenly round it (2 = along +-x, like the ribbon band).
            int loops = Mathf.Max(0, s.loops);
            float rise = s.loopRiseDeg * Mathf.Deg2Rad;
            for (int k = 0; k < loops; k++)
            {
                float phi = Mathf.PI * 2f * k / loops;
                var d = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                var pts = new List<Vector3>();
                for (int i = 0; i <= seg; i++)
                {
                    float t = i / (float)seg;
                    float a = s.loopLenPx * Mathf.Sin(Mathf.PI * t);
                    float c = s.loopFat * s.loopLenPx * Mathf.Sin(2f * Mathf.PI * t);
                    float outw = a * Mathf.Cos(rise) - c * Mathf.Sin(rise);
                    float up = a * Mathf.Sin(rise) + c * Mathf.Cos(rise);
                    float sn = Mathf.Sin(Mathf.PI * t);
                    up -= s.loopDroopPx * sn * sn;
                    var p = knot + d * outw + Vector3.up * Mathf.Max(up, -th * 0.5f) + Vector3.back * (s.loopCurlPx * sn * sn);
                    pts.Add(p);
                }
                // The strip's width lies across the loop's plane; its face normal points out of the loop.
                Sweep(b, pts, Vector3.Cross(Vector3.Cross(d, Vector3.up), (pts[1] - pts[0]).normalized), rw, th, 1f, 0f, false);
            }

            // Tails: out from under the knot toward the front, over the edge and down the front face.
            float hz = size.z * 0.5f, hx = size.x * 0.5f;
            if (s.tailLenPx > 0.5f)
                foreach (float sgn in new[] { -1f, 1f })
                {
                    float beta = sgn * s.tailSpreadDeg * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Sin(beta), 0f, -Mathf.Cos(beta));
                    float reach = hz / Mathf.Max(0.2f, Mathf.Cos(beta));
                    if (Mathf.Abs(dir.x) * reach > hx - rw) reach = (hx - rw) / Mathf.Max(0.05f, Mathf.Abs(dir.x));
                    var edge = new Vector3(dir.x * reach, top, -hz);
                    var pts = new List<Vector3>();
                    float lift = th * 0.6f;
                    int nTop = seg;
                    for (int i = 0; i <= nTop; i++)
                    {
                        float t = i / (float)nTop;
                        var p = Vector3.Lerp(new Vector3(0f, top, 0f), new Vector3(edge.x, top, edge.z + bevel), t);
                        p.y += lift + th * 1.5f * (1f - t) * (1f - t); // tucked up under the knot, flat on the top
                        pts.Add(p);
                    }
                    // Round the edge (radius ~ the bevel), then hang straight down.
                    float rr = bevel + lift;
                    var c0 = new Vector3(edge.x, top - bevel, -hz + bevel);
                    for (int i = 1; i <= 4; i++)
                    {
                        float a = 0.5f * Mathf.PI * i / 4f;
                        pts.Add(c0 + new Vector3(0f, Mathf.Cos(a), -Mathf.Sin(a)) * rr);
                    }
                    var start = pts[pts.Count - 1];
                    int nDown = Mathf.Max(3, seg / 2);
                    for (int i = 1; i <= nDown; i++)
                    {
                        float t = i / (float)nDown;
                        // A slight outward sway so the tail doesn't look glued on.
                        pts.Add(start + new Vector3(sgn * 0.12f * s.tailLenPx * t * t, -s.tailLenPx * t, -0.8f * Mathf.Sin(Mathf.PI * t)));
                    }
                    Sweep(b, pts, Vector3.up, rw * 0.92f, th, 1f, s.notchPx, true);
                }

            // Knot: a small rounded block wrapped round the middle of the loops.
            RoundedBox(b, knot + new Vector3(0f, rw * 0.35f, 0f), new Vector3(rw * 1.05f, rw * 0.8f, rw * 1.0f),
                Mathf.Min(rw * 0.6f, 2.5f), 2, 2f, Vector3.forward);

            float maxY = 0f;
            foreach (var p in b.P) maxY = Mathf.Max(maxY, p.y);
            return new Data
            {
                pos = b.P.ToArray(), nrm = b.N.ToArray(), tan = b.T.ToArray(), uv0 = b.U.ToArray(), tris = b.I.ToArray(),
                topPx = maxY,
            };
        }

        /// <summary>A box with rounded edges: each face's grid is pushed onto the rounded surface (clamp to the inner
        /// box, then out by the bevel radius), so the faces meet smoothly.</summary>
        static void RoundedBox(Builder b, Vector3 centre, Vector3 half, float r, int steps, float mat, Vector3 tangent)
        {
            var inner = new Vector3(Mathf.Max(0f, half.x - r), Mathf.Max(0f, half.y - r), Mathf.Max(0f, half.z - r));
            List<float> Coords(float h)
            {
                var l = new List<float>();
                float hi = Mathf.Max(0f, h - r);
                for (int j = 0; j <= steps; j++) l.Add(-h + r * j / steps);
                if (hi > 1e-3f) { l.Add(0f); l.Add(hi); } // middle + the other bevel start
                for (int j = 1; j <= steps; j++) l.Add(hi + r * j / steps);
                l.Sort();
                for (int k = l.Count - 1; k > 0; k--) if (l[k] - l[k - 1] < 1e-4f) l.RemoveAt(k);
                return l;
            }
            for (int axis = 0; axis < 3; axis++)
                foreach (float sgn in new[] { -1f, 1f })
                {
                    int ua = (axis + 1) % 3, va = (axis + 2) % 3;
                    var cu = Coords(half[ua]); var cv = Coords(half[va]);
                    var face = Vector3.zero; face[axis] = sgn;
                    int nu = cu.Count, nv = cv.Count, start = b.P.Count;
                    for (int iv = 0; iv < nv; iv++)
                        for (int iu = 0; iu < nu; iu++)
                        {
                            var p = Vector3.zero;
                            p[axis] = sgn * half[axis]; p[ua] = cu[iu]; p[va] = cv[iv];
                            var q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                            var off = p - q;
                            var n = off.sqrMagnitude > 1e-10f ? off.normalized : face;
                            b.Add(centre + q + n * r, n, tangent, mat);
                        }
                    for (int iv = 0; iv < nv - 1; iv++)
                        for (int iu = 0; iu < nu - 1; iu++)
                        {
                            int a = start + iv * nu + iu;
                            b.Quad(a, a + 1, a + nu + 1, a + nu, face);
                        }
                }
        }

        /// <summary>
        /// Sweeps a flat ribbon (width 2*halfW, thickness th) along pts with a parallel-transport frame starting from
        /// `normal` (the ribbon's face normal). Three vertices across, so the end can be V-notched by `notch` px.
        /// </summary>
        static void Sweep(Builder b, List<Vector3> pts, Vector3 normal, float halfW, float th, float mat, float notch, bool taperStart)
        {
            int n = pts.Count;
            if (n < 2) return;
            var T = new Vector3[n]; var N = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var t = pts[Mathf.Min(n - 1, i + 1)] - pts[Mathf.Max(0, i - 1)];
                T[i] = t.sqrMagnitude > 1e-10f ? t.normalized : (i > 0 ? T[i - 1] : Vector3.right);
            }
            var n0 = normal - Vector3.Dot(normal, T[0]) * T[0];
            N[0] = n0.sqrMagnitude > 1e-8f ? n0.normalized : Vector3.Cross(T[0], Vector3.forward).normalized;
            for (int i = 1; i < n; i++)
            {
                var v = Quaternion.FromToRotation(T[i - 1], T[i]) * N[i - 1];
                v -= Vector3.Dot(v, T[i]) * T[i];
                N[i] = v.normalized;
            }

            // Per ring: across j = -1, 0, 1, on the front (+N) and back (-N) faces, plus the two edges.
            int ringStart = b.P.Count;
            const int perRing = 10;
            for (int i = 0; i < n; i++)
            {
                var B = Vector3.Cross(T[i], N[i]).normalized;
                float w = halfW;
                if (taperStart) w *= Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(i / 3f)); // gathered under the knot
                for (int j = -1; j <= 1; j++)
                {
                    var c = pts[i] + B * (j * w);
                    if (i == n - 1 && j == 0) c -= T[i] * notch; // V-notch
                    b.Add(c + N[i] * (th * 0.5f), N[i], T[i], mat);
                    b.Add(c - N[i] * (th * 0.5f), -N[i], T[i], mat);
                }
                foreach (float sgn in new[] { -1f, 1f })
                {
                    var c = pts[i] + B * (sgn * w);
                    b.Add(c + N[i] * (th * 0.5f), B * sgn, T[i], mat);
                    b.Add(c - N[i] * (th * 0.5f), B * sgn, T[i], mat);
                }
            }
            for (int i = 0; i < n - 1; i++)
            {
                int r0 = ringStart + i * perRing, r1 = r0 + perRing;
                var B = Vector3.Cross(T[i], N[i]).normalized;
                for (int j = 0; j < 2; j++)
                {
                    int f0 = r0 + j * 2, f1 = r0 + (j + 1) * 2, g0 = r1 + j * 2, g1 = r1 + (j + 1) * 2;
                    b.Quad(f0, f1, g1, g0, N[i]);              // front
                    b.Quad(f0 + 1, f1 + 1, g1 + 1, g0 + 1, -N[i]); // back
                }
                b.Quad(r0 + 6, r0 + 7, r1 + 7, r1 + 6, -B); // edges
                b.Quad(r0 + 8, r0 + 9, r1 + 9, r1 + 8, B);
            }
        }
    }
}
