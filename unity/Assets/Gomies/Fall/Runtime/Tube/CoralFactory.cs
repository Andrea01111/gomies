// Corail mural ramifié. Si des prefabs coral1..4 (GLB du prototype,
// Assets/Gomies/Art/Models) sont assignés sur le Tube, ils servent de
// visuel ; sinon ce générateur produit un équivalent procédural :
// tronc qui part de la paroi vers -X local, 2 à 3 bras, bouts bulbeux.
// Les colliders, eux, sont TOUJOURS les sphères CORAL_COLLIDERS du
// prototype (assets.js), pour garder exactement le même gameplay.
using UnityEngine;

namespace Gomies.Fall
{
    public static class CoralFactory
    {
        /// <summary>Sphères de collision locales d'un cluster (prototype/js/assets.js CORAL_COLLIDERS).</summary>
        public static readonly (Vector3 p, float r)[] Colliders =
        {
            (new Vector3(-0.55f, 0.02f, 0.02f), 0.55f),
            (new Vector3(-1.45f, -0.06f, 0.02f), 0.48f),
            (new Vector3(-2.25f, -0.16f, -0.02f), 0.42f),
            (new Vector3(-1.85f, -0.30f, 0.22f), 0.32f),
        };

        // rose / jaune / violet / orange vif (tube2.jpeg)
        static readonly int[] Body = { 0xFF5FA8, 0xFFD400, 0x9B5BFF, 0xFF8A1F };
        static readonly int[] Tips = { 0xFFB3D6, 0xFFF08A, 0xD2B8FF, 0xFFC48A };

        static Mesh[] _variants;

        /// <summary>Cluster procédural de la variante v (1..4), origine = ancrage paroi, branches vers -X.</summary>
        public static GameObject Build(int variant, Transform parent)
        {
            int v = Mathf.Clamp(variant, 1, 4) - 1;
            _variants ??= new Mesh[8];
            var go = new GameObject("Coral" + (v + 1));
            go.transform.SetParent(parent, false);
            if (!_variants[v * 2]) BuildMeshes(v);
            AddPart(go, _variants[v * 2], FallMaterials.Toon(Body[v]));
            AddPart(go, _variants[v * 2 + 1], FallMaterials.Toon(Tips[v]));
            return go;
        }

        static void AddPart(GameObject go, Mesh m, Material mat)
        {
            var c = new GameObject(m.name);
            c.transform.SetParent(go.transform, false);
            c.AddComponent<MeshFilter>().sharedMesh = m;
            c.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static void BuildMeshes(int v)
        {
            var rng = new SeededRng((uint)(7 + v * 101));
            var branches = new CombineInstance[4 + v % 2];
            var tips = new CombineInstance[branches.Length + 1];
            // tronc : de la paroi (origine) vers le bout bulbeux du dernier collider
            var trunkEnd = new Vector3(-2.35f, -0.12f + rng.Range(-0.1f, 0.1f), 0f);
            branches[0] = Part(ProcMesh.TubeAlong(new Vector3(0.15f, 0, 0), new Vector3(-1.2f, 0.25f, 0), trunkEnd, 10, 0.42f, 8, 0.26f));
            tips[0] = Part(ProcMesh.Sphere(2), trunkEnd, 0.42f);
            for (int i = 1; i < branches.Length; i++)
            {
                float along = rng.Range(-0.6f, -1.9f);
                float up = (i % 2 == 0 ? -1f : 1f) * rng.Range(0.6f, 1.15f);
                var from = new Vector3(along, 0.05f, 0f);
                var to = new Vector3(along - rng.Range(0.3f, 0.8f), up, rng.Range(-0.55f, 0.55f));
                var mid = Vector3.Lerp(from, to, 0.5f) + new Vector3(-0.2f, 0.1f * Mathf.Sign(up), 0f);
                float r0 = rng.Range(0.18f, 0.26f);
                branches[i] = Part(ProcMesh.TubeAlong(from, mid, to, 6, r0, 7, r0 * 0.75f));
                tips[i] = Part(ProcMesh.Sphere(2), to, r0 * 1.55f);
            }
            // pied plaqué contre la paroi
            tips[branches.Length] = Part(ProcMesh.Sphere(2), new Vector3(0.05f, 0f, 0f), 0.62f);
            _variants[v * 2] = Combine(branches, "CoralBranches" + v);
            _variants[v * 2 + 1] = Combine(tips, "CoralTips" + v);
        }

        static CombineInstance Part(Mesh m, Vector3 pos = default, float scale = 1f) =>
            new CombineInstance { mesh = m, transform = Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one * scale) };

        static Mesh Combine(CombineInstance[] parts, string name)
        {
            var m = new Mesh { name = name };
            m.CombineMeshes(parts, true, true);
            m.RecalculateBounds();
            foreach (var p in parts) FallTube.DestroySafe(p.mesh);
            return m;
        }
    }
}
