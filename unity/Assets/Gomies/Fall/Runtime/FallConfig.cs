// ============================================================
// GOMIES — FallConfig : tous les réglages de la phase de chute.
// Port fidèle de prototype/js/config.js (CFG.tube, CFG.fall,
// CFG.landing, CFG.grab, CFG.ai, CFG.controls côté chute).
// Créer un asset : Assets > Create > Gomies > Fall Config, le placer
// dans un dossier Resources sous le nom « FallConfig » pour le tuner ;
// sans asset, les valeurs par défaut ci-dessous (= prototype) servent.
// ============================================================
using System;
using UnityEngine;

namespace Gomies.Fall
{
    [CreateAssetMenu(menuName = "Gomies/Fall Config", fileName = "FallConfig")]
    public class FallConfig : ScriptableObject
    {
        [Serializable]
        public class TubeSettings
        {
            [Tooltip("Rayon intérieur du verre (u)")] public float radius = 9.0f;
            [Tooltip("y du haut du tube")] public float top = 300f;
            [Tooltip("y de la sortie du tube (dessous = air libre pour viser)")] public float exit = 70f;
            [Tooltip("plus bas obstacle")] public float obstacleMinY = 88f;
            public Vector2 obstacleStep = new Vector2(18f, 22f);
            [Tooltip("espacement des coraux-tables praticables")] public Vector2 platformStep = new Vector2(20f, 30f);
            [Header("Plateau de départ (au-dessus du tube)")]
            public float deckRise = 4.0f;
            public float deckR = 8.2f;
            public float deckHoleR = 3.1f;
            public float deckSlotR = 5.6f;
            [Tooltip("s sur le plateau avant le saut auto (respawn)")] public float readyHold = 0.9f;
            [Tooltip("durée du saut plateau -> ouverture")] public float hopTime = 0.6f;
            public float hopVy = 9.0f;
            [Tooltip("bulles qui remontent (décor)")] public int bubbles = 260;
            [Tooltip("durée d'ouverture de la trappe iris")] public float gateOpenTime = 0.45f;
        }

        [Serializable]
        public class FallSettings
        {
            public float maxSpeed = 27f;
            public float turboSpeed = 42f;
            public float diveSpeed = 58f;
            public float diveDuration = 0.38f;
            public float diveCooldown = 3.0f;
            public float steerSpeed = 15f;
            public float steerLerp = 11f;
            public float hp = 100f;
            public float obstacleDmg = 35f;
            public float iframes = 0.65f;
            public float knockUp = 7.5f;
            public float knockOut = 8f;
            [Tooltip("délai après atterrissage avant nouvelle chute")] public float startDelay = 1.7f;
            [Tooltip("délai quand l'intégrité est tombée à zéro")] public float deadDelay = 2.6f;
            public float minGapWall = 0.15f;
            public float angularDamping = 2.4f;
            public float jumpVy = 11.5f;
            public float jumpCooldown = 0.5f;
            public float impactSquash = 0.075f;
            public float landSquash = 0.045f;
            [Tooltip("rebond des coraux-cerveaux (>1 = relance, impossible via PhysicsMaterial)")] public float bumperRestitution = 1.25f;
            [Tooltip("rebond sur la paroi du tube (1 = miroir)")] public float wallBounce = 1.55f;
            public float mass = 4f;
            [Tooltip("rayon de collision du P'tit Gom = TIERS[0].r * hitR")] public float dropRadius = 0.90f * 0.42f;
        }

        [Serializable]
        public class LandingSettings
        {
            [Tooltip("marge (u) ajoutée aux deux rayons pour un « pile »")] public float tolerance = 0.55f;
            [Tooltip("hauteur sous laquelle un contact avec un Gomie d'arène vaut atterrissage")] public float groundContactY = 3.4f;
        }

        [Serializable]
        public class GrabSettings
        {
            public float range = 3.4f;
            public float maxTime = 5.0f;
            public float cooldown = 3.0f;
            public float hold = 1.35f;
            public float follow = 0.8f;
            public float slowFall = 0.65f;
            public float struggle = 0.6f;
            public float fuseImmunity = 0.8f;
            public float aiRate = 0.9f;
        }

        [Serializable]
        public class AiSettings
        {
            public float reaction = 0.22f;
            public float mistake = 0.14f;
            public float drift = 0.55f;
            public float skill = 0.85f;
            public float landSkill = 0.5f;
            public Vector2 landError = new Vector2(1.2f, 2.8f);
            [Tooltip("altitude au-dessus de la sortie où l'IA passe en visée")] public float aimAbove = 25f;
        }

        [Serializable]
        public class MatchSettings
        {
            public int fallsPerPlayer = 8;
            public int capPerPlayer = 12;
            public bool fuseInAir = true;
            public float popVy = 7f;
            public float shieldDuration = 3.5f;
            public float turboDuration = 3.0f;
        }

        public TubeSettings tube = new TubeSettings();
        public FallSettings fall = new FallSettings();
        public LandingSettings landing = new LandingSettings();
        public GrabSettings grab = new GrabSettings();
        public AiSettings ai = new AiSettings();
        public MatchSettings match = new MatchSettings();

        [Header("Couleurs owner (anneaux, emplacements)")]
        public Color youColor = Hex(0x35E0FF);
        public Color aiColor = Hex(0xFF6FB5);
        public Color gold = Hex(0xFFC93C);

        public float DeckY => tube.top + tube.deckRise;
        public Color OwnerColor(int slot) => slot == 0 ? youColor : aiColor;

        static FallConfig _active;
        /// <summary>Asset Resources/FallConfig s'il existe, sinon valeurs du prototype.</summary>
        public static FallConfig Active
        {
            get
            {
                if (_active) return _active;
                _active = Resources.Load<FallConfig>("FallConfig");
                if (!_active)
                {
                    _active = CreateInstance<FallConfig>();
                    _active.name = "FallConfig (défaut)";
                    _active.hideFlags = HideFlags.DontSave;
                }
                return _active;
            }
            set => _active = value;
        }

        public static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
    }
}
