using UnityEngine;

namespace Gomies.Feedback
{
    /// <summary>
    /// Maillages et textures des effets, générés au démarrage (aucun fichier) :
    /// icosaèdre bas-poly des gouttes (IcosahedronGeometry(1, 0) du prototype),
    /// quad des confettis, points doux, étoile à 4 branches et anneau d'éclaboussure.
    /// </summary>
    public static class FxAssets
    {
        /// <summary>Icosaèdre de rayon 1, faces plates (normales par face : look facetté du prototype).</summary>
        public static Mesh Icosahedron()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var pos = new Vector3[f.Length];
            var nrm = new Vector3[f.Length];
            var idx = new int[f.Length];
            for (int i = 0; i < f.Length; i += 3)
            {
                // three.js est en repère main droite : on inverse l'ordre pour Unity (main gauche)
                Vector3 a = v[f[i]].normalized, b = v[f[i + 2]].normalized, c = v[f[i + 1]].normalized;
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(n, a + b + c) < 0f) { (b, c) = (c, b); n = -n; }
                pos[i] = a; pos[i + 1] = b; pos[i + 2] = c;
                nrm[i] = nrm[i + 1] = nrm[i + 2] = n;
                idx[i] = i; idx[i + 1] = i + 1; idx[i + 2] = i + 2;
            }
            var m = new Mesh { name = "FxIcosahedron" };
            m.vertices = pos;
            m.normals = nrm;
            m.triangles = idx;
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>Quad 0.3 × 0.42 centré (confetti du prototype), double face via le matériau.</summary>
        public static Mesh ConfettiQuad()
        {
            var m = new Mesh { name = "FxConfetti" };
            m.vertices = new[]
            {
                new Vector3(-0.15f, -0.21f, 0f), new Vector3(0.15f, -0.21f, 0f),
                new Vector3(-0.15f, 0.21f, 0f), new Vector3(0.15f, 0.21f, 0f),
            };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }

        public enum Sprite { SoftDot, Star, Ring }

        /// <summary>Texture 64×64 en niveaux de gris (alpha = luminance) pour Gomies/Glow.</summary>
        public static Texture2D Make(Sprite kind, int size = 64)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Fx" + kind,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[size * size];
            float h = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - h) / h, dy = (y - h) / h;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a;
                switch (kind)
                {
                    case Sprite.Star:
                        // cœur lumineux + 4 rayons fins (étincelle de bonbon)
                        float core = Mathf.Exp(-r * r * 18f);
                        float rays = Mathf.Exp(-Mathf.Abs(dx) * 14f) * Mathf.Exp(-Mathf.Abs(dy) * 2.2f)
                                   + Mathf.Exp(-Mathf.Abs(dy) * 14f) * Mathf.Exp(-Mathf.Abs(dx) * 2.2f);
                        a = Mathf.Clamp01(core + rays * 0.8f);
                        break;
                    case Sprite.Ring:
                        // anneau épais à bord doux, intérieur légèrement rempli
                        float ring = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.11f, 2f));
                        a = Mathf.Clamp01(ring + Mathf.SmoothStep(0.8f, 0f, r) * 0.18f);
                        break;
                    default:
                        a = Mathf.Clamp01(1f - r);
                        a *= a;
                        break;
                }
                if (r > 1f) a = 0f;
                byte b = (byte)Mathf.RoundToInt(a * 255f);
                px[y * size + x] = new Color32(255, 255, 255, b);
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
