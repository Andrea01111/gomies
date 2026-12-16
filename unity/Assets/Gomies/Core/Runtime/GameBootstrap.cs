using UnityEngine;

namespace Gomies.Core
{
    /// <summary>
    /// Premier objet de la scène Main. Applique les réglages globaux
    /// (gravité, pas fixe, framerate) et expose la GameConfig aux autres modules.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] GameConfig config;

        public static GameConfig Config { get; private set; }

        // Avec « Enter Play Mode Options » (sans domain reload), les statiques
        // survivent entre deux Play : on les remet à zéro ici.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            GameEvents.Reset();
            Services.Clear();
            MatchParticipants.Clear();
            Config = null;
        }

        void Awake()
        {
            if (config == null)
            {
                Debug.LogWarning("[Gomies] GameBootstrap sans GameConfig : valeurs par défaut utilisées.");
                config = ScriptableObject.CreateInstance<GameConfig>();
            }
            Config = config;
            Apply(config);
        }

        public static void Apply(GameConfig c)
        {
            Physics.gravity = new Vector3(0f, c.gravity, 0f);
            Time.fixedDeltaTime = c.fixedStep;
            // dt plafonné (le prototype plafonne à 0.05) : évite l'effet tunnel après un lag
            Time.maximumDeltaTime = 0.05f;
            // le palier de qualité (Gomies.Performance) peut viser 30 FPS (Low, économie de batterie)
            Application.targetFrameRate = Perf.FrameRate(c.targetFrameRate);
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            ApplyEnvironment(c);
        }

        /// <summary>Brouillard et lumière ambiante (RenderSettings de la scène active).</summary>
        public static void ApplyEnvironment(GameConfig c)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = c.fog;
            RenderSettings.fogStartDistance = c.fogNear;
            RenderSettings.fogEndDistance = c.fogFar;
            // HemisphereLight(EDF8FF, FFE7CF, 0.55) + AmbientLight(blanc, 0.14) du prototype
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = c.ambientSky * c.ambientIntensity;
            RenderSettings.ambientEquatorColor = Color.Lerp(c.ambientSky, c.ambientGround, 0.5f) * c.ambientIntensity;
            RenderSettings.ambientGroundColor = c.ambientGround * c.ambientIntensity;
        }
    }
}
