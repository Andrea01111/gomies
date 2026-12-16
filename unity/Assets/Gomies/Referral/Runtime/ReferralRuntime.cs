using System;
using System.Text;
using System.Threading.Tasks;
using Gomies.Core;
using Gomies.Meta;
using UnityEngine;
using UnityEngine.Networking;

namespace Gomies.Referral
{
    /// <summary>Réglages facultatifs : Resources/GomiesReferral.asset (Create > Gomies > Parrainage).</summary>
    [CreateAssetMenu(menuName = "Gomies/Parrainage", fileName = "GomiesReferral")]
    public sealed class ReferralConfig : ScriptableObject
    {
        [Tooltip("Vide = backend simulé (local). Sinon URL du serveur de parrainage (duel en ligne).")]
        public string serverUrl = "";
        public string token = "";
        [Tooltip("Début des liens d'invitation, le code est ajouté à la fin.")]
        public string linkBase = ReferralService.DefaultLinkBase;
    }

    /// <summary>Profil et actions via MetaStore (suit MetaStore.Instance même s'il est remplacé).</summary>
    public sealed class MetaReferralPort : IReferralProfilePort
    {
        MetaStore _store;
        public event Action<PlayerProfile> Changed;

        MetaStore Store
        {
            get
            {
                var s = MetaStore.Instance;
                if (s != _store)
                {
                    if (_store != null) _store.Changed -= Forward;
                    _store = s;
                    _store.Changed += Forward;
                }
                return _store;
            }
        }

        public MetaReferralPort() { _ = Store; }

        void Forward(PlayerProfile p) => Changed?.Invoke(p);

        public PlayerProfile Profile => Store.Profile;

        public Task<RuleResult> Redeem(string code) => Store.Act(MetaActions.RedeemReferral, new ActionArgs { referralCode = code });
        public Task<RuleResult> Claim(int confirmed) => Store.Act(MetaActions.ClaimReferral, new ActionArgs { referralConfirmed = confirmed });
        public Task<RuleResult> MarkQualified() => Store.Act(MetaActions.ReferralQualified);
    }

    /// <summary>
    /// Crée le service au lancement et l'enregistre (Services.Get&lt;IReferralService&gt;()).
    /// Liens d'invitation : Application.absoluteURL au démarrage et Application.deepLinkActivated
    /// (à déclarer côté build : intent-filter Android / domaines associés iOS, voir README).
    /// </summary>
    public static class ReferralBootstrap
    {
        const string SimKey = "gomies.referral.sim.v1";

        public static ReferralService Service { get; private set; }
        /// <summary>Backend simulé courant (null si serveur) : menus de démo de l'éditeur.</summary>
        public static SimulatedReferralBackend Simulated { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Application.deepLinkActivated -= OnDeepLink;
            Service = null;
            Simulated = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            var cfg = Resources.Load<ReferralConfig>("GomiesReferral");
            IReferralBackend backend;
            if (cfg != null && !string.IsNullOrEmpty(cfg.serverUrl)) backend = new RemoteReferralBackend(cfg.serverUrl, cfg.token);
            else
            {
                Simulated = new SimulatedReferralBackend(PlayerPrefs.GetString(SimKey, ""))
                {
                    Save = data => { PlayerPrefs.SetString(SimKey, data); PlayerPrefs.Save(); },
                };
                backend = Simulated;
            }
            Service = new ReferralService(backend, new MetaReferralPort(), () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), cfg != null ? cfg.linkBase : null);
            Services.Register<IReferralService>(Service);

            if (!string.IsNullOrEmpty(Application.absoluteURL)) Service.SetPendingFromLink(Application.absoluteURL);
            Application.deepLinkActivated += OnDeepLink;
        }

        static void OnDeepLink(string url) => Service?.SetPendingFromLink(url);
    }

    /// <summary>
    /// Backend serveur (non branché tant que le duel en ligne n'existe pas). Contrat :
    ///   POST {base}/referral/register  { playerId, code, name }      → { error? }
    ///   GET  {base}/referral/code/{code}                             → { found, ownerId, ownerName }
    ///   POST {base}/referral/attach    { playerId, code }            → { error? }
    ///   POST {base}/referral/qualified { playerId }                  → { error? }   (le serveur vérifie le niveau)
    ///   GET  {base}/referral/stats/{playerId}                        → { joined, confirmed }
    /// Le serveur garantit l'unicité des codes, un parrain par compte (et par appareil), et rejoue
    /// Gomies.Meta.Referrals pour les récompenses (le client ne fournit alors plus « confirmed »).
    /// </summary>
    public sealed class RemoteReferralBackend : IReferralBackend
    {
        [Serializable] sealed class Body { public string playerId, code, name; }
        [Serializable] sealed class Reply { public string error; public bool found; public string ownerId, ownerName; public int joined, confirmed; }

        readonly string _base, _token;

        public RemoteReferralBackend(string baseUrl, string token)
        {
            _base = baseUrl.TrimEnd('/');
            _token = token;
        }

        // message des règles (français) traduit par l'interface via Loc.Error ; le détail part dans la console
        const string Unreachable = "Serveur injoignable";

        async Task<Reply> Call(string method, string path, Body body)
        {
            try
            {
                using var req = new UnityWebRequest(_base + path, method);
                req.downloadHandler = new DownloadHandlerBuffer();
                if (body != null) req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
                req.SetRequestHeader("Content-Type", "application/json");
                if (!string.IsNullOrEmpty(_token)) req.SetRequestHeader("Authorization", "Bearer " + _token);
                var op = req.SendWebRequest();
                var tcs = new TaskCompletionSource<bool>();
                op.completed += _ => tcs.TrySetResult(true);
                await tcs.Task;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("[Gomies.Referral] " + method + " " + path + " : HTTP " + req.responseCode);
                    return new Reply { error = Unreachable };
                }
                var r = JsonUtility.FromJson<Reply>(req.downloadHandler.text) ?? new Reply();
                if (string.IsNullOrEmpty(r.error)) r.error = null;
                return r;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gomies.Referral] " + method + " " + path + " : " + e.Message);
                return new Reply { error = Unreachable };
            }
        }

        static BackendReply Map(Reply r) => r.error == null ? BackendReply.Success : BackendReply.Fail(r.error);

        public async Task<BackendReply> Register(string playerId, string code, string name) =>
            Map(await Call("POST", "/referral/register", new Body { playerId = playerId, code = code, name = name }));

        public async Task<CodeLookup> Lookup(string code)
        {
            var r = await Call("GET", "/referral/code/" + UnityWebRequest.EscapeURL(code), null);
            return new CodeLookup { error = r.error, found = r.found, ownerId = r.ownerId, ownerName = r.ownerName };
        }

        public async Task<BackendReply> Attach(string playerId, string code) =>
            Map(await Call("POST", "/referral/attach", new Body { playerId = playerId, code = code }));

        public async Task<BackendReply> ReportQualified(string playerId) =>
            Map(await Call("POST", "/referral/qualified", new Body { playerId = playerId }));

        public async Task<ReferralStats> Stats(string playerId)
        {
            var r = await Call("GET", "/referral/stats/" + UnityWebRequest.EscapeURL(playerId), null);
            return new ReferralStats { error = r.error, joined = r.joined, confirmed = r.confirmed };
        }
    }
}
