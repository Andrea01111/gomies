// ============================================================
// GOMIES — Arène · IA (partie arène de prototype/js/ai.js).
// Toutes les DragEvery s, l'IA rapproche sa paire de Gomies de même
// palier la plus proche (ils finissent fusionnés par le filet de
// sécurité, comme dans le prototype) et décide de ses sorts d'arène :
// Aimant si >= 2 paires, Onde si tes évolués menacent les siens.
// La visée des chutes reste dans le module Fall.
// ============================================================
using System;
using Gomies.Core;

namespace Gomies.Arena.Core
{
    public enum ArenaSpell { Magnet, Wave }

    public sealed class ArenaAi
    {
        readonly ArenaRules _sim;
        readonly Owner _me;
        readonly IArenaRandom _rng;
        float _dragT = 3.5f, _spellT = 1.5f, _pullT;
        GomieState _a, _b;

        // castSpell(sort) -> true si lancé (l'énergie est gérée par le flux de match)
        public Func<ArenaSpell, bool> CastSpell;

        public ArenaAi(ArenaRules sim, Owner me = Owner.Ai, IArenaRandom rng = null)
        {
            _sim = sim; _me = me; _rng = rng ?? sim.Rng;
        }

        public GomieState PullA => _a;
        public GomieState PullB => _b;

        public void Tick(float dt, bool falling = false)
        {
            var A = _sim.Config.Ai;
            _dragT -= dt;
            if (_dragT <= 0f)
            {
                _dragT = A.DragEvery * (0.8f + _rng.Value() * 0.5f);
                if (FindPair(out var a, out var b)) { _a = a; _b = b; _pullT = A.PullTime; }
            }
            if (_a != null)
            {
                if (_a.Dead || _b.Dead) { _a = _b = null; }
                else
                {
                    _pullT -= dt;
                    var pa = _a.Position; var pb = _b.Position;
                    float dx = pb.x - pa.x, dz = pb.z - pa.z;
                    float d = ArenaMath.Hypot(dx, dz);
                    if (d < 1e-4f) d = 1f;
                    float k = A.PullAccel * dt;
                    var va = _a.Handle.Velocity; var vb = _b.Handle.Velocity;
                    _a.Handle.Velocity = new Vec3(va.x + dx / d * k, va.y, va.z + dz / d * k);
                    _b.Handle.Velocity = new Vec3(vb.x - dx / d * k, vb.y, vb.z - dz / d * k);
                    if (_pullT <= 0f || d < _a.R + _b.R) _a = _b = null;
                }
            }
            _spellT -= dt;
            if (_spellT <= 0f)
            {
                _spellT = A.SpellEvery;
                if (!falling && CastSpell != null) ConsiderSpells();
            }
        }

        // paire de Gomies de même palier la plus proche
        public bool FindPair(out GomieState a, out GomieState b)
        {
            a = b = null;
            float bd = float.MaxValue;
            var list = _sim.Gomies;
            for (int i = 0; i < list.Count; i++)
            {
                var x = list[i];
                if (x.Dead || x.Parasite || x.Jelly || x.Owner != _me) continue;
                for (int j = i + 1; j < list.Count; j++)
                {
                    var y = list[j];
                    if (y.Dead || y.Parasite || y.Jelly || y.Owner != _me || y.Tier != x.Tier) continue;
                    float dx = x.Position.x - y.Position.x, dz = x.Position.z - y.Position.z;
                    float d = dx * dx + dz * dz;
                    if (d < bd) { bd = d; a = x; b = y; }
                }
            }
            return a != null;
        }

        void ConsiderSpells()
        {
            var c = _sim.Counts(_me);
            int pairs = 0;
            for (int t = 0; t < c.Tiers.Length - 1; t++) pairs += c.Tiers[t] / 2;
            if (pairs >= 2 && CastSpell(ArenaSpell.Magnet)) return;
            if (Threatened()) CastSpell(ArenaSpell.Wave);
        }

        bool Threatened()
        {
            GomieState evo = null;
            foreach (var g in _sim.Gomies)
                if (!g.Dead && !g.Parasite && g.Owner == _me && g.Tier >= ArenaRules.TowerMinTier) { evo = g; break; }
            if (evo == null) return false;
            float range = _sim.Config.Spells.WaveRadius + 1.5f;
            foreach (var g in _sim.Gomies)
            {
                if (g.Dead || g.Owner == _me || g.Tier < ArenaRules.TowerMinTier) continue;
                if (ArenaMath.Hypot(g.Position.x - evo.Position.x, g.Position.z - evo.Position.z) < range) return true;
            }
            return false;
        }

        public void Reset() { _a = _b = null; _dragT = 3.5f; _spellT = 1.5f; }
    }
}
