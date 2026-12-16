// Contrats du stockage du profil (C# pur, sans UnityEngine : testés hors éditeur).
using System.Threading.Tasks;

namespace Gomies.Meta
{
    /// <summary>
    /// Source de vérité du profil. LocalProfileAdapter (règles exécutées dans le client,
    /// fichier JSON local, partie invitée hors ligne) ou OnlineProfileAdapter (compte en ligne : le serveur
    /// exécute les mêmes Rules et renvoie le profil, cache local pour l'affichage hors ligne). L'UI ne change pas.
    /// </summary>
    public interface IProfileAdapter
    {
        PlayerProfile Profile { get; }
        Task<PlayerProfile> Load();
        Task<RuleResult> Run(string action, ActionArgs args);
        Task<PlayerProfile> Reset();
    }

    /// <summary>Stockage d'une chaîne (fichier, PlayerPrefs, mémoire pour les tests).</summary>
    public interface IProfileStorage
    {
        string Read();
        /// <summary>false si l'écriture a échoué (disque plein…).</summary>
        bool Write(string json);
        void Backup(string json, string suffix);
        void Delete();
    }

    /// <summary>Stockage en mémoire (tests, mode invité).</summary>
    public sealed class MemoryProfileStorage : IProfileStorage
    {
        public string Data;
        public string Read() => Data;
        public bool Write(string json) { Data = json; return true; }
        public void Backup(string json, string suffix) { }
        public void Delete() => Data = null;
    }
}
