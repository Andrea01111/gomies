using System;
using System.Text;

namespace Gomies.UI
{
    /// <summary>Formats d'affichage (français).</summary>
    public static class Fmt
    {
        /// <summary>12345 → « 12 345 » (espace fine insécable).</summary>
        public static string Num(int n)
        {
            if (n > -1000 && n < 1000) return n.ToString();
            var s = Math.Abs(n).ToString();
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && (s.Length - i) % 3 == 0) sb.Append(' ');
                sb.Append(s[i]);
            }
            return (n < 0 ? "-" : "") + sb;
        }

        public static string Signed(int n) => (n > 0 ? "+" : "") + Num(n);

        /// <summary>Durée restante : « 2 h 05 », « 12 min », « 45 s ».</summary>
        public static string Duration(long ms)
        {
            if (ms < 0) ms = 0;
            long s = (ms + 999) / 1000;
            if (s < 60) return s + " s";
            long m = s / 60;
            if (m < 60) return m + " min" + (m < 10 && s % 60 != 0 ? " " + (s % 60).ToString("00") : "");
            long h = m / 60;
            if (h < 24) return h + " h " + (m % 60).ToString("00");
            return (h / 24) + " j " + (h % 24) + " h";
        }

        public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>Millisecondes jusqu'au prochain minuit UTC (renouvellement boutique et quêtes).</summary>
        public static long MsToUtcMidnight(long now)
        {
            const long day = 24L * 3600 * 1000;
            return day - (now % day);
        }

        public static string Ago(long at, long now)
        {
            long m = Math.Max(0, (now - at) / 60000);
            if (m < 1) return "à l'instant";
            if (m < 60) return "il y a " + m + " min";
            long h = m / 60;
            if (h < 24) return "il y a " + h + " h";
            return "il y a " + (h / 24) + " j";
        }
    }
}
