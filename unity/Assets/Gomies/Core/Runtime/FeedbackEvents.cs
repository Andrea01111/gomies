using System;
using UnityEngine;

namespace Gomies.Core
{
    /// <summary>Sons d'interface (menus, boutique, coffres).</summary>
    public enum UiSound
    {
        Tap,      // bouton quelconque
        Confirm,  // validation, lancement de partie
        Back,     // retour, fermeture
        Error,    // action refusée (pas assez d'or…)
        Reward,   // coffre ouvert, carte améliorée
        Coin,     // achat, gain d'or
    }

    /// <summary>
    /// Retours audio/visuels « fins » qui ne sont pas des faits de partie
    /// (ceux-là passent par <see cref="GameEvents"/>) : rebonds, éclaboussures,
    /// projectiles, sorts, compte à rebours, sons d'interface, vent de chute.
    /// Écoutés par le module Gomies.Feedback (AudioManager, FxManager) ;
    /// n'importe quel module peut les émettre sans dépendre de l'audio.
    /// </summary>
    public static class GameFeedback
    {
        /// <summary>Rebond gélatineux (sfx.boing) : force 0.2 (effleurement) à 1.4 (gros choc).</summary>
        public static event Action<float, Vector3> Impact;
        /// <summary>Éclaboussure de gelée (sfx.splat + gouttes) : force 0.2–1.5, position, couleur des gouttes.</summary>
        public static event Action<float, Vector3, Color> Splat;
        /// <summary>Tir d'un Gomie (sfx.pew).</summary>
        public static event Action<Vector3> ProjectileFired;
        /// <summary>Projectile qui touche (petites gouttes + splat léger).</summary>
        public static event Action<Vector3, Color> ProjectileHit;
        /// <summary>Sort lancé par un joueur (sfx.spell + étincelles).</summary>
        public static event Action<Vector3, Color> SpellCast;
        /// <summary>Compte à rebours : 3, 2, 1 → tick ; 0 → « GO » (aussi la prolongation).</summary>
        public static event Action<int> Countdown;
        /// <summary>Son d'interface.</summary>
        public static event Action<UiSound> Ui;
        /// <summary>Vent de chute, 0 (rien) à 1 (vitesse max). Remis à 0 hors phase de chute.</summary>
        public static event Action<float> Wind;

        public static void RaiseImpact(float strength, Vector3 pos) => Impact?.Invoke(strength, pos);
        public static void RaiseSplat(float strength, Vector3 pos, Color color) => Splat?.Invoke(strength, pos, color);
        public static void RaiseProjectileFired(Vector3 pos) => ProjectileFired?.Invoke(pos);
        public static void RaiseProjectileHit(Vector3 pos, Color color) => ProjectileHit?.Invoke(pos, color);
        public static void RaiseSpellCast(Vector3 pos, Color color) => SpellCast?.Invoke(pos, color);
        public static void RaiseCountdown(int secondsLeft) => Countdown?.Invoke(secondsLeft);
        public static void RaiseUi(UiSound s) => Ui?.Invoke(s);
        public static void RaiseWind(float v01) => Wind?.Invoke(v01);

        // Même logique que GameEvents : statiques remis à zéro à chaque Play
        // (Enter Play Mode Options sans domain reload).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            Impact = null;
            Splat = null;
            ProjectileFired = null;
            ProjectileHit = null;
            SpellCast = null;
            Countdown = null;
            Ui = null;
            Wind = null;
        }
    }

    /// <summary>
    /// Réglages joueur audio + confort (implémenté par Gomies.Feedback, sauvegardé
    /// dans PlayerPrefs). L'écran d'options fait Services.Get&lt;IFeedbackSettings&gt;().
    /// </summary>
    public interface IFeedbackSettings
    {
        bool Muted { get; set; }
        /// <summary>0–1.</summary>
        float MusicVolume { get; set; }
        /// <summary>0–1.</summary>
        float SfxVolume { get; set; }
        /// <summary>Échelle des secousses caméra (0 = désactivées, accessibilité).</summary>
        float ShakeScale { get; set; }
    }
}
