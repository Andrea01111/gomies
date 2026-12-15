// ============================================================
// GOMIES — Tore horizontal (plan XZ) de rayon 1 pour les anneaux de
// camp et de PV (TorusGeometry(1, tube, 8, 40) couché du prototype).
// Un mesh partagé par épaisseur de tube.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace Gomies.Character
{
    public static class RingMesh
    {
        static readonly Dictionary<float, Mesh> Cache = new Dictionary<float, Mesh>();

        public static Mesh Get(float tube, int radial = 8, int tubular = 40)
        {
            if (Cache.TryGetValue(tube, out var m) && m != null) return m;
            m = Build(tube, radial, tubular);
            Cache[tube] = m;
            return m;
        }

        public static Mesh Build(float tube, int radial, int tubular)
        {
            var v = new Vector3[(radial + 1) * (tubular + 1)];
            var n = new Vector3[v.Length];
            var idx = new int[radial * tubular * 6];
            int k = 0;
            for (int j = 0; j <= radial; j++)
            {
                float a = j / (float)radial * Mathf.PI * 2f;
                for (int i = 0; i <= tubular; i++)
                {
                    float u = i / (float)tubular * Mathf.PI * 2f;
                    var c = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u));
                    var dir = c * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    v[k] = c + dir * tube;
                    n[k] = dir;
                    k++;
                }
            }
            k = 0;
            for (int j = 1; j <= radial; j++)
                for (int i = 1; i <= tubular; i++)
                {
                    int a = (tubular + 1) * j + i - 1, b = (tubular + 1) * (j - 1) + i - 1;
                    int c = (tubular + 1) * (j - 1) + i, d = (tubular + 1) * j + i;
                    idx[k++] = a; idx[k++] = d; idx[k++] = b;
                    idx[k++] = b; idx[k++] = d; idx[k++] = c;
                }
            var mesh = new Mesh { name = $"GomieRing_{tube:0.###}", vertices = v, normals = n, triangles = idx };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
