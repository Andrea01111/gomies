// Camp d'un Gomie. Le prototype n'a que deux camps ("you" / "ai").
// Pour le 2v2 / duel en ligne, on ajoutera des valeurs ici : le code
// doit toujours passer par OwnerUtil plutôt que de tester == You.
namespace Gomies.Core
{
    public enum Owner : byte
    {
        You = 0,
        Ai = 1,
    }

    public static class OwnerUtil
    {
        public const int Count = 2;

        public static Owner Opponent(this Owner o) => o == Owner.You ? Owner.Ai : Owner.You;

        /// <summary>Clé texte identique au prototype ("you" / "ai"), utile pour la sauvegarde et le futur serveur.</summary>
        public static string Key(this Owner o) => o == Owner.You ? "you" : "ai";
    }
}
