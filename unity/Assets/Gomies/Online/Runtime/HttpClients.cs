// ============================================================
// GOMIES — Clients HTTP du vrai serveur (mode Server). Contrat REST
// détaillé dans server/README.md. Les corps JSON sont lus par
// JsonUtility (mêmes noms de champs que le serveur).
// ============================================================
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Gomies.Online
{
    /// <summary>Appel HTTP minimal sur UnityWebRequest, awaitable, annulable.</summary>
    public sealed class HttpApi
    {
        readonly string _base;
        readonly int _timeout;

        public HttpApi(string baseUrl, float timeoutSeconds)
        {
            _base = (baseUrl ?? "").TrimEnd('/');
            _timeout = Mathf.Max(1, Mathf.RoundToInt(timeoutSeconds));
        }

        public async Task<BackendReply> Send(string method, string path, string body, string token, CancellationToken ct)
        {
            using var req = new UnityWebRequest(_base + path, method);
            req.downloadHandler = new DownloadHandlerBuffer();
            if (body != null) req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.SetRequestHeader("Content-Type", "application/json");
            if (!string.IsNullOrEmpty(token)) req.SetRequestHeader("Authorization", "Bearer " + token);
            req.timeout = _timeout;
            var op = req.SendWebRequest();
            var tcs = new TaskCompletionSource<bool>();
            op.completed += _ => tcs.TrySetResult(true);
            using (ct.Register(() => { req.Abort(); tcs.TrySetCanceled(); }))
                await tcs.Task;
            int code = (int)req.responseCode;
            if (req.result == UnityWebRequest.Result.ConnectionError || code == 0)
                return BackendReply.Fail("Réseau indisponible : " + req.error);
            if (code == 401) return BackendReply.Fail("Session expirée", 401, false);
            if (code >= 500) return BackendReply.Fail("Erreur serveur " + code, code, true);
            // 4xx métier : le corps porte l'erreur lisible
            return BackendReply.Of(req.downloadHandler.text, code);
        }
    }

    public sealed class HttpAuthApi : IAuthApi
    {
        [Serializable] sealed class GuestBody { public string deviceId; }
        [Serializable] sealed class ProviderBody { public string provider; public string credential; }
        [Serializable] sealed class RefreshBody { public string refreshToken; }

        readonly HttpApi _http;
        public HttpAuthApi(HttpApi http) { _http = http; }

        async Task<AuthReply> Call(string path, object body, string token, CancellationToken ct)
        {
            var r = await _http.Send("POST", path, JsonUtility.ToJson(body), token, ct);
            if (!r.Ok) return AuthReply.Fail(r.error, r.offline);
            var a = JsonUtility.FromJson<AuthReply>(r.body);
            if (a == null) return AuthReply.Fail("Réponse illisible", true);
            if (string.IsNullOrEmpty(a.error)) a.error = null;
            return a;
        }

        public Task<AuthReply> Guest(string deviceId, CancellationToken ct) => Call("/auth/guest", new GuestBody { deviceId = deviceId }, null, ct);
        public Task<AuthReply> SignIn(string p, string c, CancellationToken ct) => Call("/auth/signin", new ProviderBody { provider = p, credential = c }, null, ct);
        public Task<AuthReply> Link(string token, string p, string c, CancellationToken ct) => Call("/auth/link", new ProviderBody { provider = p, credential = c }, token, ct);
        public Task<AuthReply> Refresh(string r, CancellationToken ct) => Call("/auth/refresh", new RefreshBody { refreshToken = r }, null, ct);
    }

    public sealed class HttpProfileBackend : IProfileBackend
    {
        readonly HttpApi _http;
        readonly AccountClient _accounts;
        public HttpProfileBackend(HttpApi http, AccountClient accounts) { _http = http; _accounts = accounts; }

        async Task<BackendReply> Call(string method, string path, string body, CancellationToken ct)
        {
            var token = await _accounts.Token(ct);
            if (token == null) return BackendReply.Fail("Non connecté", 401, false);
            return await _http.Send(method, path, body, token, ct);
        }

        public Task<BackendReply> Fetch(CancellationToken ct = default) => Call("GET", "/me", null, ct);
        public Task<BackendReply> Run(string action, string argsJson, CancellationToken ct = default) =>
            Call("POST", "/me/actions/" + UnityWebRequest.EscapeURL(action), argsJson ?? "{}", ct);
        public Task<BackendReply> Import(string profileJson, CancellationToken ct = default) => Call("POST", "/me/import", profileJson, ct);
    }

    public sealed class HttpDuelApi : IDuelApi
    {
        [Serializable] sealed class Blob { public string data = ""; public string error = ""; }

        readonly HttpApi _http;
        readonly AccountClient _accounts;
        public HttpDuelApi(HttpApi http, AccountClient accounts) { _http = http; _accounts = accounts; }

        public async Task<QueueReply> Queue(DuelRequest request, CancellationToken ct)
        {
            var r = await _http.Send("POST", "/matchmaking/queue", JsonUtility.ToJson(request), await _accounts.Token(ct), ct);
            if (!r.Ok) return new QueueReply { error = r.error };
            return JsonUtility.FromJson<QueueReply>(r.body) ?? new QueueReply { error = "Réponse illisible" };
        }

        public async Task<PollReply> Poll(string ticketId, CancellationToken ct)
        {
            var r = await _http.Send("GET", "/matchmaking/tickets/" + UnityWebRequest.EscapeURL(ticketId), null, await _accounts.Token(ct), ct);
            if (!r.Ok) return new PollReply { error = r.error };
            return JsonUtility.FromJson<PollReply>(r.body) ?? new PollReply { error = "Réponse illisible" };
        }

        public async Task Cancel(string ticketId)
        {
            await _http.Send("DELETE", "/matchmaking/tickets/" + UnityWebRequest.EscapeURL(ticketId), null, await _accounts.Token(), CancellationToken.None);
        }

        public async Task<DuelVerdict> SubmitSolo(DuelReport report, CancellationToken ct)
        {
            // même codec binaire que le relais, en base64
            var body = JsonUtility.ToJson(new Blob { data = Convert.ToBase64String(PacketCodec.Encode(DuelPacket.ReportOf(report))) });
            var r = await _http.Send("POST", "/duels/solo-report", body, await _accounts.Token(ct), ct);
            if (!r.Ok) return null;
            var b = JsonUtility.FromJson<Blob>(r.body);
            if (b == null || string.IsNullOrEmpty(b.data)) return null;
            try { return PacketCodec.Decode(Convert.FromBase64String(b.data)).verdict; }
            catch (FormatException) { return null; }
        }
    }

    /// <summary>Session gardée dans PlayerPrefs (jeton chiffré par l'OS sur iOS/Android via le trousseau : à brancher, voir README).</summary>
    public sealed class PlayerPrefsSessionStore : ISessionStore
    {
        readonly string _key;
        public PlayerPrefsSessionStore(string key) { _key = key; }
        public string Load() => PlayerPrefs.GetString(_key, null);
        public void Save(string json) { PlayerPrefs.SetString(_key, json); PlayerPrefs.Save(); }
        public void Clear() { PlayerPrefs.DeleteKey(_key); PlayerPrefs.Save(); }
    }
}
