// Étiquette posée sur chaque collider du tube : le FallDriver lit
// Kind pour savoir comment réagir au contact (port des tags du prototype :
// { type: 'obstacle', kind: 'coral' | 'bar' | 'bumper' | 'walk' }).
using System;
using UnityEngine;

namespace Gomies.Fall
{
    public enum ObstacleKind
    {
        /// <summary>Corail mural ramifié : dégâts + knockback.</summary>
        Coral,
        /// <summary>Bras de corail rotatif (kinématique) : dégâts.</summary>
        Bar,
        /// <summary>Corail-cerveau turquoise : rebond, aucun dégât.</summary>
        Bumper,
        /// <summary>Corail-table menthe : sûr, on marche dessus.</summary>
        Walk,
    }

    [DisallowMultipleComponent]
    public class FallObstacle : MonoBehaviour
    {
        public ObstacleKind kind;
        [Tooltip("altitude de la rangée (lecture IA)")] public float rowY;
        [Tooltip("Corail-table : centre et demi-étendue du plateau praticable")]
        public Vector3 platformCenter;
        public float platformHalf;

        /// <summary>Déclenché quand un Gomie en chute le percute (squash visuel des cerveaux).</summary>
        public event Action Hit;

        public bool Hurts => kind == ObstacleKind.Coral || kind == ObstacleKind.Bar;
        public bool Walkable => kind == ObstacleKind.Walk;

        public void NotifyHit() => Hit?.Invoke();
    }

    /// <summary>Lecture d'une rangée d'obstacles pour l'IA (tube.js obstacles[]).</summary>
    public class ObstacleRow
    {
        public enum RowKind { Arc, Bar, Bumper, Walk }
        public RowKind kind;
        public float y;
        public float gapAngle, gap2;          // Arc : les deux passages libres
        public float[] angles;                // Bumper / Walk : angles occupés
        public float angVel;                  // Bar : vitesse angulaire (rad/s)
        public Func<float> angle;             // Bar : angle courant (rad)
    }
}
