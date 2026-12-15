using UnityEngine;

namespace Gomies.Online
{
    public enum OnlineMode
    {
        /// <summary>Hors ligne : partie invitée locale, bots du matchmaking local (comportement d'avant).</summary>
        Offline = 0,
        /// <summary>Serveur simulé dans le jeu (aucun réseau) + rival local : tester comptes et duel seul.</summary>
        Simulated = 1,
        /// <summary>Vrai serveur (server/) : HTTP pour les comptes et le profil, WebSocket pour le duel.</summary>
        Server = 2,
    }

    /// <summary>
    /// Réglages du jeu en ligne. Chargé depuis Resources/GomiesOnline (menu Gomies > En ligne).
    /// Sans asset : hors ligne.
    /// </summary>
    [CreateAssetMenu(menuName = "Gomies/Online Config", fileName = "GomiesOnline")]
    public sealed class OnlineConfig : ScriptableObject
    {
        public const string ResourcePath = "GomiesOnline";

        public OnlineMode mode = OnlineMode.Simulated;

        [Header("Serveur (mode Server)")]
        [Tooltip("Adresse de l'API, ex. https://api.gomies.example (pas de / final).")]
        public string apiUrl = "http://localhost:5080";
        [Tooltip("Délai max d'un appel HTTP (s).")]
        public float httpTimeout = 10f;

        [Header("Mode simulé")]
        [Tooltip("Latence aller simulée (ms).")]
        public int simLatencyMs = 60;
        public int simJitterMs = 20;
        [Tooltip("Un rival simulé entre en file avec toi (sinon : bot du serveur après l'attente).")]
        public bool simRival = true;

        [Header("Duel")]
        [Tooltip("Chaque joueur voit son côté de la cuvette au premier plan (l'invité est tourné de 180°).")]
        public bool mirrorGuest = true;
        [Tooltip("Retard d'affichage de l'arène chez l'invité (ms) : absorbe la gigue réseau.")]
        public int interpolationDelayMs = 100;

        public static OnlineConfig Load() => Resources.Load<OnlineConfig>(ResourcePath);
    }
}
