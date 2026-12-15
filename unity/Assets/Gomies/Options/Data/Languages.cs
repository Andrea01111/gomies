using System;

namespace Gomies.Options
{
    /// <summary>Règle de pluriel : quelle forme (« one » / « other ») pour un nombre.</summary>
    public enum PluralRule
    {
        /// <summary>Français : 0 et 1 au singulier.</summary>
        ZeroAndOne,
        /// <summary>Anglais, espagnol… : seul 1 est au singulier.</summary>
        OnlyOne,
    }

    /// <summary>Une langue jouable : code, nom affiché (dans la langue elle-même), formats.</summary>
    public sealed class LanguageInfo
    {
        /// <summary>Code ISO 639-1 ("fr"), aussi nom du fichier de textes (Resources/GomiesLang/fr.txt).</summary>
        public readonly string Code;
        public readonly string NativeName;
        public readonly PluralRule Plural;
        /// <summary>Séparateur des milliers ("12 345", "12,345", "12.345").</summary>
        public readonly string Group;
        public readonly string Decimal;
        /// <summary>Nombre de chiffres à partir duquel on groupe (espagnol : 5, « 1000 » mais « 10.000 »).</summary>
        public readonly int GroupFrom;
        /// <summary>Noms reconnus pour la langue de l'appareil (SystemLanguage d'Unity, noms locaux).</summary>
        public readonly string[] Aliases;

        public LanguageInfo(string code, string nativeName, PluralRule plural, string group, string dec, int groupFrom, params string[] aliases)
        {
            Code = code;
            NativeName = nativeName;
            Plural = plural;
            Group = group;
            Decimal = dec;
            GroupFrom = groupFrom;
            Aliases = aliases ?? Array.Empty<string>();
        }

        public bool IsOne(long n) => Plural == PluralRule.ZeroAndOne ? (n == 0 || n == 1 || n == -1) : (n == 1 || n == -1);
    }

    /// <summary>
    /// Langues disponibles. Ajouter une langue = une ligne ici + un fichier
    /// Options/Resources/GomiesLang/&lt;code&gt;.txt (les tests vérifient qu'il a toutes les clés).
    /// </summary>
    public static class Languages
    {
        /// <summary>Langue de base : sa table contient toutes les clés et sert de secours aux autres.</summary>
        public const string Base = "fr";
        /// <summary>Langue choisie quand celle de l'appareil n'est pas disponible.</summary>
        public const string DeviceFallback = "en";
        /// <summary>Valeur de réglage « suivre la langue de l'appareil ».</summary>
        public const string Auto = "";

        public static readonly LanguageInfo[] All =
        {
            // espace fine insécable (U+202F) pour les milliers en français
            new LanguageInfo("fr", "Français", PluralRule.ZeroAndOne, " ", ",", 4, "French", "Français", "Francais"),
            new LanguageInfo("en", "English", PluralRule.OnlyOne, ",", ".", 4, "English", "Anglais", "Inglés"),
            new LanguageInfo("es", "Español", PluralRule.OnlyOne, ".", ",", 5, "Spanish", "Español", "Espanol", "Castellano", "Espagnol"),
        };

        public static LanguageInfo Get(string code)
        {
            foreach (var l in All) if (string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)) return l;
            return null;
        }

        public static bool IsSupported(string code) => Get(code) != null;

        /// <summary>
        /// Langue de l'appareil → langue disponible. Accepte les noms de SystemLanguage ("French"),
        /// les cultures ("fr-CA", "es_MX", "en") ; le premier indice reconnu gagne, sinon <see cref="DeviceFallback"/>.
        /// </summary>
        public static string Resolve(params string[] deviceHints)
        {
            if (deviceHints != null)
                foreach (var h in deviceHints)
                {
                    var code = Match(h);
                    if (code != null) return code;
                }
            return DeviceFallback;
        }

        static string Match(string hint)
        {
            if (string.IsNullOrWhiteSpace(hint)) return null;
            hint = hint.Trim();
            foreach (var l in All)
            {
                if (string.Equals(l.Code, hint, StringComparison.OrdinalIgnoreCase)) return l.Code;
                foreach (var a in l.Aliases)
                    if (string.Equals(a, hint, StringComparison.OrdinalIgnoreCase)) return l.Code;
            }
            int cut = hint.IndexOfAny(new[] { '-', '_' });
            if (cut > 0)
            {
                var l = Get(hint.Substring(0, cut));
                if (l != null) return l.Code;
            }
            return null;
        }
    }
}
