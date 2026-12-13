using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    /// <summary>Événements d'un FallDriver (bus.onEvent du prototype) pour HUD, audio et FX.</summary>
    public enum FallEventKind
    {
        Spawn,        // apparu sur le plateau
        Jump,         // saut (fromDeck = saut du plateau)
        Bounce,       // rebond sans dégâts (cerveau, paroi, plateforme)
        Hit,          // choc d'obstacle (dégâts)
        Critical,     // intégrité à zéro (jamais éliminé en chute)
        Fuse,         // fusion EN VOL avec l'autre Gomie qui tombe
        Landed,       // atterrissage dans l'arène
        Cap,          // arène pleine : lâcher différé
        Exhausted,    // plus de lâchers
        Grab,         // prise (Attraper) commencée
        GrabRelease,  // prise terminée
    }

    public struct FallEvent
    {
        public FallEventKind Kind;
        public Owner Owner;
        public Vector3 Position;
        /// <summary>Force normalisée de l'événement (impact, squash) ~0..2.</summary>
        public float Strength;
        public float Hp;
        public int DropsLeft;
        public bool FromDeck;
        public bool Perfect;
        public bool Fused;
        public LandingKind Landing;
        public int Tier;
        public int Streak;
        public Owner Other;
    }
}
