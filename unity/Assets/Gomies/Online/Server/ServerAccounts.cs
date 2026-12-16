// ============================================================
// GOMIES — Comptes côté serveur : invité (identifiant d'appareil),
// fournisseurs liés (Apple, Google), jetons d'accès courts + jeton de
// renouvellement. Stockage derrière IAccountRepository et
// ISessionRepository (mémoire ici ; SQLite dans server/, voir README).
//
// Sécurité :
//  · jeton d'accès SIGNÉ (HMAC, sans état) : compte, expiration, époque
//    de session du compte. Changer l'époque révoque tous les jetons ;
//  · jeton de renouvellement aléatoire, stocké HACHÉ (SHA-256), à usage
//    unique. Réutiliser un jeton déjà tourné = vol probable : toutes les
//    sessions du compte sont coupées ;
//  · identifiant d'appareil des invités stocké haché ;
//  · bannissement = refus de connexion + révocation immédiate.
// ============================================================
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Gomies.Core;

namespace Gomies.Online.Server
{
    public sealed class AccountRecord
    {
        public string id;
        public string displayName;
        public long createdAt;
        /// <summary>"guest:&lt;sha256(deviceId)&gt;", "apple:&lt;sub&gt;", "google:&lt;sub&gt;"…</summary>
        public List<string> identities = new List<string>();
        /// <summary>Signalements de l'arbitre (support, bannissement).</summary>
        public int flags;
        public bool banned;
        /// <summary>Incrémentée pour révoquer d'un coup tous les jetons d'accès du compte.</summary>
        public int sessionEpoch;
    }

    public interface IAccountRepository
    {
        AccountRecord Get(string accountId);
        AccountRecord FindByIdentity(string identity);
        void Save(AccountRecord account);
    }

    /// <summary>Jeton de renouvellement (seul son hachage est gardé).</summary>
    public sealed class RefreshRecord
    {
        public string hash;
        public string accountId;
        public string provider;
        public long expiresAt;
        /// <summary>Déjà échangé : le présenter à nouveau trahit un vol.</summary>
        public bool used;
    }

    public interface ISessionRepository
    {
        RefreshRecord Get(string hash);
        void Save(RefreshRecord r);
        void Remove(string hash);
        /// <summary>Jetons encore enregistrés du compte (utilisés ou non).</summary>
        List<RefreshRecord> ForAccount(string accountId);
        void RemoveAccount(string accountId);
        /// <summary>Oublie les jetons expirés ; rend leur nombre.</summary>
        int Purge(long now);
    }

    public sealed class MemoryAccountRepository : IAccountRepository
    {
        readonly Dictionary<string, AccountRecord> _byId = new Dictionary<string, AccountRecord>();
        readonly Dictionary<string, string> _byIdentity = new Dictionary<string, string>();
        readonly object _lock = new object();

        public AccountRecord Get(string accountId)
        {
            lock (_lock) return accountId != null && _byId.TryGetValue(accountId, out var a) ? a : null;
        }

        public AccountRecord FindByIdentity(string identity)
        {
            lock (_lock) return identity != null && _byIdentity.TryGetValue(identity, out var id) ? _byId[id] : null;
        }

        public void Save(AccountRecord a)
        {
            lock (_lock)
            {
                _byId[a.id] = a;
                foreach (var i in a.identities) _byIdentity[i] = a.id;
            }
        }
    }

    public sealed class MemorySessionRepository : ISessionRepository
    {
        readonly Dictionary<string, RefreshRecord> _map = new Dictionary<string, RefreshRecord>();
        readonly object _lock = new object();

        public RefreshRecord Get(string hash) { lock (_lock) return hash != null && _map.TryGetValue(hash, out var r) ? r : null; }
        public void Save(RefreshRecord r) { lock (_lock) _map[r.hash] = r; }
        public void Remove(string hash) { lock (_lock) _map.Remove(hash); }

        public List<RefreshRecord> ForAccount(string accountId)
        {
            lock (_lock)
            {
                var list = new List<RefreshRecord>();
                foreach (var r in _map.Values) if (r.accountId == accountId) list.Add(r);
                return list;
            }
        }

        public void RemoveAccount(string accountId)
        {
            lock (_lock)
            {
                var gone = new List<string>();
                foreach (var kv in _map) if (kv.Value.accountId == accountId) gone.Add(kv.Key);
                foreach (var k in gone) _map.Remove(k);
            }
        }

        public int Purge(long now)
        {
            lock (_lock)
            {
                var gone = new List<string>();
                foreach (var kv in _map) if (kv.Value.expiresAt < now) gone.Add(kv.Key);
                foreach (var k in gone) _map.Remove(k);
                return gone.Count;
            }
        }

        public int Count { get { lock (_lock) return _map.Count; } }
    }

    /// <summary>Vérifie un jeton d'identité d'un fournisseur et rend son sujet stable.</summary>
    public interface IIdentityVerifier
    {
        bool Verify(string provider, string credential, out string subject);
    }

    /// <summary>
    /// Développement et mode simulé UNIQUEMENT : accepte "sim:&lt;sujet&gt;" pour tout fournisseur.
    /// En production : vérifier la signature du JWT Apple / Google (clés publiques JWKS, aud = identifiant de l'app).
    /// </summary>
    public sealed class DevIdentityVerifier : IIdentityVerifier
    {
        public bool Verify(string provider, string credential, out string subject)
        {
            subject = null;
            if (string.IsNullOrEmpty(credential) || !credential.StartsWith("sim:", StringComparison.Ordinal)) return false;
            subject = credential.Substring(4);
            return subject.Length > 0 && subject.Length <= 128;
        }
    }

    public sealed class ServerAccounts
    {
        public long AccessTtlMs = 60 * 60 * 1000L;          // 1 h
        public long RefreshTtlMs = 30L * 24 * 3600 * 1000;  // 30 j
        /// <summary>Sessions (jetons de renouvellement actifs) par compte : au-delà, les plus anciennes sautent.</summary>
        public int MaxSessionsPerAccount = 10;
        /// <summary>Signalements de l'arbitre avant bannissement automatique (0 = jamais, modération manuelle).</summary>
        public int AutoBanFlags;

        readonly IAccountRepository _repo;
        readonly ISessionRepository _sessions;
        readonly IIdentityVerifier _verifier;
        readonly IClock _clock;
        readonly byte[] _accessKey;
        readonly object _lock = new object();

        /// <summary>Événements de sécurité (vol de jeton, bannissement) pour le journal serveur.</summary>
        public Action<string> Log = _ => { };

        public ServerAccounts(IAccountRepository repo, IIdentityVerifier verifier, IClock clock, byte[] secret = null, ISessionRepository sessions = null)
        {
            _repo = repo;
            _verifier = verifier;
            _clock = clock;
            _sessions = sessions ?? new MemorySessionRepository();
            // clé dérivée : un jeton de salle ne peut pas servir de jeton d'accès (et inversement)
            using (var h = new HMACSHA256(secret ?? RandomBytes(32)))
                _accessKey = h.ComputeHash(Encoding.UTF8.GetBytes("gomies/access/v1"));
        }

        public IAccountRepository Repository => _repo;
        public ISessionRepository Sessions => _sessions;

        public AuthReply Guest(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 128 || HasControlChars(deviceId)) return AuthReply.Fail("Identifiant d'appareil invalide");
            string identity = AuthProviders.Guest + ":" + Sha256(deviceId);
            AccountRecord a;
            lock (_lock) a = _repo.FindByIdentity(identity) ?? Create(identity);
            return Issue(a, AuthProviders.Guest);
        }

        public AuthReply SignIn(string provider, string credential)
        {
            if (!ValidProvider(provider)) return AuthReply.Fail("Fournisseur inconnu");
            if (credential == null || credential.Length > 8192) return AuthReply.Fail("Identifiant refusé");
            if (!_verifier.Verify(provider, credential, out var sub)) return AuthReply.Fail("Identifiant refusé");
            string identity = provider + ":" + sub;
            AccountRecord a;
            lock (_lock) a = _repo.FindByIdentity(identity) ?? Create(identity);
            return Issue(a, provider);
        }

        /// <summary>Rattache un fournisseur au compte du jeton (la partie invitée devient récupérable).</summary>
        public AuthReply Link(string token, string provider, string credential)
        {
            var a = _repo.Get(Authenticate(token));
            if (a == null) return AuthReply.Fail("Session expirée");
            if (!ValidProvider(provider)) return AuthReply.Fail("Fournisseur inconnu");
            if (credential == null || credential.Length > 8192) return AuthReply.Fail("Identifiant refusé");
            if (!_verifier.Verify(provider, credential, out var sub)) return AuthReply.Fail("Identifiant refusé");
            string identity = provider + ":" + sub;
            lock (_lock)
            {
                var owner = _repo.FindByIdentity(identity);
                if (owner != null && owner.id != a.id) return AuthReply.Fail("Ce compte est déjà lié à une autre partie");
                if (owner == null)
                {
                    a = _repo.Get(a.id);
                    a.identities.Add(identity);
                    _repo.Save(a);
                }
            }
            return Issue(a, provider);
        }

        public AuthReply Refresh(string refreshToken)
        {
            if (string.IsNullOrEmpty(refreshToken) || refreshToken.Length > 128) return AuthReply.Fail("Session expirée, reconnecte-toi");
            string hash = Sha256(refreshToken);
            RefreshRecord r;
            lock (_lock)
            {
                r = _sessions.Get(hash);
                if (r == null || r.expiresAt < _clock.NowMs) return AuthReply.Fail("Session expirée, reconnecte-toi");
                if (r.used)
                {
                    // un jeton déjà tourné revient : quelqu'un d'autre l'a. On coupe tout.
                    RevokeAllLocked(r.accountId);
                    Log($"[comptes] {r.accountId} : jeton de renouvellement réutilisé, toutes les sessions sont révoquées");
                    return AuthReply.Fail("Session révoquée, reconnecte-toi");
                }
                r.used = true; // usage unique (rotation) ; gardé jusqu'à expiration pour détecter un rejeu
                _sessions.Save(r);
            }
            var a = _repo.Get(r.accountId);
            return a == null ? AuthReply.Fail("Compte introuvable") : Issue(a, string.IsNullOrEmpty(r.provider) ? AuthProviders.Guest : r.provider);
        }

        /// <summary>Déconnexion : oublie ce jeton de renouvellement (ou toutes les sessions du compte).</summary>
        public bool Logout(string refreshToken, bool everywhere)
        {
            if (string.IsNullOrEmpty(refreshToken) || refreshToken.Length > 128) return false;
            lock (_lock)
            {
                var r = _sessions.Get(Sha256(refreshToken));
                if (r == null) return false;
                if (everywhere) RevokeAllLocked(r.accountId);
                else _sessions.Remove(r.hash);
                return true;
            }
        }

        /// <summary>Identifiant du compte pour un jeton d'accès valide, sinon null.</summary>
        public string Authenticate(string token)
        {
            if (!ReadAccess(token, out var accountId, out var exp, out var epoch)) return null;
            if (exp < _clock.NowMs) return null;
            var a = _repo.Get(accountId);
            return a == null || a.banned || a.sessionEpoch != epoch ? null : accountId;
        }

        /// <summary>Coupe toutes les sessions du compte (jetons d'accès compris, via l'époque).</summary>
        public void RevokeAll(string accountId)
        {
            lock (_lock) RevokeAllLocked(accountId);
        }

        public void Ban(string accountId, bool banned, string why = "")
        {
            lock (_lock)
            {
                var a = _repo.Get(accountId);
                if (a == null) return;
                a.banned = banned;
                _repo.Save(a);
                if (banned) RevokeAllLocked(accountId);
            }
            Log($"[comptes] {accountId} {(banned ? "banni" : "réhabilité")} {why}");
        }

        public void Flag(string accountId)
        {
            bool ban;
            lock (_lock)
            {
                var a = _repo.Get(accountId);
                if (a == null) return;
                a.flags++;
                _repo.Save(a);
                ban = AutoBanFlags > 0 && a.flags >= AutoBanFlags && !a.banned;
            }
            if (ban) Ban(accountId, true, $"(automatique : {AutoBanFlags} signalements)");
        }

        /// <summary>Ménage périodique des jetons expirés (appelé par la boucle du serveur).</summary>
        public int Purge() => _sessions.Purge(_clock.NowMs);

        // ============================================================

        void RevokeAllLocked(string accountId)
        {
            _sessions.RemoveAccount(accountId);
            var a = _repo.Get(accountId);
            if (a == null) return;
            a.sessionEpoch++;
            _repo.Save(a);
        }

        AccountRecord Create(string identity)
        {
            var a = new AccountRecord { id = "acc_" + RandomToken(12), createdAt = _clock.NowMs, displayName = "" };
            a.identities.Add(identity);
            _repo.Save(a);
            return a;
        }

        AuthReply Issue(AccountRecord a, string provider)
        {
            if (a.banned) return AuthReply.Fail("Compte suspendu");
            long now = _clock.NowMs;
            string refresh = RandomToken(32);
            var s = new AccountSession
            {
                accountId = a.id,
                displayName = a.displayName ?? "",
                provider = provider,
                linked = a.identities.ConvertAll(i => i.Split(':')[0]).ToArray(),
                refreshToken = refresh,
                expiresAt = now + AccessTtlMs,
            };
            s.token = SignAccess(a.id, s.expiresAt, a.sessionEpoch);
            lock (_lock)
            {
                _sessions.Save(new RefreshRecord { hash = Sha256(refresh), accountId = a.id, provider = provider, expiresAt = now + RefreshTtlMs });
                // trop de sessions ouvertes : les plus anciennes tombent (appareils perdus, boucles de connexion)
                var live = _sessions.ForAccount(a.id).FindAll(r => !r.used);
                if (live.Count > MaxSessionsPerAccount)
                {
                    live.Sort((x, y) => x.expiresAt.CompareTo(y.expiresAt));
                    for (int i = 0; i < live.Count - MaxSessionsPerAccount; i++) _sessions.Remove(live[i].hash);
                }
            }
            return AuthReply.Of(s);
        }

        // jeton d'accès : "a1.<compte>.<expiration>.<époque>.<hmac>"
        string SignAccess(string accountId, long exp, int epoch)
        {
            string body = "a1." + accountId + "." + exp + "." + epoch;
            return body + "." + Mac(body);
        }

        bool ReadAccess(string token, out string accountId, out long exp, out int epoch)
        {
            accountId = null; exp = 0; epoch = 0;
            if (string.IsNullOrEmpty(token) || token.Length > 256) return false;
            var parts = token.Split('.');
            if (parts.Length != 5 || parts[0] != "a1") return false;
            string body = token.Substring(0, token.Length - parts[4].Length - 1);
            if (!FixedEquals(parts[4], Mac(body))) return false;
            if (!long.TryParse(parts[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out exp)) return false;
            if (!int.TryParse(parts[3], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out epoch)) return false;
            accountId = parts[1];
            return accountId.Length > 0;
        }

        string Mac(string body)
        {
            using (var h = new HMACSHA256(_accessKey))
                return B64Url(h.ComputeHash(Encoding.UTF8.GetBytes(body)));
        }

        static bool ValidProvider(string p) => p == AuthProviders.Apple || p == AuthProviders.Google || p == AuthProviders.Dev;

        static bool HasControlChars(string s)
        {
            foreach (char c in s) if (char.IsControl(c)) return true;
            return false;
        }

        public static string Sha256(string s)
        {
            using (var h = SHA256.Create()) return B64Url(h.ComputeHash(Encoding.UTF8.GetBytes(s ?? "")));
        }

        public static bool FixedEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int d = 0;
            for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }

        static byte[] RandomBytes(int n)
        {
            var b = new byte[n];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return b;
        }

        static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static string RandomToken(int bytes) => B64Url(RandomBytes(bytes));
    }
}
