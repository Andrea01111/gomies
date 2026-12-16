// ============================================================
// GOMIES — Arène v0.4 · composant de scène (port de arenaSim.js).
// Possède le cœur ArenaRules, crée les corps Rigidbody et les vues,
// construit la cuvette, traduit les retours du cœur en FX et en
// GameEvents, et expose l'API dont les autres modules ont besoin :
//   - Fall    : LandDrop, TargetAt, CanFeed, Counts/AtCap, Spawn, SpawnTwin,
//               TryGetArenaGomie (reconnaître un Gomie d'arène au contact)
//               — et la même chose via IArenaLanding (Services)
//   - match   : Victory (premier GOMYSSAH), Energy/Bonus/Noise, Reset
//   - entrées : ArenaInput (glisser + relâcher sur un jumeau = fusion)
// Implémente IArenaSim et IArenaLanding (Gomies.Core) et s'enregistre
// dans Services (voir ArenaIntegration.cs).
// Mettre ce composant sur un GameObject vide placé au centre de l'arène.
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Arena
{
    [DefaultExecutionOrder(-40)]
    [DisallowMultipleComponent]
    public sealed partial class ArenaSimBehaviour : MonoBehaviour, IArenaSim, IGomieSpawner
    {
        [Tooltip("Réglages (Assets > Create > Gomies > Arena Config). Vide = valeurs du prototype.")]
        [SerializeField] ArenaConfigAsset configAsset;
        [Tooltip("Prefab de Gomie optionnel : un composant implémentant IArenaGomieVisual dans ses enfants. Vide = vue de secours.")]
        [SerializeField] GameObject gomieVisualPrefab;
        [Tooltip("Construit la cuvette 3D (sol + collider + pads + barrières).")]
        [SerializeField] bool buildBowl = true;
        [Tooltip("Graine aléatoire (0 = aléatoire).")]
        [SerializeField] int seed;
        [Tooltip("L'IA d'arène pilote le camp Ai (rapproche ses paires, sorts).")]
        [SerializeField] bool aiEnabled = true;

        public static ArenaSimBehaviour Instance { get; private set; }

        public ArenaRules Rules { get; private set; }
        public ArenaConfig Config => Rules.Config;
        public ArenaAi Ai { get; private set; }
        public ArenaBowl Bowl { get; private set; }
        public ArenaFx Fx { get; private set; }
        public float Radius => Rules.Radius;
        public float Time => Rules.Time;
        public bool Paused { get; set; }
        /// <summary>L'IA d'arène pilote le camp Ai (false = mannequin d'entraînement).</summary>
        public bool AiEnabled { get => aiEnabled; set => aiEnabled = value; }

        // ---- événements pour le flux de match / HUD / audio ----
        public event Action<Owner, Vector3> Victory;                 // premier GOMYSSAH
        public event Action<Owner, DropResult, Vector3> Landed;
        public event Action<Owner, BonusKind, Vector3> BonusGained;
        public event Action<Owner, float> EnergyGained;               // fusion bonus énergie, pads
        public event Action<Owner, NoiseKind, Vector3> NoiseReceived; // bruit reçu (victime)
        public event Action<FxEvent> FxPlayed;                        // pour brancher le son
        public Func<Owner, ArenaSpell, bool> CastSpell;               // énergie gérée par le match

        readonly Dictionary<Projectile, MeshRenderer> _projViews = new Dictionary<Projectile, MeshRenderer>();
        readonly Dictionary<Jelly, Transform> _jellyViews = new Dictionary<Jelly, Transform>();
        Transform _gomieRoot;
        PhysicsMaterial _gomieMat;

        // ============================================================
        void Awake()
        {
            Instance = this;
            // adaptateur du flux de match (IMatchParticipant), inerte sans MatchDirector
            if (!TryGetComponent<ArenaMatchParticipant>(out _)) gameObject.AddComponent<ArenaMatchParticipant>();
            var cfg = configAsset != null ? configAsset.Config.Clone() : new ArenaConfig();
            var rng = seed != 0 ? new SystemArenaRandom(seed) : new SystemArenaRandom();
            Rules = new ArenaRules(cfg, this, new Feedback(this), rng);
            Rules.SetDecor(cfg.DefaultPads(), cfg.DefaultBarriers());
            Ai = new ArenaAi(Rules) { CastSpell = s => CastSpell != null && CastSpell(Owner.Ai, s) };

            _gomieRoot = new GameObject("Gomies").transform;
            _gomieRoot.SetParent(transform, false);
            _gomieMat = new PhysicsMaterial("Gomie")
            {
                dynamicFriction = 0.08f, staticFriction = 0.08f, bounciness = 0.52f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Maximum,
            };
            Fx = new GameObject("ArenaFx").AddComponent<ArenaFx>();
            Fx.transform.SetParent(transform, false);

            if (buildBowl)
            {
                Bowl = new GameObject("Bowl").AddComponent<ArenaBowl>();
                Bowl.transform.SetParent(transform, false);
                Bowl.Build(cfg, Rules.Pads, Rules.Barriers);
            }
        }

        void OnEnable() => RegisterServices();

        void OnDisable() => UnregisterServices();

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void FixedUpdate()
        {
            if (Paused || _replica) return;
            float dt = UnityEngine.Time.fixedDeltaTime;
            if (aiEnabled) Ai.Tick(dt);
            Rules.Tick(dt);
        }

        void Update()
        {
            var o = transform.position;
            foreach (var kv in _projViews)
                kv.Value.transform.position = o + ToU(kv.Key.Position);
            foreach (var kv in _jellyViews)
                kv.Value.localScale = new Vector3(kv.Key.Scale, 1f, kv.Key.Scale);
            if (Bowl != null && !Paused)
            {
                var C = Config.Carousel;
                float t = _replica ? _replicaTime : Rules.Time;
                float dir = Mathf.Clamp(Mathf.Sin(t * Mathf.PI / C.ReverseEvery) * 2.5f, -1f, 1f);
                Bowl.SpinMarks(C.Speed * dir, Config.FlatRadius, UnityEngine.Time.deltaTime);
            }
        }

        static Vector3 ToU(Vec3 v) => new Vector3(v.x, v.y, v.z);
        Vec3 ToLocal(Vector3 world) { var p = world - transform.position; return new Vec3(p.x, p.y, p.z); }

        // ============================================================
        // API publique
        // ============================================================
        public ArenaRules.OwnerCounts Counts(Owner owner) => Rules.Counts(owner);
        public bool AtCap(Owner owner) => Rules.AtCap(owner);

        // Gomie de 'owner' qu'une chute au point (x, z) MONDE toucherait pile (marqueur doré, IA)
        public ArenaGomie TargetAt(Owner owner, float worldX, float worldZ, float dropRadius = -1f)
        {
            var o = transform.position;
            return Wrap(Rules.TargetAt(owner, worldX - o.x, worldZ - o.z, dropRadius));
        }

        public bool CanFeed(ArenaGomie g) => g != null && g.State != null && Rules.CanFeed(g.State);

        // les Gomies qu'une chute pile peut nourrir (IA de chute)
        public int FeedTargets(Owner owner, List<ArenaGomie> into)
        {
            into.Clear();
            foreach (var g in Rules.Gomies)
                if (!g.Dead && g.Owner == owner && Rules.CanFeed(g)) into.Add((ArenaGomie)g.Handle);
            return into.Count;
        }

        public bool TryGetArenaGomie(Collider c, out ArenaGomie g)
        {
            g = c != null ? c.GetComponentInParent<ArenaGomie>() : null;
            return g != null && !g.IsDead && g.Arena == this;
        }

        public ArenaGomie Find(int id) => Wrap(Rules.Find(id));

        // Le Gomie de la chute atterrit : l'arène PREND son corps (et sa vue).
        // hit = Gomie percuté par le dessus (null : on regarde sous lui).
        public DropResult LandDrop(Owner owner, Rigidbody body, ArenaGomie hit = null, int tier = ArenaConfig.DropTier, IGomieView view = null)
        {
            var g = Adopt(body, owner, tier, view != null ? view.CandyIndex : -1, false, view);
            return Rules.LandDrop(g, owner, hit != null ? hit.State : null, tier);
        }

        public ArenaGomie Spawn(Owner owner, int tier, Vector3 worldPos, float popVy = 0f, int candyIndex = -1) =>
            Wrap(Rules.Spawn(owner, tier, ToLocal(worldPos), popVy, candyIndex));

        public ArenaGomie SpawnTwin(Owner owner, Vector3 worldPos) => Wrap(Rules.SpawnTwin(owner, ToLocal(worldPos)));

        public bool RequestMerge(ArenaGomie a, ArenaGomie b) =>
            a != null && b != null && Rules.RequestMerge(a.State, b.State);

        public bool Magnet(Owner owner) => Rules.Magnet(owner, Config.Spells.MagnetDuration);
        public bool Wave(Owner owner) => Rules.Wave(owner);

        public void ResetArena()
        {
            Rules.Reset();
            Ai.Reset();
        }

        static ArenaGomie Wrap(GomieState s) => s != null ? s.Handle as ArenaGomie : null;

        // ---------- IArenaSim (Gomies.Core) ----------
        void IArenaSim.Spawn(Owner owner, int tier, Vector3 position, float popVy) => Spawn(owner, tier, position, popVy);

        bool IArenaSim.LandDrop(Owner owner, int tier, Vector3 position, Vector3 velocity)
        {
            var g = (ArenaGomie)CreateGomie(owner, tier, ToLocal(position), 0f, -1, false);
            g.Body.linearVelocity = velocity;
            var res = Rules.LandDrop(g, owner, null, tier);
            return res.Kind == DropOutcome.Hit;
        }

        int[] IArenaSim.CountByTier(Owner owner) => Rules.Counts(owner).Tiers;
        int IArenaSim.BestTier(Owner owner) => Rules.BestTier(owner);

        // ============================================================
        // Fabrication des corps (IGomieSpawner)
        // ============================================================
        public IGomieHandle SpawnGomie(Owner owner, int tier, Vec3 pos, float popVy, int candyIndex) =>
            CreateGomie(owner, tier, pos, popVy, candyIndex, false);

        public IGomieHandle SpawnParasite(Owner owner, Vec3 pos) =>
            CreateGomie(owner, ArenaConfig.DropTier, pos, 0f, -1, true);

        IGomieHandle CreateGomie(Owner owner, int tier, Vec3 pos, float popVy, int candyIndex, bool parasite)
        {
            var go = new GameObject(parasite ? $"Parasite_{owner}" : $"Gomie_{owner}_T{tier}");
            go.transform.SetParent(_gomieRoot, false);
            go.transform.position = transform.position + ToU(pos);
            var rb = go.AddComponent<Rigidbody>();
            if (candyIndex < 0 && !parasite) candyIndex = UnityEngine.Random.Range(0, Palette.Candy.Length);
            // vue réelle du module Character si elle est enregistrée
            IGomieView view = null;
            if (!parasite && gomieVisualPrefab == null && Services.TryGet<IGomieViewFactory>(out var f))
                view = f.Create(owner, tier, candyIndex, go.transform);
            return Adopt(rb, owner, tier, candyIndex, parasite, view);
        }

        // Configure un Rigidbody (créé ici ou venu de la chute) comme Gomie d'arène
        ArenaGomie Adopt(Rigidbody rb, Owner owner, int tier, int candyIndex, bool parasite, IGomieView characterView = null)
        {
            var cfg = Config;
            var go = rb.gameObject;
            go.layer = Layers.Gomie;
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.gameObject.layer = Layers.Gomie;
            float bodyR = parasite ? cfg.BodyRadius(ArenaConfig.DropTier) * cfg.Pressure.ParasiteScale : cfg.BodyRadius(tier);
            float visualR = parasite ? cfg.Tiers[ArenaConfig.DropTier].Radius * cfg.Pressure.ParasiteScale : cfg.Tiers[tier].Radius;

            rb.mass = parasite ? 0.8f : cfg.BodyMass(tier);
            rb.linearDamping = 0.6f;
            rb.angularDamping = 2.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.isKinematic = false;
            rb.useGravity = true;

            // gabarit physique du prototype : 2 sphères de 0.7r à ±0.3r → capsule de hauteur 2r
            if (go.GetComponentInChildren<Collider>() == null)
            {
                var cap = go.AddComponent<CapsuleCollider>();
                cap.direction = 1;
                cap.radius = bodyR * 0.7f;
                cap.height = bodyR * 2f;
                cap.sharedMaterial = _gomieMat;
            }

            // vue : celle du module Character (chute ou fabrique), sinon déjà présente,
            // sinon prefab, sinon ArenaGomieView (vrai modèle GLB ou pilule)
            IArenaGomieVisual visual = characterView != null ? new CharacterViewVisual(characterView, rb) : go.GetComponentInChildren<IArenaGomieVisual>();
            if (visual == null && gomieVisualPrefab != null)
            {
                var v = Instantiate(gomieVisualPrefab, go.transform, false);
                visual = v.GetComponentInChildren<IArenaGomieVisual>();
            }
            bool hasRenderer = go.GetComponentInChildren<Renderer>() != null;
            if (visual == null && !hasRenderer) visual = go.AddComponent<ArenaGomieView>();
            if (visual == null) Debug.LogWarning($"[Arena] {go.name} : aucune vue IArenaGomieVisual (squash/HP inactifs).");
            if (candyIndex < 0 && !parasite) candyIndex = UnityEngine.Random.Range(0, Palette.Candy.Length);
            visual?.Setup(owner, tier, candyIndex, parasite, visualR, bodyR);

            if (!go.TryGetComponent<ArenaGomie>(out var ag)) ag = go.AddComponent<ArenaGomie>();
            ag.Init(this, owner, tier, candyIndex, bodyR, visual);
            if (!_netSilent) GameEvents.RaiseGomieSpawned(owner, tier, go.transform.position);
            return ag;
        }

        // ============================================================
        // Retours du cœur → Unity
        // ============================================================
        sealed class Feedback : ArenaFeedback
        {
            readonly ArenaSimBehaviour _a;
            public Feedback(ArenaSimBehaviour a) { _a = a; }

            Vector3 W(Vec3 p) => _a.transform.position + ToU(p);

            public override void Fx(in FxEvent e)
            {
                _a.Fx.Play(e, _a.transform.position);
                if (e.Kind == FxKind.Destroy) GameEvents.RaiseGomieDied(e.Owner, e.Tier, W(e.Position));
                RaiseFeedback(e);
                _a.FxPlayed?.Invoke(e);
            }

            // retours « fins » pour l'audio et les effets (module Feedback, via Core)
            void RaiseFeedback(in FxEvent e)
            {
                var pos = W(e.Position);
                switch (e.Kind)
                {
                    case FxKind.Hit:
                    case FxKind.ShieldBlock:
                        GameFeedback.RaiseProjectileHit(pos, Palette.OwnerColor(e.Owner));
                        break;
                    case FxKind.WallBounce:
                    case FxKind.BarrierBounce:
                    case FxKind.EnemyBump:
                        GameFeedback.RaiseImpact(Mathf.Max(0.2f, e.Intensity), pos);
                        break;
                    case FxKind.JellySplat:
                    case FxKind.ParasitePop:
                        GameFeedback.RaiseSplat(Mathf.Max(0.3f, e.Intensity), pos,
                            e.CandyIndex >= 0 && e.CandyIndex < Palette.Candy.Length ? Palette.Candy[e.CandyIndex] : Palette.OwnerColor(e.Owner));
                        break;
                }
            }

            public override void Merged(Owner owner, int newTier, Vec3 pos)
            {
                GameEvents.RaiseGomieMerged(owner, newTier, W(pos));
                GameEvents.RaiseScoreAdded(owner, _a.Config.Tiers[newTier].Points, W(pos));
            }

            public override void Landed(Owner owner, DropResult r, Vec3 pos)
            {
                if (r.Kind == DropOutcome.Hit) GameEvents.RaiseScoreAdded(owner, _a.Config.Score.Precise, W(pos));
                _a.Landed?.Invoke(owner, r, W(pos));
            }

            public override void Bonus(Owner owner, BonusKind kind, Vec3 pos) => _a.BonusGained?.Invoke(owner, kind, W(pos));
            public override void Energy(Owner owner, float amount) => _a.EnergyGained?.Invoke(owner, amount);
            public override void Noise(Owner victim, NoiseKind kind, Vec3 pos) => _a.NoiseReceived?.Invoke(victim, kind, W(pos));

            public override void Eliminated(Owner attacker, Vec3 pos) =>
                GameEvents.RaiseScoreAdded(attacker, _a.Config.Score.DestroyEnemy, W(pos));

            public override void Pad(Owner owner, int padIndex, Vec3 pos) =>
                GameEvents.RaiseScoreAdded(owner, _a.Config.Score.Pad, W(pos));

            public override void Gomyssah(Owner owner, Vec3 pos) => _a.Victory?.Invoke(owner, W(pos));

            public override void ProjectileFired(Projectile p)
            {
                if (!_a._projViews.TryGetValue(p, out var mr))
                {
                    mr = ArenaMaterials.Part(_a.transform, "Projectile", ArenaMaterials.Primitive(PrimitiveType.Sphere), ArenaMaterials.Glow,
                        Vector3.zero, Vector3.one * 0.32f, shadows: false);
                    _a._projViews[p] = mr;
                }
                var c = Palette.OwnerColor(p.Owner);
                ArenaMaterials.Tint(mr, c, null, 2f);
                mr.transform.localScale = Vector3.one * 0.32f * (0.7f + p.ShooterTier * 0.22f);
                mr.transform.position = W(p.Position);
                mr.gameObject.SetActive(true);
                GameFeedback.RaiseProjectileFired(W(p.Position));
            }

            public override void ProjectileEnded(Projectile p)
            {
                if (_a._projViews.TryGetValue(p, out var mr) && mr != null) mr.gameObject.SetActive(false);
            }

            public override void JellyAdded(Jelly j)
            {
                var cfg = _a.Config;
                float y = cfg.FloorHeight(Mathf.Sqrt(j.x * j.x + j.z * j.z)) + 0.07f;
                var lime = Palette.Hex(0x8CFF3C);
                var col = Color.Lerp(lime, Palette.OwnerColor(j.Owner), 0.22f);
                col.a = 0.9f;
                var mr = ArenaMaterials.Part(_a.transform, "Jelly_" + j.Owner, ArenaMaterials.Disc, ArenaMaterials.Glass,
                    new Vector3(j.x, y, j.z), new Vector3(0.01f, 1f, 0.01f), shadows: false);
                ArenaMaterials.Tint(mr, col);
                _a._jellyViews[j] = mr.transform;
            }

            public override void JellyRemoved(Jelly j)
            {
                if (_a._jellyViews.TryGetValue(j, out var t))
                {
                    if (t != null) Destroy(t.gameObject);
                    _a._jellyViews.Remove(j);
                }
            }
        }
    }
}
