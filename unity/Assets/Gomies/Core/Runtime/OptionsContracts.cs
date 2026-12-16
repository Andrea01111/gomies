using System;
using UnityEngine;

namespace Gomies.Core
{
    /// <summary>
    /// Réglages du joueur (langue, accessibilité), implémentés par Gomies.Options
    /// (OptionsStore, enregistré via Services avant le chargement de la scène).
    /// Les modules de gameplay les lisent par <see cref="Accessibility"/>.
    /// </summary>
    public interface IPlayerOptions
    {
        /// <summary>Code de la langue affichée ("fr", "en", "es"…).</summary>
        string Language { get; }
        /// <summary>Facteur de taille du texte de l'interface (1 = normal).</summary>
        float TextScale { get; }
        ColorVision ColorVision { get; }
        /// <summary>Animations d'interface réduites (pas de rebond, glissement ni pulsation).</summary>
        bool ReduceMotion { get; }
        /// <summary>Secousses de caméra atténuées.</summary>
        bool ReduceShake { get; }
        /// <summary>Retour haptique (vibrations) autorisé.</summary>
        bool Haptics { get; }
        event Action Changed;
    }

    /// <summary>
    /// Lecture des réglages d'accessibilité par tous les modules, avec des valeurs
    /// par défaut si Gomies.Options n'est pas chargé (tests, scène isolée).
    /// </summary>
    public static class Accessibility
    {
        /// <summary>Part des secousses gardée quand « Réduire les secousses » est activé.</summary>
        public const float ReducedShake = 0.2f;

        static IPlayerOptions O => Services.TryGet<IPlayerOptions>(out var o) ? o : null;

        public static ColorVision ColorVision => O?.ColorVision ?? ColorVision.Normal;
        public static bool ReduceMotion => O?.ReduceMotion ?? false;
        public static float ShakeScale => O != null && O.ReduceShake ? ReducedShake : 1f;
        public static bool HapticsEnabled => O?.Haptics ?? true;

        /// <summary>Vibration courte (récompense, victoire, fusion…), ignorée si désactivée ou hors mobile.</summary>
        public static void Haptic()
        {
            if (!HapticsEnabled) return;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }
    }
}
