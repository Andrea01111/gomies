// ============================================================
// GOMIES — Arène en duel en ligne (INetArena, contrat Core).
//  · Hôte : Capture() lit l'état pour les instantanés ; Apply*()
//    joue les gestes du joueur distant sur le camp Owner.Ai.
//  · Invité (Replica) : plus de simulation ni d'IA ; les Gomies sont
//    des corps cinématiques placés d'après l'hôte (ApplySnapshot), avec
//    les identifiants de l'hôte. Les atterrissages de la chute locale,
//    les glisser et les fusions partent au réseau (LocalLanding,
//    LocalDrag) au lieu d'être joués ici.
// Le module Online pilote tout ça (Services.Get<INetArena>()).
// ============================================================
using System;
using System.Collections;
using System.Collections.Generic;
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Arena
{
    public sealed partial class ArenaSimBehaviour : INetArena
    {
        bool _replica;
        bool _netSilent;          // pas de GameEvents pendant la création de la réplique
        float _replicaTime;
        readonly Dictionary<int, ArenaGomie> _byHost = new Dictionary<int, ArenaGomie>();
        readonly Dictionary<int, int> _hostOfLocal = new Dictionary<int, int>();
        readonly HashSet<int> _seen = new HashSet<int>();
        readonly List<int> _gone = new List<int>();

        public event Action<NetLanding> LocalLanding;
        public event Action<NetDragPhase, int, float, float, int> LocalDrag;

        float INetArena.Time => _replica ? _replicaTime : Rules.Time;

        public bool Replica
        {
            get => _replica;
            set
            {
                if (_replica == value) return;
                _replica = value;
                ResetArena();
                ClearReplica();
            }
        }

        public void GetOrigin(out float x, out float y, out float z)
        {
            var o = transform.position;
            x = o.x; y = o.y; z = o.z;
        }

        void RegisterNet() => Services.Register<INetArena>(this);
        void UnregisterNet() => Services.Unregister<INetArena>(this);

        // ============================================================
        //  Hôte
        // ============================================================
        public int Capture(List<NetGomie> into)
        {
            into.Clear();
            foreach (var g in Rules.Gomies)
            {
                if (g.Dead) continue;
                var p = g.Position;
                var ag = g.Handle as ArenaGomie;
                var v = ag != null ? ag.Body.linearVelocity : Vector3.zero;
                var f = NetGomieFlags.None;
                if (g.Parasite) f |= NetGomieFlags.Parasite;
                if (g.Jelly) f |= NetGomieFlags.Jelly;
                if (g.ShieldT > 0f) f |= NetGomieFlags.Shield;
                if (Rules.DraggedBy(g.Owner) == g) f |= NetGomieFlags.Dragged;
                into.Add(new NetGomie
                {
                    id = g.Id, owner = g.Owner, tier = (byte)g.Tier, candy = (byte)Mathf.Clamp(g.CandyIndex, 0, 255), flags = f,
                    x = p.x, y = p.y, z = p.z, vx = v.x, vy = v.y, vz = v.z,
                    hp = g.MaxHp > 0f ? g.Hp / g.MaxHp : 1f,
                });
            }
            return into.Count;
        }

        public bool ApplyRemoteLanding(NetLanding l)
        {
            if (_replica) return false;
            int tier = Mathf.Clamp(l.tier, 0, Tiers.FinalTier);
            var local = new Vec3(l.x, l.y, l.z);
            // garde-fou : un atterrissage annoncé hors de la cuvette est ramené sur son bord
            float d = ArenaMath.Hypot(local.x, local.z), R = Radius - 0.3f;
            if (d > R) { local.x = local.x / d * R; local.z = local.z / d * R; }
            var world = transform.position + ToU(local);
            switch (l.kind)
            {
                case NetLandingKind.Spawn:
                    Spawn(l.owner, tier, world, l.vy, l.candy);
                    return true;
                case NetLandingKind.Twin:
                    SpawnTwin(l.owner, world);
                    if (Services.TryGet<IMatchContext>(out var m)) m.RecordStat(l.owner, MatchStat.Perfect);
                    return true;
                default:
                {
                    var g = (ArenaGomie)CreateGomie(l.owner, Tiers.DropTier, local, 0f, l.candy, false);
                    g.Body.linearVelocity = new Vector3(l.vx, l.vy, l.vz);
                    // hitId : Gomie touché vu par l'invité (même identifiant que chez l'hôte) ; les règles tranchent
                    var hit = l.hitId > 0 ? Find(l.hitId) : null;
                    var res = Rules.LandDrop(g, l.owner, hit != null ? hit.State : null, Tiers.DropTier);
                    GameEvents.RaiseGomieLanded(l.owner, res.Tier, world);
                    return res.Kind == DropOutcome.Hit;
                }
            }
        }

        public bool ApplyRemoteMerge(Owner owner, int idA, int idB)
        {
            if (_replica) return false;
            var a = Find(idA);
            var b = Find(idB);
            if (a == null || b == null || a.Owner != owner || b.Owner != owner) return false;
            return RequestMerge(a, b);
        }

        public void ApplyRemoteDrag(Owner owner, NetDragPhase phase, int id, float x, float z, int releasedOnId)
        {
            if (_replica) return;
            switch (phase)
            {
                case NetDragPhase.Start:
                {
                    var g = Find(id);
                    if (g != null && g.Owner == owner) Rules.DragStart(g.State);
                    break;
                }
                case NetDragPhase.Move:
                    Rules.DragMove(owner, x, z);
                    break;
                case NetDragPhase.End:
                {
                    var on = releasedOnId > 0 ? Find(releasedOnId) : null;
                    Rules.DragEnd(owner, on != null && on.Owner == owner ? on.State : null);
                    break;
                }
            }
        }

        // ============================================================
        //  Invité (réplique)
        // ============================================================
        public void ApplySnapshot(IReadOnlyList<NetGomie> state, float arenaTime)
        {
            if (!_replica) return;
            _replicaTime = arenaTime;
            _seen.Clear();
            float dt = UnityEngine.Time.deltaTime;
            for (int i = 0; i < state.Count; i++)
            {
                var n = state[i];
                _seen.Add(n.id);
                if (_byHost.TryGetValue(n.id, out var ag) && (ag == null || ag.IsDead || ag.Tier != n.tier || ag.Owner != n.owner))
                {
                    RemoveReplica(n.id, ag);
                    ag = null;
                }
                if (ag == null)
                {
                    bool parasite = (n.flags & NetGomieFlags.Parasite) != 0;
                    _netSilent = true;
                    try { ag = (ArenaGomie)CreateGomie(n.owner, parasite ? Tiers.DropTier : n.tier, new Vec3(n.x, n.y, n.z), 0f, n.candy, parasite); }
                    finally { _netSilent = false; }
                    ag.Body.isKinematic = true;
                    ag.Body.interpolation = RigidbodyInterpolation.None;
                    _byHost[n.id] = ag;
                    _hostOfLocal[ag.Id] = n.id;
                }
                var target = transform.position + new Vector3(n.x, n.y, n.z);
                ag.Body.MovePosition(target);
                ag.State.Hp = n.hp * ag.State.MaxHp;
                ag.SetHp(n.hp);
                ag.SetShield((n.flags & NetGomieFlags.Shield) != 0);
                ag.Animate(dt, new Vec3(n.vx, n.vy, n.vz), true);
            }
            _gone.Clear();
            foreach (var kv in _byHost) if (!_seen.Contains(kv.Key)) _gone.Add(kv.Key);
            foreach (var id in _gone) RemoveReplica(id, _byHost[id]);
        }

        void RemoveReplica(int hostId, ArenaGomie ag)
        {
            _byHost.Remove(hostId);
            if (ag == null) return;
            _hostOfLocal.Remove(ag.Id);
            if (ag.State != null)
            {
                ag.State.Dead = true;
                Rules.Gomies.Remove(ag.State);
            }
            ag.Dispose();
        }

        void ClearReplica()
        {
            foreach (var kv in _byHost) if (kv.Value != null) kv.Value.Dispose();
            _byHost.Clear();
            _hostOfLocal.Clear();
        }

        /// <summary>Identifiant de l'hôte d'un Gomie de la réplique (-1 si inconnu).</summary>
        int HostId(int localId) => localId > 0 && _hostOfLocal.TryGetValue(localId, out var h) ? h : -1;
        int HostId(GomieState g) => g != null ? HostId(g.Id) : -1;

        // ---- gestes locaux redirigés (appelés par ArenaIntegration / ArenaInput) ----

        LandingResult ReplicaLanding(Owner owner, Rigidbody body, IGomieView view, int hitId)
        {
            var o = transform.position;
            var p = body.position - o;
            var v = body.linearVelocity;
            LocalLanding?.Invoke(new NetLanding
            {
                kind = NetLandingKind.Drop, owner = owner, tier = Tiers.DropTier,
                x = p.x, y = p.y, z = p.z, vx = v.x, vy = v.y, vz = v.z,
                hitId = HostId(hitId), candy = view != null ? view.CandyIndex : -1,
            });
            // le Gomie reste visible le temps que l'hôte le renvoie dans un instantané
            body.isKinematic = true;
            StartCoroutine(DisposeLater(body.gameObject, view, 0.45f));
            return new LandingResult { Kind = LandingKind.Miss, Tier = Tiers.DropTier };
        }

        void ReplicaSpawn(Owner owner, NetLandingKind kind, int tier, Vector3 position, float popVy, int candy)
        {
            var p = position - transform.position;
            LocalLanding?.Invoke(new NetLanding
            {
                kind = kind, owner = owner, tier = tier, x = p.x, y = p.y, z = p.z, vy = popVy, hitId = -1, candy = candy,
            });
        }

        IEnumerator DisposeLater(GameObject go, IGomieView view, float delay)
        {
            yield return new WaitForSeconds(delay);
            view?.Dispose();
            if (go != null) Destroy(go);
        }

        internal void NetDragStart(GomieState g)
        {
            if (_replica && g != null) LocalDrag?.Invoke(NetDragPhase.Start, HostId(g), 0f, 0f, -1);
        }

        internal void NetDragMove(float x, float z)
        {
            if (_replica) LocalDrag?.Invoke(NetDragPhase.Move, HostId(Rules.Dragged), x, z, -1);
        }

        /// <summary>Invité : relâcher. La fusion éventuelle est jouée par l'hôte (rien ici).</summary>
        internal void NetDragEnd(GomieState dragged, GomieState releasedOn)
        {
            if (!_replica) return;
            int a = HostId(dragged), b = HostId(releasedOn);
            // relâcher sur le jumeau = fusion, jouée par l'hôte (DragEnd avec releasedOn)
            LocalDrag?.Invoke(NetDragPhase.End, a, 0f, 0f, b);
        }
    }
}
