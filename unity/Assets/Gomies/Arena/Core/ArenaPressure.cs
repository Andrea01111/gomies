// ============================================================
// GOMIES — Arène · PRESSION façon Tetris (scénario C).
// Port de prototype/js/pressure.js.
//   - PARASITES : petits Gomies gris qui collent au plus gros Gomie de
//     leur victime (ils gênent les atterrissages pile), ne fusionnent
//     jamais, comptent dans le cap. Une fusion de la victime à côté les
//     fait éclater, une chute pile dessus aussi, sinon ils fondent seuls.
//   - GELÉE : flaque collante sous un Gomie de la victime. Ses Gomies
//     englués sont ralentis et ne peuvent ni fusionner ni être nourris.
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Arena.Core
{
    public sealed class ArenaPressure
    {
        readonly ArenaRules _sim;
        public readonly List<Jelly> Jellies = new List<Jelly>();
        readonly int[] _sent = new int[2];

        public ArenaPressure(ArenaRules sim) { _sim = sim; }

        PressureConfig P => _sim.Config.Pressure;

        public int Sent(Owner from) => _sent[(int)from];

        public List<GomieState> Parasites(Owner owner)
        {
            var list = new List<GomieState>();
            foreach (var g in _sim.Gomies)
                if (!g.Dead && g.Parasite && g.Owner == owner) list.Add(g);
            return list;
        }

        // envoi de bruit chez la victime
        public bool Send(Owner victim, NoiseKind kind, Owner from)
        {
            var anchor = _sim.Biggest(victim);
            float ax = anchor != null ? anchor.Position.x : 0f;
            float az = anchor != null ? anchor.Position.z : 0f;
            if (kind == NoiseKind.Jelly)
            {
                if (anchor == null) return false;
                JellyAt(victim, ax, az, P.JellyRadius, P.JellyLife);
            }
            else if (Parasites(victim).Count >= P.ParasiteMax)
            {
                // trop de parasites : le bruit se transforme en gelée
                if (anchor == null) return false;
                JellyAt(victim, ax, az, P.JellyRadius * 0.8f, P.JellyLife * 0.6f);
                kind = NoiseKind.Jelly;
            }
            else
            {
                float a = _sim.Rng.Value() * (float)Math.PI * 2f;
                float R = _sim.Config.FlatRadius;
                float x = ax + (float)Math.Cos(a) * 2.4f, z = az + (float)Math.Sin(a) * 2.4f;
                float d = ArenaMath.Hypot(x, z);
                if (d > R) { x = x / d * R; z = z / d * R; }
                _sim.SpawnParasite(victim, new Vec3(x, 7f, z));
            }
            _sent[(int)from]++;
            _sim.Feedback.Noise(victim, kind, new Vec3(ax, 1.5f, az));
            return true;
        }

        public Jelly JellyAt(Owner owner, float x, float z, float r, float life)
        {
            if (Jellies.Count >= P.JellyMax) DropJelly(0);
            var j = new Jelly { Owner = owner, x = x, z = z, Radius = r, Life = life, T = 0f, Scale = 0.01f };
            Jellies.Add(j);
            _sim.Feedback.JellyAdded(j);
            _sim.Fx(FxKind.JellySplat, new Vec3(x, 0.6f, z), owner, 0, -1, r, 0.8f);
            return j;
        }

        void DropJelly(int i)
        {
            var j = Jellies[i];
            Jellies.RemoveAt(i);
            _sim.Feedback.JellyRemoved(j);
        }

        // un Gomie est-il englué ? (seule la victime de la flaque est gênée)
        public bool InJelly(GomieState g)
        {
            var p = g.Position;
            foreach (var j in Jellies)
            {
                if (j.Owner != g.Owner) continue;
                float dx = p.x - j.x, dz = p.z - j.z;
                if (dx * dx + dz * dz < j.Radius * j.Radius) return true;
            }
            return false;
        }

        // une fusion de la victime fait éclater ses parasites proches
        public void OnMerge(Owner owner, Vec3 pos)
        {
            float R2 = P.PopRadius * P.PopRadius;
            foreach (var p in Parasites(owner))
            {
                float dx = p.Position.x - pos.x, dz = p.Position.z - pos.z;
                if (dx * dx + dz * dz < R2) Pop(p);
            }
        }

        public void Pop(GomieState p, bool quiet = false)
        {
            if (p == null || p.Dead) return;
            if (!quiet) _sim.Fx(FxKind.ParasitePop, p.Position, p.Owner, 0, -1, p.R, 0.5f);
            _sim.Remove(p);
        }

        public void Tick(float dt)
        {
            for (int i = Jellies.Count - 1; i >= 0; i--)
            {
                var j = Jellies[i];
                j.T += dt;
                // apparition gooey puis rétrécit sur la dernière seconde
                float grow = Math.Min(1f, j.T / 0.25f);
                float fade = ArenaMath.Clamp(j.Life - j.T, 0f, 1f);
                float s = j.Radius * grow * (0.4f + 0.6f * fade) * (1f + (float)Math.Sin(j.T * 5f) * 0.03f);
                j.Scale = Math.Max(0.01f, s);
                if (j.T >= j.Life) DropJelly(i);
            }
            foreach (var g in _sim.Gomies)
            {
                if (g.Dead || !g.Parasite) continue;
                g.LifeT -= dt;
                if (g.LifeT <= 0f) Pop(g);
            }
        }

        public void Reset()
        {
            while (Jellies.Count > 0) DropJelly(0);
            _sent[0] = _sent[1] = 0;
        }
    }
}
