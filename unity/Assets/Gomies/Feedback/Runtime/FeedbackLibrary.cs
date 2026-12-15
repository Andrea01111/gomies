using System;
using Gomies.Feedback.Data;
using UnityEngine;

namespace Gomies.Feedback
{
    /// <summary>
    /// Réglages audio/FX (Resources/GomiesFeedback.asset). Référence les shaders
    /// des particules pour qu'ils soient inclus dans le build, et permet de
    /// remplacer n'importe quel son généré par un fichier (libre de droits)
    /// sans toucher au code : ajouter une entrée dans « Remplacements ».
    /// </summary>
    [CreateAssetMenu(menuName = "Gomies/Feedback Library", fileName = "GomiesFeedback")]
    public sealed class FeedbackLibrary : ScriptableObject
    {
        public const string ResourcePath = "GomiesFeedback";

        [Serializable]
        public struct ClipOverride
        {
            public SfxId id;
            [Tooltip("Palier pour Plip (0..6), 0 sinon")] public int variant;
            public AudioClip clip;
        }

        [Header("Démarrage")]
        [Tooltip("Crée automatiquement l'objet [Feedback] (audio + FX) au lancement de chaque scène.")]
        public bool autoCreate = true;

        [Header("Shaders (inclus dans le build via cette référence)")]
        public Shader gooShader;
        public Shader glowShader;

        [Header("Audio")]
        [Range(0f, 1f)] public float masterGain = 0.55f;   // master.gain du prototype
        [Range(0f, 1f)] public float musicGain = 0.42f;
        [Tooltip("Variation aléatoire de hauteur des sons répétés (±).")]
        [Range(0f, 0.15f)] public float pitchJitter = 0.04f;
        [Range(4, 32)] public int voices = 16;
        public int sfxSampleRate = 44100;
        public int musicSampleRate = 32000;

        [Header("Remplacements (fichiers audio libres de droits)")]
        public ClipOverride[] overrides = Array.Empty<ClipOverride>();
        public AudioClip menuMusic;
        public AudioClip matchMusic;

        [Header("Effets visuels")]
        [Tooltip("Particules max par système (gouttes). Baisser sur les téléphones d'entrée de gamme.")]
        public int maxGoo = 220;
        public int maxSparkles = 160;
        public int maxConfetti = 140;
        [Tooltip("Hauteur du sol de l'arène pour le rebond des gouttes.")]
        public float floorY = 0.02f;
        [Tooltip("Force max du pulse post-process (bloom, saturation) sur les grosses fusions.")]
        [Range(0f, 1f)] public float pulseStrength = 1f;

        public AudioClip FindOverride(SfxId id, int variant)
        {
            if (overrides == null) return null;
            foreach (var o in overrides)
                if (o.id == id && o.variant == variant && o.clip != null) return o.clip;
            return null;
        }

        static FeedbackLibrary _loaded;

        /// <summary>Asset de Resources, ou valeurs par défaut (avec avertissement) s'il manque.</summary>
        public static FeedbackLibrary Load()
        {
            if (_loaded != null) return _loaded;
            _loaded = Resources.Load<FeedbackLibrary>(ResourcePath);
            if (_loaded == null)
            {
                Debug.LogWarning("[Gomies] Resources/GomiesFeedback.asset absent : réglages audio/FX par défaut.");
                _loaded = CreateInstance<FeedbackLibrary>();
            }
            return _loaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _loaded = null;
    }
}
