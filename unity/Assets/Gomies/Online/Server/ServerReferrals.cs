// ============================================================
// GOMIES — Registre des parrainages côté serveur. Le client ne peut
// rien affirmer : un code saisi doit appartenir à un vrai compte (pas
// le sien), « ami confirmé » = filleul dont le PROFIL SERVEUR a atteint
// le niveau requis, et le nombre d'amis confirmés réclamés par le
// parrain est compté ici, pas lu dans la requête.
// ============================================================
using System.Collections.Generic;

namespace Gomies.Online.Server
{
    public interface IReferralLedger
    {
        /// <summary>Code de parrainage → compte (enregistré à la création du profil).</summary>
        void Register(string code, string accountId);
        string OwnerOf(string code);
        /// <summary>Le filleul a saisi le code de ce parrain.</summary>
        void Link(string refereeId, string code);
        /// <summary>Le filleul a atteint le niveau requis (profil serveur).</summary>
        void Qualify(string refereeId);
        /// <summary>Filleuls confirmés du code.</summary>
        int CountQualified(string code);
    }

    public sealed class MemoryReferralLedger : IReferralLedger
    {
        readonly Dictionary<string, string> _owners = new Dictionary<string, string>();
        readonly Dictionary<string, string> _refereeCode = new Dictionary<string, string>();
        readonly Dictionary<string, HashSet<string>> _qualified = new Dictionary<string, HashSet<string>>();
        readonly object _lock = new object();

        public void Register(string code, string accountId) { lock (_lock) if (!_owners.ContainsKey(code)) _owners[code] = accountId; }
        public string OwnerOf(string code) { lock (_lock) return code != null && _owners.TryGetValue(code, out var a) ? a : null; }
        public void Link(string refereeId, string code) { lock (_lock) _refereeCode[refereeId] = code; }

        public void Qualify(string refereeId)
        {
            lock (_lock)
            {
                if (!_refereeCode.TryGetValue(refereeId, out var code)) return;
                if (!_qualified.TryGetValue(code, out var set)) _qualified[code] = set = new HashSet<string>();
                set.Add(refereeId);
            }
        }

        public int CountQualified(string code) { lock (_lock) return code != null && _qualified.TryGetValue(code, out var s) ? s.Count : 0; }
    }
}
