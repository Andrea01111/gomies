// ============================================================
// GOMIES — Arène · la CUVETTE en 3D (sol + collider + décor de jeu).
// Maillage procédural qui suit exactement ArenaConfig.FloorHeight :
// fond plat (rayon FlatRadius) puis remontée douce jusqu'au bord, et
// un rebord bombé. Dalles bonbon en damier (couleurs de sommet), liseré
// doré qui marque la limite du fond plat (zone du manège), pads
// lumineux et barrières rayées aux positions du prototype.
// Matériaux Gomies/Toon du socle (GomieMaterials), un par sous-maillage.
// Le collider est sur la couche Layers.ArenaFloor : un contact avec
// cette couche = atterrissage pour le module Fall.
// Le décor « château / gradins » (Arène.jpeg) n'est pas ici : il
// s'ajoute autour, la cuvette ne dépend que de la config.
// ============================================================
using System.Collections.Generic;
using Gomies.Arena.Core;
using Gomies.Core;
using Gomies.Rendering;
using UnityEngine;

namespace Gomies.Arena
{
    public sealed class ArenaBowl : MonoBehaviour
    {
        public const int Segments = 96;
        public const int RingsFlat = 10;
        public const int RingsSlope = 12;

        public MeshCollider FloorCollider { get; private set; }
        Transform _spin;
        float _angle;

        public void Build(ArenaConfig cfg, PadSpot[] pads, BarrierSpot[] barriers)
        {
            gameObject.layer = Layers.ArenaFloor;
            var mesh = BuildMesh(cfg);
            if (!TryGetComponent<MeshFilter>(out var mf)) mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            if (!TryGetComponent<MeshRenderer>(out var mr)) mr = gameObject.AddComponent<MeshRenderer>();
            // 4 sous-maillages : dalles A, dalles B (damier), pente, rebord
            mr.sharedMaterials = new[]
            {
                ArenaMaterials.ToonColor(TileA), ArenaMaterials.ToonColor(TileB),
                ArenaMaterials.ToonColor(SlopeColor), ArenaMaterials.ToonColor(RimColor),
            };
            mr.receiveShadows = true;
            if (!TryGetComponent<MeshCollider>(out var mc)) mc = gameObject.AddComponent<MeshCollider>();
            FloorCollider = mc;
            FloorCollider.sharedMesh = mesh;
            FloorCollider.sharedMaterial = new PhysicsMaterial("ArenaFloor") { dynamicFriction = 0.6f, staticFriction = 0.6f, bounciness = 0.1f };

            // liseré doré du fond plat (tourne avec le manège : on voit la cuvette tourner)
            _spin = new GameObject("CarouselMarks").transform;
            _spin.SetParent(transform, false);
            var edge = ArenaMaterials.Part(_spin, "FlatEdge", ArenaMaterials.Ring, ArenaMaterials.Glow,
                new Vector3(0f, 0.03f, 0f), Vector3.one * cfg.FlatRadius, shadows: false);
            ArenaMaterials.Tint(edge, Palette.Gold, null, 1.2f);
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f;
                var dot = ArenaMaterials.Part(_spin, "Mark", ArenaMaterials.Disc, ArenaMaterials.Glow,
                    new Vector3(Mathf.Cos(a) * cfg.FlatRadius * 0.82f, 0.035f, Mathf.Sin(a) * cfg.FlatRadius * 0.82f), Vector3.one * 0.35f, shadows: false);
                ArenaMaterials.Tint(dot, Palette.Cream, null, 0.6f);
            }

            // pads lumineux (alternés cyan / rose comme le prototype)
            for (int i = 0; i < pads.Length; i++)
            {
                var p = pads[i];
                var col = i % 2 == 0 ? Palette.You : Palette.Ai;
                float y = cfg.FloorHeight(Mathf.Sqrt(p.x * p.x + p.z * p.z)) + 0.04f;
                var pad = ArenaMaterials.Part(transform, "Pad" + i, ArenaMaterials.Disc, ArenaMaterials.Toon,
                    new Vector3(p.x, y, p.z), Vector3.one * p.r, shadows: false);
                ArenaMaterials.Tint(pad, col, null, 0.5f);
                var halo = ArenaMaterials.Part(transform, "PadHalo" + i, ArenaMaterials.Ring, ArenaMaterials.Glow,
                    new Vector3(p.x, y + 0.02f, p.z), Vector3.one * p.r * 1.08f, shadows: false);
                ArenaMaterials.Tint(halo, col, null, 1.4f);
            }

            // barrières rayées (bumpers bonbon : fût coloré + couvercle crème)
            for (int i = 0; i < barriers.Length; i++)
            {
                var b = barriers[i];
                var col = i % 2 == 0 ? Palette.Hex(0x35D6F5) : Palette.Ai;
                float y = cfg.FloorHeight(Mathf.Sqrt(b.x * b.x + b.z * b.z));
                var root = new GameObject("Barrier" + i).transform;
                root.SetParent(transform, false);
                root.localPosition = new Vector3(b.x, y, b.z);
                var drum = ArenaMaterials.Part(root, "Drum", ArenaMaterials.Primitive(PrimitiveType.Cylinder), ArenaMaterials.Toon,
                    new Vector3(0f, 0.48f, 0f), new Vector3(b.r * 1.8f, 0.48f, b.r * 1.8f));
                ArenaMaterials.Tint(drum, col);
                var top = ArenaMaterials.Part(root, "Cap", ArenaMaterials.Primitive(PrimitiveType.Sphere), ArenaMaterials.Toon,
                    new Vector3(0f, 0.95f, 0f), new Vector3(b.r * 1.72f, 0.45f, b.r * 1.72f));
                ArenaMaterials.Tint(top, Palette.Cream);
                // pas de collider : le rebond est mathématique (ArenaRules.BarrierTick),
                // comme dans le prototype, pour rester crédible et lisible
            }
        }

        // rotation visuelle des repères du manège (vitesse au bord du fond plat)
        public void SpinMarks(float tangentialSpeed, float flatRadius, float dt)
        {
            if (_spin == null || flatRadius <= 0f) return;
            _angle += tangentialSpeed / flatRadius * dt * Mathf.Rad2Deg;
            _spin.localRotation = Quaternion.Euler(0f, -_angle, 0f);
        }

        static Color TileA => Palette.Hex(0xFFF6E9);
        static Color TileB => Palette.Hex(0xBFF0FF);
        static Color SlopeColor => Palette.Hex(0x7FDDF0);
        static Color RimColor => Palette.Hex(0xFF9FC9);

        // ---------- maillage ----------
        public static Mesh BuildMesh(ArenaConfig cfg)
        {
            float R = cfg.Radius, flat = cfg.FlatRadius;
            int rings = RingsFlat + RingsSlope + 3;                 // + rebord (3 anneaux)
            int seg = Segments;
            var verts = new Vector3[(rings + 1) * (seg + 1) + 1];
            var uvs = new Vector2[verts.Length];
            var sub = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            float lip = cfg.Bowl.Depth + 0.55f;

            // centre
            verts[0] = Vector3.zero; uvs[0] = new Vector2(0.5f, 0.5f);
            for (int r = 0; r <= rings; r++)
            {
                float rd, y;
                if (r <= RingsFlat) { rd = flat * r / RingsFlat; y = 0f; }
                else if (r <= RingsFlat + RingsSlope) { rd = flat + (R - flat) * (r - RingsFlat) / RingsSlope; y = cfg.FloorHeight(rd); }
                else
                {
                    // rebord bombé au-delà du mur logique
                    int k = r - RingsFlat - RingsSlope;
                    float a = k / 3f * Mathf.PI * 0.5f;
                    rd = R + Mathf.Sin(a) * 0.9f;
                    y = cfg.Bowl.Depth + (lip - cfg.Bowl.Depth) * (1f - Mathf.Cos(a)) + (k == 3 ? -0.2f : 0f);
                }
                for (int s = 0; s <= seg; s++)
                {
                    float a = s / (float)seg * Mathf.PI * 2f;
                    int i = 1 + r * (seg + 1) + s;
                    verts[i] = new Vector3(Mathf.Cos(a) * rd, y, Mathf.Sin(a) * rd);
                    uvs[i] = new Vector2(0.5f + Mathf.Cos(a) * rd / (2f * R), 0.5f + Mathf.Sin(a) * rd / (2f * R));
                }
            }
            // éventail central (r = 0 dégénéré : on relie au centre)
            for (int s = 0; s < seg; s++)
            {
                int a = 1 + (seg + 1) + s, b = a + 1;
                var t = sub[(s / 8) % 2];
                t.Add(0); t.Add(b); t.Add(a);
            }
            for (int r = 1; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int i0 = 1 + r * (seg + 1) + s, i1 = i0 + 1;
                    int j0 = i0 + (seg + 1), j1 = j0 + 1;
                    // damier de dalles sur le fond plat, puis pente, puis rebord
                    var t = r < RingsFlat ? sub[((r / 2) + (s / 8)) % 2] : r < RingsFlat + RingsSlope ? sub[2] : sub[3];
                    t.Add(i0); t.Add(j1); t.Add(j0);
                    t.Add(i0); t.Add(i1); t.Add(j1);
                }
            var m = new Mesh { name = "ArenaBowl" };
            m.indexFormat = verts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.vertices = verts;
            m.uv = uvs;
            m.subMeshCount = sub.Length;
            for (int i = 0; i < sub.Length; i++) m.SetTriangles(sub[i], i);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
