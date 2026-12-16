// ============================================================
// GOMIES — Arène · état de jeu d'un Gomie dans la cuvette.
// (l'objet « g » de prototype/js/arenaSim.js register())
// ============================================================
using Gomies.Core;

namespace Gomies.Arena.Core
{
    public sealed class GomieState
    {
        static int _nextId = 1;

        public readonly int Id = _nextId++;
        public IGomieHandle Handle;
        public Owner Owner;
        public int Tier;
        public float R;               // rayon VISUEL (Tiers[t].Radius ; parasite : plus petit)
        public float Hp, MaxHp;
        public int CandyIndex;
        public float MergeImmunity;
        public float AttackCooldown;
        public float WanderSeed;
        public bool Dead;
        public bool WasAir;
        public float ShieldT, DamageT, PadBuffT, PadT;
        public bool OnPad;
        public bool Parasite;
        public float LifeT;           // parasite : s avant de fondre seul
        public bool Jelly;            // englué (ni fusion ni nourrissage)

        // filet de sécurité de fusion (paire restée collée)
        internal int NearWith;
        internal float NearT;

        public Vec3 Position => Handle.Position;
        public float BodyRadius => Handle.BodyRadius;
        public bool IsTower(ArenaConfig c) => !Parasite && c.Tiers[Tier].HasAttack;
        public override string ToString() => $"#{Id} {Owner} t{Tier}{(Parasite ? " parasite" : "")}{(Dead ? " dead" : "")}";
    }
}
