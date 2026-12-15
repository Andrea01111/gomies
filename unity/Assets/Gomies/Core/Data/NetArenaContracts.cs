// ============================================================
// GOMIES — Arène en réseau (duel en ligne).
// Modèle « hôte qui fait foi » : la physique Unity n'est pas
// déterministe, donc une seule machine (siège A) simule la cuvette
// partagée ; l'autre (siège B) affiche une réplique nourrie par des
// instantanés et envoie ses gestes (atterrissages, fusions, glisser,
// sorts). Chacun simule sa propre chute (même graine = même tube).
// Implémenté par le module Arena (ArenaSimBehaviour), piloté par le
// module Online via Services.Get<INetArena>(). C# pur.
// Repère : coordonnées LOCALES de l'arène (centre de la cuvette).
// ============================================================
using System;
using System.Collections.Generic;

namespace Gomies.Core
{
    [Flags]
    public enum NetGomieFlags : byte
    {
        None = 0,
        Parasite = 1,
        Jelly = 2,
        Shield = 4,
        Dragged = 8,
    }

    /// <summary>Un Gomie de l'arène dans un instantané (≈ 20 octets sur le réseau).</summary>
    public struct NetGomie
    {
        /// <summary>Identifiant de l'hôte (GomieState.Id), repris tel quel par la réplique.</summary>
        public int id;
        public Owner owner;
        public byte tier;
        public byte candy;
        public NetGomieFlags flags;
        public float x, y, z;
        /// <summary>Vitesse (extrapolation courte côté réplique).</summary>
        public float vx, vy, vz;
        /// <summary>Points de vie 0..1.</summary>
        public float hp;
    }

    public enum NetLandingKind : byte
    {
        /// <summary>Atterrissage du Gomie de la chute (IArenaLanding.LandDrop).</summary>
        Drop = 0,
        /// <summary>Apparition d'une fusion en vol (IArenaLanding.Spawn).</summary>
        Spawn = 1,
        /// <summary>Jumeau offert par une chute parfaite (IArenaLanding.SpawnTwin).</summary>
        Twin = 2,
    }

    /// <summary>Atterrissage d'un Gomie de la chute (envoyé par l'invité à l'hôte).</summary>
    public struct NetLanding
    {
        public NetLandingKind kind;
        public Owner owner;
        public int tier;
        public float x, y, z, vx, vy, vz;
        /// <summary>Gomie touché par le dessus (id de l'hôte), -1 sinon.</summary>
        public int hitId;
        public int candy;
    }

    public enum NetDragPhase : byte { Start, Move, End }

    /// <summary>Contrôle de l'arène par le réseau. Hôte : Capture + Apply*. Invité : Replica + ApplySnapshot.</summary>
    public interface INetArena
    {
        /// <summary>
        /// true sur l'invité : l'arène ne simule plus rien (ni IA, ni règles, ni GameEvents),
        /// elle affiche l'état reçu et redirige les gestes locaux vers LocalLanding / LocalMerge / LocalDrag.
        /// </summary>
        bool Replica { get; set; }

        /// <summary>Hôte : état courant (remplit into, rend le nombre de Gomies vivants).</summary>
        int Capture(List<NetGomie> into);
        /// <summary>Temps de match de l'arène (s), pour aligner la rotation de la cuvette.</summary>
        float Time { get; }
        /// <summary>Centre de la cuvette dans le monde (les événements de jeu sont en coordonnées monde).</summary>
        void GetOrigin(out float x, out float y, out float z);

        /// <summary>Hôte : un Gomie de l'adversaire distant atterrit (sa chute s'est faite chez lui).</summary>
        bool ApplyRemoteLanding(NetLanding landing);
        /// <summary>Hôte : fusion directe demandée par le joueur distant (deux Gomies de son camp).</summary>
        bool ApplyRemoteMerge(Owner owner, int idA, int idB);
        /// <summary>Hôte : glisser du joueur distant (x, z en repère arène ; releasedOnId à la fin, -1 sinon).</summary>
        void ApplyRemoteDrag(Owner owner, NetDragPhase phase, int id, float x, float z, int releasedOnId);

        /// <summary>Invité : affiche l'état de l'hôte (positions déjà interpolées par le module Online).</summary>
        void ApplySnapshot(IReadOnlyList<NetGomie> state, float arenaTime);

        /// <summary>Invité : la chute locale vient d'atterrir (l'arène a rendu le corps, rien n'est simulé ici).</summary>
        event Action<NetLanding> LocalLanding;
        /// <summary>Invité : glisser (phase, id, x, z, releasedOnId). Relâcher sur le jumeau = fusion, jouée par l'hôte.</summary>
        event Action<NetDragPhase, int, float, float, int> LocalDrag;
    }
}
