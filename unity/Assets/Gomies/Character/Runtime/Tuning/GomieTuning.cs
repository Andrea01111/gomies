// ============================================================
// GOMIES — Réglages du PERSONNAGE (portage de config.js :
// CFG.fall, CFG.controls, CFG.grab, MAT.gomie de phys.js et le
// ressort SQ de gomie.js). Valeurs par défaut = prototype v0.4.
// Créer l'asset : Assets > Create > Gomies > Gomie Tuning, ou laisser
// GomieTuning.Default (instance en mémoire avec ces valeurs).
// ============================================================
using System;
using UnityEngine;

namespace Gomies.Character
{
    [CreateAssetMenu(menuName = "Gomies/Gomie Tuning", fileName = "GomieTuning")]
    public sealed class GomieTuning : ScriptableObject
    {
        public FallTuning fall = new FallTuning();
        public ControlsTuning controls = new ControlsTuning();
        public GrabTuning grab = new GrabTuning();
        public BodyTuning body = new BodyTuning();
        public JellyTuning jelly = new JellyTuning();

        static GomieTuning _default;

        /// <summary>Asset Resources/GomieTuning s'il existe, sinon les valeurs du prototype.</summary>
        public static GomieTuning Default
        {
            get
            {
                if (_default != null) return _default;
                _default = Resources.Load<GomieTuning>("GomieTuning");
                if (_default == null)
                {
                    _default = CreateInstance<GomieTuning>();
                    _default.name = "GomieTuning (défaut)";
                    _default.hideFlags = HideFlags.DontSave;
                }
                return _default;
            }
        }
    }

    /// <summary>CFG.fall — pilotage, orientation debout, saut, marche.</summary>
    [Serializable]
    public sealed class FallTuning
    {
        [Header("Vitesses de chute (u/s)")]
        public float maxSpeed = 27f;
        public float turboSpeed = 42f;
        public float diveSpeed = 58f;
        public float diveDuration = 0.38f;
        public float diveCooldown = 3.0f;

        [Header("Pilotage horizontal")]
        public float steerSpeed = 15f;
        public float steerLerp = 11f;

        [Header("Orientation debout (rotation SEULEMENT sur un choc)")]
        [Tooltip("Couple de redressement (retour debout)")]
        public float upright = 7.5f;
        [Tooltip("Amortissement angulaire de croisière (Rigidbody.angularDamping)")]
        public float angularDamping = 2.4f;
        [Tooltip("Couple de rotation ajouté par un choc")]
        public float hitSpin = 3.2f;
        [Tooltip("rad/s — plafond absolu de vitesse angulaire")]
        public float maxSpin = 9.0f;

        [Header("Marche sur plateforme / saut")]
        public float walkSpeed = 3.4f;
        public float jumpVy = 11.5f;
        public float jumpCooldown = 0.5f;
        public float jumpCharge = 0.25f;
        [Tooltip("Squash ∝ vitesse d'impact")]
        public float impactSquash = 0.075f;
        [Tooltip("Squash ∝ vitesse verticale à l'atterrissage")]
        public float landSquash = 0.045f;
        [Tooltip("Rayon normalisé du plateau où il saute tout seul")]
        public float platformEdge = 0.78f;

        [Header("Cap (lacet) piloté par le joueur")]
        [Tooltip("rad/s par rad d'écart au cap voulu")]
        public float yawGain = 9f;
        [Tooltip("rad/s — vitesse de virage max")]
        public float yawMax = 5.5f;
        [Tooltip("s de rotation LIBRE après un contact")]
        public float hitStun = 0.55f;
    }

    /// <summary>CFG.controls — gestes 1 doigt de la chute (js/controls.js).</summary>
    [Serializable]
    public sealed class ControlsTuning
    {
        [Tooltip("dp : en dessous, le geste est un tap")]
        public float slop = 12f;
        [Tooltip("s : durée max d'un tap")]
        public float tapMax = 0.28f;
        [Tooltip("s : 2 taps rapprochés = plongeon")]
        public float doubleTap = 0.32f;
        [Tooltip("s : doigt maintenu → il avance")]
        public float holdToGo = 0.16f;
        [Tooltip("rad par dp de slide horizontal")]
        public float turnPerPx = 0.0105f;
        [Tooltip("rad par dp de slide vertical")]
        public float pitchPerPx = 1f / 300f;
        public float pitchMax = 0.45f;
        [Tooltip("rad/s au clavier")]
        public float keyTurnSpeed = 2.8f;
        [Tooltip("fraction de steerSpeed en marche avant")]
        public float forward = 0.8f;
        [Tooltip("Densité de référence des « px » du prototype (CSS px ≈ 160 dpi sur mobile)")]
        public float referenceDpi = 160f;
    }

    /// <summary>CFG.grab — ATTRAPER l'adversaire en chute (js/grab.js).</summary>
    [Serializable]
    public sealed class GrabTuning
    {
        public float range = 3.4f;
        public float maxTime = 5.0f;
        public float cooldown = 3.0f;
        [Tooltip("distance tenue = (r1 + r2) × hold (bras tendus)")]
        public float hold = 1.35f;
        [Tooltip("la victime suit le capteur (0..1, par 1/60 s)")]
        public float follow = 0.8f;
        [Tooltip("chute max de la paire agrippée × maxSpeed")]
        public float slowFall = 0.65f;
        [Tooltip("s retirées à la prise par tap de la victime")]
        public float struggle = 0.6f;
        [Tooltip("s sans fusion en vol après la prise")]
        public float fuseImmunity = 0.8f;
        [Tooltip("tentatives IA / s quand à portée")]
        public float aiRate = 0.9f;
    }

    /// <summary>Gabarit physique (phys.js gomieBody + MAT.gomie).</summary>
    [Serializable]
    public sealed class BodyTuning
    {
        [Tooltip("rayon de collision = Tiers.R × hitR")]
        public float hitR = 0.42f;
        public float massDrop = 4f;
        [Tooltip("Rapier combine par MOYENNE : mêmes valeurs par collider")]
        public float friction = 0.08f;
        public float restitution = 0.42f;
    }

    /// <summary>Ressorts visuels de gomie.js (SQ + wobble des sommets).</summary>
    [Serializable]
    public sealed class JellyTuning
    {
        [Header("Squash & stretch (ζ ≈ 0.42, ~1.7 Hz)")]
        public float k = 110f;
        public float c = 8.8f;
        public float min = 0.56f;
        public float max = 1.45f;
        public float amp = 0.55f;

        [Header("Wobble des sommets")]
        public float wobbleK = 70f;
        public float wobbleC = 4.2f;
        public float wobbleClamp = 0.16f;
        public float wobbleGain = 0.55f;
    }
}
