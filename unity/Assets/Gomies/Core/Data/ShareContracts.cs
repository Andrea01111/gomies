// Contrats du partage de clips et du parrainage.
// Placés dans Core.Data (C# pur, sans UnityEngine) pour que les cœurs C# purs
// (Clips.Core, Referral.Core) puissent les implémenter et être testés hors éditeur.
// Les modules de gameplay et l'UI n'en voient QUE ces interfaces, via Services.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gomies.Core
{
    // ------------------------------------------------------------------ clips

    /// <summary>Moments forts repérés pendant une partie (le module Clips les note seul via GameEvents).</summary>
    public enum HighlightKind
    {
        Fusion,     // value = NOUVEAU palier
        Gomyssah,   // palier final créé
        Perfect,    // chute parfaite
        Kill,       // Gomie adverse éliminé
        Spell,      // sort lancé
        Comeback,   // remontée au score
        Victory,
        Defeat,
        Custom,
    }

    public enum ClipFormat { Mp4, Gif }

    public enum ClipScope
    {
        /// <summary>Les dernières secondes de la partie (tampon circulaire).</summary>
        LastSeconds,
        /// <summary>Montage des meilleurs moments de la partie (fusions, éliminations, victoire).</summary>
        BestMoments,
    }

    /// <summary>Image capturée (RGBA 8 bits, lignes de BAS en HAUT si bottomUp, comme une lecture GPU).</summary>
    public struct ClipFrame
    {
        public double time;
        public int width, height;
        public byte[] rgba;
        public bool bottomUp;
    }

    /// <summary>
    /// Source d'images (implémentée par le module Clips : capture d'écran GPU, ou simulée).
    /// Begin renvoie false si la capture est impossible (appareil trop faible, API absente).
    /// Le puits peut être appelé depuis un autre thread que celui de Begin.
    /// </summary>
    public interface IClipCapture
    {
        bool IsSupported { get; }
        bool Begin(int width, int height, int fps, Action<ClipFrame> sink);
        void End();
    }

    /// <summary>Fichier produit par un export de clip.</summary>
    public sealed class ClipExport
    {
        public string error;
        public bool Ok => error == null;
        public string path;
        public string mime;
        public ClipFormat format;
        public float seconds;
        public int width, height, frames;
        public long bytes;
        /// <summary>Texte de partage proposé (moment fort + code de parrainage).</summary>
        public string caption;

        public static ClipExport Fail(string error) => new ClipExport { error = error };
    }

    /// <summary>
    /// Enregistreur de clips (implémenté par Gomies.Clips, Services.Get&lt;IClipRecorder&gt;()).
    /// Il démarre / s'arrête seul avec les phases de partie et note les moments forts
    /// depuis GameEvents ; MarkHighlight sert aux modules qui veulent signaler autre chose.
    /// </summary>
    public interface IClipRecorder
    {
        bool IsRecording { get; }
        /// <summary>Un clip exportable existe (partie en cours ou terminée).</summary>
        bool HasClip { get; }
        /// <summary>Durée du montage BestMoments actuel, en secondes.</summary>
        float BestSeconds { get; }
        /// <summary>Meilleur moment de la partie (pour le texte de partage), null si aucun.</summary>
        string BestMomentLabel { get; }

        void MarkHighlight(HighlightKind kind, int value = 0, string label = null);

        Task<ClipExport> Export(ClipScope scope, ClipFormat format, IProgress<float> progress = null, CancellationToken ct = default);

        /// <summary>Exporte (MP4 si possible, sinon GIF) puis ouvre la feuille de partage native.</summary>
        Task<ShareOutcome> ShareBest(IProgress<float> progress = null, CancellationToken ct = default);
    }

    // ------------------------------------------------------------------ partage natif

    public enum ShareOutcome
    {
        /// <summary>Feuille de partage ouverte puis validée (iOS le sait, Android non : voir Opened).</summary>
        Shared,
        /// <summary>Feuille ouverte, issue inconnue (Android : Intent.createChooser).</summary>
        Opened,
        Cancelled,
        Unavailable,
        Failed,
    }

    public sealed class ShareRequest
    {
        /// <summary>Fichier à partager (null = texte seul, ex. invitation).</summary>
        public string filePath;
        public string mime;
        /// <summary>Titre de la feuille de partage (Android) / sujet (mail).</summary>
        public string title;
        public string text;
        public string url;
    }

    /// <summary>Feuille de partage du système (Android Intent, iOS UIActivityViewController, simulée).</summary>
    public interface IShareSheet
    {
        bool IsAvailable { get; }
        Task<ShareOutcome> Share(ShareRequest request);
    }

    // ------------------------------------------------------------------ parrainage

    /// <summary>État du parrainage pour l'UI (copie, jamais modifiée par le service après envoi).</summary>
    public sealed class ReferralSnapshot
    {
        /// <summary>Code à donner aux amis, forme affichée "ABCD-EFGH".</summary>
        public string myCode;
        public string inviteLink;
        /// <summary>Code du parrain saisi ("" si aucun).</summary>
        public string referredBy = "";
        /// <summary>Le joueur peut encore saisir un code (compte récent, pas encore parrainé).</summary>
        public bool canRedeem;
        /// <summary>Fin de la fenêtre de saisie (ms Unix), 0 si fermée.</summary>
        public long redeemUntil;
        /// <summary>Amis inscrits avec mon code / dont l'inscription est confirmée (niveau requis atteint).</summary>
        public int joined, confirmed;
        /// <summary>Amis déjà récompensés et récompenses en attente de réclamation.</summary>
        public int rewarded, claimable;
        /// <summary>Prochain palier (nombre d'amis confirmés), 0 si tous atteints.</summary>
        public int nextMilestone;
        /// <summary>Code reçu par un lien d'invitation, à proposer à la saisie ("" sinon).</summary>
        public string pendingCode = "";
    }

    public sealed class ReferralResult
    {
        public string error;
        public bool Ok => error == null;
        public int gold, gems;
        /// <summary>Types de coffres ouverts en récompense (contenu déjà crédité).</summary>
        public string[] chests = Array.Empty<string>();
        public ReferralSnapshot snapshot;

        public static ReferralResult Fail(string error, ReferralSnapshot s = null) => new ReferralResult { error = error, snapshot = s };
    }

    /// <summary>
    /// Parrainage (implémenté par Gomies.Referral, Services.Get&lt;IReferralService&gt;()).
    /// Le filleul saisit le code du parrain (Redeem) : récompense immédiate.
    /// Le parrain est récompensé quand le filleul atteint le niveau requis (Claim).
    /// </summary>
    public interface IReferralService
    {
        ReferralSnapshot Snapshot { get; }
        event Action<ReferralSnapshot> Changed;

        /// <summary>Relit l'état côté serveur (amis inscrits / confirmés).</summary>
        Task<ReferralSnapshot> Refresh();
        Task<ReferralResult> Redeem(string code);
        /// <summary>Réclame les récompenses de parrain en attente (par ami + paliers).</summary>
        Task<ReferralResult> Claim();
        /// <summary>Texte d'invitation prêt à partager (code + lien).</summary>
        string InviteText(string context = null);
    }
}
