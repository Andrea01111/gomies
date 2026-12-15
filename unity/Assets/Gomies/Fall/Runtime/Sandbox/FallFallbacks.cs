// ============================================================
// Remplaçants pour tester la chute SEULE (sans les modules Character
// et Arena) : moteur capsule (port des parties moteur de fall.js),
// vue capsule colorée, arène plate minimale, clavier. Ils ne
// s'enregistrent que si le vrai service manque dans Services.
// ============================================================
using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    public static class FallFallbacks
    {
        public static void EnsureRegistered(FallConfig cfg)
        {
            if (!Services.TryGet<IFallMotorFactory>(out _))
            {
                Services.Register<IFallMotorFactory>(new FallbackMotorFactory(cfg));
                Debug.Log("[Gomies.Fall] moteur de remplacement (module Character absent)");
            }
            if (!Services.TryGet<IGomieViewFactory>(out _))
                Services.Register<IGomieViewFactory>(new FallbackViewFactory());
            if (!Services.TryGet<IArenaLanding>(out _))
            {
                var arena = new GameObject("FallStubArena").AddComponent<FallStubArena>();
                Services.Register<IArenaLanding>(arena);
                Debug.Log("[Gomies.Fall] arène de remplacement (module Arena absent)");
            }
            if (!Services.TryGet<IFallInput>(out _))
                Services.Register<IFallInput>(new GameObject("FallKeyboardInput").AddComponent<FallKeyboardInput>());
        }
    }

    // ------------------------------------------------------------
    /// <summary>Moteur minimal : pilotage amorti, redressement + cap, culbute, marche (fall.js).</summary>
    public class FallbackMotor : MonoBehaviour, IFallMotor
    {
        FallConfig _cfg;
        FallPlatform? _plat;
        Vector3 _walkDir = Vector3.right;
        float _hitT, _jumpCd;

        public Rigidbody Body { get; private set; }
        public float Radius { get; private set; }
        public event System.Action<Collider, float, Vector3> Hit;
        public bool HitStunned => _hitT > 0f;
        public bool Walking => _plat.HasValue;

        // réglages moteur du prototype (CFG.fall)
        const float Upright = 7.5f, HitSpin = 3.2f, MaxSpin = 9f, YawGain = 9f, YawMax = 5.5f, HitStun = 0.55f;
        const float WalkSpeed = 3.4f;

        public void Init(FallConfig cfg, float radius, float mass, float angDamping)
        {
            _cfg = cfg;
            Radius = radius;
            gameObject.layer = Layers.Gomie;
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = mass;
#if UNITY_6000_0_OR_NEWER
            Body.angularDamping = angDamping;
            Body.linearDamping = 0f;
#else
            Body.angularDrag = angDamping;
            Body.drag = 0f;
#endif
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var col = gameObject.AddComponent<SphereCollider>();
            col.radius = radius;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            _hitT = Mathf.Max(0f, _hitT - dt);
            _jumpCd = Mathf.Max(0f, _jumpCd - dt);
        }

        void OnCollisionEnter(Collision c)
        {
            if (Hit == null) return;
            var n = c.contactCount > 0 ? c.GetContact(0).normal : Vector3.up;
            float impact = Mathf.Abs(Vector3.Dot(c.relativeVelocity, n));
            Hit(c.collider, impact, n);
        }

        public void SetSteer(Vector3 input, float dt)
        {
            var v = Body.Vel();
            if (_plat.HasValue)
            {
                // marche auto : il avance seul et saute en bord de plateau
                var P = _plat.Value;
                if (Body.position.y < P.center.y - 1f) { _plat = null; }
                else
                {
                    var m = new Vector2(input.x, input.z);
                    if (m.magnitude > 0.25f) _walkDir = new Vector3(m.x, 0f, m.y).normalized;
                    Body.SetVel(new Vector3(_walkDir.x * WalkSpeed, Mathf.Min(v.y, 0f), _walkDir.z * WalkSpeed));
                    var off = new Vector2(Body.position.x - P.center.x, Body.position.z - P.center.z) / Mathf.Max(0.1f, P.half);
                    if (off.magnitude > 0.78f) Jump(0f, true);
                    return;
                }
            }
            float vx = FallMath.Damp(v.x, input.x * _cfg.fall.steerSpeed, _cfg.fall.steerLerp, dt);
            float vz = FallMath.Damp(v.z, input.z * _cfg.fall.steerSpeed, _cfg.fall.steerLerp, dt);
            Body.SetVel(new Vector3(vx, v.y, vz));
        }

        public void StandUp(float heading, float dt)
        {
            var q = Body.rotation;
            var up = q * Vector3.up;
            var w = Body.angularVelocity;
            bool free = _hitT > 0f;
            float k = Mathf.Clamp01(6f * dt);
            if (up.y < 0.995f)
            {
                float angle = Mathf.Acos(Mathf.Clamp(up.y, -1f, 1f));
                // axe de redressement : up × Y (même formule que le prototype)
                var axis = Vector3.Cross(up, Vector3.up);
                if (axis.sqrMagnitude > 1e-6f) axis.Normalize();
                float gain = Upright * angle * (free ? 0.3f : 1f);
                float kk = free ? k * 0.35f : k;
                w.x += (axis.x * gain * 2.2f - w.x) * kk;
                w.z += (axis.z * gain * 2.2f - w.z) * kk;
            }
            if (!free)
            {
                var fw = q * Vector3.forward;
                if (new Vector2(fw.x, fw.z).magnitude > 0.3f)
                {
                    float err = FallMath.AngleDelta(Mathf.Atan2(fw.x, fw.z), heading + Mathf.PI);
                    float want = Mathf.Clamp(err * YawGain, -YawMax, YawMax);
                    w.y += (want - w.y) * Mathf.Clamp01(12f * dt);
                }
                else w.y *= 1f - k;
            }
            if (w.magnitude > MaxSpin) w = w.normalized * MaxSpin;
            Body.angularVelocity = w;
        }

        public void Flip(Vector3 normal, float strength)
        {
            float s = strength * HitSpin;
            var v = Body.Vel();
            var n = normal;
            if (Vector3.Dot(v, n) > 0f) n = -n;
            var t = v - Vector3.Dot(v, n) * n;
            var axis = Vector3.Cross(n, t);
            float k = 1f;
            if (axis.magnitude < 0.5f) { axis = new Vector3(-n.z, 0f, n.x); k = 0.45f; }
            axis = axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.right;
            k *= 0.85f + Random.value * 0.25f;
            Body.angularVelocity += new Vector3(axis.x * s * k, axis.y * s * k * 0.5f, axis.z * s * k);
            _hitT = HitStun;
        }

        public bool Jump(float charge, bool auto)
        {
            if (_jumpCd > 0f) return false;
            _jumpCd = _cfg.fall.jumpCooldown;
            var v = Body.Vel();
            Body.SetVel(new Vector3(v.x, _cfg.fall.jumpVy * (0.88f + 0.28f * Mathf.Clamp01(charge)), v.z));
            _plat = null;
            return true;
        }

        public void Dive() { }

        public void SetPlatform(FallPlatform? platform) => _plat = platform;

        public void Release()
        {
            Hit = null;
            _plat = null;
        }
    }

    public class FallbackMotorFactory : IFallMotorFactory
    {
        readonly FallConfig _cfg;
        public FallbackMotorFactory(FallConfig cfg) { _cfg = cfg; }

        public IFallMotor Create(Owner owner, Vector3 position, float radius, float mass, float angularDamping)
        {
            var go = new GameObject("FallGomie_" + owner.Key());
            go.transform.position = position;
            var m = go.AddComponent<FallbackMotor>();
            m.Init(_cfg, radius, mass, angularDamping);
            return m;
        }
    }

    // ------------------------------------------------------------
    /// <summary>Vue minimale : capsule bonbon + anneau du camp, squash & stretch.</summary>
    public class FallbackView : IGomieView
    {
        readonly GameObject _go;
        readonly Transform _body;
        float _squash, _stretch, _wobble, _t;

        public Transform Root => _go.transform;
        public Color Candy { get; }
        public int CandyIndex { get; }
        public float Radius { get; }

        public FallbackView(Owner owner, int tier, int candyIndex, Transform parent)
        {
            CandyIndex = Mathf.Clamp(candyIndex, 0, Palette.Candy.Length - 1);
            Candy = Palette.Candy[CandyIndex];
            float r = Tiers.All[Mathf.Clamp(tier, 0, Tiers.Count - 1)].R;
            Radius = r * Tiers.HitR;
            _go = new GameObject("FallView_" + owner.Key());
            _go.transform.SetParent(parent, false);
            var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            FallTube.DestroySafe(cap.GetComponent<Collider>());
            cap.transform.SetParent(_go.transform, false);
            cap.transform.localScale = new Vector3(0.81f, 1.03f, 0.81f) * r;   // ratio 2,5 du modèle
            var mat = new Material(FallMaterials.Toon(0xFFFFFF));
            FallMaterials.SetColor(mat, Candy);
            cap.GetComponent<MeshRenderer>().sharedMaterial = mat;
            _body = cap.transform;
            var ring = new GameObject("OwnerRing");
            ring.transform.SetParent(_go.transform, false);
            ring.transform.localPosition = Vector3.down * r * 0.95f;
            ring.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Torus(r * 0.6f, 0.06f, 6, 32);
            ring.AddComponent<MeshRenderer>().sharedMaterial = FallMaterials.Glow(owner == Owner.You ? 0x35E0FF : 0xFF6FB5, 0.9f);
        }

        public void SquashKick(float k) => _squash = Mathf.Max(_squash, k);
        public void Stretch(float k) => _stretch = Mathf.Max(_stretch, k);
        public void Wobble(float k) => _wobble = Mathf.Max(_wobble, k);
        public void SetHp(float frac) { }
        public void SetShield(bool on) { }
        public void SetReach(Vector3? worldPos) { }
        public void SetStruggle(bool on) { if (on) _wobble = Mathf.Max(_wobble, 0.2f); }

        public void Tick(float dt, in GomieAnimState s)
        {
            _t += dt;
            _go.transform.rotation = s.Rotation;
            _squash = Mathf.MoveTowards(_squash, 0f, dt * 3f);
            _stretch = Mathf.MoveTowards(_stretch, 0f, dt * 2f);
            _wobble = Mathf.MoveTowards(_wobble, 0f, dt * 1.5f);
            float sy = 1f - _squash * 0.35f + _stretch * 0.3f + Mathf.Sin(_t * 18f) * _wobble * 0.1f;
            float sxz = 1f / Mathf.Sqrt(Mathf.Max(0.3f, sy));
            _body.localScale = Vector3.Scale(new Vector3(0.81f, 1.03f, 0.81f) * (Radius / Tiers.HitR), new Vector3(sxz, sy, sxz));
        }

        public void Dispose() => FallTube.DestroySafe(_go);
    }

    public class FallbackViewFactory : IGomieViewFactory
    {
        public IGomieView Create(Owner owner, int tier, int candyIndex, Transform parent) =>
            new FallbackView(owner, tier, candyIndex < 0 ? Random.Range(0, Palette.Candy.Length) : candyIndex, parent);
    }
}
