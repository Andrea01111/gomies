// ============================================================
// GOMIES — Arène · réglages éditables dans l'inspecteur.
// Assets > Create > Gomies > Arena Config. Valeurs par défaut =
// prototype/js/config.js. Le jeu travaille sur une COPIE : modifier
// l'asset pendant le Play ne change rien avant le prochain Play.
// ============================================================
using Gomies.Arena.Core;
using UnityEngine;

namespace Gomies.Arena
{
    [CreateAssetMenu(menuName = "Gomies/Arena Config", fileName = "ArenaConfig")]
    public sealed class ArenaConfigAsset : ScriptableObject
    {
        public ArenaConfig Config = new ArenaConfig();

        void OnValidate()
        {
            if (Config.Tiers == null || Config.Tiers.Length < 2) Config.Tiers = ArenaConfig.DefaultTiers();
        }
    }
}
