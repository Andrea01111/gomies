using System;
using System.Threading.Tasks;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Meta
{
    /// <summary>
    /// Façade de la méta-progression utilisée par l'UI et le jeu (store.js MetaStore).
    /// L'UI ne parle QU'À MetaStore ; MetaStore délègue à un IProfileAdapter.
    ///
    /// Usage :
    ///   await MetaStore.Instance.Init();
    ///   MetaStore.Instance.Changed += p => RefreshUi(p);
    ///   var res = await MetaStore.Instance.Act(MetaActions.UpgradeCard, new ActionArgs { cardId = "shield" });
    ///   if (!res.Ok) ShowToast(res.error);
    ///
    /// En partie : Services.Get&lt;ISpellLevels&gt;().SpellMultiplier(owner, "shield").
    /// En fin de partie : GameEvents.RaiseMatchEnded(result) suffit (MetaStore l'écoute).
    /// </summary>
    public sealed class MetaStore : ISpellLevels
    {
        static MetaStore _instance;

        /// <summary>
        /// Instance par défaut. L'adaptateur est choisi à l'Init : compte en ligne si le module Online a
        /// enregistré IAccountService + IProfileBackend (Services), sinon partie invitée locale. Remplaçable via Use().
        /// </summary>
        public static MetaStore Instance => _instance ??= new MetaStore();

        public static void Use(MetaStore store)
        {
            _instance?.Detach();
            _instance = store;
        }

        public IProfileAdapter Adapter { get; private set; }
        public PlayerProfile Profile => Adapter?.Profile;
        /// <summary>Profil d'un compte en ligne (serveur) plutôt que partie invitée locale.</summary>
        public bool Online => Adapter is OnlineProfileAdapter;
        /// <summary>En ligne mais serveur injoignable : profil du cache, actions refusées.</summary>
        public bool Offline => Adapter is OnlineProfileAdapter o && o.Offline;
        public bool Ready => Profile != null;

        /// <summary>Profil modifié (après Init, une action réussie ou Reset).</summary>
        public event Action<PlayerProfile> Changed;
        /// <summary>Résultat de la dernière fin de partie (récompenses + événements) pour l'écran de fin.</summary>
        public event Action<RuleResult> MatchReported;

        bool _attached;

        readonly bool _auto;

        public MetaStore(IProfileAdapter adapter)
        {
            Adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
        }

        /// <summary>Adaptateur choisi à l'Init selon les services en ligne présents.</summary>
        MetaStore() { _auto = true; }

        /// <summary>Fichier de la partie invitée (aussi la source de l'import au premier passage en ligne).</summary>
        public const string GuestFile = "gomies.profile.v1.json";
        public const string OnlineCacheFile = "gomies.online-cache.v1.json";

        static IProfileAdapter ChooseAdapter()
        {
            if (Services.TryGet<IProfileBackend>(out var backend) && Services.TryGet<IAccountService>(out var accounts))
            {
                var json = Services.TryGet<IJsonCodec>(out var j) ? j : new JsonUtilityCodec();
                return new OnlineProfileAdapter(backend, accounts, json, new FileProfileStorage(OnlineCacheFile), new FileProfileStorage(GuestFile));
            }
            return new LocalProfileAdapter(new FileProfileStorage(GuestFile));
        }

        /// <summary>
        /// Recharge le profil (connexion, liaison à un autre compte, retour du réseau). En mode auto,
        /// rebascule entre en ligne et invité si les services ont changé.
        /// </summary>
        public async Task<PlayerProfile> Reload()
        {
            if (_auto) Adapter = ChooseAdapter();
            await Adapter.Load();
            Changed?.Invoke(Profile);
            return Profile;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _instance = null;

        public async Task<PlayerProfile> Init()
        {
            if (Adapter == null) Adapter = ChooseAdapter();
            await Adapter.Load();
            Attach();
            Changed?.Invoke(Profile);
            return Profile;
        }

        /// <summary>Branche le store sur le jeu : ISpellLevels + écoute de MatchEnded.</summary>
        public void Attach()
        {
            if (_attached) return;
            _attached = true;
            Services.Register<ISpellLevels>(this);
            GameEvents.MatchEnded += OnMatchEnded;
            if (Services.TryGet<IAccountService>(out var acc))
            {
                _accounts = acc;
                _accountId = acc.Current?.accountId;
                acc.Changed += OnAccountChanged;
            }
        }

        public void Detach()
        {
            if (!_attached) return;
            _attached = false;
            Services.Unregister<ISpellLevels>(this);
            GameEvents.MatchEnded -= OnMatchEnded;
            if (_accounts != null) _accounts.Changed -= OnAccountChanged;
            _accounts = null;
        }

        IAccountService _accounts;
        string _accountId;

        // connexion à un autre compte (ou déconnexion) : on recharge le bon profil
        async void OnAccountChanged(AccountSession s)
        {
            string id = s?.accountId;
            if (id == _accountId) return;
            _accountId = id;
            try { await Reload(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        async void OnMatchEnded(MatchResult result)
        {
            try
            {
                var res = await ReportMatch(result);
                MatchReported?.Invoke(res);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        public async Task<RuleResult> Act(string action, ActionArgs args = null)
        {
            var res = await Adapter.Run(action, args ?? new ActionArgs());
            if (res.Ok) Changed?.Invoke(Profile);
            return res;
        }

        public Task<RuleResult> ReportMatch(MatchResult result) =>
            Act(MetaActions.ReportMatch, new ActionArgs { result = result });

        public async Task Reset()
        {
            await Adapter.Reset();
            Changed?.Invoke(Profile);
        }

        // ---- lectures dérivées (synchrones, pour le jeu) ----
        public int CardLevel(string cardId) => Profile?.CardLevel(cardId) ?? 1;

        public LeagueDef League() => Rules.LeagueFor(Profile?.trophies ?? 0);

        /// <summary>
        /// Bonus de sort en partie. Joueur : niveau de sa carte. IA : niveau fixé par la partie
        /// en cours (IMatchContext.Setup.aiSpellLevel : ligue du joueur en classé, choix d'Andrea,
        /// difficulté en duel), sinon niveau de la ligue du joueur.
        /// </summary>
        public float SpellMultiplier(Owner owner, string cardId)
        {
            int level = owner == Owner.You ? CardLevel(cardId) : AiSpellLevel();
            return Rules.SpellMultiplier(level);
        }

        int AiSpellLevel() =>
            Services.TryGet<IMatchContext>(out var m) && m.Setup != null ? m.Setup.aiSpellLevel : League().AiLevel;
    }
}
