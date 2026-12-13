// ============================================================
// GOMIES — GrabSystem : ATTRAPER l'adversaire pendant la chute
// (portage de js/grab.js).
//
// Quand les deux Gomies en chute se croisent (distance < range), le
// bouton ✊ (ou E) agrippe l'autre pour le gêner : la victime perd le
// contrôle, suit son capteur (qui peut la traîner contre le corail) et
// chute moins vite. Prise de 5 s MAX ; le capteur peut lâcher (même
// bouton), la victime se débat (chaque tap retire `struggle` s). Pas de
// fusion en vol pendant la prise. L'IA attrape et se débat aussi.
// C# pur (corps abstraits par IGrabBody) : testable en EditMode.
// ============================================================
using System;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Character
{
    /// <summary>Corps vu par la prise (adaptateur d'IFallMotor, ou faux corps en test).</summary>
    public interface IGrabBody
    {
        Vector3 Position { get; }
        Vector3 Velocity { get; set; }
        float Radius { get; }
    }

    public sealed class GrabSystem : IGrabService
    {
        sealed class Slot
        {
            public IGrabBody body;
            public IGomieView view;
            public float cd, grabLock;
        }

        sealed class Hold
        {
            public Owner by, target;
            public float t, aiLen;
        }

        readonly Slot[] _s = new Slot[OwnerUtil.Count];
        Hold _cur;
        float _aiStruggleT;
        readonly System.Random _rng;
        GrabTuning _g;
        FallTuning _f;

        /// <summary>Camps pilotés par l'IA (attrape / se débat / lâche seuls).</summary>
        public bool[] AiControlled = { false, true };
        /// <summary>Prises réalisées (auto-test).</summary>
        public int Count { get; private set; }
        public GrabEnd LastEnd { get; private set; }

        public event Action<Owner, Owner> Grabbed;
        public event Action<Owner, Owner, GrabEnd> Released;

        public GrabSystem(GrabTuning g, FallTuning f, int seed = 0)
        {
            _g = g; _f = f;
            _rng = seed == 0 ? new System.Random() : new System.Random(seed);
            for (int i = 0; i < _s.Length; i++) _s[i] = new Slot();
        }

        float Rand() => (float)_rng.NextDouble();
        Slot S(Owner o) => _s[(int)o];

        // ---------------- liaison ----------------
        public void Bind(Owner owner, IFallMotor motor, IGomieView view) =>
            BindBody(owner, motor != null ? new MotorBody(motor) : null, view);

        public void BindBody(Owner owner, IGrabBody body, IGomieView view)
        {
            var s = S(owner);
            s.body = body;
            s.view = view;
        }

        public void Unbind(Owner owner)
        {
            if (_cur != null && (_cur.by == owner || _cur.target == owner)) Release(GrabEnd.Lost);
            var s = S(owner);
            s.body = null;
            s.view = null;
        }

        public void ResetAll()
        {
            if (_cur != null) Release(GrabEnd.Reset);
            foreach (var s in _s) { s.cd = 0f; s.grabLock = 0f; }
            Count = 0;
        }

        bool Ok(Owner o) => S(o).body != null;

        public float Distance()
        {
            if (!Ok(Owner.You) || !Ok(Owner.Ai)) return float.PositiveInfinity;
            return Vector3.Distance(S(Owner.You).body.Position, S(Owner.Ai).body.Position);
        }

        public bool CanGrab(Owner o) => _cur == null && S(o).cd <= 0f && Distance() < _g.range;

        public GrabStatus Status(Owner o)
        {
            if (_cur != null) return _cur.by == o ? GrabStatus.Grab : GrabStatus.Held;
            if (!Ok(o)) return GrabStatus.Off;
            return CanGrab(o) ? GrabStatus.Ready : GrabStatus.Idle;
        }

        public bool FuseLocked(Owner o) => S(o).grabLock > 0f;

        public void Press(Owner o)
        {
            if (_cur != null)
            {
                if (_cur.by == o) Release(GrabEnd.Drop);
                else if (_cur.target == o) Struggle();
                return;
            }
            if (CanGrab(o)) Start(o);
        }

        void Start(Owner o)
        {
            var tgt = o.Opponent();
            _cur = new Hold { by = o, target = tgt, t = 0f, aiLen = 2f + Rand() * 3f };
            Count++;
            S(o).grabLock = S(tgt).grabLock = _g.maxTime + _g.fuseImmunity;
            S(tgt).view?.SquashKick(0.35f);
            S(o).view?.Stretch(0.25f);
            Grabbed?.Invoke(o, tgt);
        }

        void Struggle()
        {
            if (_cur == null) return;
            _cur.t += _g.struggle;
            S(_cur.target).view?.Wobble(0.4f);
        }

        public void Release(GrabEnd why)
        {
            var c = _cur;
            if (c == null) return;
            _cur = null;
            LastEnd = why;
            S(c.by).cd = _g.cooldown;
            foreach (var s in _s)
            {
                s.grabLock = Mathf.Min(s.grabLock, _g.fuseImmunity);
                s.view?.SetReach(null);
                s.view?.SetStruggle(false);
            }
            // la victime est relâchée avec une petite poussée latérale
            if (Ok(c.target) && Ok(c.by))
            {
                var a = S(c.by).body; var b = S(c.target).body;
                Vector3 n = b.Position - a.Position; n.y = 0f;
                float l = n.magnitude; if (l < 1e-6f) l = 1f;
                b.Velocity += new Vector3(n.x / l * 4f, 0f, n.z / l * 4f);
            }
            Released?.Invoke(c.by, c.target, why);
        }

        /// <summary>À appeler une fois par pas fixe, APRÈS les pilotes et AVANT la physique.</summary>
        public void Tick(float dt)
        {
            foreach (var s in _s)
            {
                s.cd = Mathf.Max(0f, s.cd - dt);
                s.grabLock = Mathf.Max(0f, s.grabLock - dt);
            }
            Ai(dt);
            var c = _cur;
            if (c == null) return;
            if (!Ok(c.by) || !Ok(c.target)) { Release(GrabEnd.Lost); return; }
            c.t += dt;
            if (c.t >= _g.maxTime) Release(GrabEnd.Time);
            else Constrain(dt, c);
        }

        // contrainte « bras tendus » : la victime est ramenée à distance de prise
        // et suit la vitesse de son capteur ; les deux chutent moins vite.
        void Constrain(float dt, Hold c)
        {
            var A = S(c.by); var B = S(c.target);
            var a = A.body; var b = B.body;
            float L = (a.Radius + b.Radius) * _g.hold;
            Vector3 n = b.Position - a.Position;
            float dist = n.magnitude; if (dist < 1e-6f) dist = 1f;
            // arrachés l'un de l'autre (éjection, plateforme…) : la prise casse
            if (dist > _g.range * 2.2f) { Release(GrabEnd.Lost); return; }
            n /= dist;
            float corr = Mathf.Clamp((L - dist) * 7f, -14f, 14f);   // ressort de distance
            Vector3 av = a.Velocity, bv = b.Velocity;
            float f = 1f - Mathf.Pow(1f - _g.follow, dt * 60f);
            Vector3 tv = av + n * corr;
            b.Velocity = bv + (tv - bv) * f;   // la victime suit : elle perd le contrôle
            a.Velocity = new Vector3(av.x - n.x * corr * 0.08f,
                                     Mathf.Max(av.y, -_f.maxSpeed * _g.slowFall),
                                     av.z - n.z * corr * 0.08f);
            A.view?.SetReach(b.Position);
            B.view?.SetReach(a.Position);
            B.view?.SetStruggle(true);
        }

        void Ai(float dt)
        {
            var c = _cur;
            if (c == null)
            {
                for (int i = 0; i < _s.Length; i++)
                {
                    var o = (Owner)i;
                    if (AiControlled[i] && CanGrab(o) && Rand() < _g.aiRate * dt) { Start(o); return; }
                }
                return;
            }
            if (AiControlled[(int)c.by] && c.t > c.aiLen) Release(GrabEnd.Drop);
            else if (AiControlled[(int)c.target])
            {
                _aiStruggleT -= dt;
                if (_aiStruggleT <= 0f)
                {
                    _aiStruggleT = 0.45f + Rand() * 0.6f;
                    if (Rand() < 0.55f) Struggle();
                }
            }
        }

        /// <summary>Adaptateur IFallMotor → IGrabBody.</summary>
        sealed class MotorBody : IGrabBody
        {
            readonly IFallMotor _m;
            public MotorBody(IFallMotor m) { _m = m; }
            public Vector3 Position => _m.Body != null ? _m.Body.position : Vector3.zero;
            public Vector3 Velocity
            {
                get => _m.Body != null ? _m.Body.linearVelocity : Vector3.zero;
                set { if (_m.Body != null) _m.Body.linearVelocity = value; }
            }
            public float Radius => _m.Radius;
        }
    }
}
