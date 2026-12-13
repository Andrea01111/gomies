// ============================================================
// Contrats de la phase de chute, partagés par Fall, Character et Arena
// (les modules de gameplay ne se référencent pas entre eux).
//  · IFallMotor / IFallMotorFactory : implémentés par Character (corps
//    du Gomie, pilotage, redressement, marche) ; Fall les pilote.
//  · IArenaLanding : implémenté par Arena ; Fall lui remet le Gomie à
//    l'atterrissage et l'interroge pour la chute PILE.
// Port de l'interface FallDriver <-> arenaSim de prototype/js/fall.js.
// Propriétaire : thread chute. IGomieView vient de GomieContracts.cs.
// ============================================================
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gomies.Core
{
    /// <summary>Plateau praticable (corail-table) sur lequel le Gomie marche seul.</summary>
    public struct FallPlatform
    {
        /// <summary>Centre ; y = dessus du plateau.</summary>
        public Vector3 center;
        /// <summary>Demi-étendue du plateau (octogone, lu comme un disque).</summary>
        public float half;
    }

    /// <summary>
    /// Corps physique + moteur d'un Gomie en chute (module Character).
    /// Le FallDriver garde les états, les murs du tube, le plafond de vitesse
    /// verticale, les dégâts et l'atterrissage ; il corrige Body après le pas physique.
    /// </summary>
    public interface IFallMotor
    {
        Rigidbody Body { get; }
        /// <summary>Rayon de collision (Tiers.All[tier].HitRadius).</summary>
        float Radius { get; }
        /// <summary>Contact : (autre collider, vitesse d'impact, normale orientée de l'obstacle vers le Gomie).</summary>
        event Action<Collider, float, Vector3> Hit;
        /// <summary>Pilotage horizontal, x/z dans [-1, 1] en repère monde. Gère la marche si une plateforme est posée.</summary>
        void SetSteer(Vector3 input, float dt);
        /// <summary>Redressement amorti + alignement sur le cap (rad, convention main.js : 0 = face à -Z).</summary>
        void StandUp(float heading, float dt);
        /// <summary>Couple de contact (culbute) ; démarre la période de rotation libre.</summary>
        void Flip(Vector3 normal, float strength);
        /// <summary>Rotation libre après un choc (hitStun) en cours.</summary>
        bool HitStunned { get; }
        /// <summary>Saut (tap ou automatique en bord de plateau). False si en recharge.</summary>
        bool Jump(float charge, bool auto);
        /// <summary>Plongeon : vitesse verticale forte, pose « plongeon ».</summary>
        void Dive();
        /// <summary>Plateau sur lequel le Gomie vient de se poser (null = aucun).</summary>
        void SetPlatform(FallPlatform? platform);
        bool Walking { get; }
        /// <summary>Coupe Hit et rend le corps (l'arène le reprend ou il est détruit).</summary>
        void Release();
    }

    /// <summary>Fabrique de corps de Gomie, enregistrée par Character : Services.Register&lt;IFallMotorFactory&gt;(…).</summary>
    public interface IFallMotorFactory
    {
        IFallMotor Create(Owner owner, Vector3 position, float radius, float mass, float angularDamping);
    }

    /// <summary>
    /// Pilotage de la caméra de chute par la phase de chute : implémenté par
    /// l'entrée du joueur (Character, qui implémente aussi ICameraTarget).
    /// FallPhase l'appelle si l'IFallInput du joueur l'implémente.
    /// </summary>
    public interface IFallCameraControl
    {
        /// <summary>Deck pendant l'attente sur le plateau, Fall dès le saut.</summary>
        void SetFallMode(CameraMode mode);
        /// <summary>Nouveau lâcher : cap et inclinaison remis à zéro, cible = corps du Gomie.</summary>
        void ResetFall(Transform body);
    }

    public enum LandingKind
    {
        /// <summary>Pile sur un de ses Gomies : +1 palier.</summary>
        Hit,
        /// <summary>A crevé un parasite.</summary>
        Pop,
        /// <summary>Sur un Gomie adverse : il est repoussé.</summary>
        Enemy,
        /// <summary>Raté : simple dépôt (+ flaque de gelée éventuelle).</summary>
        Miss,
        /// <summary>Cible non nourrissable (palier max, englué…).</summary>
        Blocked,
    }

    public struct LandingResult
    {
        public LandingKind Kind;
        public int Tier;
        public int Streak;
    }

    /// <summary>Lecture d'un Gomie d'arène, sans dépendre du module Arena.</summary>
    public struct ArenaGomieInfo
    {
        public int Id;
        public Owner Owner;
        public int Tier;
        public bool Parasite;
        /// <summary>Une chute pile dessus le ferait monter d'un palier (arenaSim.canFeed).</summary>
        public bool CanFeed;
        public Vector3 Position;
        public Vector3 Velocity;
        /// <summary>Rayon de collision.</summary>
        public float Radius;
    }

    /// <summary>
    /// Ce dont la chute a besoin de l'arène (module Arena) :
    /// Services.Register&lt;IArenaLanding&gt;(this). Le sol de l'arène est sur Layers.ArenaFloor.
    /// </summary>
    public interface IArenaLanding
    {
        float Radius { get; }
        /// <summary>Temps de match écoulé (s).</summary>
        float Time { get; }
        int TotalCount(Owner owner);
        /// <summary>Le collider appartient-il à un Gomie d'arène ?</summary>
        bool TryGetGomie(Collider c, out ArenaGomieInfo info);
        /// <summary>Gomie nourrissable de ce camp sous (x, z) pour un Gomie lâché de rayon dropRadius (targetAt + canFeed).</summary>
        bool TargetAt(Owner owner, float x, float z, float dropRadius, out ArenaGomieInfo target);
        /// <summary>Remplit into avec les Gomies nourrissables du camp (visée de l'IA). Rend le nombre ajouté.</summary>
        int FeedTargets(Owner owner, List<ArenaGomieInfo> into);
        /// <summary>
        /// Atterrissage : l'arène reprend body et view (arenaSim.landDrop). hitId = Id du Gomie
        /// touché par le dessus (chute pile) ou d'un contact latéral adverse/parasite, -1 sinon.
        /// </summary>
        LandingResult LandDrop(Owner owner, Rigidbody body, IGomieView view, int hitId);
        /// <summary>Apparition (fusion en vol). candyIndex dans Palette.Candy, -1 = aléatoire.</summary>
        void Spawn(Owner owner, int tier, Vector3 position, float popVy, int candyIndex);
        /// <summary>Jumeau offert par une chute parfaite (aucun choc).</summary>
        void SpawnTwin(Owner owner, Vector3 position);
    }
}
