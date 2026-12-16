// Entrée clavier de remplacement (le thread personnage fournit les gestes
// tactiles). Q/D ou ←/→ : cap · Z/W ou ↑ : avancer · Espace : saut ·
// Maj : plongeon · E : attraper. Pilotage relatif au cap (caméra derrière).
using Gomies.Core;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Gomies.Fall
{
    public class FallKeyboardInput : MonoBehaviour, IFallInput
    {
        public float turnSpeed = 2.8f;     // CFG.controls.keyTurnSpeed
        public float forward = 0.8f;       // CFG.controls.forward
        float _heading;
        bool _jump, _dive, _grab;
        Vector2 _steer;

        public Vector2 Steer => _steer;
        public float Heading => _heading;
        public bool ConsumeJump(out float charge) { charge = 0f; bool j = _jump; _jump = false; return j; }
        public bool ConsumeDive() { bool d = _dive; _dive = false; return d; }
        public bool ConsumeGrab() { bool g = _grab; _grab = false; return g; }

        void Update()
        {
            float turn = 0f, fwd = 0f;
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return;
            if (k.leftArrowKey.isPressed || k.aKey.isPressed) turn -= 1f;
            if (k.rightArrowKey.isPressed || k.dKey.isPressed) turn += 1f;
            if (k.upArrowKey.isPressed || k.wKey.isPressed) fwd += 1f;
            if (k.downArrowKey.isPressed || k.sKey.isPressed) fwd -= 1f;
            if (k.spaceKey.wasPressedThisFrame) _jump = true;
            if (k.leftShiftKey.wasPressedThisFrame) _dive = true;
            if (k.eKey.wasPressedThisFrame) _grab = true;
#elif ENABLE_LEGACY_INPUT_MANAGER
            turn = Input.GetAxisRaw("Horizontal");
            fwd = Input.GetAxisRaw("Vertical");
            if (Input.GetKeyDown(KeyCode.Space)) _jump = true;
            if (Input.GetKeyDown(KeyCode.LeftShift)) _dive = true;
            if (Input.GetKeyDown(KeyCode.E)) _grab = true;
#endif
            // cap : d(avant)/d(cap) = droite de la caméra, donc droite = cap croissant
            _heading += turn * turnSpeed * Time.deltaTime;
            // avant = direction du cap (heading 0 = vers -Z)
            var dir = new Vector2(-Mathf.Sin(_heading), -Mathf.Cos(_heading));
            _steer = dir * (fwd * forward);
        }
    }
}
