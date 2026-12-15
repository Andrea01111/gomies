// Arène de remplacement : cuvette plate (sol sur Layers.ArenaFloor),
// garde les Gomies atterris pour tester la chute PILE (+1 palier) et le
// marqueur doré sans le module Arena. Aucune IA d'arène, aucun combat.
using System.Collections.Generic;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    public class FallStubArena : MonoBehaviour, IArenaLanding
    {
        public float radius = 13f;

        class G { public int id; public Owner owner; public int tier; public Rigidbody body; public IGomieView view; }
        readonly List<G> _list = new List<G>();
        readonly Dictionary<Collider, G> _byCol = new Dictionary<Collider, G>();
        int _nextId = 1;
        float _t;

        public float Radius => radius;
        public float Time => _t;

        void Awake()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "StubArenaFloor";
            floor.layer = Layers.ArenaFloor;
            floor.transform.SetParent(transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(radius * 2f, 0.5f, radius * 2f);
            FallTube.DestroySafe(floor.GetComponent<Collider>());
            var box = floor.AddComponent<MeshCollider>();
            box.convex = true;
            floor.GetComponent<MeshRenderer>().sharedMaterial = FallMaterials.Toon(0xBDEBC9);
        }

        void Update() => _t += UnityEngine.Time.deltaTime;

        void FixedUpdate()
        {
            // les Gomies posés restent dans la cuvette et se redressent
            foreach (var g in _list)
            {
                if (!g.body) continue;
                var p = g.body.position;
                float d = new Vector2(p.x, p.z).magnitude, lim = radius - 0.6f;
                if (d > lim) g.body.position = new Vector3(p.x / d * lim, p.y, p.z / d * lim);
                g.body.angularVelocity *= 0.9f;
                g.body.MoveRotation(Quaternion.Slerp(g.body.rotation, Quaternion.Euler(0f, g.body.rotation.eulerAngles.y, 0f), 0.1f));
                if (g.view != null)
                {
                    g.view.Root.position = g.body.position;
                    var st = new GomieAnimState { Mode = GomieAnimMode.Arena, Rotation = g.body.rotation, Grounded = true, Velocity = g.body.Vel() };
                    g.view.Tick(UnityEngine.Time.fixedDeltaTime, in st);
                }
            }
        }

        public int TotalCount(Owner owner) { int n = 0; foreach (var g in _list) if (g.owner == owner) n++; return n; }

        ArenaGomieInfo Info(G g) => new ArenaGomieInfo
        {
            Id = g.id, Owner = g.owner, Tier = g.tier, Parasite = false, CanFeed = g.tier < Tiers.FinalTier,
            Position = g.body ? g.body.position : Vector3.zero, Velocity = g.body ? g.body.Vel() : Vector3.zero,
            Radius = Tiers.All[g.tier].HitRadius,
        };

        public bool TryGetGomie(Collider c, out ArenaGomieInfo info)
        {
            if (c && _byCol.TryGetValue(c, out var g)) { info = Info(g); return true; }
            info = default;
            return false;
        }

        public bool TargetAt(Owner owner, float x, float z, float dropRadius, out ArenaGomieInfo target)
        {
            target = default;
            float best = float.PositiveInfinity;
            foreach (var g in _list)
            {
                if (g.owner != owner || !g.body || g.tier >= Tiers.FinalTier) continue;
                var p = g.body.position;
                float d = new Vector2(p.x - x, p.z - z).magnitude;
                float lim = dropRadius + Tiers.All[g.tier].HitRadius + 0.55f;
                if (d < lim && d < best) { best = d; target = Info(g); }
            }
            return best < float.PositiveInfinity;
        }

        public int FeedTargets(Owner owner, List<ArenaGomieInfo> into)
        {
            int n = 0;
            foreach (var g in _list)
                if (g.owner == owner && g.body && g.tier < Tiers.FinalTier) { into.Add(Info(g)); n++; }
            return n;
        }

        public LandingResult LandDrop(Owner owner, Rigidbody body, IGomieView view, int hitId)
        {
            G hit = null;
            foreach (var g in _list) if (g.id == hitId) hit = g;
            // à l'aplomb d'un de ses Gomies, même sans contact par le dessus
            if (hit == null && TargetAt(owner, body.position.x, body.position.z, Tiers.All[0].HitRadius, out var t))
                foreach (var g in _list) if (g.id == t.Id) hit = g;
            if (hit != null && hit.owner == owner && hit.tier < Tiers.FinalTier)
            {
                // chute PILE : +1 palier (le Gomie lâché est absorbé)
                FallTube.DestroySafe(body.gameObject);
                view?.Dispose();
                hit.tier++;
                if (hit.view != null) { hit.view.Dispose(); hit.view = Services.Get<IGomieViewFactory>().Create(owner, hit.tier, -1, transform); }
                ResizeCollider(hit);
                GameEvents.RaiseGomieMerged(owner, hit.tier, hit.body.position);
                return new LandingResult { Kind = LandingKind.Hit, Tier = hit.tier, Streak = 1 };
            }
            var ng = new G { id = _nextId++, owner = owner, tier = Tiers.DropTier, body = body, view = view };
            _list.Add(ng);
            foreach (var c in body.GetComponentsInChildren<Collider>()) _byCol[c] = ng;
            return new LandingResult { Kind = LandingKind.Miss, Tier = Tiers.DropTier };
        }

        void ResizeCollider(G g)
        {
            var s = g.body.GetComponent<SphereCollider>();
            if (s) s.radius = Tiers.All[g.tier].HitRadius;
        }

        public void Spawn(Owner owner, int tier, Vector3 position, float popVy, int candyIndex)
        {
            var go = new GameObject("StubGomie_" + owner.Key()) { layer = Layers.Gomie };
            go.transform.position = position;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 4f;
            go.AddComponent<SphereCollider>().radius = Tiers.All[tier].HitRadius;
            rb.SetVel(Vector3.up * popVy);
            var view = Services.TryGet<IGomieViewFactory>(out var f) ? f.Create(owner, tier, candyIndex, transform) : null;
            var g = new G { id = _nextId++, owner = owner, tier = tier, body = rb, view = view };
            _list.Add(g);
            _byCol[go.GetComponent<Collider>()] = g;
        }

        public void SpawnTwin(Owner owner, Vector3 position) =>
            Spawn(owner, Tiers.DropTier, position + new Vector3(1.2f, 1f, 0f), 4f, -1);
    }
}
