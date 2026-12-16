// ============================================================
// GOMIES — Compte côté client (IAccountService) : session enregistrée
// sur l'appareil, renouvellement du jeton avant expiration, connexion
// invité automatique au premier lancement, liaison Apple/Google.
// Le transport (HTTP ou serveur simulé) est derrière IAuthApi.
// ============================================================
using System;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Online
{
    public interface IAuthApi
    {
        Task<AuthReply> Guest(string deviceId, CancellationToken ct);
        Task<AuthReply> SignIn(string provider, string credential, CancellationToken ct);
        Task<AuthReply> Link(string token, string provider, string credential, CancellationToken ct);
        Task<AuthReply> Refresh(string refreshToken, CancellationToken ct);
    }

    /// <summary>Où garder la session entre deux lancements (PlayerPrefs, fichier, mémoire en test).</summary>
    public interface ISessionStore
    {
        string Load();
        void Save(string json);
        void Clear();
    }

    public sealed class MemorySessionStore : ISessionStore
    {
        public string Data;
        public string Load() => Data;
        public void Save(string json) => Data = json;
        public void Clear() => Data = null;
    }

    public sealed class AccountClient : IAccountService
    {
        readonly IAuthApi _api;
        readonly ISessionStore _store;
        readonly IJsonCodec _json;
        readonly IClock _clock;
        Task<AuthReply> _refreshing;

        public AccountSession Current { get; private set; }
        public bool SignedIn => Current != null && Current.Valid;
        public event Action<AccountSession> Changed;
        /// <summary>Identifiant d'appareil pour la connexion invité automatique.</summary>
        public string DeviceId;

        public AccountClient(IAuthApi api, ISessionStore store, IJsonCodec json, IClock clock = null, string deviceId = null)
        {
            _api = api ?? throw new ArgumentNullException(nameof(api));
            _store = store ?? new MemorySessionStore();
            _json = json ?? throw new ArgumentNullException(nameof(json));
            _clock = clock ?? SystemClock.Instance;
            DeviceId = deviceId;
        }

        public async Task<AuthReply> Restore(CancellationToken ct = default)
        {
            if (Current == null)
            {
                string raw = _store.Load();
                if (!string.IsNullOrEmpty(raw))
                {
                    try { Current = _json.FromJson<AccountSession>(raw); }
                    catch (Exception) { Current = null; _store.Clear(); }
                }
            }
            if (Current == null || !Current.Valid) return AuthReply.Fail("Aucune session");
            if (!Current.ExpiresSoon(_clock.NowMs)) { Changed?.Invoke(Current); return AuthReply.Of(Current); }
            return await RefreshNow(ct);
        }

        /// <summary>Session valide garantie : reprise, sinon invité (premier lancement). Échoue seulement hors ligne.</summary>
        public async Task<AuthReply> EnsureSignedIn(CancellationToken ct = default)
        {
            var r = await Restore(ct);
            if (r.Ok || r.offline) return r;
            if (string.IsNullOrEmpty(DeviceId)) return AuthReply.Fail("Identifiant d'appareil inconnu");
            return await SignInGuest(DeviceId, ct);
        }

        /// <summary>Jeton d'accès valide (renouvelé au besoin) pour un appel au serveur, null si déconnecté.</summary>
        public async Task<string> Token(CancellationToken ct = default)
        {
            if (Current == null || !Current.Valid) return null;
            if (Current.ExpiresSoon(_clock.NowMs))
            {
                var r = await RefreshNow(ct);
                if (!r.Ok) return r.offline ? Current?.token : null;
            }
            return Current?.token;
        }

        public Task<AuthReply> SignInGuest(string deviceId, CancellationToken ct = default) => Use(_api.Guest(deviceId, ct));
        public Task<AuthReply> SignIn(string provider, string credential, CancellationToken ct = default) => Use(_api.SignIn(provider, credential, ct));

        public Task<AuthReply> Link(string provider, string credential, CancellationToken ct = default)
        {
            if (!SignedIn) return Task.FromResult(AuthReply.Fail("Connecte-toi d'abord"));
            return Use(_api.Link(Current.token, provider, credential, ct));
        }

        public void SignOut()
        {
            Current = null;
            _store.Clear();
            Changed?.Invoke(null);
        }

        Task<AuthReply> RefreshNow(CancellationToken ct)
        {
            // un seul renouvellement à la fois (plusieurs appels simultanés au démarrage)
            if (_refreshing != null && !_refreshing.IsCompleted) return _refreshing;
            return _refreshing = DoRefresh(ct);
        }

        async Task<AuthReply> DoRefresh(CancellationToken ct)
        {
            var r = await _api.Refresh(Current.refreshToken, ct);
            if (r.Ok) Set(r.session);
            else if (!r.offline) SignOut(); // refus net : session révoquée
            return r;
        }

        async Task<AuthReply> Use(Task<AuthReply> call)
        {
            AuthReply r;
            try { r = await call; }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { r = AuthReply.Fail("Serveur injoignable (" + e.Message + ")", true); }
            if (r.Ok) Set(r.session);
            return r;
        }

        void Set(AccountSession s)
        {
            Current = s;
            _store.Save(_json.ToJson(s));
            Changed?.Invoke(s);
        }
    }
}
