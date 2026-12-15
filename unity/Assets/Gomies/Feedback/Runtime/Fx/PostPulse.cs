using Gomies.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Gomies.Feedback
{
    /// <summary>
    /// « Punch » post-process des grosses fusions et de la victoire : un Volume
    /// global créé à l'exécution (bloom renforcé, saturation, légère exposition,
    /// aberration chromatique discrète) dont le poids monte puis retombe.
    /// Tout reste dans la passe « uber » d'URP : pas de passe en plus sur mobile.
    /// La vignette fixe est dans le profil de base (Gomies > Setup).
    /// </summary>
    public sealed class PostPulse : MonoBehaviour
    {
        Volume _volume;
        VolumeProfile _profile;
        float _weight;
        float _scale = 1f;

        public void Init(float strengthScale)
        {
            _scale = Mathf.Clamp01(strengthScale);
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "FxPulse (runtime)";

            float baseExposure = GameBootstrap.Config != null ? Mathf.Log(GameBootstrap.Config.exposure, 2f) : 0.29f;
            var bloom = _profile.Add<Bloom>(true);
            bloom.intensity.Override(1.6f);
            bloom.threshold.Override(0.9f);
            var ca = _profile.Add<ColorAdjustments>(true);
            ca.saturation.Override(28f);
            ca.postExposure.Override(baseExposure + 0.28f);
            var chroma = _profile.Add<ChromaticAberration>(true);
            chroma.intensity.Override(0.22f);

            _volume = gameObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 50f;      // au-dessus du volume de base de la scène
            _volume.sharedProfile = _profile;
            _volume.weight = 0f;
        }

        /// <summary>Déclenche un pulse (0..1) ; les pulses se cumulent au maximum, pas en somme.</summary>
        public void Pulse(float strength)
        {
            _weight = Mathf.Max(_weight, Mathf.Clamp01(strength) * _scale);
        }

        void Update()
        {
            if (_volume == null) return;
            // retombée rapide, temps réel (le ralenti de fin ne doit pas figer l'image)
            _weight *= Mathf.Exp(-3.2f * Time.unscaledDeltaTime);
            if (_weight < 0.003f) _weight = 0f;
            _volume.weight = _weight;
            _volume.enabled = _weight > 0f; // aucun coût de mélange quand il est inactif
        }

        void OnDestroy()
        {
            if (_profile != null) Destroy(_profile);
        }
    }
}
