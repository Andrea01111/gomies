// Doublures de test du cœur de l'arène : corps « physique » minimal
// (intégration explicite de la vitesse, sol de la cuvette) et
// enregistreur de retours.
using System.Collections.Generic;
using Gomies.Arena.Core;
using Gomies.Core;

namespace Gomies.Arena.Tests
{
    public sealed class FakeHandle : IGomieHandle
    {
        public Vec3 Position { get; set; }
        public Vec3 Velocity { get; set; }
        public float BodyRadius { get; set; }
        public int CandyIndex { get; set; }
        public bool Shield, Disposed, Collapsed;
        public float Hp = 1f;
        public int Kicks;

        public GomieState State;
        public void Bind(GomieState state) { State = state; }
        public void AddAngularVelocity(Vec3 w) { }
        public void Upright(float gain, float dt) { }
        public void SquashKick(float k) { Kicks++; }
        public void Stretch(float k) { }
        public void Wobble(float k) { }
        public void SetHp(float frac) { Hp = frac; }
        public void SetShield(bool on) { Shield = on; }
        public void Animate(float dt, Vec3 velocity, bool grounded) { }
        public void CollapseTo(Vec3 point, float duration) { Collapsed = true; }
        public void Dispose() { Disposed = true; }
    }

    public sealed class FakeSpawner : IGomieSpawner
    {
        public ArenaConfig Config;
        public readonly List<FakeHandle> All = new List<FakeHandle>();

        public IGomieHandle SpawnGomie(Owner owner, int tier, Vec3 pos, float popVy, int candyIndex)
        {
            var h = new FakeHandle { Position = pos, BodyRadius = Config.BodyRadius(tier), CandyIndex = candyIndex < 0 ? 0 : candyIndex };
            All.Add(h);
            return h;
        }

        public IGomieHandle SpawnParasite(Owner owner, Vec3 pos)
        {
            var h = new FakeHandle { Position = pos, BodyRadius = Config.BodyRadius(0) * Config.Pressure.ParasiteScale, CandyIndex = -1 };
            All.Add(h);
            return h;
        }
    }

    public sealed class RecordingFeedback : ArenaFeedback
    {
        public readonly List<(Owner owner, int tier)> Merges = new List<(Owner, int)>();
        public readonly List<(Owner victim, NoiseKind kind)> Noises = new List<(Owner, NoiseKind)>();
        public readonly List<Projectile> Fired = new List<Projectile>();
        public readonly List<FxKind> Fxs = new List<FxKind>();
        public Owner? Winner;
        public int Jellies;
        public float DamageDealt;

        public override void Merged(Owner owner, int newTier, Vec3 pos) => Merges.Add((owner, newTier));
        public override void Noise(Owner victim, NoiseKind kind, Vec3 pos) => Noises.Add((victim, kind));
        public override void Gomyssah(Owner owner, Vec3 pos) => Winner = owner;
        public override void ProjectileFired(Projectile p) => Fired.Add(p);
        public override void JellyAdded(Jelly j) => Jellies++;
        public override void Damage(Owner attacker, float amount) => DamageDealt += amount;
        public override void Fx(in FxEvent e) => Fxs.Add(e.Kind);
    }

    public sealed class ArenaHarness
    {
        public readonly ArenaConfig Config;
        public readonly FakeSpawner Spawner;
        public readonly RecordingFeedback Feedback = new RecordingFeedback();
        public readonly ArenaRules Rules;

        public ArenaHarness(ArenaConfig config = null, int seed = 1)
        {
            Config = config ?? new ArenaConfig();
            Spawner = new FakeSpawner { Config = Config };
            Rules = new ArenaRules(Config, Spawner, Feedback, new SystemArenaRandom(seed));
        }

        // Gomie posé au sol, immunité de naissance écoulée
        public GomieState Put(Owner owner, int tier, float x, float z, int candy = 0)
        {
            var g = Rules.Spawn(owner, tier, new Vec3(x, 0f, z), 0f, candy);
            g.MergeImmunity = 0f;
            g.Handle.Velocity = Vec3.Zero;
            return g;
        }

        // un Gomie de chute qui arrive en (x, z) ; le corps est remis à l'arène
        public DropResult Drop(Owner owner, float x, float z, GomieState hit = null)
        {
            var h = new FakeHandle { Position = new Vec3(x, Config.BodyRadius(0), z), BodyRadius = Config.BodyRadius(0), CandyIndex = 2 };
            Spawner.All.Add(h);
            return Rules.LandDrop(h, owner, hit);
        }

        // pas de simulation : Tick + intégration explicite (gravité -30, sol de la cuvette)
        public void Step(float seconds, float dt = 1f / 60f)
        {
            for (float t = 0f; t < seconds; t += dt)
            {
                Rules.Tick(dt);
                foreach (var g in Rules.Gomies)
                {
                    var h = (FakeHandle)g.Handle;
                    var vel = h.Velocity; vel.y -= 30f * dt; h.Velocity = vel;
                    var p = h.Position + h.Velocity * dt;
                    float floor = Config.FloorHeight(p.HorizontalLength) + h.BodyRadius;
                    if (p.y < floor) { p.y = floor; var v = h.Velocity; v.y = 0f; h.Velocity = v; }
                    h.Position = p;
                }
            }
        }
    }
}
