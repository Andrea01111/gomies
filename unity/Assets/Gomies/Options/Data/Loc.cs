using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gomies.Options
{
    /// <summary>
    /// Traductions : texte d'une clé dans la langue courante, avec repli sur la langue de base
    /// (français), puis sur la clé elle-même (visible à l'écran = clé manquante).
    /// Formats propres à chaque langue : nombres, décimales, durées, « il y a… », pluriels.
    /// <code>
    /// Loc.Use("en", code => File.ReadAllText(code + ".txt"));
    /// Loc.T("home.fight");                     // « FIGHT »
    /// Loc.T("profile.level", 12);              // « Level 12 »
    /// Loc.P("cards.count", 3);                 // « 3 cards »
    /// Loc.Or("card.shield.name", card.Name);   // texte du catalogue si la clé manque
    /// </code>
    /// C# pur (aucune dépendance Unity) : utilisable par tous les modules et par un serveur.
    /// </summary>
    public static class Loc
    {
        static Dictionary<string, string> _current = new Dictionary<string, string>(StringComparer.Ordinal);
        static Dictionary<string, string> _base = _current;
        static LanguageInfo _lang = Languages.Get(Languages.Base);

        /// <summary>Changement de langue (l'interface se reconstruit).</summary>
        public static event Action Changed;

        public static string Language => _lang.Code;
        public static LanguageInfo Info => _lang;
        /// <summary>Faux tant qu'aucune table n'est chargée (T renvoie alors la clé).</summary>
        public static bool Loaded { get; private set; }

        /// <summary>
        /// Charge la langue <paramref name="code"/> (et la langue de base pour le repli).
        /// <paramref name="source"/> : code → contenu du fichier de textes (null si absent).
        /// </summary>
        public static void Use(string code, Func<string, string> source, List<string> errors = null)
        {
            var lang = Languages.Get(code) ?? Languages.Get(Languages.Base);
            var baseTable = StringTable.Parse(source?.Invoke(Languages.Base), errors);
            var table = lang.Code == Languages.Base ? baseTable : StringTable.Parse(source?.Invoke(lang.Code), errors);
            bool changed = !Loaded || lang != _lang;
            _lang = lang;
            _base = baseTable;
            _current = table;
            Loaded = true;
            if (changed) Changed?.Invoke();
        }

        /// <summary>Retour à l'état initial (tests).</summary>
        public static void Reset()
        {
            _current = _base = new Dictionary<string, string>(StringComparer.Ordinal);
            _lang = Languages.Get(Languages.Base);
            Loaded = false;
            Changed = null;
        }

        static string Lookup(string key)
        {
            if (key == null) return null;
            if (_current.TryGetValue(key, out var v)) return v;
            if (_base.TryGetValue(key, out v)) return v;
            return null;
        }

        /// <summary>La clé existe dans la langue courante (sans repli).</summary>
        public static bool HasOwn(string key) => key != null && _current.ContainsKey(key);
        public static bool Has(string key) => Lookup(key) != null;

        public static string T(string key) => Lookup(key) ?? key;

        public static string T(string key, params object[] args) => Format(T(key), args);

        /// <summary>Texte de la clé, ou <paramref name="fallback"/> si elle n'existe nulle part (noms du catalogue).</summary>
        public static string Or(string key, string fallback) => Lookup(key) ?? fallback;

        /// <summary>Pluriel : clé.one / clé.other selon <paramref name="n"/> ; {0} = n formaté, {1}… = <paramref name="extra"/>.</summary>
        public static string P(string key, long n, params object[] extra)
        {
            var form = Lookup(key + (_lang.IsOne(n) ? ".one" : ".other")) ?? Lookup(key + ".other") ?? Lookup(key) ?? key;
            var args = new object[1 + (extra?.Length ?? 0)];
            args[0] = n;
            if (extra != null) Array.Copy(extra, 0, args, 1, extra.Length);
            return Format(form, args);
        }

        /// <summary>Remplace {0}, {1}… ; les entiers sont formatés avec <see cref="Num"/>, les réels avec une décimale.</summary>
        public static string Format(string pattern, params object[] args)
        {
            if (string.IsNullOrEmpty(pattern) || args == null || args.Length == 0 || pattern.IndexOf('{') < 0) return pattern;
            var sb = new StringBuilder(pattern.Length + 16);
            for (int i = 0; i < pattern.Length; i++)
            {
                char c = pattern[i];
                if (c == '{')
                {
                    int j = i + 1, n = 0;
                    bool digits = false;
                    while (j < pattern.Length && pattern[j] >= '0' && pattern[j] <= '9') { n = n * 10 + (pattern[j] - '0'); j++; digits = true; }
                    if (digits && j < pattern.Length && pattern[j] == '}' && n < args.Length)
                    {
                        sb.Append(Arg(args[n]));
                        i = j;
                        continue;
                    }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        static string Arg(object a)
        {
            switch (a)
            {
                case null: return "";
                case int i: return Num(i);
                case long l: return Num(l);
                case float f: return Dec(f, 1);
                case double d: return Dec(d, 1);
                default: return a.ToString();
            }
        }

        // ------------------------------------------------------------------ nombres

        /// <summary>12345 → « 12 345 » (fr), « 12,345 » (en), « 12.345 » (es).</summary>
        public static string Num(long n)
        {
            var s = Math.Abs(n).ToString(CultureInfo.InvariantCulture);
            if (s.Length < _lang.GroupFrom) return (n < 0 ? "-" : "") + s;
            var sb = new StringBuilder(s.Length + 4);
            if (n < 0) sb.Append('-');
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && (s.Length - i) % 3 == 0) sb.Append(_lang.Group);
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public static string Signed(long n) => (n > 0 ? "+" : "") + Num(n);

        /// <summary>Nombre décimal avec le séparateur de la langue (3,5 / 3.5).</summary>
        public static string Dec(double v, int decimals)
        {
            var s = v.ToString("F" + Math.Max(0, decimals), CultureInfo.InvariantCulture);
            return _lang.Decimal == "." ? s : s.Replace(".", _lang.Decimal);
        }

        /// <summary>Pourcentage : « 12 % » (fr, es), « 12% » (en), d'après la clé fmt.pct.</summary>
        public static string Pct(long n) => Format(T("fmt.pct"), n);

        // ------------------------------------------------------------------ temps

        /// <summary>Durée restante : « 2 h 05 », « 12 min », « 45 s », « 1 j 3 h » (clés time.*).</summary>
        public static string Duration(long ms)
        {
            if (ms < 0) ms = 0;
            long s = (ms + 999) / 1000;
            if (s < 60) return Format(T("time.s"), s);
            long m = s / 60;
            if (m < 60)
                return m < 10 && s % 60 != 0
                    ? Format(T("time.min_s"), m, (s % 60).ToString("00", CultureInfo.InvariantCulture))
                    : Format(T("time.min"), m);
            long h = m / 60;
            if (h < 24) return Format(T("time.h_min"), h, (m % 60).ToString("00", CultureInfo.InvariantCulture));
            return Format(T("time.d_h"), h / 24, h % 24);
        }

        /// <summary>« à l'instant », « il y a 5 min », « il y a 3 h », « il y a 2 j ».</summary>
        public static string Ago(long at, long now)
        {
            long m = Math.Max(0, (now - at) / 60000);
            if (m < 1) return T("ago.now");
            if (m < 60) return Format(T("ago.min"), m);
            long h = m / 60;
            if (h < 24) return Format(T("ago.h"), h);
            return Format(T("ago.d"), h / 24);
        }

        // ------------------------------------------------------------------ erreurs de la méta

        /// <summary>
        /// Message d'erreur des règles de la méta (écrits en français dans Meta.Data) → traduction
        /// sous la clé « err.&lt;slug&gt; » (ex. « Pas assez d’or » → err.pas_assez_d_or). Inconnu = message d'origine.
        /// </summary>
        public static string Error(string message)
        {
            if (string.IsNullOrEmpty(message)) return message;
            return Lookup(ErrorKey(message)) ?? message;
        }

        public static string ErrorKey(string message) => "err." + Slug(message);

        /// <summary>Texte → identifiant : minuscules sans accents, mots séparés par « _ ».</summary>
        public static string Slug(string text)
        {
            var d = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            bool sep = false;
            foreach (char ch in d)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                char c = char.ToLowerInvariant(ch);
                if (c == 'œ') { Append("oe"); continue; }
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) Append(c.ToString());
                else sep = sb.Length > 0;
            }
            return sb.ToString();

            void Append(string s)
            {
                if (sep) sb.Append('_');
                sep = false;
                sb.Append(s);
            }
        }
    }
}
