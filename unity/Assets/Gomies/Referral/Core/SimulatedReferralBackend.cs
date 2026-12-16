// Backend de parrainage simulé (C# pur) : un « serveur » local qui applique les mêmes garanties
// qu'un vrai (un code par compte, un parrain par compte, filleul confirmé au niveau requis).
// Il connaît des joueurs de démo (codes affichés dans le README) et sait simuler des amis.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Gomies.Meta;

namespace Gomies.Referral
{
    public sealed class SimulatedReferralBackend : IReferralBackend
    {
        sealed class Owner { public string id, name; }

        readonly Dictionary<string, Owner> _codes = new Dictionary<string, Owner>();
        readonly Dictionary<string, string> _referrerOf = new Dictionary<string, string>(); // filleul → code du parrain
        readonly HashSet<string> _qualified = new HashSet<string>();
        int _simCount;

        /// <summary>Appelé après chaque modification (persistance : PlayerPrefs côté Unity).</summary>
        public Action<string> Save;
        /// <summary>Simule une panne réseau (tests).</summary>
        public bool Offline;

        public static readonly (string id, string name)[] DemoPlayers = { ("demo-aya", "Aya"), ("demo-tom", "Tom") };

        public SimulatedReferralBackend(string saved = null)
        {
            foreach (var d in DemoPlayers) _codes[Meta.Referrals.CodeFor(d.id)] = new Owner { id = d.id, name = d.name };
            if (!string.IsNullOrEmpty(saved)) Load(saved);
        }

        /// <summary>Codes des joueurs de démo, forme affichée.</summary>
        public static IEnumerable<string> DemoCodes()
        {
            foreach (var d in DemoPlayers) yield return Meta.Referrals.Display(Meta.Referrals.CodeFor(d.id));
        }

        Task<T> Reply<T>(T value) => Task.FromResult(value);

        public Task<BackendReply> Register(string playerId, string code, string name)
        {
            if (Offline) return Reply(BackendReply.Fail("Serveur injoignable"));
            code = Meta.Referrals.Normalize(code);
            if (_codes.TryGetValue(code, out var o) && o.id != playerId) return Reply(BackendReply.Fail("Code déjà pris"));
            _codes[code] = new Owner { id = playerId, name = name ?? "" };
            Changed();
            return Reply(BackendReply.Success);
        }

        public Task<CodeLookup> Lookup(string code)
        {
            if (Offline) return Reply(new CodeLookup { error = "Serveur injoignable" });
            bool found = _codes.TryGetValue(Meta.Referrals.Normalize(code), out var o);
            return Reply(new CodeLookup { found = found, ownerId = o?.id, ownerName = o?.name });
        }

        public Task<BackendReply> Attach(string playerId, string code)
        {
            if (Offline) return Reply(BackendReply.Fail("Serveur injoignable"));
            code = Meta.Referrals.Normalize(code);
            if (!_codes.TryGetValue(code, out var o)) return Reply(BackendReply.Fail("Ce code n'existe pas"));
            if (o.id == playerId) return Reply(BackendReply.Fail("C'est ton propre code !"));
            if (_referrerOf.ContainsKey(playerId)) return Reply(BackendReply.Fail("Tu as déjà un parrain"));
            _referrerOf[playerId] = code;
            Changed();
            return Reply(BackendReply.Success);
        }

        public Task<BackendReply> ReportQualified(string playerId)
        {
            if (Offline) return Reply(BackendReply.Fail("Serveur injoignable"));
            if (!_referrerOf.ContainsKey(playerId)) return Reply(BackendReply.Fail("Pas de parrain"));
            _qualified.Add(playerId);
            Changed();
            return Reply(BackendReply.Success);
        }

        public Task<ReferralStats> Stats(string playerId)
        {
            if (Offline) return Reply(new ReferralStats { error = "Serveur injoignable" });
            var s = new ReferralStats();
            foreach (var kv in _referrerOf)
            {
                if (!_codes.TryGetValue(kv.Value, out var o) || o.id != playerId) continue;
                s.joined++;
                if (_qualified.Contains(kv.Key)) s.confirmed++;
            }
            return Reply(s);
        }

        /// <summary>Démo / tests : un faux ami s'inscrit avec ce code (et atteint le niveau requis si confirmed).</summary>
        public string SimulateFriend(string referrerCode, bool confirmed)
        {
            string id = "sim-friend-" + (++_simCount) + "-" + Meta.Referrals.Normalize(referrerCode);
            _referrerOf[id] = Meta.Referrals.Normalize(referrerCode);
            if (confirmed) _qualified.Add(id);
            Changed();
            return id;
        }

        /// <summary>Démo : confirme tous les amis inscrits avec ce code.</summary>
        public void ConfirmAll(string referrerCode)
        {
            string code = Meta.Referrals.Normalize(referrerCode);
            foreach (var kv in _referrerOf) if (kv.Value == code) _qualified.Add(kv.Key);
            Changed();
        }

        void Changed() => Save?.Invoke(Serialize());

        // une ligne par fait : C|code|id|nom  A|filleul|code  Q|filleul  N|compteur
        public string Serialize()
        {
            var sb = new StringBuilder();
            foreach (var kv in _codes) sb.Append("C|").Append(kv.Key).Append('|').Append(Esc(kv.Value.id)).Append('|').Append(Esc(kv.Value.name)).Append('\n');
            foreach (var kv in _referrerOf) sb.Append("A|").Append(Esc(kv.Key)).Append('|').Append(kv.Value).Append('\n');
            foreach (var q in _qualified) sb.Append("Q|").Append(Esc(q)).Append('\n');
            sb.Append("N|").Append(_simCount).Append('\n');
            return sb.ToString();
        }

        void Load(string data)
        {
            foreach (var line in data.Split('\n'))
            {
                var f = line.Split('|');
                try
                {
                    switch (f[0])
                    {
                        case "C" when f.Length >= 4: _codes[f[1]] = new Owner { id = Unesc(f[2]), name = Unesc(f[3]) }; break;
                        case "A" when f.Length >= 3: _referrerOf[Unesc(f[1])] = f[2]; break;
                        case "Q" when f.Length >= 2: _qualified.Add(Unesc(f[1])); break;
                        case "N" when f.Length >= 2: int.TryParse(f[1], out _simCount); break;
                    }
                }
                catch (Exception) { /* ligne illisible ignorée */ }
            }
        }

        static string Esc(string s) => Uri.EscapeDataString(s ?? "");
        static string Unesc(string s) => Uri.UnescapeDataString(s ?? "");
    }
}
