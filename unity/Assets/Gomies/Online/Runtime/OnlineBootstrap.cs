// ============================================================
// GOMIES — Démarrage du jeu en ligne. Avant le chargement de la
// première scène, selon OnlineConfig (Resources/GomiesOnline) :
//  · Offline   : rien n'est enregistré (partie invitée, bots locaux) ;
//  · Simulated : serveur en mémoire + rival local (SimulatedOnline) ;
//  · Server    : clients HTTP + WebSocket vers server/.
// Enregistre les contrats Core (IJsonCodec, IAccountService,
// IProfileBackend, IOnlineDuelService) et crée l'objet [Online]
// (pompe réseau + pont de duel). Meta et Match les trouvent via Services.
// ============================================================
using Gomies.Core;
using Gomies.Online.Simulation;
using UnityEngine;

namespace Gomies.Online
{
    public static class OnlineBootstrap
    {
        public const string SessionKey = "gomies.session.v1";

        public static OnlineMode Mode { get; private set; }
        public static OnlineConfig Config { get; private set; }
        public static AccountClient Accounts { get; private set; }
        public static OnlineDuelClient Duels { get; private set; }
        /// <summary>Mode simulé : le serveur en mémoire (tests, menu de debug).</summary>
        public static SimulatedOnline Simulation { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Config = OnlineConfig.Load();
            Start(Config);
        }

        /// <summary>(Re)démarre le jeu en ligne (appelé au lancement ; utilisable par un menu de debug).</summary>
        public static void Start(OnlineConfig cfg)
        {
            Stop();
            Config = cfg;
            Mode = cfg != null ? cfg.mode : OnlineMode.Offline;
            if (Mode == OnlineMode.Offline) return;

            var json = new JsonUtilityCodec();
            Services.Register<IJsonCodec>(json);
            string device = SystemInfo.deviceUniqueIdentifier;
            if (string.IsNullOrEmpty(device) || device == SystemInfo.unsupportedIdentifier) device = PlayerPrefsDeviceId();

            IProfileBackend profiles;
            if (Mode == OnlineMode.Simulated)
            {
                // session simulée séparée de la vraie, pour ne pas mélanger les comptes
                Simulation = new SimulatedOnline(json, SystemClock.Instance, new PlayerPrefsSessionStore(SessionKey + ".sim"), "sim-" + device,
                    cfg.simLatencyMs, cfg.simJitterMs) { RivalEnabled = cfg.simRival };
                Accounts = Simulation.Accounts;
                profiles = Simulation.Profiles;
                Duels = Simulation.Duels;
            }
            else
            {
                var http = new HttpApi(cfg.apiUrl, cfg.httpTimeout);
                Accounts = new AccountClient(new HttpAuthApi(http), new PlayerPrefsSessionStore(SessionKey), json, SystemClock.Instance, device);
                profiles = new HttpProfileBackend(http, Accounts);
                Duels = new OnlineDuelClient(new HttpDuelApi(http, Accounts), () => new WebSocketTransport(), SystemClock.Instance);
            }
            Services.Register<IAccountService>(Accounts);
            Services.Register<IProfileBackend>(profiles);
            Services.Register<IOnlineDuelService>(Duels);

            var go = new GameObject("[Online]");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.NotEditable;
            go.AddComponent<OnlineDuelBridge>();
            Debug.Log("[Gomies.Online] Mode " + Mode + (Mode == OnlineMode.Server ? " (" + cfg.apiUrl + ")" : ""));
        }

        public static void Stop()
        {
            if (Accounts != null) Services.Unregister<IAccountService>(Accounts);
            if (Duels != null) Services.Unregister<IOnlineDuelService>(Duels);
            if (Services.TryGet<IProfileBackend>(out var pb)) Services.Unregister(pb);
            Duels?.Close();
            Duels = null;
            Accounts = null;
            Simulation = null;
            Mode = OnlineMode.Offline;
            var go = GameObject.Find("[Online]");
            if (go != null) Object.Destroy(go);
        }

        static string PlayerPrefsDeviceId()
        {
            const string key = "gomies.device";
            var id = PlayerPrefs.GetString(key, "");
            if (string.IsNullOrEmpty(id))
            {
                id = System.Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(key, id);
                PlayerPrefs.Save();
            }
            return id;
        }
    }
}
