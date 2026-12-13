// ============================================================
// GOMIES — GrabSystem : ATTRAPER l'adversaire pendant la chute.
// Port de prototype/js/grab.js. Quand les deux Gomies en chute se
// croisent (distance < range), le bouton « Attraper » agrippe l'autre :
// la victime perd le contrôle, suit son capteur (qui peut la traîner
// contre le corail) et la paire chute moins vite. Prise de maxTime s
// MAX ; le capteur lâche (même bouton), la victime se débat (même
// bouton : chaque tap retire struggle s). Pas de fusion en vol pendant
// la prise. L'IA attrape et se débat aussi.
// ============================================================
using System.Collections.Generic;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    public enum GrabStatus { Off, Idle, Ready, Grab, Held }
    public enum GrabEnd { Drop, Time, Lost, Reset }

    public class GrabSystem
    {
        readonly FallConfig _cfg;
        readonly Dictionary<Owner, FallDriver> _d = new Dictionary<Owner, FallDriver>();
        readonly Dictionary<Owner, float> _cd = new Dictionary<Owner, float>();
        readonly HashSet<Owner> _aiOwners = new HashSet<Owner>();
        Current _cur;
        float _aiStruggleT;

        class Current { public Owner by, target; public float t, aiLen; }

        public int Count { get; private set; }
        public GrabEnd LastEnd { get; private set; }
        public System.Action<string, string> Announce;   // (titre, sous-titre) pour le HUD

        public GrabSystem(FallConfig cfg, FallDriver a, FallDriver b)
        {
            _cfg = cfg;
            _d[a.Owner] = a; _d[b.Owner] = b;
            _cd[a.Owner] = _cd[b.Owner] = 0f;
            if (!a.IsLocal) _aiOwners.Add(a.Owner);
            if (!b.IsLocal) _aiOwners.Add(b.Owner);
        }

        FallDriver Opp(Owner o) => _d[o.Opponent()];

        bool Ok(Owner o) => _d.TryGetValue(o, out var d) && d.State == FallState.Falling && d.Body && !d.Fused;

        public float Distance()
        {
            var you = _d[Owner.You];
            if (!Ok(Owner.You) || !Ok(Owner.Ai)) return float.PositiveInfinity;
            return Vector3.Distance(you.Body.position, Opp(Owner.You).Body.position);
        }

        public bool CanGrab(Owner o) => _cur == null && _cd[o] <= 0f && Distance() < _cfg.grab.range;

        public GrabStatus Status(Owner o)
        {
            if (_cur != null) return _cur.by == o ? GrabStatus.Grab : GrabStatus.Held;
            if (!Ok(o)) return GrabStatus.Off;
            return CanGrab(o) ? GrabStatus.Ready : GrabStatus.Idle;
        }

        /// <summary>Bouton Attraper (IFallInput.ConsumeGrab) : attrape, lâche ou se débat.</summary>
        public void Press(Owner o)
        {
            var c = _cur;
            if (c != null)
            {
                if (c.by == o) Release(GrabEnd.Drop);
                else if (c.target == o) Struggle();
                return;
            }
            if (CanGrab(o)) Start(o);
        }

        void Start(Owner o)
        {
            var tgt = o.Opponent();
            _cur = new Current { by = o, target = tgt, t = 0f, aiLen = 2f + Random.value * 3f };
            Count++;
            var a = _d[o];
            var b = _d[tgt];
            a.GrabLock = b.GrabLock = _cfg.grab.maxTime + _cfg.grab.fuseImmunity;
            b.View?.SquashKick(0.35f);
            a.View?.Stretch(0.25f);
            a.RaiseGrab(true, b.Body.position);
            if (o == Owner.You) Announce?.Invoke("ATTRAPÉ !", "traîne-le dans le corail");
            else Announce?.Invoke("L'IA T'ATTRAPE !", "tape ✊ pour te débattre");
        }

        void Struggle()
        {
            if (_cur == null) return;
            _cur.t += _cfg.grab.struggle;
            _d[_cur.target].View?.Wobble(0.4f);
        }

        public void Release(GrabEnd reason)
        {
            var c = _cur;
            if (c == null) return;
            _cur = null;
            LastEnd = reason;
            _cd[c.by] = _cfg.grab.cooldown;
            foreach (var d in _d.Values)
            {
                d.GrabLock = Mathf.Min(d.GrabLock, _cfg.grab.fuseImmunity);
                d.View?.SetReach(null);
                d.View?.SetStruggle(false);
            }
            // la victime est relâchée avec une petite poussée latérale
            if (Ok(c.target) && Ok(c.by))
            {
                var a = _d[c.by].Body;
                var b = _d[c.target].Body;
                var n = new Vector3(b.position.x - a.position.x, 0f, b.position.z - a.position.z);
                n = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.right;
                b.SetVel(b.Vel() + n * 4f);
                _d[c.by].RaiseGrab(false, b.position);
            }
            if (reason == GrabEnd.Reset) return;
            if (c.by == Owner.You) Announce?.Invoke("LÂCHÉ", null);
            if (c.target == Owner.You) Announce?.Invoke("LIBRE !", null);
        }

        public void Reset()
        {
            if (_cur != null) Release(GrabEnd.Reset);
            foreach (var k in new List<Owner>(_cd.Keys)) _cd[k] = 0f;
            Count = 0;
        }

        /// <summary>Après les PreStep des drivers, AVANT le pas physique.</summary>
        public void PreStep(float dt)
        {
            foreach (var k in new List<Owner>(_cd.Keys)) _cd[k] = Mathf.Max(0f, _cd[k] - dt);
            Ai(dt);
            var c = _cur;
            if (c == null) return;
            if (!Ok(c.by) || !Ok(c.target)) { Release(GrabEnd.Lost); return; }
            c.t += dt;
            if (c.t >= _cfg.grab.maxTime) Release(GrabEnd.Time);
            else Constrain(dt, c);
        }

        // contrainte « bras tendus » : la victime est ramenée à distance de prise
        // et suit la vitesse de son capteur ; la paire chute moins vite.
        void Constrain(float dt, Current c)
        {
            var G = _cfg.grab;
            var A = _d[c.by];
            var B = _d[c.target];
            var a = A.Body;
            var b = B.Body;
            float L = (A.Motor.Radius + B.Motor.Radius) * G.hold;
            var n = b.position - a.position;
            float dist = n.magnitude;
            if (dist < 1e-4f) dist = 1f;
            // arrachés l'un de l'autre (éjection, plateforme…) : la prise casse
            if (dist > G.range * 2.2f) { Release(GrabEnd.Lost); return; }
            n /= dist;
            float corr = Mathf.Clamp((L - dist) * 7f, -14f, 14f);
            var av = a.Vel();
            var bv = b.Vel();
            float f = 1f - Mathf.Pow(1f - G.follow, dt * 60f);
            var target = av + n * corr;
            b.SetVel(bv + (target - bv) * f);
            a.SetVel(new Vector3(av.x - n.x * corr * 0.08f, Mathf.Max(av.y, -_cfg.fall.maxSpeed * G.slowFall), av.z - n.z * corr * 0.08f));
            A.View?.SetReach(b.position);
            B.View?.SetReach(a.position);
            B.View?.SetStruggle(true);
        }

        void Ai(float dt)
        {
            var c = _cur;
            if (c == null)
            {
                foreach (var o in _aiOwners)
                    if (CanGrab(o) && Random.value < _cfg.grab.aiRate * dt) { Start(o); return; }
                return;
            }
            if (_aiOwners.Contains(c.by) && c.t > c.aiLen) Release(GrabEnd.Drop);
            else if (_aiOwners.Contains(c.target))
            {
                _aiStruggleT -= dt;
                if (_aiStruggleT <= 0f)
                {
                    _aiStruggleT = 0.45f + Random.value * 0.6f;
                    if (Random.value < 0.55f) Struggle();
                }
            }
        }
    }
}
