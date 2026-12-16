using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Gomies.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Gomies.Meta
{
    /// <summary>
    /// Arguments d'une action méta. Mêmes noms que les futurs endpoints serveur
    /// (POST /me/actions/&lt;action&gt;) et que la table ACTIONS de store.js.
    /// </summary>
    [Serializable]
    public sealed class ActionArgs
    {
        public MatchResult result;   // reportMatch
        public int slot = -1;        // startUnlock, openChest
        public bool pay;             // openChest
        public string cardId;        // upgradeCard
        public string skinId;        // buySkin, equipSkin
        public int index = -1;       // buyDaily
        public string offerId;       // buyOffer
        public string name;          // rename
        public string questId;       // claimQuest
        public string referralCode;  // redeemReferral
        public int referralConfirmed; // claimReferral (nombre d'amis confirmés, donné par le backend de parrainage)
    }

    public static class MetaActions
    {
        public const string ReportMatch = "reportMatch";
        public const string StartUnlock = "startUnlock";
        public const string OpenChest = "openChest";
        public const string ClaimFree = "claimFree";
        public const string UpgradeCard = "upgradeCard";
        public const string BuySkin = "buySkin";
        public const string EquipSkin = "equipSkin";
        public const string BuyDaily = "buyDaily";
        public const string BuyOffer = "buyOffer";
        public const string Rename = "rename";
        public const string ClaimQuest = "claimQuest";
        public const string RedeemReferral = "redeemReferral";
        public const string ClaimReferral = "claimReferral";
        public const string ReferralQualified = "referralQualified";
    }

    /// <summary>
    /// Source de vérité du profil. Aujourd'hui LocalProfileAdapter (règles exécutées
    /// dans le client, fichier JSON local). Demain RemoteProfileAdapter (duel en ligne :
    /// le serveur exécute les mêmes Rules et renvoie le profil). L'UI ne change pas.
    /// </summary>
    public interface IProfileAdapter
    {
        PlayerProfile Profile { get; }
        Task<PlayerProfile> Load();
        Task<RuleResult> Run(string action, ActionArgs args);
        Task<PlayerProfile> Reset();
    }

    /// <summary>Exécute une action sur un profil (partagé par l'adaptateur local et les tests).</summary>
    public static class ActionTable
    {
        public static RuleResult Execute(PlayerProfile p, string action, ActionArgs a, long now, Func<double> rng)
        {
            a ??= new ActionArgs();
            RuleResult res;
            switch (action)
            {
                case MetaActions.ReportMatch: res = Rules.ApplyMatch(p, a.result ?? new MatchResult(), now); break;
                case MetaActions.StartUnlock: res = Rules.StartUnlock(p, a.slot, now); break;
                case MetaActions.OpenChest:   res = Rules.OpenChest(p, a.slot, now, rng, a.pay); break;
                case MetaActions.ClaimFree:   res = Rules.ClaimFreeChest(p, now, rng); break;
                case MetaActions.UpgradeCard: res = Rules.UpgradeCard(p, a.cardId, now); break;
                case MetaActions.BuySkin:     res = Rules.BuySkin(p, a.skinId, now); break;
                case MetaActions.EquipSkin:   res = Rules.EquipSkin(p, a.skinId, now); break;
                case MetaActions.BuyDaily:    res = Rules.BuyDaily(p, a.index, now); break;
                case MetaActions.BuyOffer:    res = Rules.BuyOffer(p, a.offerId, now, rng); break;
                case MetaActions.Rename:      res = Rules.Rename(p, a.name, now); break;
                case MetaActions.ClaimQuest:  res = Quests.Claim(Quests.Refresh(p, now, rng), a.questId, now); break;
                case MetaActions.RedeemReferral:    res = Referrals.Redeem(p, a.referralCode, now, rng); break;
                case MetaActions.ClaimReferral:     res = Referrals.Claim(p, a.referralConfirmed, now, rng); break;
                case MetaActions.ReferralQualified: res = Referrals.MarkQualified(p, now); break;
                default: throw new ArgumentException("Action inconnue : " + action);
            }
            if (!res.Ok) return res;

            // quêtes du jour : progression apportée par l'action (res.profile est toujours une copie neuve)
            switch (action)
            {
                case MetaActions.ReportMatch: res.profile = Quests.TrackMatch(res.profile, a.result, now, rng); break;
                case MetaActions.UpgradeCard: res.profile = Quests.Bump(res.profile, QuestGoal.Upgrade, 1, now, rng); break;
                case MetaActions.OpenChest:
                case MetaActions.ClaimFree:   res.profile = Quests.Bump(res.profile, QuestGoal.OpenChests, 1, now, rng); break;
            }
            return res;
        }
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

    /// <summary>Fichier JSON dans Application.persistentDataPath (écrit d'abord dans un .tmp).</summary>
    public sealed class FileProfileStorage : IProfileStorage
    {
        readonly string _path;

        public FileProfileStorage(string fileName = "gomies.profile.v1.json")
        {
            _path = Path.Combine(Application.persistentDataPath, fileName);
        }

        public string Read() => File.Exists(_path) ? File.ReadAllText(_path, Encoding.UTF8) : null;

        public bool Write(string json)
        {
            try
            {
                string tmp = _path + ".tmp";
                File.WriteAllText(tmp, json, Encoding.UTF8);
                // copie puis suppression : File.Replace n'est pas fiable sur toutes les plateformes mobiles
                File.Copy(tmp, _path, true);
                File.Delete(tmp);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gomies.Meta] Sauvegarde impossible : " + e.Message);
                return false;
            }
        }

        public void Backup(string json, string suffix)
        {
            try { File.WriteAllText(_path + "." + suffix, json, Encoding.UTF8); } catch { /* ignore */ }
        }

        public void Delete()
        {
            try { if (File.Exists(_path)) File.Delete(_path); } catch { /* ignore */ }
        }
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

    /// <summary>Adaptateur local : règles exécutées dans le client, profil persisté en JSON.</summary>
    public sealed class LocalProfileAdapter : IProfileAdapter
    {
        readonly IProfileStorage _storage;
        readonly Func<long> _now;
        readonly Func<double> _rng;

        public PlayerProfile Profile { get; private set; }

        public LocalProfileAdapter(IProfileStorage storage = null, Func<long> now = null, Func<double> rng = null)
        {
            _storage = storage ?? new FileProfileStorage();
            _now = now ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var sys = new System.Random();
            _rng = rng ?? (() => sys.NextDouble());
        }

        public Task<PlayerProfile> Load()
        {
            PlayerProfile p = null;
            string raw = null;
            try
            {
                raw = _storage.Read();
                if (!string.IsNullOrEmpty(raw)) p = Rules.Migrate(JsonUtility.FromJson<PlayerProfile>(raw));
            }
            catch (Exception) { p = null; }

            if (p == null && !string.IsNullOrEmpty(raw))
            {
                // profil illisible : on le garde de côté au lieu de l'écraser sans trace
                _storage.Backup(raw, "corrupt-" + _now());
                Debug.LogWarning("[Gomies.Meta] Profil illisible, sauvegardé à part et remplacé par un neuf.");
            }
            if (p == null) p = Rules.NewProfile(_now(), _rng);
            p = Rules.RefreshShop(p, _now(), _rng);
            p = Quests.Refresh(p, _now(), _rng);
            Save(p);
            return Task.FromResult(Profile);
        }

        bool Save(PlayerProfile p)
        {
            Profile = p;
            return _storage.Write(JsonUtility.ToJson(p));
        }

        public Task<RuleResult> Run(string action, ActionArgs args)
        {
            if (Profile == null) throw new InvalidOperationException("Profil non chargé : appeler Load() d'abord.");
            var res = ActionTable.Execute(Profile, action, args, _now(), _rng);
            if (res.Ok && !Save(Rules.GrantLeagueUnlocks(res.profile)))
                res.warning = "Sauvegarde impossible sur cet appareil";
            res.profile = Profile;
            return Task.FromResult(res);
        }

        public Task<PlayerProfile> Reset()
        {
            _storage.Delete();
            Profile = null;
            return Load();
        }
    }

    /// <summary>
    /// Squelette d'adaptateur serveur (non branché). Contrat :
    ///   GET  {base}/me            → profil
    ///   POST {base}/me/actions/X  → { profile, error? }
    /// Le serveur exécute Rules (Gomies.Meta.Data est sans dépendance Unity).
    /// </summary>
    public sealed class RemoteProfileAdapter : IProfileAdapter
    {
        [Serializable]
        sealed class ActionResponse
        {
            public PlayerProfile profile;
            public string error;
        }

        readonly string _base;
        readonly string _token;

        public PlayerProfile Profile { get; private set; }

        public RemoteProfileAdapter(string baseUrl, string token)
        {
            _base = baseUrl.TrimEnd('/');
            _token = token;
        }

        async Task<string> Call(string method, string path, string body)
        {
            using var req = new UnityWebRequest(_base + path, method);
            req.downloadHandler = new DownloadHandlerBuffer();
            if (body != null) req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + _token);
            var op = req.SendWebRequest();
            var tcs = new TaskCompletionSource<bool>();
            op.completed += _ => tcs.TrySetResult(true);
            await tcs.Task;
            if (req.result != UnityWebRequest.Result.Success) throw new Exception("HTTP " + req.responseCode + " " + req.error);
            return req.downloadHandler.text;
        }

        public async Task<PlayerProfile> Load()
        {
            Profile = JsonUtility.FromJson<PlayerProfile>(await Call("GET", "/me", null));
            return Profile;
        }

        public async Task<RuleResult> Run(string action, ActionArgs args)
        {
            try
            {
                var res = JsonUtility.FromJson<ActionResponse>(await Call("POST", "/me/actions/" + action, JsonUtility.ToJson(args)));
                if (res.profile != null && !string.IsNullOrEmpty(res.profile.id)) Profile = res.profile;
                return new RuleResult { profile = Profile, error = string.IsNullOrEmpty(res.error) ? null : res.error };
            }
            catch (Exception e)
            {
                return RuleResult.Fail(Profile, "Serveur injoignable (" + e.Message + ")");
            }
        }

        public Task<PlayerProfile> Reset() => throw new NotSupportedException("Non disponible en ligne");
    }
}
