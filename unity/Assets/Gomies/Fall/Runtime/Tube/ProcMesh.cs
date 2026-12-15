// Géométries procédurales de la phase de chute (équivalents des
// THREE.*Geometry utilisées par tube.js). Toutes les fonctions rendent un
// Mesh neuf, normales recalculées, prêt pour le static batching.
using System.Collections.Generic;
using UnityEngine;

namespace Gomies.Fall
{
    public static class ProcMesh
    {
        static Mesh Finish(string name, List<Vector3> v, List<int> t, List<Vector2> uv = null, bool smooth = true)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            if (uv != null) m.SetUVs(0, uv);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Surface de révolution autour de Y (THREE.LatheGeometry), phi depuis +Z vers +X.
        /// Face visible à gauche du sens de parcours du profil dans le plan (r, y) :
        /// un profil parcouru dans le sens antihoraire est vu de l'extérieur.
        /// </summary>
        public static Mesh Lathe(IList<Vector2> profile, int segments, float phiStart = 0f, float phiLength = Mathf.PI * 2f)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            int n = profile.Count;
            for (int i = 0; i <= segments; i++)
            {
                float phi = phiStart + i / (float)segments * phiLength;
                float s = Mathf.Sin(phi), c = Mathf.Cos(phi);
                for (int j = 0; j < n; j++) v.Add(new Vector3(profile[j].x * s, profile[j].y, profile[j].x * c));
            }
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < n - 1; j++)
                {
                    int a = i * n + j, b = (i + 1) * n + j;
                    t.Add(a); t.Add(b); t.Add(a + 1);
                    t.Add(b); t.Add(b + 1); t.Add(a + 1);
                }
            return Finish("Lathe", v, t);
        }

        /// <summary>Tore dans le plan XZ (déjà « couché », pas besoin de rotation.x = π/2).</summary>
        public static Mesh Torus(float R, float r, int radial = 8, int tubular = 48)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i <= tubular; i++)
            {
                float u = i / (float)tubular * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u));
                for (int j = 0; j <= radial; j++)
                {
                    float w = j / (float)radial * Mathf.PI * 2f;
                    v.Add(dir * (R + r * Mathf.Cos(w)) + Vector3.up * (r * Mathf.Sin(w)));
                }
            }
            int stride = radial + 1;
            for (int i = 0; i < tubular; i++)
                for (int j = 0; j < radial; j++)
                {
                    int a = i * stride + j, b = (i + 1) * stride + j;
                    t.Add(a); t.Add(a + 1); t.Add(b);
                    t.Add(b); t.Add(a + 1); t.Add(b + 1);
                }
            return Finish("Torus", v, t);
        }

        /// <summary>Cylindre (THREE.CylinderGeometry) ; theta mesuré depuis +Z vers +X.</summary>
        public static Mesh Cylinder(float rTop, float rBot, float h, int radial = 24,
            float thetaStart = 0f, float thetaLen = Mathf.PI * 2f, bool caps = true)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            float hy = h * 0.5f;
            for (int i = 0; i <= radial; i++)
            {
                float th = thetaStart + i / (float)radial * thetaLen;
                float s = Mathf.Sin(th), c = Mathf.Cos(th);
                v.Add(new Vector3(rTop * s, hy, rTop * c));
                v.Add(new Vector3(rBot * s, -hy, rBot * c));
            }
            for (int i = 0; i < radial; i++)
            {
                int a = i * 2;
                t.Add(a); t.Add(a + 1); t.Add(a + 2);
                t.Add(a + 1); t.Add(a + 3); t.Add(a + 2);
            }
            if (caps)
            {
                for (int side = 0; side < 2; side++)
                {
                    float y = side == 0 ? hy : -hy, r = side == 0 ? rTop : rBot;
                    if (r <= 0f) continue;
                    int center = v.Count;
                    v.Add(new Vector3(0f, y, 0f));
                    for (int i = 0; i <= radial; i++)
                    {
                        float th = thetaStart + i / (float)radial * thetaLen;
                        v.Add(new Vector3(r * Mathf.Sin(th), y, r * Mathf.Cos(th)));
                    }
                    for (int i = 0; i < radial; i++)
                    {
                        if (side == 0) { t.Add(center); t.Add(center + 1 + i); t.Add(center + 2 + i); }
                        else { t.Add(center); t.Add(center + 2 + i); t.Add(center + 1 + i); }
                    }
                }
            }
            return Finish("Cylinder", v, t);
        }

        /// <summary>Disque horizontal tourné vers +Y.</summary>
        public static Mesh Disc(float r, int segs = 30)
        {
            var v = new List<Vector3> { Vector3.zero };
            var t = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
            for (int i = 0; i < segs; i++) { t.Add(0); t.Add(i + 2); t.Add(i + 1); }
            return Finish("Disc", v, t);
        }

        /// <summary>Tube le long d'une courbe de Bézier quadratique (tiges de corail).</summary>
        public static Mesh TubeAlong(Vector3 p0, Vector3 p1, Vector3 p2, int segs, float radius, int radial,
            float endRadius = -1f)
        {
            if (endRadius < 0f) endRadius = radius;
            var v = new List<Vector3>();
            var t = new List<int>();
            Vector3 prevN = Vector3.zero;
            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                Vector3 p = (1 - u) * (1 - u) * p0 + 2 * (1 - u) * u * p1 + u * u * p2;
                Vector3 tan = (2 * (1 - u) * (p1 - p0) + 2 * u * (p2 - p1)).normalized;
                if (tan.sqrMagnitude < 1e-6f) tan = Vector3.up;
                Vector3 n = i == 0
                    ? Vector3.Cross(tan, Mathf.Abs(tan.y) < 0.9f ? Vector3.up : Vector3.right).normalized
                    : Vector3.Cross(Vector3.Cross(tan, prevN), tan).normalized;   // transport parallèle
                prevN = n;
                Vector3 b = Vector3.Cross(tan, n);
                float r = Mathf.Lerp(radius, endRadius, u);
                for (int j = 0; j <= radial; j++)
                {
                    float a = j / (float)radial * Mathf.PI * 2f;
                    v.Add(p + (n * Mathf.Cos(a) + b * Mathf.Sin(a)) * r);
                }
            }
            int stride = radial + 1;
            for (int i = 0; i < segs; i++)
                for (int j = 0; j < radial; j++)
                {
                    int a = i * stride + j, c = (i + 1) * stride + j;
                    t.Add(a); t.Add(a + 1); t.Add(c);
                    t.Add(a + 1); t.Add(c + 1); t.Add(c);
                }
            return Finish("TubeAlong", v, t);
        }

        public static Mesh Segment(Vector3 from, Vector3 to, float radius, int radial = 6) =>
            TubeAlong(from, (from + to) * 0.5f, to, 1, radius, radial);

        // ---------- icosphère ----------
        static readonly Dictionary<int, (Vector3[] v, int[] t)> _ico = new Dictionary<int, (Vector3[], int[])>();

        /// <summary>Sommets/triangles d'une icosphère unitaire (cache par niveau).</summary>
        public static (Vector3[] v, int[] t) Icosphere(int detail)
        {
            if (_ico.TryGetValue(detail, out var c)) return c;
            float p = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var t = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int d = 0; d < detail; d++)
            {
                var mid = new Dictionary<long, int>();
                var nt = new List<int>(t.Count * 4);
                int Mid(int a, int b)
                {
                    long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (mid.TryGetValue(k, out int idx)) return idx;
                    v.Add(((v[a] + v[b]) * 0.5f).normalized);
                    mid[k] = v.Count - 1;
                    return v.Count - 1;
                }
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], cc = t[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, cc), ca = Mid(cc, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, cc, ca, bc, ab, bc, ca });
                }
                t = nt;
            }
            c = (v.ToArray(), t.ToArray());
            _ico[detail] = c;
            return c;
        }

        public static Mesh Sphere(int detail = 2)
        {
            var (v, t) = Icosphere(detail);
            return Finish("Sphere", new List<Vector3>(v), new List<int>(t));
        }

        static Mesh _brain;
        /// <summary>Corail-cerveau : sphère à sillons, légèrement écrasée (tube.js brainGeo).</summary>
        public static Mesh Brain()
        {
            if (_brain) return _brain;
            var (src, t) = Icosphere(4);
            var v = new List<Vector3>(src.Length);
            foreach (var s in src)
            {
                float k = Mathf.Sin(s.x * 9f + Mathf.Sin(s.y * 7f) * 1.6f) * Mathf.Cos(s.z * 8f - s.y * 3f);
                var p = s * (1f + 0.075f * k);
                p.y *= 0.86f;
                v.Add(p);
            }
            _brain = Finish("BrainCoral", v, new List<int>(t));
            return _brain;
        }

        /// <summary>Plateau festonné du corail-table (tube.js _makeTableCoral).</summary>
        public static Mesh TableTop(float rad, float phase)
        {
            var m = Cylinder(rad, rad * 0.82f, 0.55f, 30);
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                float r = Mathf.Sqrt(v[i].x * v[i].x + v[i].z * v[i].z);
                if (r < 0.01f) continue;
                float th = Mathf.Atan2(v[i].z, v[i].x);
                float k = 1f + 0.07f * Mathf.Sin(th * 7f + phase * 3f) + 0.04f * Mathf.Sin(th * 13f);
                v[i].x *= k; v[i].z *= k;
            }
            m.vertices = v;
            m.RecalculateNormals();
            m.RecalculateBounds();
            m.name = "TableCoral";
            return m;
        }

        /// <summary>Chevron plat posé sur XZ, pointe vers +X.</summary>
        public static Mesh Chevron()
        {
            var v = new List<Vector3>
            {
                new Vector3(0.45f, 0, 0), new Vector3(-0.3f, 0, 0.45f), new Vector3(-0.08f, 0, 0), new Vector3(-0.3f, 0, -0.45f),
            };
            var t = new List<int> { 0, 2, 1, 0, 3, 2 };
            return Finish("Chevron", v, t);
        }

        /// <summary>Octaèdre (repère lumineux des portes).</summary>
        public static Mesh Octahedron(float r)
        {
            var v = new List<Vector3>
            {
                new Vector3(r,0,0), new Vector3(-r,0,0), new Vector3(0,r,0), new Vector3(0,-r,0), new Vector3(0,0,r), new Vector3(0,0,-r),
            };
            var t = new List<int> { 2,4,0, 2,1,4, 2,5,1, 2,0,5, 3,0,4, 3,4,1, 3,1,5, 3,5,0 };
            return Finish("Octahedron", v, t);
        }
    }
}
