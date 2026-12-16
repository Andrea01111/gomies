using Gomies.Core;
using UnityEngine;

namespace Gomies.Rendering
{
    /// <summary>
    /// Caméra du jeu : portage de main.js _updateCamera.
    ///  - Deck  : plan large du plateau de départ ;
    ///  - Fall  : derrière le Gomie, suit son cap (Heading) et l'inclinaison (Pitch),
    ///            passe progressivement du cadrage « chute » au cadrage « visée »
    ///            quand le Gomie approche de l'arène ;
    ///  - Arena : plan fixe sur la cuvette (aussi quand aucune cible n'est branchée).
    /// Secousses : GameEvents.RaiseCameraShake(amplitude) ou AddShake.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(1000)] // après le gameplay
    public sealed class CameraRig : MonoBehaviour
    {
        public static CameraRig Instance { get; private set; }

        [Tooltip("Vide = GameBootstrap.Config, sinon valeurs par défaut.")]
        [SerializeField] GameConfig config;

        public Camera Camera { get; private set; }
        public ICameraTarget Target { get; private set; }
        public CameraMode CurrentMode => Target != null ? Target.Mode : CameraMode.Arena;

        Vector3 _pos;   // position amortie, sans secousse
        Vector3 _look;
        float _yaw;
        bool _snap = true;
        float _shake;
        float _shakeTime;

        /// <summary>Fréquence du bruit de secousse (Hz approx.).</summary>
        public float ShakeFrequency = 22f;
        /// <summary>Roulis max (degrés) pour une amplitude de 1.</summary>
        public float ShakeRollDegrees = 2.2f;

        GameConfig Cfg
        {
            get
            {
                if (config == null) config = GameBootstrap.Config != null ? GameBootstrap.Config : ScriptableObject.CreateInstance<GameConfig>();
                return config;
            }
        }

        void Awake()
        {
            Instance = this;
            Camera = GetComponent<Camera>();
            Camera.fieldOfView = Cfg.fov;
            Camera.nearClipPlane = 0.1f;
            Camera.farClipPlane = 950f;
        }

        void OnEnable() => GameEvents.CameraShake += AddShake;
        void OnDisable() => GameEvents.CameraShake -= AddShake;
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Branche la cible suivie (null = plan arène). Le prochain cadrage est immédiat.</summary>
        public void SetTarget(ICameraTarget target, bool snap = false)
        {
            Target = target;
            if (target != null) _yaw = target.Heading;
            if (snap) _snap = true;
        }

        /// <summary>Le prochain cadrage sera immédiat (nouvelle partie, téléportation).</summary>
        public void Snap() => _snap = true;

        public void AddShake(float amount) => _shake = Mathf.Min(_shake + Mathf.Max(0f, amount), 2.4f);

        /// <summary>Amplitude de secousse courante (avant échelle joueur).</summary>
        public float ShakeAmount => _shake;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            ComputeDesired(dt, out var pos, out var look, out float lambda);

            Transform t = transform;
            if (_snap)
            {
                _pos = pos; _look = look; _snap = false;
            }
            else if (dt > 0f)
            {
                _pos = Damp(_pos, pos, lambda, dt);
                _look = Damp(_look, look, lambda * 1.4f, dt);
            }
            t.position = _pos;
            t.LookAt(_look);

            ApplyShake(t, dt);
        }

        /// <summary>
        /// Secousse amortie (Shake de visuals.js : décroissance exp(-5.5·dt), plafond 2.4).
        /// Le bruit blanc du prototype est remplacé par un bruit de Perlin à ~22 Hz
        /// (même amplitude, moins de « grésillement » sur écran 120 Hz) avec un
        /// léger roulis. L'échelle vient des réglages joueur (IFeedbackSettings, 0 = coupée)
        /// × Accessibility.ShakeScale (réglage « Réduire les secousses » de Gomies.Options).
        /// </summary>
        void ApplyShake(Transform t, float dt)
        {
            _shake *= Mathf.Exp(-5.5f * dt);
            if (_shake < 0.001f) _shake = 0f;
            if (_shake <= 0f) return;

            float scale = (Services.TryGet<IFeedbackSettings>(out var fs) ? fs.ShakeScale : 1f) * Accessibility.ShakeScale; // + réglage « Réduire les secousses »
            float a = _shake * scale;
            if (a <= 0f) return;
            _shakeTime += dt * ShakeFrequency;
            float nx = Mathf.PerlinNoise(_shakeTime, 0.13f) - 0.5f;
            float ny = Mathf.PerlinNoise(17.7f, _shakeTime) - 0.5f;
            float nz = Mathf.PerlinNoise(_shakeTime, 41.3f) - 0.5f;
            float nr = Mathf.PerlinNoise(73.1f, _shakeTime) - 0.5f;
            // Perlin centré ∈ ~[-0.5, 0.5] comme (random - 0.5) ; ×1.6 pour garder l'énergie du bruit blanc
            t.position += t.right * (nx * a * 0.9f * 1.6f) + t.up * (ny * a * 0.9f * 1.6f) + t.forward * (nz * a * 0.5f * 1.6f);
            t.Rotate(0f, 0f, nr * a * ShakeRollDegrees, Space.Self);
        }

        void ComputeDesired(float dt, out Vector3 pos, out Vector3 look, out float lambda)
        {
            var c = Cfg;
            var tgt = Target;
            var mode = tgt != null ? tgt.Mode : CameraMode.Arena;

            switch (mode)
            {
                case CameraMode.Deck:
                {
                    // plan large : on voit tous les Gomies et l'ouverture du tube
                    Vector3 b = tgt.Position;
                    float dy = c.deckHeight;
                    pos = new Vector3(b.x * 0.4f, dy + 8.5f, b.z * 0.4f + 13.5f);
                    look = new Vector3(0f, dy - 0.5f, b.z * -0.15f);
                    lambda = c.followLerp * 0.6f;
                    break;
                }
                case CameraMode.Fall:
                {
                    Vector3 b = tgt.Position;
                    // 0 en haut du tube → 1 en approche de l'arène
                    float blend = Mathf.Clamp01(Mathf.InverseLerp(c.aimBlendRange.x, c.aimBlendRange.y, b.y));
                    float offY = Mathf.Lerp(c.fallOffset.x, c.aimOffset.x, blend);
                    float offZ = Mathf.Lerp(c.fallOffset.y, c.aimOffset.y, blend);
                    float lookY = Mathf.Lerp(c.fallLookY, c.aimLookY, blend);
                    look = new Vector3(b.x, b.y + lookY, b.z);

                    // derrière le Gomie, avec un léger retard angulaire
                    _yaw += Mathf.DeltaAngle(_yaw * Mathf.Rad2Deg, tgt.Heading * Mathf.Rad2Deg) * Mathf.Deg2Rad
                            * (1f - Mathf.Exp(-c.headingLerp * dt));

                    // inclinaison : rotation du bras dans le plan (arrière, haut)
                    float back = offZ, up = offY - lookY;
                    float pitch = tgt.Pitch;
                    if (pitch != 0f)
                    {
                        float cp = Mathf.Cos(pitch), sp = Mathf.Sin(pitch);
                        float nu = up * cp - back * sp;
                        back = up * sp + back * cp;
                        up = nu;
                    }
                    pos = new Vector3(b.x + Mathf.Sin(_yaw) * back, look.y + up, b.z + Mathf.Cos(_yaw) * back);
                    lambda = c.followLerp;
                    break;
                }
                default:
                    pos = c.arenaPosition;
                    look = c.arenaLook;
                    lambda = c.positionLerp;
                    break;
            }
        }

        static Vector3 Damp(Vector3 a, Vector3 b, float lambda, float dt) =>
            Vector3.Lerp(a, b, 1f - Mathf.Exp(-lambda * dt));
    }
}
