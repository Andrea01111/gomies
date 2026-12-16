// ============================================================
// GOMIES — Outils de synchro : horloge commune, sièges ↔ camps,
// tampon d'interpolation des instantanés de l'arène.
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Online
{
    /// <summary>
    /// Estime l'écart entre l'horloge locale et celle du serveur (Ping/Pong, façon NTP) :
    /// on garde l'échantillon au plus petit aller-retour parmi les derniers, le moins bruité.
    /// </summary>
    public sealed class ClockSync
    {
        const int Window = 8;
        readonly Queue<(long rtt, long offset)> _samples = new Queue<(long, long)>();

        public bool Synced => _samples.Count > 0;
        /// <summary>Heure serveur = heure locale + Offset.</summary>
        public long Offset { get; private set; }
        public long RttMs { get; private set; } = -1;
        /// <summary>Moyenne lissée de l'aller-retour (affichage du ping).</summary>
        public float SmoothedRtt { get; private set; } = -1f;

        public void OnPong(long sentLocal, long serverTime, long nowLocal)
        {
            long rtt = Math.Max(0, nowLocal - sentLocal);
            long offset = serverTime + rtt / 2 - nowLocal;
            _samples.Enqueue((rtt, offset));
            while (_samples.Count > Window) _samples.Dequeue();
            var best = (rtt: long.MaxValue, offset: 0L);
            foreach (var s in _samples) if (s.rtt < best.rtt) best = s;
            Offset = best.offset;
            RttMs = rtt;
            SmoothedRtt = SmoothedRtt < 0f ? rtt : SmoothedRtt + (rtt - SmoothedRtt) * 0.2f;
        }

        public long ToServer(long local) => local + Offset;
        public long ToLocal(long server) => server - Offset;
    }

    /// <summary>
    /// Sièges ↔ camps. Localement, le joueur est toujours Owner.You. Hôte (A) : You = A, Ai = B.
    /// Invité (B) : You = B, Ai = A. Les positions de l'invité sont tournées de 180° autour de l'axe
    /// vertical (chacun voit son côté de la cuvette au premier plan) : x → -x, z → -z.
    /// </summary>
    public readonly struct SeatMap
    {
        public readonly DuelSeat Local;
        public readonly bool Mirror;

        public SeatMap(DuelSeat local, bool mirror = true) { Local = local; Mirror = mirror; }

        public bool IsHost => Local == DuelSeat.A;
        public DuelSeat Remote => Local == DuelSeat.A ? DuelSeat.B : DuelSeat.A;

        public DuelSeat SeatOf(Owner o) => o == Owner.You ? Local : Remote;
        public Owner OwnerOf(DuelSeat s) => s == Local ? Owner.You : Owner.Ai;

        bool Flip => Mirror && Local == DuelSeat.B;

        /// <summary>Repère local → repère de l'hôte (celui du réseau).</summary>
        public V3 ToWire(V3 p) => Flip ? new V3(-p.x, p.y, -p.z) : p;
        /// <summary>Repère de l'hôte → repère local (la rotation est sa propre inverse).</summary>
        public V3 FromWire(V3 p) => ToWire(p);
        public void ToWire(ref float x, ref float z) { if (Flip) { x = -x; z = -z; } }
        public float HeadingToWire(float h) => Flip ? h + (float)Math.PI : h;

        public NetGomie FromWire(NetGomie g)
        {
            g.owner = OwnerOf((DuelSeat)(byte)g.owner);
            if (Flip) { g.x = -g.x; g.z = -g.z; g.vx = -g.vx; g.vz = -g.vz; }
            return g;
        }

        /// <summary>Hôte : état local → réseau (le camp devient le siège).</summary>
        public NetGomie ToWire(NetGomie g)
        {
            g.owner = (Owner)(byte)SeatOf(g.owner);
            if (Flip) { g.x = -g.x; g.z = -g.z; g.vx = -g.vx; g.vz = -g.vz; }
            return g;
        }

        public NetLanding ToWire(NetLanding l)
        {
            l.owner = (Owner)(byte)SeatOf(l.owner);
            if (Flip) { l.x = -l.x; l.z = -l.z; l.vx = -l.vx; l.vz = -l.vz; }
            return l;
        }

        public NetLanding FromWire(NetLanding l)
        {
            l.owner = OwnerOf((DuelSeat)(byte)l.owner);
            if (Flip) { l.x = -l.x; l.z = -l.z; l.vx = -l.vx; l.vz = -l.vz; }
            return l;
        }
    }

    /// <summary>
    /// Tampon d'instantanés de l'arène côté invité : on affiche l'état d'il y a DelayMs
    /// (interpolation entre les deux instantanés qui l'encadrent), ce qui absorbe la gigue.
    /// Au-delà du dernier instantané : extrapolation courte par la vitesse (MaxExtrapolationMs).
    /// </summary>
    public sealed class SnapshotBuffer
    {
        public int DelayMs = 100;
        public int MaxExtrapolationMs = 150;
        const int Capacity = 32;

        sealed class Snap
        {
            public long at;
            public float arenaTime;
            public readonly List<NetGomie> gomies = new List<NetGomie>();
        }

        readonly List<Snap> _snaps = new List<Snap>();
        readonly Stack<Snap> _pool = new Stack<Snap>();
        readonly Dictionary<int, NetGomie> _prev = new Dictionary<int, NetGomie>();

        public int Count => _snaps.Count;
        public uint LastTick { get; private set; }

        public void Clear()
        {
            foreach (var s in _snaps) _pool.Push(s);
            _snaps.Clear();
            LastTick = 0;
        }

        /// <summary>Ajoute un instantané (déjà converti dans le repère local). at = heure locale de l'état chez l'hôte.</summary>
        public bool Add(uint tick, long at, float arenaTime, IReadOnlyList<NetGomie> gomies)
        {
            if (_snaps.Count > 0 && tick <= LastTick) return false; // en retard ou doublon
            LastTick = tick;
            var s = _pool.Count > 0 ? _pool.Pop() : new Snap();
            s.at = at; s.arenaTime = arenaTime;
            s.gomies.Clear();
            for (int i = 0; i < gomies.Count; i++) s.gomies.Add(gomies[i]);
            _snaps.Add(s);
            while (_snaps.Count > Capacity) { _pool.Push(_snaps[0]); _snaps.RemoveAt(0); }
            return true;
        }

        /// <summary>État à afficher à l'heure locale now. Rend false tant qu'aucun instantané n'est arrivé.</summary>
        public bool Sample(long now, List<NetGomie> into, out float arenaTime)
        {
            into.Clear();
            arenaTime = 0f;
            if (_snaps.Count == 0) return false;
            long t = now - DelayMs;
            int i = _snaps.Count - 1;
            while (i > 0 && _snaps[i].at > t) i--;
            var a = _snaps[i];
            if (i == _snaps.Count - 1 || a.at > t)
            {
                // après le dernier (ou avant le premier) : extrapolation bornée
                float dt = Math.Max(0f, Math.Min(MaxExtrapolationMs, t - a.at)) / 1000f;
                arenaTime = a.arenaTime + dt;
                foreach (var g in a.gomies)
                {
                    var o = g;
                    o.x += g.vx * dt; o.y += g.vy * dt; o.z += g.vz * dt;
                    into.Add(o);
                }
                return true;
            }
            var b = _snaps[i + 1];
            float k = b.at == a.at ? 1f : (float)(t - a.at) / (b.at - a.at);
            k = k < 0f ? 0f : k > 1f ? 1f : k;
            arenaTime = a.arenaTime + (b.arenaTime - a.arenaTime) * k;
            _prev.Clear();
            foreach (var g in a.gomies) _prev[g.id] = g;
            // la liste de b fait foi (apparitions, disparitions) ; position interpolée si le Gomie existait dans a
            foreach (var g in b.gomies)
            {
                var o = g;
                if (_prev.TryGetValue(g.id, out var p))
                {
                    o.x = p.x + (g.x - p.x) * k;
                    o.y = p.y + (g.y - p.y) * k;
                    o.z = p.z + (g.z - p.z) * k;
                    o.hp = p.hp + (g.hp - p.hp) * k;
                }
                into.Add(o);
            }
            return true;
        }
    }
}
