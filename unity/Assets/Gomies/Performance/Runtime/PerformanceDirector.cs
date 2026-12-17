using System;
using Gomies.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;

namespace Gomies.Performance
{
    /// <summary>
    /// Qualité adaptative. Créé tout seul avant la première scène ([Performance], persistant) :
    ///  1. détecte le palier de l'appareil (DeviceClassifier), ou prend celui forcé par le joueur ;
    ///  2. l'applique : copie de l'asset URP (résolution, MSAA, HDR, ombres, LUT), soleil (ombres douces
    ///     ou dures), bloom (volume prioritaire), FPS visé, LOD ;
    ///  3. régule la résolution en continu (FrameGovernor) et descend d'un palier si l'appareil
    ///     reste trop lent au minimum (chauffe, appareil mal classé) ;
    ///  4. libère la mémoire quand l'OS le demande et ramasse les miettes aux moments calmes (menu, fin) ;
    ///  5. ne dessine pas la scène 3D cachée derrière les menus opaques (MenuCameraSleep).
    /// Les modules lisent la façade <see cref="Perf"/> (Gomies.Core).
    /// </summary>
    [DefaultExecutionOrder(-900)]
    public sealed class PerformanceDirector : MonoBehaviour, IPerformanceInfo
    {
        public const string KeyTier = "gomies.perf.tier";        // -1 = auto, 0..2 = palier forcé
        public const string KeyBattery = "gomies.perf.battery";  // 0/1

        public static PerformanceDirector Instance { get; private set; }

        /// <summary>Régulation de la résolution dans l'éditeur (désactivée : les temps d'image y sont bruités).</summary>
        public static bool GovernInEditor;

        DeviceSpecs _specs;
        QualityTier _detected, _tier;
        QualityTier? _override;
        bool _battery;
        QualityProfile _profile;
        FrameGovernor _governor;
        readonly UrpQuality _urp = new UrpQuality();
        readonly FrameTiming[] _timings = new FrameTiming[1];
        Volume _bloomVolume;
        VolumeProfile _bloomProfile;
        Bloom _bloom;

        public event Action<QualityTier> TierChanged;
        public event Action LowMemory;

        public DeviceSpecs Specs => _specs;
        public QualityProfile Profile => _profile;
        public FrameGovernor Governor => _governor;
        public float RenderScale => _governor != null ? _governor.Scale : 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        [Preserve]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("[Performance]");
            DontDestroyOnLoad(go);
            go.AddComponent<PerformanceDirector>();
        }

        // ------------------------------------------------------------------ IPerformanceInfo
        public QualityTier Tier => _tier;
        public QualityTier DetectedTier => _detected;
        public bool TierIsAuto => !_override.HasValue;
        public bool BatterySaver => _battery;
        public float ParticleScale => _profile != null ? _profile.particleScale : 1f;

        public int TargetFrameRate
        {
            get
            {
                int fps = _profile != null ? _profile.targetFrameRate : 60;
                return _battery ? Mathf.Min(fps, QualityProfiles.BatterySaverFrameRate) : fps;
            }
        }

        public void SetTierOverride(QualityTier? tier)
        {
            _override = tier;
            PlayerPrefs.SetInt(KeyTier, tier.HasValue ? (int)tier.Value : -1);
            PlayerPrefs.Save();
            Apply(tier ?? _detected, "choix du joueur");
        }

        public void SetBatterySaver(bool on)
        {
            if (_battery == on) return;
            _battery = on;
            PlayerPrefs.SetInt(KeyBattery, on ? 1 : 0);
            PlayerPrefs.Save();
            ApplyFrameRate();
        }

        // ------------------------------------------------------------------ cycle de vie
        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            _specs = DeviceProbe.Read();
            _detected = DeviceClassifier.Classify(_specs);
            int o = PlayerPrefs.GetInt(KeyTier, -1);
            _override = o >= 0 && o <= (int)QualityTier.High ? (QualityTier)o : (QualityTier?)null;
            _battery = PlayerPrefs.GetInt(KeyBattery, 0) == 1;

            CreateBloomVolume();
            Services.Register<IPerformanceInfo>(this);
            Apply(_override ?? _detected, "démarrage");
            Debug.Log($"[Gomies] Performance : palier {_tier} (détecté {_detected}) — {DeviceProbe.Describe(_specs)}");

            gameObject.AddComponent<MenuCameraSleep>();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            gameObject.AddComponent<PerfMonitor>();
#endif
        }

        void OnEnable()
        {
            Application.lowMemory += OnLowMemory;
            SceneManager.sceneLoaded += OnSceneLoaded;
            GameEvents.PhaseChanged += OnPhase;
        }

        void OnDisable()
        {
            Application.lowMemory -= OnLowMemory;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            GameEvents.PhaseChanged -= OnPhase;
        }

        void Start()
        {
            // après les Awake de la scène (GameBootstrap règle aussi le FPS, via Perf.FrameRate)
            ApplyFrameRate();
            ApplySceneLights();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Services.Unregister<IPerformanceInfo>(this);
            _urp.Restore();
            if (_bloomProfile != null) Destroy(_bloomProfile);
            Instance = null;
        }

        void OnApplicationQuit() => _urp.Restore();

        // ------------------------------------------------------------------ application d'un palier
        void Apply(QualityTier tier, string reason)
        {
            bool changed = _profile == null || tier != _tier;
            _tier = tier;
            _profile = QualityProfiles.For(tier);

            float start = QualityProfiles.StartRenderScale(_profile, _specs.screenShortSide);
            if (_governor == null) _governor = new FrameGovernor(start, _profile.minRenderScale, start, TargetFrameRate);
            else _governor.Reset(start, _profile.minRenderScale, start, TargetFrameRate);

            _urp.Apply(_profile, start);
            QualitySettings.lodBias = _profile.lodBias;
            ApplyFrameRate();
            ApplySceneLights();
            ApplyBloom();

            if (changed)
            {
                Debug.Log($"[Gomies] Performance : palier {tier} ({reason}), rendu ×{start:0.00}, {TargetFrameRate} FPS.");
                TierChanged?.Invoke(tier);
            }
        }

        void ApplyFrameRate()
        {
            int fps = TargetFrameRate;
            Application.targetFrameRate = fps;
            QualitySettings.vSyncCount = 0;
            _governor?.SetTargetFps(fps);
        }

        /// <summary>Ombres douces (High) ou dures du soleil ; les lumières sans ombre restent sans ombre.</summary>
        void ApplySceneLights()
        {
            if (_profile == null) return;
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (var l in lights)
            {
                if (l.type != LightType.Directional || l.shadows == LightShadows.None) continue;
                l.shadows = _profile.softShadows ? LightShadows.Soft : LightShadows.Hard;
            }
        }

        /// <summary>
        /// Volume global prioritaire (au-dessus du pulse des fusions, priorité 50) : coupe le bloom en Low,
        /// l'allège en Medium (quart de résolution, moins d'itérations). Rien n'est modifié sur disque.
        /// </summary>
        void CreateBloomVolume()
        {
            _bloomProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _bloomProfile.name = "Performance (runtime)";
            _bloom = _bloomProfile.Add<Bloom>(false); // false : aucun paramètre surchargé par défaut
            _bloomVolume = gameObject.AddComponent<Volume>();
            _bloomVolume.isGlobal = true;
            _bloomVolume.priority = 60f;
            _bloomVolume.sharedProfile = _bloomProfile;
        }

        void ApplyBloom()
        {
            if (_bloom == null) return;
            // par défaut : rien n'est surchargé (le profil de la scène décide)
            _bloom.intensity.overrideState = false;
            _bloom.downscale.overrideState = false;
            _bloom.maxIterations.overrideState = false;
            _bloom.highQualityFiltering.Override(false);
            if (!_profile.bloom) _bloom.intensity.Override(0f); // intensité 0 : URP saute la passe
            else if (_profile.tier == QualityTier.Medium)
            {
                _bloom.downscale.Override(BloomDownscaleMode.Quarter);
                _bloom.maxIterations.Override(4);
            }
        }

        // ------------------------------------------------------------------ régulation
        void Update()
        {
            if (_governor == null || _urp.Runtime == null) return;
            if (Application.isEditor && !GovernInEditor) return;

            float dt = Time.unscaledDeltaTime;
            float work = ReadWorkMs();
            if (_governor.Step(dt, dt * 1000f, work))
                _urp.SetRenderScale(_governor.Scale);

            if (_governor.WantsLowerTier)
            {
                _governor.AcknowledgeTierDrop();
                if (TierIsAuto && _tier > QualityTier.Low)
                    Apply(_tier - 1, "appareil trop lent au minimum de résolution");
            }
        }

        /// <summary>max(CPU principal hors attente, CPU rendu, GPU) en ms, ou -1 si l'appareil ne le mesure pas.</summary>
        float ReadWorkMs()
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timings) == 0) return -1f;
            var t = _timings[0];
            if (t.gpuFrameTime <= 0.0) return -1f;
            double main = t.cpuMainThreadFrameTime - t.cpuMainThreadPresentWaitTime;
            double work = Math.Max(Math.Max(main, t.cpuRenderThreadFrameTime), t.gpuFrameTime);
            return work > 0.0 ? (float)work : -1f;
        }

        // ------------------------------------------------------------------ mémoire et GC
        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplySceneLights();

        void OnLowMemory()
        {
            Debug.LogWarning("[Gomies] Performance : mémoire basse signalée par l'OS, libération des caches.");
            LowMemory?.Invoke();
            Resources.UnloadUnusedAssets();
            GC.Collect();
        }

        /// <summary>
        /// Moments calmes (accueil, fin de partie) : ramassage complet, pour qu'aucune pause
        /// du GC ne tombe en pleine chute ou en pleine arène.
        /// </summary>
        void OnPhase(MatchPhase phase)
        {
            if (phase == MatchPhase.End) GC.Collect();
            else if (phase == MatchPhase.Home)
            {
                GC.Collect();
                Resources.UnloadUnusedAssets(); // plus lent : seulement au retour à l'accueil
            }
        }
    }
}
