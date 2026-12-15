// ============================================================
// GOMIES — Profil d'un compte en ligne (remplace l'ancien squelette
// RemoteProfileAdapter). Le serveur est la source de vérité : chaque
// action part au serveur (IProfileBackend, contrat Core), qui exécute
// les Rules et renvoie le profil. Le profil reçu est gardé en cache sur
// l'appareil pour l'affichage hors ligne (lecture seule).
// Premier passage en ligne : si le compte serveur est neuf et qu'une
// partie invitée existe sur l'appareil, elle est importée une fois
// (bornée par le serveur), puis marquée comme importée.
// C# pur (JSON via IJsonCodec) : testé hors éditeur.
// ============================================================
using System;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Meta
{
    public sealed class OnlineProfileAdapter : IProfileAdapter
    {
        /// <summary>Résultat d'une partie en ligne pas encore arbitré : nouvelles tentatives.</summary>
        public int PendingRetries = 4;
        public Func<int, Task> RetryDelay = ms => Task.Delay(ms);

        readonly IProfileBackend _backend;
        readonly IAccountService _accounts;
        readonly IJsonCodec _json;
        readonly IProfileStorage _cache;
        readonly IProfileStorage _guest;
        readonly Func<long> _now;

        public PlayerProfile Profile { get; private set; }
        /// <summary>Dernier chargement fait depuis le cache (serveur injoignable) : actions refusées.</summary>
        public bool Offline { get; private set; }
        public long Revision { get; private set; }
        /// <summary>La partie invitée de l'appareil a été reprise par ce compte au dernier chargement.</summary>
        public bool ImportedGuest { get; private set; }

        /// <param name="cache">Copie locale du profil serveur (affichage hors ligne).</param>
        /// <param name="guest">Sauvegarde de la partie invitée (LocalProfileAdapter), candidate à l'import.</param>
        public OnlineProfileAdapter(IProfileBackend backend, IAccountService accounts, IJsonCodec json,
            IProfileStorage cache, IProfileStorage guest = null, Func<long> now = null)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _accounts = accounts ?? throw new ArgumentNullException(nameof(accounts));
            _json = json ?? throw new ArgumentNullException(nameof(json));
            _cache = cache ?? new MemoryProfileStorage();
            _guest = guest;
            _now = now ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        public async Task<PlayerProfile> Load()
        {
            ImportedGuest = false;
            var auth = await _accounts.EnsureSignedIn();
            if (!auth.Ok && !auth.offline) return FromCache("Connexion refusée : " + auth.error);
            var r = await _backend.Fetch();
            if (!r.Ok) return FromCache(r.error);
            var w = Parse(r.body);
            if (w?.profile == null) return FromCache("Réponse illisible");

            if (w.fresh && TryReadGuest(out var guestJson))
            {
                var imp = await _backend.Import(guestJson);
                var wi = imp.Ok ? Parse(imp.body) : null;
                if (wi != null && wi.Ok && wi.profile != null)
                {
                    w = wi;
                    ImportedGuest = true;
                    // la partie invitée reste sur l'appareil, mais n'est plus proposée
                    _guest.Backup(guestJson, "imported-" + _now());
                    _guest.Delete();
                }
            }
            Set(w);
            Offline = false;
            return Profile;
        }

        public async Task<RuleResult> Run(string action, ActionArgs args)
        {
            if (Profile == null) throw new InvalidOperationException("Profil non chargé : appeler Load() d'abord.");
            if (Offline)
            {
                // on retente une fois : le réseau est peut-être revenu
                await Load();
                if (Offline) return RuleResult.Fail(Profile, "Hors ligne : connexion nécessaire");
            }
            string body = _json.ToJson(args ?? new ActionArgs());
            for (int attempt = 0; ; attempt++)
            {
                var r = await _backend.Run(action, body);
                if (!r.Ok)
                {
                    if (r.offline) Offline = true;
                    return RuleResult.Fail(Profile, "Serveur injoignable (" + r.error + ")");
                }
                var w = Parse(r.body);
                if (w == null) return RuleResult.Fail(Profile, "Réponse illisible");
                if (w.pending && attempt < PendingRetries)
                {
                    await RetryDelay(1500);
                    continue;
                }
                if (w.profile != null && w.Ok) Set(w);
                var res = w.ToResult();
                res.profile = Profile;
                return res;
            }
        }

        public Task<PlayerProfile> Reset() =>
            Task.FromException<PlayerProfile>(new NotSupportedException("Impossible de remettre à zéro un compte en ligne"));

        // ============================================================
        void Set(RuleResultWire w)
        {
            if (w.revision < Revision && Profile != null) return; // réponse plus ancienne que ce qu'on a
            Profile = Rules.Migrate(w.profile) ?? w.profile;
            Revision = w.revision;
            _cache.Write(_json.ToJson(new RuleResultWire { profile = Profile, revision = Revision }));
        }

        PlayerProfile FromCache(string why)
        {
            Offline = true;
            if (Profile != null) return Profile;
            var w = Parse(_cache.Read());
            Profile = Rules.Migrate(w?.profile);
            Revision = w?.revision ?? 0;
            // jamais connecté et pas de cache : profil neuf affiché (aucune action possible tant qu'on est hors ligne)
            if (Profile == null) Profile = Rules.NewProfile(_now(), new Random().NextDouble);
            return Profile;
        }

        bool TryReadGuest(out string json)
        {
            json = _guest?.Read();
            if (string.IsNullOrEmpty(json)) return false;
            try
            {
                var p = Rules.Migrate(_json.FromJson<PlayerProfile>(json));
                // rien à importer si la partie invitée n'a jamais été jouée
                return p != null && (p.stats.played > 0 || p.trophies > 0);
            }
            catch (Exception) { return false; }
        }

        RuleResultWire Parse(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            try { return _json.FromJson<RuleResultWire>(body); }
            catch (Exception) { return null; }
        }
    }
}
