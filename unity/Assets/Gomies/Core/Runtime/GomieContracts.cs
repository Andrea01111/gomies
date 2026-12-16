// ============================================================
// GOMIES — Contrats du GOMIE partagés par Character, Fall et Arena.
// Ajouté par le module Character (vue GLB, gestes) ; Fall et Arena
// les consomment sans référencer Gomies.Character :
//   Services.TryGet<IGomieViewFactory>(out var f) → f.Create(...)
// Le Rigidbody n'est jamais déformé : tout le « squishy » est visuel.
// ============================================================
using UnityEngine;

namespace Gomies.Core
{
    public enum GomieAnimMode { Fall, Arena }

    /// <summary>État d'animation passé à chaque frame par le pilote (chute ou arène).</summary>
    public struct GomieAnimState
    {
        public GomieAnimMode Mode;
        /// <summary>Vitesse monde du corps (u/s).</summary>
        public Vector3 Velocity;
        /// <summary>0..1 : vitesse de chute normalisée (bouche, vent, bras).</summary>
        public float Speed01;
        /// <summary>Rotation PHYSIQUE du corps (appliquée telle quelle).</summary>
        public Quaternion Rotation;
        /// <summary>Au sol (arène). Ignoré en chute sauf si Walking.</summary>
        public bool Grounded;
        /// <summary>Plongeon en cours : pose profilée.</summary>
        public bool Dive;
        /// <summary>Marche sur une plateforme pendant la chute.</summary>
        public bool Walking;
        /// <summary>Rotation libre après un choc (secousse des membres).</summary>
        public bool Hit;

        public static GomieAnimState Arena(Vector3 velocity, Quaternion rotation, bool grounded = true) =>
            new GomieAnimState { Mode = GomieAnimMode.Arena, Velocity = velocity, Rotation = rotation, Grounded = grounded };
    }

    public interface IGomieView
    {
        /// <summary>Racine positionnée par le pilote (anneaux à l'horizontale).</summary>
        Transform Root { get; }
        Color Candy { get; }
        int CandyIndex { get; }
        /// <summary>Échelle VISUELLE du palier (Tiers[tier].R).</summary>
        float Radius { get; }

        void SquashKick(float k);
        void Stretch(float k);
        void Wobble(float k);
        void SetHp(float frac);
        void SetShield(bool on);
        /// <summary>Bras tendus vers une position monde (prise) ; null pour relâcher.</summary>
        void SetReach(Vector3? worldPos);
        void SetStruggle(bool on);
        void Tick(float dt, in GomieAnimState s);
        void Dispose();
    }

    public interface IFallInput
    {
        /// <summary>Intention de déplacement horizontal en MONDE : x = X, y = Z, norme ≤ 1.</summary>
        Vector2 Steer { get; }

        /// <summary>Cap voulu (rad), convention ICameraTarget/main.js : 0 = face à -Z (caméra derrière en +Z), croissant = virage à droite.</summary>
        float Heading { get; }

        /// <summary>Un saut a été demandé depuis le dernier appel (tap / Espace).</summary>
        bool ConsumeJump(out float charge);

        /// <summary>Un plongeon a été demandé (double tap / Maj).</summary>
        bool ConsumeDive();

        /// <summary>Le bouton Attraper a été pressé (✊ / E).</summary>
        bool ConsumeGrab();
    }

    /// <summary>Fabrique de vues (enregistrée par Gomies.Character).</summary>
    public interface IGomieViewFactory
    {
        IGomieView Create(Owner owner, int tier, int candyIndex, Transform parent = null);
    }
}
