// ============================================================
// GOMIES — GomieCharacter : le Gomie PHYSIQUE (Rigidbody + moteur).
// Implémente IFallMotor pour le FallDriver (module Fall) :
//   pilotage, marche auto + saut au bord des plateformes, redressement
//   debout + cap, culbute sur choc, saut, plongeon, événement Hit avec
//   la vitesse d'impact RÉELLE (relativeVelocity · normale).
// Le FallDriver garde : états, tube, murs, plafond de chute, dégâts,
// atterrissage, fusion. Hors FallDriver (bac à sable, tests), poser
// autoStep = true : le composant applique lui-même plafond + StandUp.
// ============================================================
using System;
using Gomies.Core;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Gomies.Character
{
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed class GomieCharacter : MonoBehaviour, IFallMotor
    {
        [SerializeField] GomieTuning tuning;
        [Tooltip("Bac à sable : applique plafond de chute + redressement à chaque FixedUpdate.")]
        public bool autoStep;

        Rigidbody _rb;
        float _radius;
        float _hitT, _diveT, _diveCd, _jumpCd, _turboT;
        WalkPlatform? _plat;
        Vector2 _walkDir = new Vector2(1f, 0f);
        bool _released;

        public event Action<Collider, float, Vector3> Hit;
        /// <summary>Saut effectué (auto = bord de plateforme).</summary>
        public event Action<bool> Jumped;
        public event Action Dived;

        public GomieTuning Tuning => tuning != null ? tuning : (tuning = GomieTuning.Default);
        public Rigidbody Body => _rb != null ? _rb : (_rb = GetComponent<Rigidbody>());
        public float Radius => _radius;
        public Owner Owner { get; private set; }
        /// <summary>Vue attachée (facultatif) : reçoit le juice des sauts/plongeons.</summary>
        public IGomieView View { get; set; }
        /// <summary>Cap courant (convention ICameraTarget) utilisé par autoStep.</summary>
        public float Heading { get; set; }

        public bool HitStunned => _hitT > 0f;
        public bool Walking => _plat.HasValue;
        public bool Diving => _diveT > 0f;
        public bool DiveReady => _diveCd <= 0f;
        public bool Turbo => _turboT > 0f;
        public float HitStunLeft => _hitT;

        /// <summary>Initialise un Gomie existant (corps déjà créé par GomieBodyFactory).</summary>
        public void Init(Owner owner, float radius, GomieTuning t = null)
        {
            Owner = owner;
            _radius = radius;
            if (t != null) tuning = t;
            _rb = GetComponent<Rigidbody>();
            _released = false;
        }

        /// <summary>Crée un GameObject Gomie complet (corps + moteur), debout, immobile.</summary>
        public static GomieCharacter Spawn(Owner owner, Vector3 pos, float radius, float mass, float angularDamping,
                                           GomieTuning t = null, Transform parent = null)
        {
            var go = new GameObject($"Gomie ({owner.Key()})");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.identity);
            GomieBodyFactory.Create(go, radius, mass, angularDamping, t);
            var c = go.AddComponent<GomieCharacter>();
            c.Init(owner, radius, t);
            return c;
        }

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
        }

        // ---------------- IFallMotor ----------------

        public void SetSteer(Vector3 input, float dt)
        {
            var rb = Body;
            var v = rb.linearVelocity;
            var inp = new Vector2(input.x, input.z);
            if (_plat.HasValue)
            {
                var p = _plat.Value;
                if (GomieMotor.Walk(ref v, rb.position, p, inp, ref _walkDir, Tuning.fall, out bool autoJump))
                {
                    rb.linearVelocity = v;
                    if (autoJump) Jump(0f, true);
                    return;
                }
                _plat = null;   // tombé de la plateforme
            }
            rb.linearVelocity = GomieMotor.Steer(v, inp, dt, Tuning.fall);
        }

        public void StandUp(float heading, float dt)
        {
            Heading = heading;
            var rb = Body;
            rb.angularVelocity = GomieMotor.StandUp(rb.rotation, rb.angularVelocity, heading, _hitT > 0f, dt, Tuning.fall);
        }

        public void Flip(Vector3 normal, float k)
        {
            var rb = Body;
            rb.angularVelocity = GomieMotor.Flip(rb.linearVelocity, rb.angularVelocity, normal, k, Random.value, Tuning.fall);
            _hitT = Tuning.fall.hitStun;
        }

        public bool Jump(float charge, bool auto)
        {
            if (_jumpCd > 0f) return false;
            var t = Tuning.fall;
            _jumpCd = t.jumpCooldown;
            Body.linearVelocity = GomieMotor.Jump(Body.linearVelocity, charge, t);
            _plat = null;
            View?.SquashKick(auto ? 0.35f : 0.55f);
            Jumped?.Invoke(auto);
            return true;
        }

        public void Dive()
        {
            if (_diveCd > 0f) return;
            var t = Tuning.fall;
            _diveT = t.diveDuration;
            _diveCd = t.diveCooldown;
            // pas de rotation physique : la pose « plongeon » est jouée par la vue
            Body.linearVelocity = GomieMotor.Dive(Body.linearVelocity, t);
            View?.Stretch(0.5f);
            Dived?.Invoke();
        }

        public void SetPlatform(FallPlatform? p)
        {
            if (!p.HasValue) { _plat = null; return; }
            var f = p.Value;
            _plat = new WalkPlatform(f.center, f.half, f.half, f.center.y + 0.3f);
        }

        public void Release()
        {
            Hit = null;
            _plat = null;
            _released = true;
            autoStep = false;
        }

        // ---------------- extras ----------------

        /// <summary>Sort Turbo (CFG.spells.turboDuration) : relève le plafond de chute.</summary>
        public void StartTurbo(float duration) => _turboT = Mathf.Max(_turboT, duration);

        /// <summary>Applique le plafond de vitesse verticale (le FallDriver peut le faire lui-même).</summary>
        public void ClampFallSpeed()
        {
            Body.linearVelocity = GomieMotor.ClampFall(Body.linearVelocity, _diveT > 0f, _turboT > 0f, Tuning.fall);
        }

        /// <summary>État d'animation « chute » prêt à passer à IGomieView.Tick.</summary>
        public GomieAnimState FallAnimState()
        {
            var v = Body.linearVelocity;
            return new GomieAnimState
            {
                Mode = GomieAnimMode.Fall,
                Velocity = v,
                Speed01 = Mathf.Clamp01(Mathf.Abs(v.y) / Tuning.fall.diveSpeed),
                Rotation = Body.rotation,
                Dive = _diveT > 0f,
                Walking = _plat.HasValue,
                Hit = _hitT > 0f,
            };
        }

        /// <summary>Décompte des minuteries (appelé par FixedUpdate ; public pour les tests EditMode).</summary>
        public void AdvanceTimers(float dt)
        {
            _hitT = Mathf.Max(0f, _hitT - dt);
            _diveT = Mathf.Max(0f, _diveT - dt);
            _diveCd = Mathf.Max(0f, _diveCd - dt);
            _jumpCd = Mathf.Max(0f, _jumpCd - dt);
            _turboT = Mathf.Max(0f, _turboT - dt);
        }

        void FixedUpdate()
        {
            if (_released) return;
            float dt = Time.fixedDeltaTime;
            AdvanceTimers(dt);
            if (!autoStep) return;
            ClampFallSpeed();
            StandUp(Heading, dt);
        }

        void OnCollisionEnter(Collision c)
        {
            if (_released || Hit == null || c.contactCount == 0) return;
            // normale de Unity : de l'autre collider vers ce Gomie
            Vector3 n = c.GetContact(0).normal;
            float impact = Mathf.Abs(Vector3.Dot(c.relativeVelocity, n));
            Hit.Invoke(c.collider, impact, n);
        }
    }
}
