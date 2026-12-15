// ============================================================
// GOMIES — FallTube : tube de verre, plateau de départ et récif.
// Port de prototype/js/tube.js (v0.4) :
//  · plateau de départ suspendu au-dessus du tube (anneau rayé façon
//    manège, ampoules, jambes de force, un emplacement coloré par
//    joueur, chevrons, trappe iris de 6 pétales ouverte au GO) ;
//  · récif 100 % corail, une couleur = une lecture : corail mural et
//    bras rotatifs = dégâts ; corail-cerveau turquoise = rebond ;
//    corail-table menthe = sûr, on marche dessus ; « portes »
//    lumineuses aux deux passages de chaque rangée ;
//  · verre : colonne d'eau qui fonce avec la profondeur, caustiques,
//    graduations tous les 12 u (shader Gomies/TubeGlass), bulles.
// Génération seedée (SeededRng = mulberry32) : même seed = même récif
// que le prototype web.
// ============================================================
using System.Collections.Generic;
using Gomies.Core;
using Gomies.Rendering;
using UnityEngine;

namespace Gomies.Fall
{
    public class FallTube : MonoBehaviour
    {
        [Tooltip("Visuels des coraux muraux. Vide = coral1..4 de la ModelLibrary, sinon corail procédural.")]
        public GameObject[] coralPrefabs;
        [Tooltip("Shader du verre (Gomies/TubeGlass si vide)")]
        public Shader glassShader;

        // lecture des obstacles par couleur (tube.js)
        const int CBounce = 0x21E0CE;   // corail-cerveau : rebondit, sans dégâts
        const int CSafe = 0x7CF7D0;     // corail-table : sûr, on marche dessus
        const int CGate = 0xB9FFE2;     // passage libre dans une rangée
        const int CoralVariants = 4;

        public readonly List<ObstacleRow> Rows = new List<ObstacleRow>();
        public bool Built { get; private set; }

        FallConfig _cfg;
        SeededRng _rng;
        Transform _static, _dynamic, _colliders;
        readonly Dictionary<int, Transform> _bands = new Dictionary<int, Transform>();
        readonly List<Bar> _bars = new List<Bar>();
        readonly List<Bumper> _bumpers = new List<Bumper>();
        readonly List<GlowRing> _glowRings = new List<GlowRing>();
        readonly List<Petal> _petals = new List<Petal>();
        readonly List<Object> _owned = new List<Object>();   // meshes / matériaux à détruire
        Material _glassMat;
        ParticleSystem _bubbles;
        float _gateT = -1f, _t;
        int _coralCount;

        class Bar { public Rigidbody body; public float angVel; public float yaw; }
        class Bumper { public Transform tr; public float punch; }
        class GlowRing { public Material mat; public float y; public bool entrance; }
        class Petal { public Transform tr; public float dx, dz; }

        static readonly int TimeId = Shader.PropertyToID("_TubeTime");

        // ------------------------------------------------------------
        /// <summary>
        /// Construit tout le tube. slotOwners : un camp par emplacement du
        /// plateau (ordre = numéro d'emplacement, voir DeckLayout).
        /// </summary>
        public void Build(uint seed, IReadOnlyList<Owner> slotOwners, FallConfig cfg = null)
        {
            Clear();
            _cfg = cfg ? cfg : FallConfig.Active;
            _rng = new SeededRng(seed);
            _static = NewChild("Static", transform);
            _dynamic = NewChild("Dynamic", transform);
            _colliders = NewChild("Colliders", transform);

            BuildGlass();
            BuildDeck(slotOwners);
            GenerateObstacles();
            MakeWalkPlatforms();
            BuildBubbles();
            FinalizeBands();
            Built = true;
        }

        // ---------- verre : fresnel, colonne d'eau, graduations ----------
        void BuildGlass()
        {
            var T = _cfg.tube;
            float height = T.top - T.exit, midY = (T.top + T.exit) * 0.5f;
            var sh = glassShader ? glassShader : Shader.Find("Gomies/TubeGlass");
            _glassMat = sh ? new Material(sh) : FallMaterials.Glow(0xBFEFFF, 0.18f, false);
            _glassMat.name = "TubeGlass";
            _glassMat.SetFloat("_Top", T.top);
            _glassMat.SetFloat("_Exit", T.exit);
            _owned.Add(_glassMat);
            var shell = MeshObject("Glass", Own(ProcMesh.Cylinder(T.radius, T.radius, height, 56, caps: false)), _glassMat, _dynamic);
            shell.transform.localPosition = new Vector3(0, midY, 0);
            shell.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // liserés haut / bas
            var rim = Own(ProcMesh.Torus(T.radius - 0.04f, 0.13f, 8, 64));
            foreach (float y in new[] { T.top - 0.2f, T.exit + 0.2f })
                MeshObject("Rim", rim, FallMaterials.Glow(0xBFF0FF, 0.22f), _dynamic).transform.localPosition = new Vector3(0, y, 0);

            // anneaux de profondeur fins, collés au verre
            var ring = Own(ProcMesh.Torus(T.radius - 0.05f, 0.07f, 6, 72));
            for (float y = T.exit + 30f; y < T.top - 20f; y += 65f)
            {
                var m = Own(FallMaterials.Glow(0x9FE8FF, 0.16f, false));
                MeshObject("DepthRing", ring, m, _dynamic).transform.localPosition = new Vector3(0, y, 0);
                _glowRings.Add(new GlowRing { mat = m, y = y });
            }
        }

        // ---------- PLATEAU DE DÉPART ----------
        void BuildDeck(IReadOnlyList<Owner> slotOwners)
        {
            var T = _cfg.tube;
            float y = _cfg.DeckY, rIn = T.deckHoleR, rOut = T.deckR, th = 0.7f;
            var deck = NewChild("Deck", Band(T.top));
            deck.localPosition = new Vector3(0, y, 0);

            // profil de l'anneau (bord arrondi, lèvre intérieure), parcouru
            // dans le sens antihoraire du plan (r, y) pour être vu de l'extérieur
            var prof = new List<Vector2>
            {
                new Vector2(rIn, -th * 0.5f),
                new Vector2(rIn + 0.6f, -th * 1.25f),
                new Vector2(rOut - 0.25f, -th),
                new Vector2(rOut, -th * 0.45f),
                new Vector2(rOut - 0.08f, -0.08f),
                new Vector2(rOut - 0.35f, 0f),
                new Vector2(rIn, 0f),
                new Vector2(rIn - 0.12f, -th * 0.1f),
                new Vector2(rIn, -th * 0.5f),
            };
            const int N = 16;
            for (int i = 0; i < N; i++)
            {
                var seg = Own(ProcMesh.Lathe(prof, 3, i / (float)N * Mathf.PI * 2f, Mathf.PI * 2f / N));
                MeshObject("Stripe", seg, FallMaterials.Toon(i % 2 == 0 ? 0xFFF1D6 : 0xFF7FB8), deck);
            }
            MeshObject("Lip", Own(ProcMesh.Torus(rIn, 0.16f, 8, 48)), FallMaterials.Toon(0xFFC93C), deck);
            MeshObject("Edge", Own(ProcMesh.Torus(rOut - 0.1f, 0.2f, 8, 64)), FallMaterials.Toon(0xD2418B), deck)
                .transform.localPosition = new Vector3(0, -0.2f, 0);
            // ampoules de manège
            var bulb = Own(ProcMesh.Sphere(1));
            for (int i = 0; i < 24; i++)
            {
                float a = i / 24f * Mathf.PI * 2f;
                var b = MeshObject("Bulb", bulb, FallMaterials.Toon(i % 2 == 1 ? 0xFFF6B0 : 0xFFFFFF), deck);
                b.transform.localPosition = FallMath.Polar(a, rOut - 0.1f, 0.02f);
                b.transform.localScale = Vector3.one * 0.16f;
            }
            // jambes de force : le plateau repose sur le bord du tube
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f;
                var from = FallMath.Polar(a, rOut - 1.2f, -th);
                var to = FallMath.Polar(a, T.radius + 0.1f, -T.deckRise);
                MeshObject("Strut", Own(ProcMesh.Segment(from, to, 0.22f)), FallMaterials.Toon(0xD2418B), deck);
            }
            // emplacements (couleur du camp) + chevrons vers l'ouverture
            var pad = Own(ProcMesh.Cylinder(1.15f, 1.25f, 0.14f, 28));
            var inner = Own(ProcMesh.Cylinder(0.8f, 0.8f, 0.16f, 28));
            var chev = Own(ProcMesh.Chevron());
            var halo = Own(ProcMesh.Torus(1f, 0.06f, 6, 48));
            int n = slotOwners != null ? slotOwners.Count : 0;
            for (int s = 0; s < n; s++)
            {
                var slot = DeckLayout.Slot(s, n, _cfg);
                var col = Palette.OwnerColor(slotOwners[s]);
                int colHex = ToHex(col);
                MeshObject("SlotPad", pad, FallMaterials.Toon(colHex), deck).transform.localPosition = new Vector3(slot.x, 0.07f, slot.z);
                MeshObject("SlotInner", inner, FallMaterials.Toon(0xFFFFFF), deck).transform.localPosition = new Vector3(slot.x, 0.08f, slot.z);
                for (int k = 0; k < 2; k++)
                {
                    float f = (T.deckSlotR - 1.5f - k * 0.7f) / T.deckSlotR;
                    var c = MeshObject("Chevron", chev, FallMaterials.Toon(k == 1 ? 0xFFC93C : 0xFFE38A), deck);
                    c.transform.localPosition = new Vector3(slot.x * f, 0.04f, slot.z * f);
                    c.transform.localRotation = FallMath.Yaw(Mathf.PI - slot.a);   // +X -> vers l'ouverture
                }
                // halo pulsant de l'emplacement (hors batching)
                var hm = Own(FallMaterials.Glow(colHex, 0.6f, false));
                var h = MeshObject("SlotHalo", halo, hm, _dynamic);
                h.transform.localPosition = new Vector3(slot.x, y + 0.2f, slot.z);
                h.transform.localScale = Vector3.one * 1.45f;
                _glowRings.Add(new GlowRing { mat = hm, y = y, entrance = true });
            }

            // trappe iris : 6 pétales animés à l'ouverture
            for (int i = 0; i < 6; i++)
            {
                float a0 = i / 6f * Mathf.PI * 2f;
                var geo = Own(ProcMesh.Cylinder(rIn - 0.05f, rIn - 0.05f, 0.22f, 8, a0, Mathf.PI / 3f));
                var p = MeshObject("Petal", geo, FallMaterials.Toon(i % 2 == 1 ? 0xFFD84D : 0xFFF1D6), _dynamic);
                p.transform.localPosition = new Vector3(0, y - 0.12f, 0);
                float mid = a0 + Mathf.PI / 6f;
                // Cylinder : theta mesuré depuis +Z vers +X
                _petals.Add(new Petal { tr = p.transform, dx = Mathf.Sin(mid), dz = Mathf.Cos(mid) });
            }
            // halo doré de l'ouverture
            var gm = Own(FallMaterials.Glow(0xFFC93C, 0.65f, false));
            var gh = MeshObject("HoleHalo", halo, gm, _dynamic);
            gh.transform.localPosition = new Vector3(0, y + 0.08f, 0);
            gh.transform.localScale = Vector3.one * (rIn + 0.25f);
            _glowRings.Add(new GlowRing { mat = gm, y = T.top, entrance = true });
        }

        /// <summary>GO : la trappe s'ouvre (les pétales glissent sous le plateau).</summary>
        public void OpenGate()
        {
            if (_gateT < 0f) _gateT = 0f;
        }

        public bool GateOpen => _gateT >= 0f;

        // ---------- obstacles organiques ----------
        void GenerateObstacles()
        {
            var T = _cfg.tube;
            float y = T.top - 16f;
            bool first = true;
            string lastKind = "";
            while (y >= T.obstacleMinY)
            {
                string kind = first ? "coral" : PickKind();
                if (kind == lastKind && kind != "coral") kind = "coral";   // varier le rythme
                first = false;
                lastKind = kind;
                switch (kind)
                {
                    case "coral": MakeCoralRow(y, false); break;
                    case "branch": MakeCoralRow(y, true); break;
                    case "bar": MakeOrganicBar(y); break;
                    default: MakeBrainCorals(y); break;
                }
                y -= _rng.Range(T.obstacleStep.x, T.obstacleStep.y);
            }
        }

        // un récif 100 % corail : chaque famille a UNE lecture
        string PickKind()
        {
            float r = _rng.Next();
            if (r < 0.36f) return "coral";    // rangée murale à 2 passages (dégâts)
            if (r < 0.56f) return "branch";   // rangée organique décalée (dégâts)
            if (r < 0.78f) return "brain";    // corail-cerveau turquoise (rebond)
            return "bar";                     // bras de corail rotatif (dégâts)
        }

        // cluster de corail fixé à la paroi (origine = ancrage, branche vers -X)
        void PlaceCoral(float a, float y, float scale)
        {
            float R = _cfg.tube.radius;
            int variant = 1 + ((_coralCount + Mathf.FloorToInt(a * 10f)) % CoralVariants);
            _coralCount++;
            var anchor = FallMath.Polar(a, R - 0.2f, y);
            var rot = FallMath.Yaw(-a);
            var cluster = CoralVisual(variant, Band(y));
            cluster.transform.localPosition = anchor;
            cluster.transform.localRotation = rot;
            cluster.transform.localScale = Vector3.one * scale;
            StripColliders(cluster);

            // colliders : sphères locales tournées vers l'angle a
            foreach (var (p, r) in CoralFactory.Colliders)
                AddBall(anchor + rot * (p * scale), r * scale, ObstacleKind.Coral, y);
        }

        // visuel d'un corail : prefab assigné > GLB du prototype (ModelLibrary) > procédural
        GameObject CoralVisual(int variant, Transform parent)
        {
            var prefab = coralPrefabs != null && coralPrefabs.Length >= variant ? coralPrefabs[variant - 1] : null;
            var lib = ModelLibrary.Active;
            string key = "coral" + variant;
            GameObject model = null;
            if (prefab) model = Instantiate(prefab);
            else if (lib && lib.Has(key)) model = lib.Get(key);
            if (!model) return CoralFactory.Build(variant, parent);
            // L'import glTF peut retourner l'axe X (main droite -> main gauche) : on
            // remet les branches vers -X local, comme le cluster du prototype.
            var holder = new GameObject(key);
            holder.transform.SetParent(parent, false);
            model.transform.SetParent(holder.transform, false);
            model.transform.localPosition = Vector3.zero;
            var rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                if (holder.transform.InverseTransformPoint(b.center).x > 0f)
                    model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            return holder;
        }

        // rangée à DEUX passages opposés : on CHOISIT un chemin
        void MakeCoralRow(float y, bool organic)
        {
            float gapAngle = _rng.Angle();
            int n = organic ? _rng.Int(2, 3) : _rng.Int(3, 4);
            float total = Mathf.PI * 2f;
            for (int i = 0; i < n; i++)
            {
                float a = gapAngle + 0.95f + (i + 0.5f) * ((total - 1.9f) / n);
                float yy = organic ? y + _rng.Range(-3.2f, 3.2f) : y;
                PlaceCoral(a, yy, organic ? _rng.Range(1.15f, 1.45f) : _rng.Range(1.25f, 1.5f));
            }
            // « portes » : un anneau menthe marque chaque passage libre
            var ring = Own(ProcMesh.Torus(1f, 0.06f, 6, 48));
            var dot = Own(ProcMesh.Octahedron(0.5f));
            foreach (float ga in new[] { gapAngle, gapAngle + Mathf.PI })
            {
                var pos = FallMath.Polar(ga, _cfg.tube.radius * 0.58f, y + 2.6f);
                var g = MeshObject("Gate", ring, FallMaterials.Glow(CGate, 0.4f), Band(y));
                g.transform.localPosition = pos;
                g.transform.localScale = Vector3.one * 2.1f;
                var d = MeshObject("GateDot", dot, FallMaterials.Glow(CGate, 0.55f), Band(y));
                d.transform.localPosition = pos;
                d.transform.localScale = new Vector3(0.35f, 0.5f, 0.35f);
            }
            Rows.Add(new ObstacleRow { kind = ObstacleRow.RowKind.Arc, y = y, gapAngle = gapAngle, gap2 = gapAngle + Mathf.PI });
        }

        // bras rotatif organique : collider boîte KINÉMATIQUE, visuel = 2 branches
        void MakeOrganicBar(float y)
        {
            float angVel = _rng.Sign() * _rng.Range(0.5f, 0.85f);
            float yaw = _rng.Angle();
            var go = new GameObject("CoralBar") { layer = Layers.Obstacle };
            go.transform.SetParent(_dynamic, false);
            go.transform.localPosition = new Vector3(0, y, 0);
            go.transform.localRotation = FallMath.Yaw(yaw);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(5.4f, 0.45f, 0.55f) * 2f;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var tag = go.AddComponent<FallObstacle>();
            tag.kind = ObstacleKind.Bar;
            tag.rowY = y;

            int v = 1 + _rng.Int(0, CoralVariants - 1);
            for (int s = -1; s <= 1; s += 2)
            {
                var arm = CoralVisual(v, go.transform);
                StripColliders(arm);
                arm.transform.localPosition = new Vector3(0.3f * s, 0.05f, 0);
                if (s > 0) arm.transform.localRotation = Quaternion.Euler(0, 180f, 0);   // branche miroir vers +X
                arm.transform.localScale = Vector3.one * 1.15f;
            }
            var knuckle = MeshObject("Knuckle", Own(ProcMesh.Sphere(2)), FallMaterials.Toon(0xFF5F8E), go.transform);
            knuckle.transform.localScale = Vector3.one * 0.62f;

            var bar = new Bar { body = rb, angVel = angVel, yaw = yaw };
            _bars.Add(bar);
            Rows.Add(new ObstacleRow
            {
                kind = ObstacleRow.RowKind.Bar, y = y, angVel = angVel,
                // angle dans la convention du prototype (atan2 du quaternion)
                angle = () => bar.yaw,
            });
        }

        // CORAUX-CERVEAUX turquoise : rebondissent (aucun dégât), reliés à la paroi
        void MakeBrainCorals(float y)
        {
            int n = _rng.Int(2, 3);
            float baseA = _rng.Angle();
            float R = _cfg.tube.radius;
            var angles = new float[n];
            var glowMesh = Own(ProcMesh.Sphere(2));
            for (int i = 0; i < n; i++)
            {
                float a = baseA + i * _rng.Range(1.5f, 2.3f);
                angles[i] = a;
                float d = _rng.Range(3.0f, 4.2f);
                float rad = _rng.Range(1.05f, 1.3f);
                float yy = y + _rng.Range(-1.5f, 1.5f);
                var c = FallMath.Polar(a, d, yy);
                var col = AddBall(c, rad * 0.92f, ObstacleKind.Bumper, yy);

                var g = new GameObject("BrainCoral");
                g.transform.SetParent(_dynamic, false);
                g.transform.localPosition = c;
                g.transform.localRotation = FallMath.Yaw(_rng.Angle());
                var brain = MeshObject("Brain", ProcMesh.Brain(), FallMaterials.Toon(CBounce), g.transform);
                brain.transform.localScale = Vector3.one * rad;
                var glow = MeshObject("Glow", glowMesh, FallMaterials.Glow(CBounce, 0.18f), g.transform);
                glow.transform.localScale = Vector3.one * (rad * 0.62f * 2.05f);
                var st = new Bumper { tr = g.transform };
                _bumpers.Add(st);
                col.GetComponent<FallObstacle>().Hit += () => st.punch = 1f;

                // tige : de la paroi jusque sous la boule
                var wall = FallMath.Polar(a, R - 0.2f, yy - 1.6f);
                var mid = FallMath.Polar(a, d + rad + 0.8f, yy - 1.2f);
                var end = FallMath.Polar(a, d + rad * 0.5f, yy - rad * 0.4f);
                MeshObject("Stem", Own(ProcMesh.TubeAlong(wall, mid, end, 10, 0.24f, 6)), FallMaterials.Toon(0x14A89A), Band(yy));
            }
            // petits polypes muraux (décor) pour annoncer la famille de loin
            for (int i = 0; i < 3; i++)
            {
                float a = _rng.Angle();
                var p = MeshObject("Polyp", ProcMesh.Brain(), FallMaterials.Toon(0x63F0E0), Band(y));
                p.transform.localScale = Vector3.one * _rng.Range(0.35f, 0.6f);
                p.transform.localPosition = FallMath.Polar(a, R - 0.35f, y + _rng.Range(-4f, 4f));
            }
            Rows.Add(new ObstacleRow { kind = ObstacleRow.RowKind.Bumper, y = y, angles = angles });
        }

        // Plateformes PRATICABLES : le Gomie s'y pose, marche seul, saute seul
        void MakeWalkPlatforms()
        {
            var T = _cfg.tube;
            float y = T.top - 30f, R = T.radius;
            while (y >= T.obstacleMinY + 6f)
            {
                float a = _rng.Angle();
                float d = _rng.Range(R * 0.30f, R * 0.52f);
                var center = FallMath.Polar(a, d, y);
                // collider OCTOGONAL (2 carrés dont un tourné de 45°)
                float rad = _rng.Range(2.4f, 3.2f);
                float h = rad * 0.95f;
                foreach (float rotDeg in new[] { 0f, 45f })
                {
                    var go = new GameObject("TablePlatform") { layer = Layers.Platform };
                    go.transform.SetParent(_colliders, false);
                    go.transform.localPosition = center;
                    go.transform.localRotation = Quaternion.Euler(0, rotDeg, 0);
                    go.AddComponent<BoxCollider>().size = new Vector3(h * 2f, 0.6f, h * 2f);
                    var tag = go.AddComponent<FallObstacle>();
                    tag.kind = ObstacleKind.Walk;
                    tag.rowY = y;
                    tag.platformCenter = center + Vector3.up * 0.3f;
                    tag.platformHalf = h;
                }
                MakeTableCoral(center, rad, a);
                Rows.Add(new ObstacleRow { kind = ObstacleRow.RowKind.Walk, y = y, angles = new[] { a } });
                y -= _rng.Range(T.platformStep.x, T.platformStep.y);
            }
        }

        // CORAIL-TABLE : plateau festonné menthe, pied tordu vers la paroi, liseré lumineux
        void MakeTableCoral(Vector3 c, float rad, float a)
        {
            float y = c.y;
            var band = Band(y);
            MeshObject("TableTop", Own(ProcMesh.TableTop(rad, a)), FallMaterials.Toon(0x6BE3A5), band)
                .transform.localPosition = c + Vector3.up * 0.02f;
            MeshObject("TableCap", Own(ProcMesh.Disc(rad * 0.93f)), FallMaterials.Toon(0xB8F7D4), band)
                .transform.localPosition = c + Vector3.up * 0.3f;
            var dotMesh = Own(ProcMesh.Sphere(1));
            for (int i = 0; i < 9; i++)
            {
                float da = _rng.Angle(), dr = Mathf.Sqrt(_rng.Next()) * rad * 0.8f;
                var dt = MeshObject("Polka", dotMesh, FallMaterials.Toon(0x3CC98A), band);
                dt.transform.localScale = new Vector3(0.13f, 0.052f, 0.13f);
                dt.transform.localPosition = c + FallMath.Polar(da, dr, 0.31f);
            }
            float R = _cfg.tube.radius;
            float dEdge = new Vector2(c.x, c.z).magnitude + rad * 0.55f;
            var wall = FallMath.Polar(a, R - 0.2f, y - 2.6f);
            var mid = FallMath.Polar(a, R - 0.6f, y - 0.9f);
            var end = FallMath.Polar(a, dEdge, y - 0.15f);
            MeshObject("TableStem", Own(ProcMesh.TubeAlong(wall, mid, end, 10, 0.32f, 7)), FallMaterials.Toon(0x2FA67A), band);
            var ring = MeshObject("TableRing", Own(ProcMesh.Torus(1f, 0.06f, 6, 48)), FallMaterials.Glow(CSafe, 0.5f), _dynamic);
            ring.transform.localPosition = c + Vector3.up * 0.34f;
            ring.transform.localScale = Vector3.one * (rad * 1.04f);
        }

        // BULLES : remontent dans tout le tube (lecture de la vitesse de chute)
        void BuildBubbles()
        {
            var T = _cfg.tube;
            var go = new GameObject("Bubbles");
            go.transform.SetParent(_dynamic, false);
            go.transform.localPosition = new Vector3(0, T.exit, 0);
            go.transform.localRotation = Quaternion.Euler(-90f, 0, 0);    // émet vers +Y
            _bubbles = go.AddComponent<ParticleSystem>();
            _bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _bubbles.main;
            float speedMin = 1.2f, speedMax = 3.2f;
            float life = (T.top - T.exit) / ((speedMin + speedMax) * 0.5f);
            main.startLifetime = life;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = 0.42f;
            main.maxParticles = Mathf.Max(16, T.bubbles);
            main.prewarm = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = new Color(0.86f, 0.98f, 1f, 0.55f);
            var em = _bubbles.emission;
            em.rateOverTime = T.bubbles / life;
            var shape = _bubbles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;     // disque de base, émission selon l'axe
            shape.angle = 0f;
            shape.radius = T.radius - 0.6f;
            shape.radiusThickness = 1f;
            var noise = _bubbles.noise;          // léger zigzag
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.4f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = BubbleMaterial();
            _bubbles.Play();
        }

        Material BubbleMaterial()
        {
            var sh = Shader.Find("Gomies/FallBubble");
            if (!sh) return FallMaterials.Glow(0xDCFAFF, 0.55f);
            return Own(new Material(sh) { name = "TubeBubble" });
        }

        // ---------- regroupement statique par bande verticale de 100 u ----------
        Transform Band(float y)
        {
            int b = Mathf.FloorToInt(y / 100f);
            if (_bands.TryGetValue(b, out var t)) return t;
            t = NewChild("Band" + b, _static);
            _bands[b] = t;
            return t;
        }

        // fusionne chaque bande (N meshes -> ~1 draw par matériau), le
        // culling peut ensuite exclure les bandes hors champ
        void FinalizeBands()
        {
            foreach (var kv in _bands)
            {
                foreach (var r in kv.Value.GetComponentsInChildren<MeshRenderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                StaticBatchingUtility.Combine(kv.Value.gameObject);
            }
        }

        // ---------- mise à jour ----------
        void FixedUpdate()
        {
            // bras rotatifs : rotation kinématique (pousse les Gomies)
            float dt = Time.fixedDeltaTime;
            foreach (var b in _bars)
            {
                b.yaw += b.angVel * dt;
                b.body.MoveRotation(transform.rotation * FallMath.Yaw(b.yaw));
            }
        }

        void Update()
        {
            if (!Built) return;
            float dt = Time.deltaTime;
            _t += dt;
            if (_glassMat) _glassMat.SetFloat(TimeId, _t);
            var T = _cfg.tube;
            // trappe iris : les pétales glissent sous le plateau puis disparaissent
            if (_gateT >= 0f && _gateT < 1f)
            {
                _gateT = Mathf.Min(1f, _gateT + dt / T.gateOpenTime);
                float e = 1f - Mathf.Pow(1f - _gateT, 3f);
                float y0 = _cfg.DeckY - 0.12f;
                foreach (var p in _petals)
                {
                    p.tr.localPosition = new Vector3(p.dx * e * T.deckHoleR * 1.05f, y0 - e * 0.5f, p.dz * e * T.deckHoleR * 1.05f);
                    p.tr.localScale = Vector3.one * (1f - e * 0.35f);
                    if (_gateT >= 1f) p.tr.gameObject.SetActive(false);
                }
            }
            // cerveaux : squash visuel quand percutés
            foreach (var bp in _bumpers)
            {
                if (bp.punch <= 0f) continue;
                bp.punch = Mathf.Max(0f, bp.punch - dt * 5f);
                bp.tr.localScale = new Vector3(1f + bp.punch * 0.25f, Mathf.Max(0.55f, 1f - bp.punch * 0.45f), 1f + bp.punch * 0.25f);
            }
            // pulsation des anneaux
            foreach (var r in _glowRings)
            {
                float a = (r.entrance ? 0.65f : 0.22f) + Mathf.Sin(_t * 2.4f + r.y * 0.05f) * (r.entrance ? 0.15f : 0.1f);
                FallMaterials.SetAlpha(r.mat, a);
            }
        }

        /// <summary>Prochaine rangée sous l'altitude y (pour l'IA).</summary>
        public ObstacleRow NextRowBelow(float y)
        {
            ObstacleRow best = null;
            foreach (var o in Rows)
                if (o.y < y - 1.5f && (best == null || o.y > best.y)) best = o;
            return best;
        }

        // ---------- utilitaires ----------
        GameObject AddBall(Vector3 c, float r, ObstacleKind kind, float rowY)
        {
            var go = new GameObject(kind.ToString()) { layer = Layers.Obstacle };
            go.transform.SetParent(_colliders, false);
            go.transform.localPosition = c;
            go.AddComponent<SphereCollider>().radius = r;
            var tag = go.AddComponent<FallObstacle>();
            tag.kind = kind;
            tag.rowY = rowY;
            return go;
        }

        static void StripColliders(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>()) DestroySafe(c);
        }

        static Transform NewChild(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static GameObject MeshObject(string name, Mesh mesh, Material mat, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        T Own<T>(T o) where T : Object { _owned.Add(o); return o; }

        static int ToHex(Color c) =>
            (Mathf.RoundToInt(c.r * 255f) << 16) | (Mathf.RoundToInt(c.g * 255f) << 8) | Mathf.RoundToInt(c.b * 255f);

        public static void DestroySafe(Object o)
        {
            if (!o) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        /// <summary>Détruit tout ce que Build a créé (nouvelle partie, nouveau seed).</summary>
        public void Clear()
        {
            Built = false;
            for (int i = transform.childCount - 1; i >= 0; i--) DestroySafe(transform.GetChild(i).gameObject);
            foreach (var o in _owned) DestroySafe(o);
            _owned.Clear();
            _bands.Clear();
            _bars.Clear();
            _bumpers.Clear();
            _glowRings.Clear();
            _petals.Clear();
            Rows.Clear();
            _gateT = -1f;
            _coralCount = 0;
            _bubbles = null;
        }

        void OnDestroy() => Clear();
    }
}
