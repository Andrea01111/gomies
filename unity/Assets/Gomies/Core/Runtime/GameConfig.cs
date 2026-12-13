using UnityEngine;

namespace Gomies.Core
{
    /// <summary>
    /// Réglages globaux (physique, rendu, caméra). Équivalent des sections
    /// CFG.physics / CFG.render / CFG.cam de config.js. Les réglages propres à
    /// un module (chute, arène, personnage) vivent dans le ScriptableObject du module.
    /// Créer via Assets > Create > Gomies > Game Config (le menu Gomies > Setup en crée un).
    /// </summary>
    [CreateAssetMenu(menuName = "Gomies/Game Config", fileName = "GameConfig")]
    public sealed class GameConfig : ScriptableObject
    {
        [Header("Physique")]
        public float gravity = -30f;
        [Tooltip("Pas fixe de la physique (1/120 dans le prototype).")]
        public float fixedStep = 1f / 120f;
        public int targetFrameRate = 60;

        [Header("Match")]
        public float matchDuration = 180f;
        public int fallsPerPlayer = 8;
        public int players = 2;
        public float arenaBaseRadius = 13f;

        [Header("Rendu")]
        public Color skyTop = Palette.Hex(0x2F8FDD);
        public Color skyMid = Palette.Hex(0x63BDF2);
        public Color skyBottom = Palette.Hex(0x86CDF6);
        public Color fog = Palette.Hex(0xA9D5F2);
        public float fogNear = 90f;
        public float fogFar = 620f;
        public Color ambientSky = Palette.Hex(0xEDF8FF);
        public Color ambientGround = Palette.Hex(0xFFE7CF);
        public float ambientIntensity = 0.69f;
        public Color sunColor = Palette.Hex(0xFFF6E6);
        public float sunIntensity = 0.92f;
        [Tooltip("Exposition avant tonemapping ACES (toneMappingExposure du prototype).")]
        public float exposure = 1.22f;
        [Tooltip("Direction d'où vient le soleil (position (26, 42, 18) du prototype).")]
        public Vector3 sunFrom = new Vector3(26f, 42f, 18f);

        [Header("Caméra (CFG.cam)")]
        public float fov = 62f;
        public Vector2 fallOffset = new Vector2(5.6f, 7.6f);   // (y, z) derrière le Gomie en haut du tube
        public float fallLookY = -2.2f;
        public Vector2 aimOffset = new Vector2(10f, 15.5f);    // (y, z) en sortie de tube (visée)
        public float aimLookY = -13f;
        public Vector3 arenaPosition = new Vector3(0f, 28f, 36f);
        public Vector3 arenaLook = new Vector3(0f, 3f, -5f);
        [Tooltip("Hauteurs (y du Gomie) entre lesquelles le cadrage passe de 'chute' à 'visée'.")]
        public Vector2 aimBlendRange = new Vector2(95f, 20f);
        public float followLerp = 6.5f;
        public float positionLerp = 3.2f;
        public float headingLerp = 8f;
        [Tooltip("Hauteur du plateau de départ (CFG.tube.top + deckRise).")]
        public float deckHeight = 304f;

        /// <summary>Rayon de l'arène selon le nombre de joueurs (arenaRadius de config.js).</summary>
        public float ArenaRadius(int nbPlayers)
        {
            int n = Mathf.Max(2, nbPlayers);
            return arenaBaseRadius * Mathf.Sqrt(n / 2f);
        }
    }
}
