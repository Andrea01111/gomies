using System;
using Gomies.Options;

namespace Gomies.UI
{
    /// <summary>Formats d'affichage, dans la langue courante (délègue à <see cref="Loc"/>).</summary>
    public static class Fmt
    {
        /// <summary>12345 → « 12 345 » (fr), « 12,345 » (en), « 12.345 » (es).</summary>
        public static string Num(int n) => Loc.Num(n);

        public static string Signed(int n) => Loc.Signed(n);

        /// <summary>Durée restante : « 2 h 05 », « 12 min », « 45 s » (selon la langue).</summary>
        public static string Duration(long ms) => Loc.Duration(ms);

        public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>Millisecondes jusqu'au prochain minuit UTC (renouvellement boutique et quêtes).</summary>
        public static long MsToUtcMidnight(long now)
        {
            const long day = 24L * 3600 * 1000;
            return day - (now % day);
        }

        public static string Ago(long at, long now) => Loc.Ago(at, now);
    }
}
