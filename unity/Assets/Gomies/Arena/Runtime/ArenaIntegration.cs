// ============================================================
// GOMIES — Arène · branchements avec les autres modules.
//  · IArenaLanding (Core/Runtime/FallContracts.cs) : ce dont la chute a
//    besoin (atterrissage, cible « pile », jumeau, fusion en vol).
//  · CharacterViewVisual : adapte l'IGomieView du module Character
//    (Core/Runtime/GomieContracts.cs) au contrat de vue de l'arène.
// Les modules de gameplay ne se référencent pas : tout passe par Core.
// ============================================================
using System.Collections.Generic;
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Arena
{
    public sealed partial class ArenaSimBehaviour : IArenaLanding
    {
        void RegisterServices()
        {
            Services.Register<IArenaSim>(this);
            Services.Register<IArenaLanding>(this);
            RegisterNet();
        }

        void UnregisterServices()
        {
            Services.Unregister<IArenaSim>(this);
            Services.Unregister<IArenaLanding>(this);
            UnregisterNet();
        }

        ArenaGomieInfo Info(GomieState g)
        {
            var o = transform.position;
            var ag = g.Handle as ArenaGomie;
            return new ArenaGomieInfo
            {
                Id = g.Id,
                Owner = g.Owner,
                Tier = g.Tier,
                Parasite = g.Parasite,
                CanFeed = Rules.CanFeed(g),
                Position = o + new Vector3(g.Position.x, g.Position.y, g.Position.z),
                Velocity = ag != null ? ag.Body.linearVelocity : Vector3.zero,
                Radius = g.BodyRadius,
            };
        }

        static LandingResult ToCore(DropResult r) => new LandingResult
        {
            Kind = r.Kind switch
            {
                DropOutcome.Hit => LandingKind.Hit,
                DropOutcome.Pop => LandingKind.Pop,
                DropOutcome.Enemy => LandingKind.Enemy,
                DropOutcome.Blocked => LandingKind.Blocked,
                _ => LandingKind.Miss,
            },
            Tier = r.Tier,
            Streak = r.Streak,
        };

        // ---------- IArenaLanding ----------
        int IArenaLanding.TotalCount(Owner owner) => Rules.Counts(owner).Total;

        bool IArenaLanding.TryGetGomie(Collider c, out ArenaGomieInfo info)
        {
            if (TryGetArenaGomie(c, out var g)) { info = Info(g.State); return true; }
            info = default;
            return false;
        }

        bool IArenaLanding.TargetAt(Owner owner, float x, float z, float dropRadius, out ArenaGomieInfo target)
        {
            var o = transform.position;
            var g = Rules.TargetAt(owner, x - o.x, z - o.z, dropRadius);
            if (g != null && Rules.CanFeed(g)) { target = Info(g); return true; }
            target = default;
            return false;
        }

        int IArenaLanding.FeedTargets(Owner owner, List<ArenaGomieInfo> into)
        {
            int n = 0;
            foreach (var g in Rules.Gomies)
                if (!g.Dead && g.Owner == owner && Rules.CanFeed(g)) { into.Add(Info(g)); n++; }
            return n;
        }

        // duel en ligne, invité : la chute locale est jouée par l'hôte (ArenaNet)
        LandingResult IArenaLanding.LandDrop(Owner owner, Rigidbody body, IGomieView view, int hitId) =>
            _replica ? ReplicaLanding(owner, body, view, hitId)
                     : ToCore(LandDrop(owner, body, hitId > 0 ? Find(hitId) : null, ArenaConfig.DropTier, view));

        void IArenaLanding.Spawn(Owner owner, int tier, Vector3 position, float popVy, int candyIndex)
        {
            if (_replica) ReplicaSpawn(owner, NetLandingKind.Spawn, tier, position, popVy, candyIndex);
            else Spawn(owner, tier, position, popVy, candyIndex);
        }

        void IArenaLanding.SpawnTwin(Owner owner, Vector3 position)
        {
            if (_replica) ReplicaSpawn(owner, NetLandingKind.Twin, Tiers.DropTier, position, 0f, -1);
            else SpawnTwin(owner, position);
        }
    }

    // IGomieView (module Character) → IArenaGomieVisual
    public sealed class CharacterViewVisual : IArenaGomieVisual
    {
        readonly IGomieView _view;
        readonly Rigidbody _body;
        float _collapse;
        Vector3 _scale = Vector3.one;

        public CharacterViewVisual(IGomieView view, Rigidbody body)
        {
            _view = view;
            _body = body;
            if (view.Root != null) _scale = view.Root.localScale;
        }

        public IGomieView View => _view;

        public void Setup(Owner owner, int tier, int candyIndex, bool parasite, float visualRadius, float bodyRadius) { }
        public void SquashKick(float k) => _view.SquashKick(k);
        public void Stretch(float k) => _view.Stretch(k);
        public void Wobble(float k) => _view.Wobble(k);
        public void SetHp(float frac) => _view.SetHp(frac);
        public void SetShield(bool on) => _view.SetShield(on);

        public void Animate(float dt, Vector3 velocity, bool grounded)
        {
            var root = _view.Root;
            // vue hors du corps (créée sans parent) : on la recolle au corps
            if (root != null && _body != null && !root.IsChildOf(_body.transform)) root.position = _body.position;
            var s = GomieAnimState.Arena(velocity, _body != null ? _body.rotation : Quaternion.identity, grounded);
            s.Speed01 = Mathf.Clamp01(new Vector2(velocity.x, velocity.z).magnitude / 8f);
            _view.Tick(dt, s);
        }

        public void Collapse(float k)
        {
            _collapse = k;
            var root = _view.Root;
            if (root == null) return;
            float c = 1f - _collapse * 0.85f;
            root.localScale = new Vector3(_scale.x * c, _scale.y * c * (1f + _collapse * 0.5f), _scale.z * c);
        }

        public void Release() => _view.Dispose();
    }
}
