using System.Collections.Generic;
using Gomies.Core;
using Gomies.Feedback.Data;
using UnityEngine;

namespace Gomies.Feedback
{
    /// <summary>
    /// Sons et musique du jeu. Écoute GameEvents (faits de partie) et
    /// GameFeedback (rebonds, UI, vent…) : aucun module de gameplay n'appelle
    /// l'audio directement. Sons 2D avec panoramique selon la position à l'écran
    /// (le jeu est vu de haut, la spatialisation 3D n'apporte rien sur mobile).
    /// Enregistré comme IFeedbackSettings (volumes, muet, secousses).
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class AudioManager : MonoBehaviour, IFeedbackSettings
    {
        public static AudioManager Instance { get; private set; }

        const string PrefMuted = "gomies.audio.muted";
        const string PrefMusic = "gomies.audio.music";
        const string PrefSfx = "gomies.audio.sfx";
        const string PrefShake = "gomies.fx.shake";

        FeedbackLibrary _lib;
        readonly ClipBank _bank = new ClipBank();
        AudioSource[] _voices;
        float[] _voiceStart;
        AudioSource _musicA, _musicB, _wind;
        readonly Dictionary<int, float> _lastPlay = new Dictionary<int, float>();

        bool _muted;
        float _musicVol = 0.8f, _sfxVol = 1f, _shakeScale = 1f;
        MusicTrack _track = MusicTrack.None, _pendingTrack = MusicTrack.None;
        float _musicFade = 1f;     // 0 → 1 : fondu de A (sortant) vers B (entrant)
        float _windTarget, _windLevel;

        public bool Ready => _bank.Ready;
        public MusicTrack CurrentTrack => _track;

        // ---------- IFeedbackSettings ----------
        public bool Muted
        {
            get => _muted;
            set { _muted = value; PlayerPrefs.SetInt(PrefMuted, value ? 1 : 0); ApplyVolumes(); }
        }
        public float MusicVolume
        {
            get => _musicVol;
            set { _musicVol = Mathf.Clamp01(value); PlayerPrefs.SetFloat(PrefMusic, _musicVol); ApplyVolumes(); }
        }
        public float SfxVolume
        {
            get => _sfxVol;
            set { _sfxVol = Mathf.Clamp01(value); PlayerPrefs.SetFloat(PrefSfx, _sfxVol); ApplyVolumes(); }
        }
        public float ShakeScale
        {
            get => _shakeScale;
            set { _shakeScale = Mathf.Clamp(value, 0f, 1.5f); PlayerPrefs.SetFloat(PrefShake, _shakeScale); }
        }

        float SfxGain => _muted ? 0f : _lib.masterGain * _sfxVol;
        float MusicGain => _muted ? 0f : _lib.musicGain * _musicVol;

        // ---------- cycle de vie ----------
        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            _lib = FeedbackLibrary.Load();
            _muted = PlayerPrefs.GetInt(PrefMuted, 0) == 1;
            _musicVol = PlayerPrefs.GetFloat(PrefMusic, 0.8f);
            _sfxVol = PlayerPrefs.GetFloat(PrefSfx, 1f);
            _shakeScale = PlayerPrefs.GetFloat(PrefShake, 1f);

            int n = Mathf.Clamp(_lib.voices, 4, 32);
            _voices = new AudioSource[n];
            _voiceStart = new float[n];
            for (int i = 0; i < n; i++) _voices[i] = NewSource("Voice" + i, false);
            _musicA = NewSource("MusicA", true);
            _musicB = NewSource("MusicB", true);
            _wind = NewSource("Wind", true);
            _musicA.priority = _musicB.priority = 0; // jamais coupée par le mixage
            Services.Register<IFeedbackSettings>(this);
        }

        async void Start()
        {
            float t0 = Time.realtimeSinceStartup;
            await _bank.BuildAsync(_lib);
            if (this == null) { _bank.Dispose(); return; } // détruit pendant le rendu
            Debug.Log($"[Gomies] Audio prêt ({(Time.realtimeSinceStartup - t0) * 1000f:0} ms).");
            var w = _bank.Get(SfxId.Wind);
            if (w != null) { _wind.clip = w; _wind.volume = 0f; _wind.Play(); }
            if (_pendingTrack != MusicTrack.None) PlayMusic(_pendingTrack);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            Services.Unregister<IFeedbackSettings>(this);
            _bank.Dispose();
        }

        AudioSource NewSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            s.dopplerLevel = 0f;
            return s;
        }

        // ---------- événements ----------
        void OnEnable()
        {
            GameEvents.GomieLanded += OnLanded;
            GameEvents.GomieMerged += OnMerged;
            GameEvents.GomieDied += OnDied;
            GameEvents.ScoreAdded += OnScore;
            GameEvents.PhaseChanged += OnPhase;
            GameEvents.MatchEnded += OnMatchEnded;
            GameFeedback.Impact += OnImpact;
            GameFeedback.Splat += OnSplat;
            GameFeedback.ProjectileFired += OnPew;
            GameFeedback.ProjectileHit += OnProjectileHit;
            GameFeedback.SpellCast += OnSpell;
            GameFeedback.Countdown += OnCountdown;
            GameFeedback.Ui += OnUi;
            GameFeedback.Wind += SetWind;
        }

        void OnDisable()
        {
            GameEvents.GomieLanded -= OnLanded;
            GameEvents.GomieMerged -= OnMerged;
            GameEvents.GomieDied -= OnDied;
            GameEvents.ScoreAdded -= OnScore;
            GameEvents.PhaseChanged -= OnPhase;
            GameEvents.MatchEnded -= OnMatchEnded;
            GameFeedback.Impact -= OnImpact;
            GameFeedback.Splat -= OnSplat;
            GameFeedback.ProjectileFired -= OnPew;
            GameFeedback.ProjectileHit -= OnProjectileHit;
            GameFeedback.SpellCast -= OnSpell;
            GameFeedback.Countdown -= OnCountdown;
            GameFeedback.Ui -= OnUi;
            GameFeedback.Wind -= SetWind;
        }

        // atterrissage (fall.js : splat(0.5 + f·0.4) + boing(0.35 + f·0.3))
        void OnLanded(Owner o, int tier, Vector3 p)
        {
            Play(SfxId.Splat, 0, 0.9f, 0.95f, p);
            Play(SfxId.Boing, 0, 0.65f, 0.65f, p, gateKey: 1);
        }

        // fusion (arenaSim.js : plip(newTier)) ; GOMYSSAH : jackpot en plus
        void OnMerged(Owner o, int tier, Vector3 p)
        {
            Play(SfxId.Plip, Mathf.Clamp(tier, 0, SfxRecipes.PlipHz.Length - 1), 1f, 1f, p, jitter: false);
            if (tier >= Tiers.FinalTier) Play(SfxId.Jackpot, 0, 1f, 1f, p, gate: 0f, jitter: false);
        }

        void OnDied(Owner o, int tier, Vector3 p) => Play(SfxId.Splat, 0, 1.3f, 0.85f, p);

        void OnScore(Owner o, int pts, Vector3 p)
        {
            if (o == Owner.You) Play(SfxId.Ding, 0, 0.8f, 1f, p, gate: 0.12f, jitter: false);
        }

        void OnPhase(MatchPhase phase)
        {
            switch (phase)
            {
                case MatchPhase.Home: PlayMusic(MusicTrack.Menu); SetWind(0f); break;
                case MatchPhase.Deck: PlayMusic(MusicTrack.Match); break;
                case MatchPhase.Arena: SetWind(0f); break;
                case MatchPhase.End: PlayMusic(MusicTrack.None); SetWind(0f); break;
            }
        }

        void OnMatchEnded(MatchResult r) => Play(r.win ? SfxId.Win : SfxId.Lose, 0, 1f, 1f, null, gate: 0f, jitter: false);

        void OnImpact(float s, Vector3 p)
        {
            s = Mathf.Clamp(s, 0.2f, 1.4f);
            Play(SfxId.Boing, 0, s, s, p, gate: 0.05f);
        }

        void OnSplat(float s, Vector3 p, Color c)
        {
            s = Mathf.Clamp(s, 0.2f, 1.5f);
            Play(SfxId.Splat, 0, s, Mathf.Lerp(1.15f, 0.85f, s / 1.5f), p);
        }

        void OnPew(Vector3 p) => Play(SfxId.Pew, 0, 1f, 1f, p, gate: 0.08f);
        void OnProjectileHit(Vector3 p, Color c) => Play(SfxId.Boing, 0, 0.6f, 0.6f, p);
        void OnSpell(Vector3 p, Color c) => Play(SfxId.Spell, 0, 1f, 1f, p, gate: 0.1f);

        void OnCountdown(int left) =>
            Play(left > 0 ? SfxId.Tick : SfxId.Go, 0, 1f, 1f, null, gate: 0.2f, jitter: false);

        void OnUi(UiSound s)
        {
            SfxId id;
            switch (s)
            {
                case UiSound.Confirm: id = SfxId.UiConfirm; break;
                case UiSound.Back: id = SfxId.UiBack; break;
                case UiSound.Error: id = SfxId.UiError; break;
                case UiSound.Reward: id = SfxId.UiReward; break;
                case UiSound.Coin: id = SfxId.UiCoin; break;
                default: id = SfxId.UiTap; break;
            }
            Play(id, 0, 1f, 1f, null, gate: 0.04f, jitter: false);
        }

        // ---------- lecture ----------
        /// <summary>
        /// Joue un son. strength module le volume ; pitch la hauteur (boing(s) ≈ pitch s).
        /// pos = null : centré. gate = intervalle mini entre deux lectures du même son (_gate du prototype).
        /// </summary>
        public void Play(SfxId id, int variant, float strength, float pitch, Vector3? pos,
                         float gate = 0.05f, bool jitter = true, int gateKey = 0)
        {
            if (!_bank.Ready || SfxGain <= 0f) return;
            var clip = _bank.Get(id, variant);
            if (clip == null) return;

            int key = ((int)id << 12) | (variant << 4) | gateKey;
            float now = Time.unscaledTime;
            if (gate > 0f && _lastPlay.TryGetValue(key, out float last) && now - last < gate) return;
            _lastPlay[key] = now;

            var src = TakeVoice(now);
            src.clip = clip;
            src.volume = Mathf.Clamp(strength, 0f, 1.5f) * SfxGain;
            float j = jitter ? Random.Range(-_lib.pitchJitter, _lib.pitchJitter) : 0f;
            src.pitch = Mathf.Clamp(pitch * (1f + j), 0.4f, 2.5f);
            src.panStereo = pos.HasValue ? PanFor(pos.Value) : 0f;
            src.Play();
        }

        AudioSource TakeVoice(float now)
        {
            int oldest = 0;
            for (int i = 0; i < _voices.Length; i++)
            {
                if (!_voices[i].isPlaying) { _voiceStart[i] = now; return _voices[i]; }
                if (_voiceStart[i] < _voiceStart[oldest]) oldest = i;
            }
            _voiceStart[oldest] = now; // vol de voix : la plus ancienne
            return _voices[oldest];
        }

        static float PanFor(Vector3 world)
        {
            var cam = Camera.main;
            if (cam == null) return 0f;
            var v = cam.WorldToViewportPoint(world);
            if (v.z < 0f) return 0f;
            return Mathf.Clamp((v.x - 0.5f) * 1.2f, -0.6f, 0.6f);
        }

        // ---------- musique ----------
        /// <summary>Change de morceau avec un fondu de 1,2 s (None = silence).</summary>
        public void PlayMusic(MusicTrack track)
        {
            if (!_bank.Ready) { _pendingTrack = track; return; }
            if (track == _track) return;
            _track = track;
            // B devient le morceau entrant, A celui qui sort
            (_musicA, _musicB) = (_musicB, _musicA);
            _musicB.Stop();
            var clip = track == MusicTrack.None ? null : _bank.Music(track);
            if (clip != null)
            {
                _musicB.clip = clip;
                _musicB.volume = 0f;
                _musicB.Play();
            }
            _musicFade = 0f;
        }

        public void SetWind(float v01) => _windTarget = Mathf.Clamp01(v01);

        void ApplyVolumes()
        {
            if (_musicB != null && _musicFade >= 1f) _musicB.volume = MusicGain;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_musicFade < 1f)
            {
                _musicFade = Mathf.Min(1f, _musicFade + dt / 1.2f);
                _musicA.volume = MusicGain * (1f - _musicFade);
                _musicB.volume = MusicGain * _musicFade;
                if (_musicFade >= 1f) _musicA.Stop();
            }
            // vent : gain ∝ v², lissé (setTargetAtTime 0.08 s du prototype)
            _windLevel += (_windTarget - _windLevel) * (1f - Mathf.Exp(-dt / 0.08f));
            if (_wind.clip != null) _wind.volume = _windLevel * _windLevel * 0.42f * SfxGain;
        }

        void OnApplicationPause(bool paused)
        {
            // le vent ne doit pas reprendre fort après une pause pendant la chute
            if (paused) { _windTarget = 0f; _windLevel = 0f; }
        }
    }
}
