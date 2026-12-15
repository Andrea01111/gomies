// ============================================================
// Bac à sable de la phase de chute : poser ce composant sur un objet
// vide d'une scène vide, Play. Il crée FallPhase + FallFx, une arène
// plate de remplacement si le module Arena est absent, une caméra qui
// suit le Gomie du joueur (si la CameraRig du socle n'est pas là),
// lance le compte à rebours puis le GO. Touche R : nouvelle partie.
// Voir unity/Assets/Gomies/Fall/README.md (validation manuelle).
// ============================================================
using Gomies.Core;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Gomies.Fall
{
    public class FallSandbox : MonoBehaviour
    {
        public uint seed = 1234;
        public float countdown = 3f;
        [Tooltip("Caméra de test qui suit le Gomie (désactiver si la CameraRig du socle est dans la scène)")]
        public bool driveCamera = true;
        [Tooltip("Petit HUD de test (états, PV, lâchers)")]
        public bool showHud = true;

        FallPhase _phase;
        float _countT;
        bool _went;
        string _last = "";
        Camera _cam;
        Vector3 _camVel;

        void Start()
        {
            if (Mathf.Abs(Physics.gravity.y + 30f) > 0.01f) Physics.gravity = new Vector3(0f, -30f, 0f);
            Time.fixedDeltaTime = 1f / 120f;
            _phase = gameObject.AddComponent<FallPhase>();
            gameObject.AddComponent<FallFx>();
            _phase.Event += e => _last = $"{e.Owner.Key()} : {e.Kind}" + (e.Kind == FallEventKind.Landed ? $" ({e.Landing}, palier {e.Tier}{(e.Perfect ? ", parfait" : "")})" : "");
            _cam = Camera.main;
            if (!_cam)
            {
                _cam = new GameObject("SandboxCamera").AddComponent<Camera>();
                _cam.tag = "MainCamera";
            }
            _cam.fieldOfView = 62f;
            _cam.farClipPlane = 1000f;
            if (!FindAnyObjectByType<Light>())
            {
                var l = new GameObject("Sun").AddComponent<Light>();
                l.type = LightType.Directional;
                l.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }
            Restart();
        }

        void Restart()
        {
            _phase.Begin(seed);
            _countT = countdown;
            _went = false;
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) { seed++; Restart(); }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.R)) { seed++; Restart(); }
#endif
            if (!_went)
            {
                _countT -= Time.deltaTime;
                if (_countT <= 0f) { _went = true; _phase.Go(); }
            }
        }

        // caméra de test : plan large sur le plateau, puis derrière le Gomie (main.js cam.fallOff)
        void LateUpdate()
        {
            if (!driveCamera || !_cam || _phase.You == null) return;
            var d = _phase.You;
            var cfg = FallConfig.Active;
            Vector3 pos, look;
            if (d.OnDeck || d.Body == null)
            {
                look = new Vector3(0f, cfg.DeckY, 0f);
                pos = look + new Vector3(0f, 9f, 16f);
            }
            else
            {
                var p = d.Body.position;
                var back = new Vector3(Mathf.Sin(d.Heading), 0f, Mathf.Cos(d.Heading));   // derrière = opposé du cap
                pos = p + back * 7.6f + Vector3.up * 5.6f;
                look = p + Vector3.down * 2.2f;
            }
            _cam.transform.position = Vector3.SmoothDamp(_cam.transform.position, pos, ref _camVel, 0.12f);
            _cam.transform.rotation = Quaternion.Slerp(_cam.transform.rotation,
                Quaternion.LookRotation(look - _cam.transform.position), 1f - Mathf.Exp(-6.5f * Time.deltaTime));
        }

        void OnGUI()
        {
            if (!showHud || _phase == null || _phase.You == null) return;
            var y = _phase.You;
            var a = _phase.Ai;
            GUILayout.BeginArea(new Rect(10, 10, 420, 220), GUI.skin.box);
            GUILayout.Label(_went ? "GO !" : $"Départ dans {Mathf.CeilToInt(_countT)}");
            GUILayout.Label($"Toi : {y.State}  PV {y.Hp:0}  lâchers {y.DropsLeft}/{y.DropsMax}  {(y.LockOn ? "PILE DESSUS !" : "")}");
            GUILayout.Label($"IA : {a.State}  PV {a.Hp:0}  lâchers {a.DropsLeft}/{a.DropsMax}");
            GUILayout.Label("Prise : " + (_phase.Grab != null ? _phase.Grab.Status(Owner.You).ToString() : "service absent"));
            GUILayout.Label("Dernier : " + _last);
            GUILayout.Label("←/→ cap · ↑ avancer · Espace saut · Maj plongeon · E attraper · R rejouer");
            GUILayout.EndArea();
        }
    }
}
