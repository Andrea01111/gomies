// ============================================================
// GOMIES — Arène · contrats du cœur (C# pur).
// Le cœur (ArenaRules) ne connaît ni Rigidbody ni Transform : il
// parle à chaque Gomie via IGomieHandle (implémenté côté Unity par
// le MonoBehaviour ArenaGomie) et remonte tout le « juice » via
// ArenaFeedback (FX, sons, score, HUD).
// ============================================================
using System;
using Gomies.Core;

namespace Gomies.Arena.Core
{
    // Vecteur minimal (le cœur reste sans UnityEngine)
    [Serializable]
    public struct Vec3
    {
        public float x, y, z;
        public Vec3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static readonly Vec3 Zero = new Vec3(0, 0, 0);
        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vec3 operator *(Vec3 a, float k) => new Vec3(a.x * k, a.y * k, a.z * k);
        public float HorizontalLength => (float)Math.Sqrt(x * x + z * z);
        public static Vec3 Lerp(Vec3 a, Vec3 b, float t) => a + (b - a) * t;
        public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";
    }

    public static class ArenaMath
    {
        public static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
        public static float Hypot(float a, float b) => (float)Math.Sqrt(a * a + b * b);
        // amortissement exponentiel indépendant du framerate (utils.js damp)
        public static float Damp(float a, float b, float lambda, float dt) =>
            a + (b - a) * (1f - (float)Math.Exp(-lambda * dt));
        public static Owner Other(Owner o) => o.Opponent();
    }

    public interface IArenaRandom { float Value(); }     // [0, 1)

    public sealed class SystemArenaRandom : IArenaRandom
    {
        readonly Random _r;
        public SystemArenaRandom(int seed) { _r = new Random(seed); }
        public SystemArenaRandom() { _r = new Random(); }
        public float Value() => (float)_r.NextDouble();
    }

    // Un Gomie présent dans la cuvette : corps physique + vue.
    // Position / vitesse dans le repère LOCAL de l'arène (centre = 0, sol plat y = 0).
    public interface IGomieHandle
    {
        void Bind(GomieState state);                 // appelé par ArenaRules.Register
        Vec3 Position { get; set; }
        Vec3 Velocity { get; set; }
        float BodyRadius { get; }
        int CandyIndex { get; }
        void AddAngularVelocity(Vec3 w);
        void Upright(float gain, float dt);          // redressement doux au sol
        // vue (squash & stretch)
        void SquashKick(float k);
        void Stretch(float k);
        void Wobble(float k);
        void SetHp(float frac);
        void SetShield(bool on);
        void Animate(float dt, Vec3 velocity, bool grounded);
        // fusion : le corps disparaît, la vue s'aspire vers 'point' puis se détruit
        void CollapseTo(Vec3 point, float duration);
        // destruction immédiate (élimination, parasite qui éclate, reset)
        void Dispose();
    }

    public interface IGomieSpawner
    {
        IGomieHandle SpawnGomie(Owner owner, int tier, Vec3 pos, float popVy, int candyIndex);
        IGomieHandle SpawnParasite(Owner owner, Vec3 pos);
    }

    public enum DropOutcome { Hit, Pop, Enemy, Miss, Blocked }

    public struct DropResult
    {
        public DropOutcome Kind;
        public int Tier;            // palier créé (Hit) ou palier de la chute
        public int Streak;          // série de chutes pile (Hit)
        public GomieState Gomie;    // le Gomie lâché s'il reste dans la cuvette (null si fusionné)
        public override string ToString() => $"{Kind} tier={Tier} streak={Streak}";
    }

    public enum BonusKind { Shield, Damage, Energy }
    public enum NoiseKind { Parasite, Jelly }

    public enum FxKind
    {
        MergeBurst,      // fusion (tier = palier créé)
        BonusRing,       // fusion bonus
        Hit,             // projectile qui touche
        ShieldBlock,     // projectile absorbé par le bouclier
        Destroy,         // Gomie éliminé
        WallBounce,      // rebond sur le mur de la cuvette
        BarrierBounce,   // rebond sur une barrière rayée
        PadPulse,        // pad lumineux
        WaveBlast,       // sort Onde
        MagnetPulse,     // sort Aimant (par Gomie)
        ParasitePop,     // un parasite éclate
        JellySplat,      // une flaque apparaît
        EnemyBump,       // chute sur un Gomie adverse
        Projectile,      // tir
    }

    public struct FxEvent
    {
        public FxKind Kind;
        public Vec3 Position;
        public Owner Owner;
        public int Tier;
        public int CandyIndex;    // -1 = sans couleur bonbon
        public float Size;        // échelle conseillée (rayon visuel)
        public float Intensity;   // 0..1+ (shake, volume)
    }

    // Retour d'information du cœur vers le jeu (HUD, score, FX, sons).
    // Toutes les méthodes sont optionnelles (no-op par défaut).
    public class ArenaFeedback
    {
        public virtual void Fx(in FxEvent e) { }
        public virtual void Merged(Owner owner, int newTier, Vec3 pos) { }
        public virtual void Bonus(Owner owner, BonusKind kind, Vec3 pos) { }
        public virtual void Energy(Owner owner, float amount) { }
        public virtual void Noise(Owner victim, NoiseKind kind, Vec3 pos) { }
        public virtual void Damage(Owner attacker, float amount) { }
        public virtual void Eliminated(Owner attacker, Vec3 pos) { }
        public virtual void Pad(Owner owner, int padIndex, Vec3 pos) { }
        public virtual void Landed(Owner owner, DropResult result, Vec3 pos) { }
        public virtual void Gomyssah(Owner owner, Vec3 pos) { }   // victoire (premier GOMYSSAH)
        public virtual void ProjectileFired(Projectile p) { }
        public virtual void ProjectileEnded(Projectile p) { }
        public virtual void JellyAdded(Jelly j) { }
        public virtual void JellyRemoved(Jelly j) { }
    }

    [Serializable]
    public struct PadSpot { public float x, z, r; public PadSpot(float x, float z, float r) { this.x = x; this.z = z; this.r = r; } }

    [Serializable]
    public struct BarrierSpot { public float x, z, r; public BarrierSpot(float x, float z, float r) { this.x = x; this.z = z; this.r = r; } }

    public sealed class Projectile
    {
        public bool Active;
        public Vec3 From, To, Position;
        public float T, Duration, Arc, Damage;
        public int ShooterTier;
        public Owner Owner;
        public GomieState Target;
        public object ViewSlot;   // libre pour la vue Unity (pool de meshes)
    }

    public sealed class Jelly
    {
        public Owner Owner;
        public float x, z, Radius, T, Life;
        public float Scale;       // rayon affiché (apparition puis fonte)
        public object ViewSlot;
    }
}
