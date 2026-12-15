using System;
using UnityEngine;

namespace Gomies.Core
{
    /// <summary>
    /// Bus d'événements de partie, partagé par tous les modules (chute, arène,
    /// personnage, HUD, audio, méta). Les émetteurs appellent Raise*, les
    /// abonnés s'inscrivent dans OnEnable et se désinscrivent dans OnDisable.
    /// Reset() est appelé par GameBootstrap à chaque entrée en Play Mode
    /// (Enter Play Mode Options sans domain reload).
    /// </summary>
    public static class GameEvents
    {
        /// <summary>Un Gomie lâché touche l'arène. Émis par la phase de chute.</summary>
        public static event Action<Owner, int, Vector3> GomieLanded;
        /// <summary>Un Gomie (ou une fusion) apparaît dans l'arène.</summary>
        public static event Action<Owner, int, Vector3> GomieSpawned;
        /// <summary>Fusion réalisée : (camp, NOUVEAU palier, position). Émis par l'arène.</summary>
        public static event Action<Owner, int, Vector3> GomieMerged;
        /// <summary>Un Gomie est détruit (attaque, sortie d'arène…).</summary>
        public static event Action<Owner, int, Vector3> GomieDied;
        /// <summary>Points ajoutés au score d'un camp : (camp, points, position).</summary>
        public static event Action<Owner, int, Vector3> ScoreAdded;
        /// <summary>Changement de phase de la partie.</summary>
        public static event Action<MatchPhase> PhaseChanged;
        /// <summary>Fin de partie : résultat à envoyer à la méta (MetaStore.ReportMatch).</summary>
        public static event Action<MatchResult> MatchEnded;
        /// <summary>Demande de secousse caméra (amplitude ~0.2 léger, 1 fort, max 2.4).</summary>
        public static event Action<float> CameraShake;

        public static void RaiseGomieLanded(Owner o, int tier, Vector3 p) => GomieLanded?.Invoke(o, tier, p);
        public static void RaiseGomieSpawned(Owner o, int tier, Vector3 p) => GomieSpawned?.Invoke(o, tier, p);
        public static void RaiseGomieMerged(Owner o, int tier, Vector3 p) => GomieMerged?.Invoke(o, tier, p);
        public static void RaiseGomieDied(Owner o, int tier, Vector3 p) => GomieDied?.Invoke(o, tier, p);
        public static void RaiseScoreAdded(Owner o, int pts, Vector3 p) => ScoreAdded?.Invoke(o, pts, p);
        public static void RaisePhaseChanged(MatchPhase phase) => PhaseChanged?.Invoke(phase);
        public static void RaiseMatchEnded(MatchResult r) => MatchEnded?.Invoke(r);
        public static void RaiseCameraShake(float amount) => CameraShake?.Invoke(amount);

        /// <summary>Vide tous les abonnements (appelé au démarrage du jeu).</summary>
        public static void Reset()
        {
            GomieLanded = null;
            GomieSpawned = null;
            GomieMerged = null;
            GomieDied = null;
            ScoreAdded = null;
            PhaseChanged = null;
            MatchEnded = null;
            CameraShake = null;
        }
    }

    /// <summary>Phases d'une partie (state de main.js).</summary>
    public enum MatchPhase
    {
        Home,      // écran d'accueil / méta
        Deck,      // plateau de départ au-dessus du tube
        Fall,      // chute dans le tube
        Arena,     // tous les Gomies du joueur sont dans l'arène
        End,       // écran de fin
    }
}
