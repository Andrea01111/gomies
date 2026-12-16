using System;
using System.Collections.Generic;
using System.Text;

namespace Gomies.Options
{
    /// <summary>
    /// Table de textes d'une langue. Format texte UTF-8, une entrée par ligne :
    /// <code>
    /// # commentaire
    /// home.fight = COMBAT
    /// end.reason = Tu as créé le {0} !     ({0}, {1}… = paramètres)
    /// cards.count.one = {0} carte          (pluriel : .one / .other)
    /// cards.count.other = {0} cartes
    /// </code>
    /// Échappements dans la valeur : \n (retour à la ligne), \\ (barre oblique).
    /// </summary>
    public static class StringTable
    {
        public static Dictionary<string, string> Parse(string text, List<string> errors = null)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text)) return map;
            if (text[0] == '﻿') text = text.Substring(1);
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimEnd('\r');
                var t = line.TrimStart();
                if (t.Length == 0 || t[0] == '#') continue;
                int eq = t.IndexOf('=');
                if (eq <= 0)
                {
                    errors?.Add($"ligne {i + 1} : « clé = valeur » attendu");
                    continue;
                }
                var key = t.Substring(0, eq).Trim();
                var value = Unescape(t.Substring(eq + 1).Trim());
                if (key.IndexOf(' ') >= 0) { errors?.Add($"ligne {i + 1} : espace dans la clé « {key} »"); continue; }
                if (map.ContainsKey(key)) errors?.Add($"ligne {i + 1} : clé « {key} » en double");
                map[key] = value;
            }
            return map;
        }

        static string Unescape(string v)
        {
            if (v.IndexOf('\\') < 0) return v;
            var sb = new StringBuilder(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                char c = v[i];
                if (c == '\\' && i + 1 < v.Length)
                {
                    char n = v[++i];
                    if (n == 'n') sb.Append('\n');
                    else if (n == 't') sb.Append('\t');
                    else sb.Append(n);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Indices des paramètres {0}, {1}… présents dans un texte (pour vérifier les traductions).</summary>
        public static SortedSet<int> Placeholders(string value)
        {
            var set = new SortedSet<int>();
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] != '{') continue;
                int j = i + 1, n = 0;
                bool digits = false;
                while (j < value.Length && char.IsDigit(value[j])) { n = n * 10 + (value[j] - '0'); j++; digits = true; }
                if (digits && j < value.Length && value[j] == '}') set.Add(n);
            }
            return set;
        }
    }
}
