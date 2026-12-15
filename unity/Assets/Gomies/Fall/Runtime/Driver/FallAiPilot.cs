// ============================================================
// GOMIES — FallAiPilot : pilote IA de la chute (partie « tube » de
// prototype/js/ai.js). Vise un passage des rangées de corail, fuit le
// bras rotatif et les cerveaux, puis vise PILE son plus gros Gomie
// nourrissable en anticipant le manège (landSkill), avec bruit et
// erreurs. Sorts de chute : bouclier si l'intégrité baisse, turbo en
// haut du tube, lancés via CastSpell (énergie et cartes du module
// Spells, branché par FallPhase). Les manipulations d'arène restent au module Arena.
// ============================================================
using System.Collections.Generic;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    /// <summary>Sorts de chute que l'IA sait lancer.</summary>
    public enum FallSpell { Shield, Turbo }

    public class FallAiPilot : IFallInput
    {
        /// <summary>
        /// Lancement d'un sort par l'IA (true = lancé). FallPhase le relie au
        /// système de sorts (énergie, main, niveau de ligue) ; null = sorts
        /// directs, sans énergie (bac à sable de la chute seul).
        /// </summary>
        public System.Func<FallSpell, bool> CastSpell;

        readonly FallDriver _driver;
        readonly FallConfig _cfg;
        readonly IArenaLanding _arena;
        readonly SeededRng _rng;
        readonly List<ArenaGomieInfo> _targets = new List<ArenaGomieInfo>();
        FallTube _tube;
        Vector2 _steer, _target;
        float _reactionT, _spellT = 1.5f, _t, _noiseSeed;
        bool _wantDive;
        Rigidbody _aimBody;
        Vector2 _aimErr;
        float _aimLead = 1f;

        public FallAiPilot(FallDriver driver, FallConfig cfg, IArenaLanding arena, uint seed)
        {
            _driver = driver;
            _cfg = cfg;
            _arena = arena;
            _rng = new SeededRng(seed);
            _noiseSeed = _rng.Range(0f, 100f);
        }

        public void SetTube(FallTube tube) => _tube = tube;

        // ---- IFallInput ----
        public Vector2 Steer => _steer;
        public float Heading => _driver.Heading;   // l'IA regarde où elle va (AutoHeading)
        public bool ConsumeJump(out float charge) { charge = 0f; return false; }
        public bool ConsumeDive() { bool d = _wantDive; _wantDive = false; return d; }
        public bool ConsumeGrab() => false;         // la prise de l IA est gérée par IGrabService (Character)

        public void Update(float dt)
        {
            _t += dt;
            var body = _driver.Body;
            if (_driver.State == FallState.Falling && body)
            {
                _reactionT -= dt;
                if (_reactionT <= 0f) { _reactionT = _cfg.ai.reaction; ComputeTarget(body); }
                // pilotage lissé vers la cible
                var to = _target - new Vector2(body.position.x, body.position.z);
                float d = to.magnitude;
                float mag = d > 0.01f ? Mathf.Clamp(d / 1.6f, 0.25f, 1f) : 0f;
                _steer = d > 0.01f ? to / d * mag : Vector2.zero;
            }
            else _steer = Vector2.zero;

            _spellT -= dt;
            if (_spellT <= 0f) { _spellT = 0.7f; ConsiderSpells(); }
        }

        void ComputeTarget(Rigidbody body)
        {
            var b = body.position;
            float vy = Mathf.Abs(body.Vel().y);

            // phase de visée : atterrir PILE sur un de ses Gomies
            if (b.y < _cfg.tube.exit + _cfg.ai.aimAbove)
            {
                _target = FusionSpot(body, b.y, vy);
                if (_driver.Hp > 70f && _rng.Next() < _cfg.ai.skill * 0.35f) _wantDive = true;
                return;
            }

            var obs = _tube ? _tube.NextRowBelow(b.y) : null;
            float angle, radius = 1.6f;
            if (obs == null) angle = Mathf.Atan2(b.z, b.x) + _rng.Range(-0.4f, 0.4f);
            else
            {
                float tImpact = Mathf.Clamp((b.y - obs.y) / Mathf.Max(vy, 8f), 0.1f, 4f);
                switch (obs.kind)
                {
                    case ObstacleRow.RowKind.Arc:
                        angle = obs.gapAngle;
                        radius = 1.5f;
                        break;
                    case ObstacleRow.RowKind.Bar:
                    {
                        float barA = obs.angle != null ? obs.angle() : 0f;
                        float safe1 = barA + Mathf.PI / 2f, safe2 = barA - Mathf.PI / 2f;
                        float cur = Mathf.Atan2(b.z, b.x);
                        angle = Mathf.Abs(FallMath.AngleDelta(cur, safe1)) < Mathf.Abs(FallMath.AngleDelta(cur, safe2)) ? safe1 : safe2;
                        radius = 2.0f;
                        angle += obs.angVel * tImpact * 0.4f;   // mène légèrement la rotation
                        break;
                    }
                    default:
                    {
                        // cerveaux / plateformes : l'angle le plus loin des obstacles
                        float bestA = 0f, bestScore = -1f;
                        for (int k = 0; k < 8; k++)
                        {
                            float cand = k / 8f * Mathf.PI * 2f, score = float.PositiveInfinity;
                            foreach (float a in obs.angles) score = Mathf.Min(score, Mathf.Abs(FallMath.AngleDelta(cand, a)));
                            if (score > bestScore) { bestScore = score; bestA = cand; }
                        }
                        angle = bestA;
                        radius = 2.1f;
                        break;
                    }
                }
            }
            // proba d'erreur + bruit dérivé
            if (_rng.Next() < _cfg.ai.mistake) angle += _rng.Sign() * _rng.Range(0.3f, 0.85f);
            float nx = Mathf.Sin(_t * 0.7f + _noiseSeed) * _cfg.ai.drift;
            float nz = Mathf.Cos(_t * 0.9f + _noiseSeed * 2f) * _cfg.ai.drift;
            _target = new Vector2(Mathf.Cos(angle) * radius + nx, Mathf.Sin(angle) * radius + nz);
        }

        // vise son plus gros Gomie nourrissable en anticipant le manège ;
        // une visée « ratée » est tirée UNE fois par chute
        Vector2 FusionSpot(Rigidbody body, float y, float vy)
        {
            if (_arena == null) return Vector2.zero;
            _targets.Clear();
            _arena.FeedTargets(_driver.Owner, _targets);
            ArenaGomieInfo best = default;
            float score = float.NegativeInfinity;
            bool found = false;
            foreach (var g in _targets)
            {
                float d = new Vector2(g.Position.x, g.Position.z).magnitude;
                float s = g.Tier * 3f - d * 0.15f;
                if (s > score) { score = s; best = g; found = true; }
            }
            if (!found) return Vector2.zero;
            if (body != _aimBody)
            {
                _aimBody = body;
                if (_rng.Next() < _cfg.ai.landSkill) { _aimErr = Vector2.zero; _aimLead = 1f; }
                else
                {
                    float a = _rng.Range(0f, Mathf.PI * 2f), e = _rng.Range(_cfg.ai.landError.x, _cfg.ai.landError.y);
                    _aimErr = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * e;
                    _aimLead = 0.3f;
                }
            }
            float tImpact = Mathf.Clamp(y / Mathf.Max(8f, vy), 0f, 3f);
            return new Vector2(
                best.Position.x + best.Velocity.x * tImpact * _aimLead + _aimErr.x,
                best.Position.z + best.Velocity.z * tImpact * _aimLead + _aimErr.y);
        }

        void ConsiderSpells()
        {
            var d = _driver;
            if (!d.Falling) return;
            if (d.Hp < 45f) { Cast(FallSpell.Shield); return; }
            if (d.Hp > 85f && d.Body && d.Body.position.y > _cfg.tube.exit + 55f) Cast(FallSpell.Turbo);
        }

        bool Cast(FallSpell spell)
        {
            if (CastSpell != null) return CastSpell(spell);
            return spell == FallSpell.Shield ? _driver.CastShield() : _driver.CastTurbo();
        }
    }
}
