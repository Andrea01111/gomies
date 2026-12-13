// ============================================================
// GOMIES — Bac à sable du PERSONNAGE (validation manuelle sans le
// tube ni l'arène). Scène vide + un GameObject avec ce composant, Play :
//   - un sol, des plateformes praticables et des obstacles ;
//   - TON Gomie (cyan) lâché en hauteur : tap = saut, double tap =
//     plongeon, slide ↔ = cap (caméra derrière), slide ↕ = caméra,
//     doigt maintenu = il avance ; clavier ←/→ ↑/↓ Espace Maj E ;
//   - un Gomie IA (rose) qui tombe à côté pour tester ✊ Attraper ;
//   - R = relancer la chute.
// Ce n'est pas le FallDriver (module Fall) : juste assez de règles pour
// éprouver la physique, les gestes et la vue.
// ============================================================
using Gomies.Core;
using Gomies.Rendering;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Gomies.Character
{
    public sealed class CharacterSandbox : MonoBehaviour
    {
        public float dropHeight = 60f;
        public bool spawnAi = true;
        [Tooltip("Applique gravité -30 et pas fixe 1/120 si GameBootstrap est absent.")]
        public bool applyPhysicsSettings = true;
        [Tooltip("Facultatif : bibliothèque de modèles (sinon capsule de secours si aucune n'est active).")]
        public ModelLibrary library;

        PlayerFallInput _input;
        Pilot _you, _ai;
        Camera _cam;
        float _camYaw;
        GrabSystem _grab;

        sealed class Pilot
        {
            public Owner owner;
            public GomieCharacter motor;
            public GomieView view;
            public bool landed;
            public float respawnT;
            public float heading;
        }

        void Start()
        {
            if (applyPhysicsSettings)
            {
                Physics.gravity = new Vector3(0f, -30f, 0f);
                Time.fixedDeltaTime = 1f / 120f;
            }
            if (library != null && ModelLibrary.Active == null) library.Activate();
            BuildLevel();
            _input = new GameObject("PlayerFallInput").AddComponent<PlayerFallInput>();
            _grab = CharacterServices.Grab ?? new GrabSystem(GomieTuning.Default.grab, GomieTuning.Default.fall);
            _you = Spawn(Owner.You, new Vector3(-1.2f, dropHeight, 0f));
            _input.target = _you.motor.transform;
            if (spawnAi) _ai = Spawn(Owner.Ai, new Vector3(1.2f, dropHeight + 1f, 0f));
            if (CameraRig.Instance != null)
            {
                _input.Mode = CameraMode.Fall;
                CameraRig.Instance.SetTarget(_input, true);
                return;
            }
            _cam = Camera.main;
            if (_cam == null)
            {
                _cam = new GameObject("Main Camera").AddComponent<Camera>();
                _cam.tag = "MainCamera";
            }
            _cam.fieldOfView = 62f;
        }

        Pilot Spawn(Owner owner, Vector3 pos, Pilot p = null)
        {
            var t = GomieTuning.Default;
            float r = GomieBodyFactory.PhysicalRadius(Tiers.DropTier, t);
            p ??= new Pilot { owner = owner };
            p.landed = false;
            p.heading = 0f;
            p.motor = GomieCharacter.Spawn(owner, pos, r, t.body.massDrop, t.fall.angularDamping, t, transform);
            p.view = GomieView.Create(owner, Tiers.DropTier, -1, transform, t);
            p.view.followTarget = p.motor.transform;
            p.motor.View = p.view;
            p.motor.Hit += (other, impact, n) => OnHit(p, other, impact, n);
            _grab?.Bind(owner, p.motor, p.view);
            p.view.Stretch(0.5f);
            return p;
        }

        void Respawn(Pilot p, Vector3 pos)
        {
            _grab?.Unbind(p.owner);
            Destroy(p.motor.gameObject);
            p.view.Dispose();
            Spawn(p.owner, pos, p);
            if (p.owner == Owner.You) { _input.ResetFall(); _input.target = p.motor.transform; }
        }

        void OnHit(Pilot p, Collider other, float impact, Vector3 n)
        {
            var t = GomieTuning.Default.fall;
            float f = GomieMotor.ImpactStrength(impact);
            if (other.gameObject.layer == Layers.Platform)
            {
                p.view.SquashKick(GomieMotor.ImpactSquash(impact, t) * 0.5f);
                if (n.y > 0.25f && p.motor.Body.linearVelocity.y < 2f)
                {
                    var b = other.bounds;
                    p.motor.SetPlatform(new FallPlatform { center = new Vector3(b.center.x, b.max.y, b.center.z), half = b.extents.x });
                }
                return;
            }
            if (other.gameObject.layer == Layers.ArenaFloor)
            {
                p.view.SquashKick(Mathf.Min(2.2f, 0.9f + impact * t.landSquash * 6f));
                p.view.Wobble(0.8f);
                p.landed = true;
                p.respawnT = 1.7f;
                _grab?.Unbind(p.owner);
                return;
            }
            // obstacle / autre Gomie : ça culbute
            p.motor.Flip(n, f);
            p.view.SquashKick(GomieMotor.ImpactSquash(impact, t));
            p.view.Wobble(0.35f + f * 0.3f);
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Drive(_you, dt, true);
            if (_ai != null) Drive(_ai, dt, false);
        }

        void Drive(Pilot p, float dt, bool player)
        {
            if (p.landed) { p.motor.StandUp(p.heading, dt); return; }
            Vector3 steer;
            if (player)
            {
                if (_input.ConsumeJump(out float ch)) p.motor.Jump(ch, false);
                if (_input.ConsumeDive()) p.motor.Dive();
                if (_input.ConsumeGrab()) _grab?.Press(Owner.You);
                p.heading = _input.Heading;
                steer = new Vector3(_input.Steer.x, 0f, _input.Steer.y);
            }
            else
            {
                // IA minimale : dérive vers le joueur, regarde là où elle va
                Vector3 d = _you.motor.Body.position - p.motor.Body.position;
                d.y = 0f;
                steer = d.sqrMagnitude > 1f ? d.normalized * 0.6f : Vector3.zero;
                var v = p.motor.Body.linearVelocity;
                if (new Vector2(v.x, v.z).magnitude > 2f) p.heading = GomieMotor.HeadingFromVelocity(v);
            }
            p.motor.SetSteer(steer, dt);
            p.motor.ClampFallSpeed();
            p.motor.StandUp(p.heading, dt);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Tick(_you, dt);
            if (_ai != null) Tick(_ai, dt);
            bool restart = false;
#if ENABLE_INPUT_SYSTEM
            restart = Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            restart = Input.GetKeyDown(KeyCode.R);
#endif
            if (restart)
            {
                Respawn(_you, new Vector3(-1.2f, dropHeight, 0f));
                if (_ai != null) Respawn(_ai, new Vector3(1.2f, dropHeight + 1f, 0f));
            }
        }

        void Tick(Pilot p, float dt)
        {
            var s = p.motor.FallAnimState();
            if (p.landed)
            {
                s = GomieAnimState.Arena(p.motor.Body.linearVelocity, p.motor.Body.rotation);
                p.respawnT -= dt;
                if (p.respawnT <= 0f)
                {
                    float x = p.owner == Owner.You ? -1.2f : 1.2f;
                    Respawn(p, new Vector3(x, dropHeight, 0f));
                    return;
                }
            }
            p.view.Tick(dt, s);
        }

        // caméra : derrière le Gomie, suit le cap (même formule que main.js)
        void LateUpdate()
        {
            if (_you == null || _cam == null) return;
            float dt = Time.deltaTime;
            Vector3 b = _you.motor.transform.position;
            _camYaw += GomieMotor.AngleDelta(_camYaw, _input.Heading) * (1f - Mathf.Exp(-8f * dt));
            float back = 7.6f, lookY = -2.2f, up = 5.6f - lookY;
            float pitch = _input.Pitch;
            if (pitch != 0f)
            {
                float cp = Mathf.Cos(pitch), sp = Mathf.Sin(pitch);
                float nu = up * cp - back * sp;
                back = up * sp + back * cp;
                up = nu;
            }
            Vector3 look = b + new Vector3(0f, lookY, 0f);
            Vector3 want = new Vector3(b.x + Mathf.Sin(_camYaw) * back, look.y + up, b.z + Mathf.Cos(_camYaw) * back);
            _cam.transform.position = Vector3.Lerp(_cam.transform.position, want, 1f - Mathf.Exp(-6.5f * dt));
            _cam.transform.LookAt(look);
        }

        void BuildLevel()
        {
            Box("Sol", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f), Layers.ArenaFloor, new Color(0.55f, 0.85f, 0.6f));
            // plateformes praticables (marche auto + saut au bord)
            Box("Plateforme A", new Vector3(-3f, 40f, -2f), new Vector3(5f, 0.6f, 5f), Layers.Platform, new Color(0.7f, 1f, 0.85f));
            Box("Plateforme B", new Vector3(3f, 25f, 2f), new Vector3(5f, 0.6f, 5f), Layers.Platform, new Color(0.7f, 1f, 0.85f));
            // obstacles (culbute)
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.1f;
                var o = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                o.name = "Obstacle " + i;
                o.layer = Layers.Obstacle;
                o.transform.SetParent(transform, false);
                o.transform.position = new Vector3(Mathf.Cos(a) * 3f, 48f - i * 6f, Mathf.Sin(a) * 3f);
                o.transform.localScale = Vector3.one * 2.2f;
                Tint(o, new Color(1f, 0.55f, 0.45f));
            }
        }

        void Box(string name, Vector3 pos, Vector3 size, int layer, Color c)
        {
            var o = GameObject.CreatePrimitive(PrimitiveType.Cube);
            o.name = name;
            o.layer = layer;
            o.transform.SetParent(transform, false);
            o.transform.position = pos;
            o.transform.localScale = size;
            Tint(o, c);
        }

        static void Tint(GameObject o, Color c)
        {
            var r = o.GetComponent<Renderer>();
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor(ShaderIds.BaseColor, c);
            r.SetPropertyBlock(mpb);
        }
    }
}
