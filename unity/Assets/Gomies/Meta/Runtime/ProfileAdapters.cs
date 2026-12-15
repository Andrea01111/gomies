using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Meta
{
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
}
