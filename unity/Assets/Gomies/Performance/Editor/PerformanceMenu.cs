using Gomies.Core;
using UnityEditor;
using UnityEngine;

namespace Gomies.Performance.EditorTools
{
    /// <summary>
    /// Menu « Gomies > Performance » : tester les paliers dans l'éditeur (Play), afficher les mesures.
    /// Le palier forcé est enregistré comme le ferait le réglage joueur (PlayerPrefs).
    /// </summary>
    static class PerformanceMenu
    {
        const string Root = "Gomies/Performance/";

        [MenuItem(Root + "Palier automatique", priority = 0)]
        static void Auto() => Force(null);

        [MenuItem(Root + "Forcer Low", priority = 1)]
        static void Low() => Force(QualityTier.Low);

        [MenuItem(Root + "Forcer Medium", priority = 2)]
        static void Medium() => Force(QualityTier.Medium);

        [MenuItem(Root + "Forcer High", priority = 3)]
        static void High() => Force(QualityTier.High);

        static void Force(QualityTier? tier)
        {
            var d = PerformanceDirector.Instance;
            if (Application.isPlaying && d != null) d.SetTierOverride(tier);
            else
            {
                PlayerPrefs.SetInt(PerformanceDirector.KeyTier, tier.HasValue ? (int)tier.Value : -1);
                PlayerPrefs.Save();
            }
            Debug.Log("[Gomies] Palier " + (tier.HasValue ? tier.Value.ToString() : "automatique")
                      + (Application.isPlaying ? " appliqué." : " enregistré pour le prochain Play."));
        }

        [MenuItem(Root + "Économie de batterie (30 FPS)", priority = 20)]
        static void Battery()
        {
            bool on = PlayerPrefs.GetInt(PerformanceDirector.KeyBattery, 0) != 1;
            var d = PerformanceDirector.Instance;
            if (Application.isPlaying && d != null) d.SetBatterySaver(on);
            else { PlayerPrefs.SetInt(PerformanceDirector.KeyBattery, on ? 1 : 0); PlayerPrefs.Save(); }
            Debug.Log("[Gomies] Économie de batterie : " + (on ? "activée" : "désactivée"));
        }

        [MenuItem(Root + "Économie de batterie (30 FPS)", true)]
        static bool BatteryCheck()
        {
            Menu.SetChecked(Root + "Économie de batterie (30 FPS)", PlayerPrefs.GetInt(PerformanceDirector.KeyBattery, 0) == 1);
            return true;
        }

        [MenuItem(Root + "Afficher les mesures (F3)", priority = 40)]
        static void Stats() => PerfMonitor.Visible = !PerfMonitor.Visible;

        [MenuItem(Root + "Résolution dynamique dans l'éditeur", priority = 41)]
        static void Govern() => PerformanceDirector.GovernInEditor = !PerformanceDirector.GovernInEditor;

        [MenuItem(Root + "Résolution dynamique dans l'éditeur", true)]
        static bool GovernCheck()
        {
            Menu.SetChecked(Root + "Résolution dynamique dans l'éditeur", PerformanceDirector.GovernInEditor);
            return true;
        }
    }
}
