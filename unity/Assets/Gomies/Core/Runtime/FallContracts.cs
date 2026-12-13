// ============================================================
// GOMIES — Contrats MOTEUR de la chute, partagés par Fall (pilote)
// et Character (implémentation : GomieCharacter). Fichier identique
// dans les PR Fall et Character : ne le modifier qu'en accord.
// ============================================================
using System;
using UnityEngine;

namespace Gomies.Core
{
    /// <summary>Plateforme praticable du tube. center.y = dessus du plateau, half = demi-étendue de l'octogone.</summary>
    public struct FallPlatform
    {
        public Vector3 center;
        public float half;
    }

    public interface IFallMotor
    {
        Rigidbody Body { get; }
        float Radius { get; }
        /// <summary>Autre collider, vitesse d'impact, normale orientée vers le Gomie.</summary>
        event Action<Collider, float, Vector3> Hit;
        /// <summary>x,z dans [-1,1], repère monde ; gère la marche si plateforme.</summary>
        void SetSteer(Vector3 input, float dt);
        void StandUp(float heading, float dt);
        void Flip(Vector3 normal, float k);
        bool HitStunned { get; }
        bool Jump(float charge, bool auto);
        void Dive();
        void SetPlatform(FallPlatform? p);
        bool Walking { get; }
        /// <summary>Coupe Hit, rend le corps à l'arène.</summary>
        void Release();
    }

    /// <summary>Via Services.</summary>
    public interface IFallMotorFactory
    {
        IFallMotor Create(Owner owner, Vector3 pos, float radius, float mass, float angularDamping);
    }
}
