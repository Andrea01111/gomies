// Outils communs des tests du module Online : codec JSON, fausse arène, faux jeu, boucle de pompe.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Online.Tests
{
    public static class TestJson
    {
#if UNITY_5_3_OR_NEWER
        public static readonly IJsonCodec Codec = new JsonUtilityCodec();
#else
        public static readonly IJsonCodec Codec = new StjCodec();
#endif
    }

    /// <summary>Arène minimale : Suika sans physique (deux Gomies identiques du même camp fusionnent aussitôt).</summary>
    public sealed class FakeArena : INetArena
    {
        public readonly List<NetGomie> Gomies = new List<NetGomie>();
        public readonly List<NetLanding> RemoteLandings = new List<NetLanding>();
        public readonly List<(Owner, int, int)> RemoteMerges = new List<(Owner, int, int)>();
        public List<NetGomie> LastSnapshot = new List<NetGomie>();
        public int Snapshots;
        int _nextId = 100;
        /// <summary>Événements « GameEvents » produits par cette arène (hôte) : (genre, camp, palier, valeur).</summary>
        public Action<DuelEventKind, Owner, int, int> Emit = (k, o, t, v) => { };

        public bool Replica { get; set; }
        public float Time { get; set; }
        public void GetOrigin(out float x, out float y, out float z) { x = y = z = 0f; }

        public int Capture(List<NetGomie> into)
        {
            into.Clear();
            into.AddRange(Gomies);
            return into.Count;
        }

        /// <summary>Atterrissage (local ou distant) : apparaît, puis fusionne avec son jumeau s'il y en a un.</summary>
        public void Land(Owner owner, float x, float z)
        {
            Emit(DuelEventKind.Landed, owner, 0, 0);
            Add(owner, 0, x, z);
        }

        void Add(Owner owner, int tier, float x, float z)
        {
            Emit(DuelEventKind.Spawned, owner, tier, 0);
            int twin = Gomies.FindIndex(g => g.owner == owner && g.tier == tier);
            if (twin >= 0 && tier < Tiers.FinalTier)
            {
                Gomies.RemoveAt(twin);
                Emit(DuelEventKind.Merged, owner, tier + 1, 0);
                Emit(DuelEventKind.Score, owner, 0, Tiers.All[tier + 1].Points);
                Add(owner, tier + 1, x, z);
                return;
            }
            Gomies.Add(new NetGomie { id = _nextId++, owner = owner, tier = (byte)tier, x = x, z = z, hp = 1f });
        }

        public bool ApplyRemoteLanding(NetLanding l)
        {
            RemoteLandings.Add(l);
            if (l.kind == NetLandingKind.Drop) Land(l.owner, l.x, l.z);
            return true;
        }

        public bool ApplyRemoteMerge(Owner owner, int idA, int idB) { RemoteMerges.Add((owner, idA, idB)); return false; }
        public void ApplyRemoteDrag(Owner owner, NetDragPhase phase, int id, float x, float z, int releasedOnId) { }

        public void ApplySnapshot(IReadOnlyList<NetGomie> state, float arenaTime)
        {
            Snapshots++;
            LastSnapshot = new List<NetGomie>(state);
            Time = arenaTime;
        }

        public event Action<NetLanding> LocalLanding;
        public event Action<NetDragPhase, int, float, float, int> LocalDrag;
        public void RaiseLocalLanding(NetLanding l) => LocalLanding?.Invoke(l);
        public void RaiseLocalDrag(NetDragPhase p, int id, float x, float z, int on) => LocalDrag?.Invoke(p, id, x, z, on);
    }

    /// <summary>Le « jeu » vu par la synchro : enregistre ce qu'on lui demande.</summary>
    public sealed class FakeGame : IDuelGame
    {
        public readonly List<(DuelEventKind kind, Owner owner, int tier, int value)> Replayed = new List<(DuelEventKind, Owner, int, int)>();
        public Owner? Winner;
        public string Reason;
        public readonly List<int> Casts = new List<int>();
        public int Ghosts;

        public void Replay(DuelEventKind kind, Owner owner, int tier, int value, V3 pos) => Replayed.Add((kind, owner, tier, value));
        public void Conclude(Owner winner, string reason) { Winner ??= winner; Reason ??= reason; }
        public bool CastRemote(int slot) { Casts.Add(slot); return true; }
        public void ShowGhost(V3 pos, float heading, MatchPhase phase) => Ghosts++;

        public int Score(Owner o)
        {
            int s = 0;
            foreach (var r in Replayed) if (r.kind == DuelEventKind.Score && r.owner == o) s += r.value;
            return s;
        }
    }

    public static class Pump
    {
        /// <summary>Fait avancer l'horloge et tout ce qui tourne à chaque image jusqu'à la fin de la tâche.</summary>
        public static T Until<T>(Task<T> task, ManualClock clock, Action tick, int maxSteps = 5000, int stepMs = 20)
        {
            for (int i = 0; i < maxSteps && !task.IsCompleted; i++) { clock.Advance(stepMs); tick(); System.Threading.Thread.Sleep(0); }
            for (int i = 0; i < 200 && !task.IsCompleted; i++) System.Threading.Thread.Sleep(5);
            if (!task.IsCompleted) throw new TimeoutException("La tâche n'a pas fini");
            return task.GetAwaiter().GetResult();
        }

        public static void Until(Task task, ManualClock clock, Action tick, int maxSteps = 5000, int stepMs = 20) =>
            Until(task.ContinueWith(t => { t.GetAwaiter().GetResult(); return true; }), clock, tick, maxSteps, stepMs);

        public static void Run(ManualClock clock, Action tick, int ms, int stepMs = 20)
        {
            for (int t = 0; t < ms; t += stepMs) { clock.Advance(stepMs); tick(); }
        }

        public static void While(Func<bool> cond, ManualClock clock, Action tick, int maxMs = 60000, int stepMs = 20)
        {
            for (int t = 0; t < maxMs && cond(); t += stepMs) { clock.Advance(stepMs); tick(); System.Threading.Thread.Sleep(0); }
            // les suites des tâches tournent sur le pool : leur laisser un instant réel
            for (int i = 0; i < 200 && cond(); i++) { System.Threading.Thread.Sleep(5); tick(); }
            if (cond()) throw new TimeoutException("Condition jamais remplie");
        }
    }
}
