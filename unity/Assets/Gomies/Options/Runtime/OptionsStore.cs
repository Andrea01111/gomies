using System;
using System.Globalization;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Options
{
    /// <summary>
    /// Réglages de l'appareil (langue, accessibilité) : chargés avant la première scène,
    /// sauvegardés dans PlayerPrefs, exposés aux modules par <see cref="IPlayerOptions"/>
    /// (lecture via <see cref="Accessibility"/>) et à l'interface par <see cref="Instance"/>.
    /// <code>
    /// OptionsStore.Instance.Set(o => o.language = "es");   // l'interface se reconstruit (Changed)
    /// OptionsStore.Instance.Set(o => o.reduceShake = true); // CameraRig lit Accessibility.ShakeScale
    /// </code>
    /// </summary>
    public sealed class OptionsStore : IPlayerOptions
    {
        public const string PrefsKey = "gomies.options.v1";
        /// <summary>Dossier des tables dans Resources : Resources/GomiesLang/&lt;code&gt;.txt.</summary>
        public const string TablesFolder = "GomiesLang";

        public static OptionsStore Instance { get; private set; }

        PlayerOptions _o = new PlayerOptions();

        /// <summary>Langue détectée sur l'appareil (proposée par « Automatique »).</summary>
        public string DeviceLanguage { get; private set; } = Languages.DeviceFallback;

        /// <summary>Copie des réglages actuels.</summary>
        public PlayerOptions Current => _o.Clone();

        public string Language => Loc.Language;
        public float TextScale => _o.textScale;
        public ColorVision ColorVision => _o.colorVision;
        public bool ReduceMotion => _o.reduceMotion;
        public bool ReduceShake => _o.reduceShake;
        public bool Haptics => _o.haptics;

        /// <summary>Un réglage a changé (contrat Core).</summary>
        public event Action Changed;
        /// <summary>Détail des réglages changés (l'interface ne se reconstruit que pour <see cref="OptionsChange.Layout"/>).</summary>
        public event Action<OptionsChange> ChangedWhat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        /// <summary>Avant la scène, après le vidage de Services (SubsystemRegistration).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot() => Ensure();

        /// <summary>Crée et enregistre le service si besoin (aussi appelable depuis l'éditeur).</summary>
        public static OptionsStore Ensure()
        {
            if (Instance == null)
            {
                Instance = new OptionsStore();
                Instance.Load();
            }
            Services.Register<IPlayerOptions>(Instance);
            return Instance;
        }

        void Load()
        {
            DeviceLanguage = Languages.Resolve(DeviceHints());
            PlayerOptions saved = null;
            var json = PlayerPrefs.GetString(PrefsKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try { saved = JsonUtility.FromJson<PlayerOptions>(json); }
                catch (Exception e) { Debug.LogWarning("[Gomies.Options] Réglages illisibles, valeurs par défaut : " + e.Message); }
            }
            _o = OptionsRules.Sanitize(saved);
            UseLanguage(OptionsRules.EffectiveLanguage(_o, DeviceLanguage));
        }

        /// <summary>Indices de langue de l'appareil, du plus fiable au moins fiable.</summary>
        static string[] DeviceHints()
        {
            string culture = null;
            try { culture = CultureInfo.CurrentUICulture?.Name; } catch { /* IL2CPP sans données de culture */ }
            return new[] { Application.systemLanguage.ToString(), culture };
        }

        static void UseLanguage(string code)
        {
            var errors = new System.Collections.Generic.List<string>();
            Loc.Use(code, c => Resources.Load<TextAsset>(TablesFolder + "/" + c)?.text, errors);
            foreach (var e in errors) Debug.LogWarning("[Gomies.Options] Table « " + code + " » : " + e);
            if (!Loc.Has("app.name")) Debug.LogWarning("[Gomies.Options] Tables de textes introuvables dans Resources/" + TablesFolder);
        }

        /// <summary>Modifie les réglages (copie passée à <paramref name="edit"/>), valide, sauvegarde, prévient.</summary>
        public OptionsChange Set(Action<PlayerOptions> edit)
        {
            var next = _o.Clone();
            edit?.Invoke(next);
            next = OptionsRules.Sanitize(next);
            string langBefore = Loc.Language;
            string langAfter = OptionsRules.EffectiveLanguage(next, DeviceLanguage);
            var change = OptionsRules.Diff(_o, next, langBefore, langAfter);
            bool autoChanged = next.language != _o.language;
            _o = next;
            if (change == OptionsChange.None && !autoChanged) return change;
            if ((change & OptionsChange.Language) != 0) UseLanguage(langAfter);
            Save();
            if (change != OptionsChange.None)
            {
                ChangedWhat?.Invoke(change);
                Changed?.Invoke();
            }
            return change;
        }

        /// <summary>Valeurs par défaut (langue de l'appareil, texte normal, tout activé).</summary>
        public OptionsChange ResetToDefaults() => Set(o =>
        {
            var d = new PlayerOptions();
            o.language = d.language; o.textScale = d.textScale; o.colorVision = d.colorVision;
            o.reduceMotion = d.reduceMotion; o.reduceShake = d.reduceShake; o.haptics = d.haptics;
        });

        void Save()
        {
            try
            {
                PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(_o));
                PlayerPrefs.Save();
            }
            catch (Exception e) { Debug.LogWarning("[Gomies.Options] Sauvegarde des réglages impossible : " + e.Message); }
        }
    }
}
