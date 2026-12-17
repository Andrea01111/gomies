// Textes des clips (bandeaux, carte de fin, légende) dans la langue du joueur
// (tables Options/Resources/GomiesLang). Sans table chargée (tests, serveur) :
// le texte français donné en repli.
using Gomies.Options;

namespace Gomies.Clips
{
    static class ClipText
    {
        public static string T(string key, string fr, params object[] args) =>
            Loc.Format(Loc.Or(key, fr), args);
    }
}
