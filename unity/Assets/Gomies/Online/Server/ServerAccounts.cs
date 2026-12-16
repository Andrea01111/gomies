// ============================================================
// GOMIES — Comptes côté serveur : invité (identifiant d'appareil),
// fournisseurs liés (Apple, Google), jetons d'accès courts + jeton de
// renouvellement. Stockage derrière IAccountRepository (mémoire ici ;
// base de données en production, voir server/README.md).
// ============================================================
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Gomies.Core;

namespace Gomies.Online.Server
{
    public sealed class AccountRecord
    {
        public string id;
        public string displayName;
        public long createdAt;
        /// <summary>"guest:&lt;deviceId&gt;", "apple:&lt;sub&gt;", "google:&lt;sub&gt;"…</summary>
        public readonly List<string> identities = new List<string>();
        /// <summary>Signalements de l'arbitre (support, bannissement manuel).</summary>
        public int flags;
        public bool banned;
    }

    public interface IAccountRepository
    {
        AccountRecord Get(string accountId);
        AccountRecord FindByIdentity(string identity);
        void Save(AccountRecord account);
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

        readonly IAccountRepository _repo;
        readonly IIdentityVerifier _verifier;
        readonly IClock _clock;
        readonly Dictionary<string, (string account, long exp)> _access = new Dictionary<string, (string, long)>();
        readonly Dictionary<string, (string account, long exp)> _refresh = new Dictionary<string, (string, long)>();
        readonly object _lock = new object();

        public ServerAccounts(IAccountRepository repo, IIdentityVerifier verifier, IClock clock)
        {
            _repo = repo;
            _verifier = verifier;
            _clock = clock;
        }

        public IAccountRepository Repository => _repo;

        public AuthReply Guest(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 128) return AuthReply.Fail("Identifiant d'appareil invalide");
            string identity = AuthProviders.Guest + ":" + deviceId;
            var a = _repo.FindByIdentity(identity) ?? Create(identity);
            return Issue(a, AuthProviders.Guest);
        }

        public AuthReply SignIn(string provider, string credential)
        {
            if (!ValidProvider(provider)) return AuthReply.Fail("Fournisseur inconnu");
            if (!_verifier.Verify(provider, credential, out var sub)) return AuthReply.Fail("Identifiant refusé");
            string identity = provider + ":" + sub;
            var a = _repo.FindByIdentity(identity) ?? Create(identity);
            return Issue(a, provider);
        }

        /// <summary>Rattache un fournisseur au compte du jeton (la partie invitée devient récupérable).</summary>
        public AuthReply Link(string token, string provider, string credential)
        {
            var a = _repo.Get(Authenticate(token));
            if (a == null) return AuthReply.Fail("Session expirée");
            if (!ValidProvider(provider)) return AuthReply.Fail("Fournisseur inconnu");
            if (!_verifier.Verify(provider, credential, out var sub)) return AuthReply.Fail("Identifiant refusé");
            string identity = provider + ":" + sub;
            var owner = _repo.FindByIdentity(identity);
            if (owner != null && owner.id != a.id) return AuthReply.Fail("Ce compte est déjà lié à une autre partie");
            if (owner == null) { a.identities.Add(identity); _repo.Save(a); }
            return Issue(a, provider);
        }

        public AuthReply Refresh(string refreshToken)
        {
            string id;
            lock (_lock)
            {
                if (refreshToken == null || !_refresh.TryGetValue(refreshToken, out var r) || r.exp < _clock.NowMs)
                    return AuthReply.Fail("Session expirée, reconnecte-toi");
                _refresh.Remove(refreshToken); // usage unique (rotation)
                id = r.account;
            }
            var a = _repo.Get(id);
            return a == null ? AuthReply.Fail("Compte introuvable") : Issue(a, a.identities.Count > 0 ? a.identities[0].Split(':')[0] : AuthProviders.Guest);
        }

        /// <summary>Identifiant du compte pour un jeton d'accès valide, sinon null.</summary>
        public string Authenticate(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            lock (_lock)
            {
                if (!_access.TryGetValue(token, out var t)) return null;
                if (t.exp < _clock.NowMs) { _access.Remove(token); return null; }
                var a = _repo.Get(t.account);
                return a == null || a.banned ? null : t.account;
            }
        }

        public void Flag(string accountId)
        {
            var a = _repo.Get(accountId);
            if (a == null) return;
            a.flags++;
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
            var s = new AccountSession
            {
                accountId = a.id,
                displayName = a.displayName ?? "",
                provider = provider,
                linked = a.identities.ConvertAll(i => i.Split(':')[0]).ToArray(),
                token = RandomToken(32),
                refreshToken = RandomToken(32),
                expiresAt = now + AccessTtlMs,
            };
            lock (_lock)
            {
                _access[s.token] = (a.id, s.expiresAt);
                _refresh[s.refreshToken] = (a.id, now + RefreshTtlMs);
            }
            return AuthReply.Of(s);
        }

        static bool ValidProvider(string p) => p == AuthProviders.Apple || p == AuthProviders.Google || p == AuthProviders.Dev;

        public static string RandomToken(int bytes)
        {
            var b = new byte[bytes];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
