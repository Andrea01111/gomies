using System.Collections.Generic;
using System.IO;

namespace Gomies.Options.Tests
{
    /// <summary>Lit les tables de textes depuis le disque (dossier courant = racine du projet Unity).</summary>
    static class TestTables
    {
        public const string Folder = "Assets/Gomies/Options/Resources/GomiesLang";
        public const string MetaData = "Assets/Gomies/Meta/Data";
        public const string ReferralCore = "Assets/Gomies/Referral/Core";

        public static string Read(string code)
        {
            var path = Path.Combine(Folder, code + ".txt");
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        public static Dictionary<string, string> Parse(string code, List<string> errors = null) => StringTable.Parse(Read(code), errors);

        public static void Use(string code) => Loc.Use(code, Read);
    }
}
