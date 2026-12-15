// ============================================================
// GOMIES — Arène · un Gomie dans la cuvette (côté Unity).
// Posé sur le GameObject du Rigidbody. Fait le pont entre le cœur
// (IGomieHandle, repère local de l'arène) et la physique Unity.
// Les autres modules (chute, caméra, HUD) le reconnaissent par
// GetComponent<ArenaGomie>() : Owner, Tier, IsParasite, IsDead, Id.
// ============================================================
using System.Collections;
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Arena
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ArenaGomie : MonoBehaviour, IGomieHandle
    {
        public GomieState State { get; private set; }
        public ArenaSimBehaviour Arena { get; private set; }
        public IArenaGomieVisual Visual { get; private set; }
        public Rigidbody Body { get; private set; }

        public Owner Owner => State != null ? State.Owner : _owner;
        public int Tier => State != null ? State.Tier : _tier;
        public int Id => State != null ? State.Id : 0;
        public bool IsParasite => State != null && State.Parasite;
        public bool IsDead => State == null || State.Dead;

        Owner _owner;
        int _tier;
        int _candy;
        float _bodyR;
        bool _gone;

        // appelé par ArenaSimBehaviour avant l'enregistrement dans le cœur
        internal void Init(ArenaSimBehaviour arena, Owner owner, int tier, int candyIndex, float bodyRadius, IArenaGomieVisual visual)
        {
            Arena = arena;
            Body = GetComponent<Rigidbody>();
            _owner = owner;
            _tier = tier;
            _candy = candyIndex;
            _bodyR = bodyRadius;
            Visual = visual;
        }

        void IGomieHandle.Bind(GomieState state) => State = state;

        Vector3 Origin => Arena != null ? Arena.transform.position : Vector3.zero;

        static Vector3 ToU(Vec3 v) => new Vector3(v.x, v.y, v.z);
        static Vec3 ToC(Vector3 v) => new Vec3(v.x, v.y, v.z);

        // ---------- IGomieHandle ----------
        public Vec3 Position
        {
            get => ToC(Body.position - Origin);
            set
            {
                var p = ToU(value) + Origin;
                if ((p - Body.position).sqrMagnitude > 1e-8f) Body.position = p;
            }
        }

        public Vec3 Velocity
        {
            get => ToC(Body.linearVelocity);
            set => Body.linearVelocity = ToU(value);
        }

        public float BodyRadius => _bodyR;
        public int CandyIndex => _candy;

        public void AddAngularVelocity(Vec3 w) => Body.angularVelocity += ToU(w);

        // redressement doux au sol (arenaSim.js _upright) : couple vers la verticale
        public void Upright(float gain, float dt)
        {
            Vector3 up = Body.rotation * Vector3.up;
            if (up.y > 0.995f) return;
            float angle = Mathf.Acos(Mathf.Clamp(up.y, -1f, 1f));
            Vector3 axis = Vector3.Cross(up, Vector3.up);
            float al = axis.magnitude;
            if (al < 1e-4f) axis = Vector3.right; else axis /= al;
            float g = gain * angle * 2.2f;
            float k = Mathf.Clamp01(6f * dt);
            Vector3 w = Body.angularVelocity;
            w.x += (axis.x * g - w.x) * k;
            w.y *= 1f - k;
            w.z += (axis.z * g - w.z) * k;
            Body.angularVelocity = w;
        }

        public void SquashKick(float k) => Visual?.SquashKick(k);
        public void Stretch(float k) => Visual?.Stretch(k);
        public void Wobble(float k) => Visual?.Wobble(k);
        public void SetHp(float frac) => Visual?.SetHp(frac);
        public void SetShield(bool on) => Visual?.SetShield(on);
        public void Animate(float dt, Vec3 velocity, bool grounded) => Visual?.Animate(dt, ToU(velocity), grounded);

        internal void SetCandy(int candyIndex) => _candy = candyIndex;

        // fusion : plus de physique, la vue s'aspire vers le point puis disparaît
        public void CollapseTo(Vec3 point, float duration)
        {
            if (_gone) return;
            _gone = true;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            Body.isKinematic = true;
            if (isActiveAndEnabled) StartCoroutine(CollapseRoutine(ToU(point) + Origin, Mathf.Max(0.01f, duration)));
            else { Visual?.Release(); Destroy(gameObject); }
        }

        IEnumerator CollapseRoutine(Vector3 to, float dur)
        {
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float f = Mathf.Min(1f, 14f * Time.deltaTime);
                transform.position += (to - transform.position) * f;
                Visual?.Collapse(Mathf.Min(1f, t / dur));
                yield return null;
            }
            Visual?.Release();
            Destroy(gameObject);
        }

        public void Dispose()
        {
            if (_gone) return;
            _gone = true;
            Visual?.Release();
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            // détruit de l'extérieur (changement de scène, autre module) : le cœur l'oublie
            if (State != null && !State.Dead) State.Dead = true;
        }
    }
}
