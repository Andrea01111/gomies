// ============================================================
// GOMIES — PlayerFallInput : entrée du JOUEUR pendant la chute.
// Tactile (multi-doigts) + souris (= un doigt) + clavier, via l'Input
// System (repli sur l'ancien Input Manager si seul celui-ci est actif).
// Implémente IFallInput (pour le FallDriver) et ICameraTarget (pour
// CameraRig : cap + inclinaison au doigt, caméra derrière le Gomie)
// et IFallCameraControl (le FallDriver fixe le mode et la cible).
//
// Clavier (touches PHYSIQUES, AZERTY = Q/Z/S/D) :
//   ←/→ (A/D) tourner · ↑ (W) avancer · ↓ (S) reculer
//   Espace = saut · Maj = plongeon · E = Attraper
// Bouton ✊ du HUD : appeler PressGrab() (onClick d'un Button UGUI).
// ============================================================
using System;
using Gomies.Core;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using ETouch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using ETouchPhase = UnityEngine.InputSystem.TouchPhase;
#endif

namespace Gomies.Character
{
    [DefaultExecutionOrder(-50)]   // avant les pilotes qui consomment l'entrée
    public sealed class PlayerFallInput : MonoBehaviour, IFallInput, ICameraTarget, IFallCameraControl
    {
        [SerializeField] GomieTuning tuning;
        [Tooltip("Gomie suivi par la caméra (le FallDriver le remplace à chaque lâcher).")]
        public Transform target;
        [Tooltip("Ignorer les entrées (pause, compte à rebours…).")]
        public bool inputEnabled = true;

        /// <summary>Le HUD peut indiquer qu'un doigt commence sur un bouton (ex. EventSystem.IsPointerOverGameObject).</summary>
        public Func<Vector2, bool> IsPointerBlocked;

        /// <summary>Tap/clic en dehors d'un geste suivi (ex. menus). Facultatif.</summary>
        public event Action<GestureAction> Gesture;

        FallGestures _gestures;
        Vector2 _steer;
        bool _jump, _dive, _grab;
        const int MouseId = -1;
        bool _mouseDown;

        public GomieTuning Tuning => tuning != null ? tuning : (tuning = GomieTuning.Default);
        public FallGestures Gestures => _gestures ??= new FallGestures(Tuning.controls);

        // ---------------- IFallInput ----------------
        public Vector2 Steer => _steer;
        public float Heading => Gestures.Heading;
        public bool ConsumeJump(out float charge)
        {
            charge = _jump ? 1f : 0f;
            bool j = _jump; _jump = false; return j;
        }
        public bool ConsumeDive() { bool d = _dive; _dive = false; return d; }
        public bool ConsumeGrab() { bool g = _grab; _grab = false; return g; }

        // ---------------- ICameraTarget ----------------
        public Vector3 Position => target != null ? target.position : transform.position;
        public float Pitch => Gestures.CamPitch;
        public CameraMode Mode { get; set; } = CameraMode.Fall;

        // ---------------- IFallCameraControl (appelé par le module Fall) ----------------
        public void SetFallMode(CameraMode mode) => Mode = mode;

        public void ResetFall(Transform body)
        {
            ResetFall();
            target = body;
        }

        /// <summary>Bouton ✊ du HUD (Attraper / Lâcher / Se débattre).</summary>
        public void PressGrab() { if (inputEnabled) _grab = true; }

        /// <summary>Nouveau lâcher : cap et caméra remis à zéro, entrées en attente vidées.</summary>
        public void ResetFall()
        {
            Gestures.Reset();
            _steer = Vector2.zero;
            _jump = _dive = _grab = false;
            _mouseDown = false;
        }

        float DpScale
        {
            get
            {
                float dpi = Screen.dpi;
                return dpi > 1f ? Tuning.controls.referenceDpi / dpi : 1f;
            }
        }

#if ENABLE_INPUT_SYSTEM
        void OnEnable() { EnhancedTouchSupport.Enable(); }
        void OnDisable() { EnhancedTouchSupport.Disable(); }
#endif

        void Update()
        {
            var g = Gestures;
            g.Tuning = Tuning.controls;
            float now = Time.unscaledTime;
            float dt = Time.deltaTime;
            float turn = 0f, fwd = 0f;
            if (inputEnabled)
            {
                PollPointers(g, now);
                ReadKeys(ref turn, ref fwd);
            }
            _steer = g.Resolve(turn, fwd, dt, now);
        }

        void Apply(GestureAction a)
        {
            if (a == GestureAction.Jump) _jump = true;
            else if (a == GestureAction.Dive) _dive = true;
            if (a != GestureAction.None) Gesture?.Invoke(a);
        }

        void PointerDown(FallGestures g, int id, Vector2 screen, float now)
        {
            if (IsPointerBlocked != null && IsPointerBlocked(screen)) return;
            g.Down(id, screen * DpScale, now);
        }

#if ENABLE_INPUT_SYSTEM
        void PollPointers(FallGestures g, float now)
        {
            foreach (var t in ETouch.activeTouches)
            {
                int id = t.touchId;
                switch (t.phase)
                {
                    case ETouchPhase.Began: PointerDown(g, id, t.screenPosition, now); break;
                    case ETouchPhase.Moved:
                    case ETouchPhase.Stationary: g.Move(id, t.screenPosition * DpScale); break;
                    case ETouchPhase.Ended: g.Move(id, t.screenPosition * DpScale); Apply(g.Up(id, now)); break;
                    case ETouchPhase.Canceled: g.Cancel(id); break;
                }
            }
            var m = Mouse.current;
            if (m == null) return;
            Vector2 mp = m.position.ReadValue();
            if (m.leftButton.wasPressedThisFrame) { PointerDown(g, MouseId, mp, now); _mouseDown = true; }
            else if (_mouseDown && m.leftButton.isPressed) g.Move(MouseId, mp * DpScale);
            if (_mouseDown && m.leftButton.wasReleasedThisFrame)
            {
                g.Move(MouseId, mp * DpScale);
                Apply(g.Up(MouseId, now));
                _mouseDown = false;
            }
        }

        void ReadKeys(ref float turn, ref float fwd)
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) turn -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) turn += 1f;
            if (k.wKey.isPressed || k.upArrowKey.isPressed) fwd += 1f;
            if (k.sKey.isPressed || k.downArrowKey.isPressed) fwd -= 1f;
            if (k.spaceKey.wasPressedThisFrame) _jump = true;
            if (k.leftShiftKey.wasPressedThisFrame || k.rightShiftKey.wasPressedThisFrame) _dive = true;
            if (k.eKey.wasPressedThisFrame) _grab = true;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        void PollPointers(FallGestures g, float now)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                int id = t.fingerId;
                switch (t.phase)
                {
                    case UnityEngine.TouchPhase.Began: PointerDown(g, id, t.position, now); break;
                    case UnityEngine.TouchPhase.Moved:
                    case UnityEngine.TouchPhase.Stationary: g.Move(id, t.position * DpScale); break;
                    case UnityEngine.TouchPhase.Ended: g.Move(id, t.position * DpScale); Apply(g.Up(id, now)); break;
                    case UnityEngine.TouchPhase.Canceled: g.Cancel(id); break;
                }
            }
            if (Input.touchCount > 0) return;   // pas de souris simulée par-dessus le tactile
            Vector2 mp = Input.mousePosition;
            if (Input.GetMouseButtonDown(0)) { PointerDown(g, MouseId, mp, now); _mouseDown = true; }
            else if (_mouseDown && Input.GetMouseButton(0)) g.Move(MouseId, mp * DpScale);
            if (_mouseDown && Input.GetMouseButtonUp(0))
            {
                g.Move(MouseId, mp * DpScale);
                Apply(g.Up(MouseId, now));
                _mouseDown = false;
            }
        }

        void ReadKeys(ref float turn, ref float fwd)
        {
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) turn -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) turn += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) fwd += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) fwd -= 1f;
            if (Input.GetKeyDown(KeyCode.Space)) _jump = true;
            if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift)) _dive = true;
            if (Input.GetKeyDown(KeyCode.E)) _grab = true;
        }
#else
        void PollPointers(FallGestures g, float now) { }
        void ReadKeys(ref float turn, ref float fwd) { }
#endif
    }
}
