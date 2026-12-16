using System;
using System.Collections.Generic;
using System.IO;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Clips
{
    /// <summary>Réglages facultatifs : créer Assets/.../Resources/GomiesClips.asset (Create > Gomies > Clips).</summary>
    [CreateAssetMenu(menuName = "Gomies/Clips", fileName = "GomiesClips")]
    public sealed class ClipConfig : ScriptableObject
    {
        public ClipSettings settings = new ClipSettings();
        [Tooltip("Éditeur : capture simulée (bonbons qui rebondissent) au lieu de l'écran.")]
        public bool simulatedCaptureInEditor;
        [Tooltip("Retournement vertical de la capture d'écran. Auto = selon SystemInfo.graphicsUVStartsAtTop.")]
        public CaptureFlip flip = CaptureFlip.Auto;
        [Tooltip("Secondes de capture gardées après la fin de partie (célébration).")]
        public float tailSeconds = 2.6f;
    }

    public enum CaptureFlip { Auto, Never, Always }

    /// <summary>
    /// Enregistreur de clips du jeu, créé tout seul au lancement (objet « GomiesClips »).
    /// Enregistre IClipRecorder et IShareSheet dans Services, écoute GameEvents :
    /// PhaseChanged(Deck) = début de capture, GomieMerged / GomieDied = moments forts,
    /// MatchEnded = victoire / défaite puis arrêt de la capture après la célébration.
    /// Tout le reste (tampon, montage, GIF, texte) est dans Gomies.Clips.Core (C# pur, testé).
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class ClipService : MonoBehaviour
    {
        public const string ObjectName = "GomiesClips";

        /// <summary>Encodeur MP4 de l'éditeur (branché par Gomies.Clips.Editor, MediaEncoder).</summary>
        public static Func<IClipEncoder> EditorMp4Factory;

        public static ClipService Instance { get; private set; }
        public ClipController Controller { get; private set; }
        public IShareSheet ShareSheet { get; private set; }

        ClipConfig _config;
        SimulatedClipCapture _simulated;
        IosShareSheet _ios;
        float _stopAt = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject(ObjectName);
            DontDestroyOnLoad(go);
            go.AddComponent<ClipService>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            name = ObjectName; // cible des retours natifs (UnitySendMessage)
            _config = Resources.Load<ClipConfig>("GomiesClips");
            var settings = (_config != null ? _config.settings : new ClipSettings()).Validated();

            IClipCapture capture;
            if (Application.isEditor && _config != null && _config.simulatedCaptureInEditor) capture = _simulated = new SimulatedClipCapture();
            else capture = new ScreenClipCapture(this, _config != null ? _config.flip : CaptureFlip.Auto);

            var encoders = new List<IClipEncoder>();
            string dir = Path.Combine(Application.temporaryCachePath, "gomies_clips");
            switch (Application.platform)
            {
                case RuntimePlatform.Android:
                    ShareSheet = new AndroidShareSheet();
                    encoders.Add(new AndroidMp4Encoder(settings.mp4Bitrate));
                    dir = AndroidShareSheet.ClipDir() ?? dir; // dossier servi par le ContentProvider
                    break;
                case RuntimePlatform.IPhonePlayer:
                    ShareSheet = _ios = new IosShareSheet(ObjectName);
                    encoders.Add(new IosMp4Encoder(settings.mp4Bitrate));
                    break;
                default:
                    ShareSheet = new DesktopShareSheet();
                    if (Application.isEditor && EditorMp4Factory != null) encoders.Add(EditorMp4Factory());
                    break;
            }
            encoders.Add(new GifClipEncoder { UseThreadPool = Application.platform != RuntimePlatform.WebGLPlayer });

            Controller = new ClipController(settings, capture, ShareSheet, encoders, () => Time.unscaledTimeAsDouble, dir,
                () => Services.TryGet<IReferralService>(out var r) ? r : null);
            Services.Register<IClipRecorder>(Controller);
            Services.Register<IShareSheet>(ShareSheet);
        }

        void OnEnable()
        {
            GameEvents.PhaseChanged += OnPhase;
            GameEvents.GomieMerged += OnMerged;
            GameEvents.GomieDied += OnDied;
            GameEvents.ScoreAdded += OnScore;
            GameEvents.MatchEnded += OnMatchEnded;
        }

        void OnDisable()
        {
            GameEvents.PhaseChanged -= OnPhase;
            GameEvents.GomieMerged -= OnMerged;
            GameEvents.GomieDied -= OnDied;
            GameEvents.ScoreAdded -= OnScore;
            GameEvents.MatchEnded -= OnMatchEnded;
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Controller?.StopCapture();
            if (Controller != null) Services.Unregister<IClipRecorder>(Controller);
            if (ShareSheet != null) Services.Unregister(ShareSheet);
            Instance = null;
        }

        void OnPhase(MatchPhase phase)
        {
            switch (phase)
            {
                case MatchPhase.Deck:
                    _stopAt = -1;
                    Controller.BeginMatch();
                    break;
                case MatchPhase.Fall:
                case MatchPhase.Arena:
                    if (!Controller.IsRecording) { _stopAt = -1; Controller.BeginMatch(); } // partie lancée sans plateau
                    break;
                case MatchPhase.End:
                    ScheduleStop();
                    break;
                case MatchPhase.Home:
                    _stopAt = -1;
                    Controller.StopCapture();
                    break;
            }
        }

        void OnMerged(Owner owner, int tier, Vector3 _) => Controller.OnGomieMerged(owner, tier);
        void OnDied(Owner owner, int tier, Vector3 _) => Controller.OnGomieDied(owner, tier);
        void OnScore(Owner owner, int points, Vector3 _) => Controller.OnScoreAdded(owner, points);

        void OnMatchEnded(MatchResult result)
        {
            Controller.EndMatch(result);
            ScheduleStop();
        }

        void ScheduleStop()
        {
            if (Controller.IsRecording && _stopAt < 0) _stopAt = Time.unscaledTime + (_config != null ? _config.tailSeconds : 2.6f);
        }

        void Update()
        {
            if (_stopAt >= 0 && Time.unscaledTime >= _stopAt) { _stopAt = -1; Controller.StopCapture(); }
            _simulated?.Tick(Time.unscaledTimeAsDouble);
        }

        /// <summary>Retour de la feuille de partage iOS (UnitySendMessage).</summary>
        public void OnShareResult(string result) => _ios?.Complete(result);
    }
}
