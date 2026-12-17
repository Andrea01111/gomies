// Texte proposé avec le clip : le moment fort + l'invitation (code de parrainage et lien).
using Gomies.Core;

namespace Gomies.Clips
{
    public static class ClipCaption
    {
        public const string Hashtags = "#Gomies";

        public static string Headline(HighlightMark best, bool? win)
        {
            if (best != null)
            {
                switch (best.kind)
                {
                    case HighlightKind.Gomyssah: return ClipText.T("clip.cap.gomyssah", "J'ai créé le GOMYSSAH sur Gomies !");
                    case HighlightKind.Fusion when best.value >= Tiers.FinalTier: return ClipText.T("clip.cap.gomyssah", "J'ai créé le GOMYSSAH sur Gomies !");
                    case HighlightKind.Fusion: return ClipText.T("clip.cap.on_gomies", "{0} sur Gomies !", best.label.Trim(' ', '!', '¡'));
                    case HighlightKind.Comeback: return ClipText.T("clip.cap.comeback", "Remontada sur Gomies !");
                    case HighlightKind.Kill: return ClipText.T("clip.cap.kill", "Élimination propre sur Gomies !");
                }
            }
            if (win == true) return ClipText.T("clip.cap.victory", "Victoire sur Gomies !");
            return ClipText.T("clip.cap.best", "Mon meilleur moment sur Gomies !");
        }

        /// <summary>invite : texte du parrainage (IReferralService.InviteText), null = hashtags seuls.</summary>
        public static string Build(HighlightMark best, bool? win, string invite)
        {
            string head = Headline(best, win);
            return string.IsNullOrEmpty(invite) ? head + " " + Hashtags : head + " " + invite;
        }

        /// <summary>Lien sans « https:// » ni « www. » pour la carte de fin.</summary>
        public static string ShortLink(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            string s = url;
            int i = s.IndexOf("://", System.StringComparison.Ordinal);
            if (i >= 0) s = s.Substring(i + 3);
            if (s.StartsWith("www.")) s = s.Substring(4);
            return s.TrimEnd('/');
        }
    }
}
