// ============================================================
// GOMIES — Contrats du jeu en ligne (comptes, sauvegarde, duel).
// C# pur (Core.Data) : implémentés par le module Online (HTTP/WebSocket
// ou simulé), consommés par Meta (profil) et Match (matchmaking) via
// Services, sans référence entre modules. Les corps échangés sont des
// chaînes JSON (le format appartient au module qui les lit : Meta pour
// le profil) pour que Core ne connaisse aucun type de la méta.
// ============================================================
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gomies.Core
{
    // ---------------------------------------------------------------- JSON

    /// <summary>
    /// Sérialiseur partagé (JsonUtility dans Unity, System.Text.Json côté serveur et tests).
    /// Contrat : champs publics, noms identiques des deux côtés.
    /// </summary>
    public interface IJsonCodec
    {
        string ToJson(object value);
        T FromJson<T>(string json);
    }

    // ---------------------------------------------------------------- comptes

    /// <summary>Fournisseurs d'identité. Invité = identifiant d'appareil, lié plus tard à un vrai compte.</summary>
    public static class AuthProviders
    {
        public const string Guest = "guest";
        public const string Apple = "apple";
        public const string Google = "google";
        /// <summary>Jeton factice "sim:&lt;sujet&gt;" accepté par le serveur simulé et le serveur de dev.</summary>
        public const string Dev = "dev";
    }

    [Serializable]
    public sealed class AccountSession
    {
        public string accountId = "";
        public string displayName = "";
        /// <summary>AuthProviders.* du dernier identifiant utilisé.</summary>
        public string provider = AuthProviders.Guest;
        /// <summary>Fournisseurs liés au compte (un invité n'en a qu'un : guest).</summary>
        public string[] linked = new string[0];
        /// <summary>Jeton d'accès (Authorization: Bearer).</summary>
        public string token = "";
        /// <summary>Jeton long pour renouveler l'accès sans se reconnecter.</summary>
        public string refreshToken = "";
        /// <summary>Expiration du jeton d'accès (ms Unix).</summary>
        public long expiresAt;

        public bool Valid => !string.IsNullOrEmpty(accountId) && !string.IsNullOrEmpty(token);
        public bool IsGuest => linked == null || Array.TrueForAll(linked, l => l == AuthProviders.Guest);
        public bool ExpiresSoon(long nowMs, long marginMs = 60_000) => expiresAt - marginMs <= nowMs;
    }

    [Serializable]
    public sealed class AuthReply
    {
        public AccountSession session;
        /// <summary>null si succès. Texte affichable (français).</summary>
        public string error;
        /// <summary>true si l'échec vient du réseau (réessayer), false si refus du serveur.</summary>
        public bool offline;

        public bool Ok => error == null && session != null && session.Valid;
        public static AuthReply Fail(string error, bool offline = false) => new AuthReply { error = error, offline = offline };
        public static AuthReply Of(AccountSession s) => new AuthReply { session = s };
    }

    /// <summary>
    /// Connexion du joueur (Services.Get&lt;IAccountService&gt;()). Premier lancement : invité
    /// (identifiant d'appareil) ; « Lier le compte » rattache Apple/Google au même compte,
    /// ce qui permet de retrouver sa progression sur un autre appareil.
    /// </summary>
    public interface IAccountService
    {
        AccountSession Current { get; }
        bool SignedIn { get; }
        event Action<AccountSession> Changed;

        /// <summary>Reprend la session enregistrée (renouvelle le jeton si besoin). Échoue sans session.</summary>
        Task<AuthReply> Restore(CancellationToken ct = default);
        /// <summary>Reprise, sinon connexion invité (premier lancement). N'échoue que hors ligne.</summary>
        Task<AuthReply> EnsureSignedIn(CancellationToken ct = default);
        /// <summary>Connexion invité : même deviceId = même compte.</summary>
        Task<AuthReply> SignInGuest(string deviceId, CancellationToken ct = default);
        /// <summary>Connexion avec un fournisseur (jeton d'identité Apple/Google, ou "sim:x" en dev).</summary>
        Task<AuthReply> SignIn(string provider, string credential, CancellationToken ct = default);
        /// <summary>Lie un fournisseur au compte courant (refusé s'il appartient déjà à un autre compte).</summary>
        Task<AuthReply> Link(string provider, string credential, CancellationToken ct = default);
        /// <summary>Déconnexion locale (oublie la session).</summary>
        void SignOut();
    }

    // ---------------------------------------------------------------- profil (sauvegarde serveur)

    /// <summary>Réponse brute du serveur de profil. Corps = JSON défini par Meta (RuleResultWire).</summary>
    [Serializable]
    public sealed class BackendReply
    {
        public int status;
        public string body;
        /// <summary>Erreur de transport (hors ligne, 5xx, session expirée…). Les refus métier sont dans body.</summary>
        public string error;
        public bool offline;

        public bool Ok => error == null;
        public static BackendReply Of(string body, int status = 200) => new BackendReply { status = status, body = body };
        public static BackendReply Fail(string error, int status = 0, bool offline = true) =>
            new BackendReply { error = error, status = status, offline = offline };
    }

    /// <summary>
    /// Profil côté serveur (source de vérité en ligne : le serveur exécute les mêmes Rules,
    /// le client ne pousse jamais un profil modifié, sauf l'import unique d'une partie invitée).
    ///   GET  /me                → profil
    ///   POST /me/actions/{name} → résultat de la règle
    ///   POST /me/import         → reprise unique d'un profil hors ligne (bornée côté serveur)
    /// </summary>
    public interface IProfileBackend
    {
        Task<BackendReply> Fetch(CancellationToken ct = default);
        Task<BackendReply> Run(string action, string argsJson, CancellationToken ct = default);
        Task<BackendReply> Import(string profileJson, CancellationToken ct = default);
    }

    // ---------------------------------------------------------------- duel en ligne

    /// <summary>Place dans le duel. A = hôte : simule l'arène partagée et fait foi pour l'affichage.</summary>
    public enum DuelSeat : byte { A = 0, B = 1 }

    [Serializable]
    public sealed class DuelRequest
    {
        public string playerName = "Toi";
        public int trophies;
        public int level = 1;
        public float avgCardLevel = 1f;
        public string skinId = "";
        public string region = "eu";
        /// <summary>Compléter avec un bot après ce délai (s) si personne n'est trouvé, comme Clash Royale.</summary>
        public float botAfter = 20f;
    }

    [Serializable]
    public sealed class DuelTicket
    {
        public string matchId = "";
        /// <summary>Graine commune choisie par le serveur (tube, récif identiques).</summary>
        public uint seed = 1;
        public DuelSeat seat = DuelSeat.A;
        public OpponentInfo opponent = new OpponentInfo();
        /// <summary>Adresse du relais de la salle (ws://…) ; vide en simulé.</summary>
        public string relayUrl = "";
        /// <summary>Jeton d'entrée dans la salle (signé par le serveur, propre à ce joueur).</summary>
        public string roomToken = "";
        /// <summary>Durée de la partie fixée par le serveur (s).</summary>
        public float duration = 180f;
        public int fallsPerPlayer = 8;
        /// <summary>Si l'adversaire est un bot (complément après attente) : force 0..1 et sorts.</summary>
        public float botRating = 0.5f;
        public int aiSpellLevel = 1;
        /// <summary>Durée de recherche réelle (s), pour l'affichage.</summary>
        public float searchSeconds;

        public bool VsBot => opponent != null && opponent.isBot;
    }

    /// <summary>État du lien de duel, pour le HUD (« connexion faible », « adversaire déconnecté »).</summary>
    public enum DuelLinkState : byte { Connecting, Waiting, Live, Reconnecting, Closed }

    /// <summary>
    /// Matchmaking et partie en ligne (Services.Get&lt;IOnlineDuelService&gt;()).
    /// Match l'appelle depuis son IMatchmaker ; le module Online branche lui-même la partie
    /// (participant IMatchParticipant) dès que MatchSetup.matchId correspond au ticket.
    /// </summary>
    public interface IOnlineDuelService
    {
        bool Available { get; }
        Task<DuelTicket> FindDuel(DuelRequest request, CancellationToken ct);
        /// <summary>Partie en cours (null hors duel en ligne).</summary>
        DuelTicket Active { get; }
        DuelLinkState LinkState { get; }
        /// <summary>Aller-retour réseau mesuré (ms), -1 inconnu.</summary>
        float RttMs { get; }
        event Action<DuelLinkState> LinkChanged;
    }
}
