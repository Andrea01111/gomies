// ============================================================
// GOMIES — Sorts · HUD de validation (IMGUI), en attendant le vrai HUD.
// Jauge d'énergie des deux camps, 4 boutons (ou touches 1-4), niveau
// effectif de chaque carte. Pas du gameplay : à retirer du build final.
// ============================================================
using Gomies.Core;
using UnityEngine;

namespace Gomies.Spells
{
    [RequireComponent(typeof(SpellSystem))]
    public sealed class SpellDebugHud : MonoBehaviour
    {
        [SerializeField] bool showAi = true;

        SpellSystem _sys;
        string _last = "";
        GUIStyle _btn, _lbl;

        void Awake() => _sys = GetComponent<SpellSystem>();
        void OnEnable() => _sys.SpellCastDetailed += OnCast;
        void OnDisable() => _sys.SpellCastDetailed -= OnCast;

        void OnCast(SpellCastInfo i)
        {
            var name = i.Spell.Card?.Name.ToUpperInvariant() ?? i.Spell.CardId;
            _last = (i.Owner == Owner.You ? name + " !" : "IA : " + name) + "  " + i.Params;
        }

        void Update()
        {
            if (!_sys.Running) return;
            for (int s = 0; s < _sys.SlotCount && s < 9; s++)
                if (KeyDown(s)) _sys.TryCast(Owner.You, s);
        }

#if ENABLE_INPUT_SYSTEM
        static bool KeyDown(int slot)
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            return kb != null && kb[UnityEngine.InputSystem.Key.Digit1 + slot].wasPressedThisFrame;
        }
#else
        static bool KeyDown(int slot) => Input.GetKeyDown(KeyCode.Alpha1 + slot);
#endif

        void OnGUI()
        {
            float u = Mathf.Max(1f, Screen.height / 900f);
            _btn ??= new GUIStyle(GUI.skin.button) { wordWrap = true };
            _lbl ??= new GUIStyle(GUI.skin.label);
            _btn.fontSize = Mathf.RoundToInt(13 * u);
            _lbl.fontSize = Mathf.RoundToInt(14 * u);

            float w = Screen.width, pad = 8 * u, bh = 70 * u;
            float y = Screen.height - bh - 40 * u;

            if (!_sys.Running)
            {
                if (GUI.Button(new Rect(pad, y, 220 * u, 44 * u), "Démarrer une partie (sorts)", _btn)) _sys.BeginMatch();
                return;
            }

            Bar(new Rect(pad, y - 26 * u, w - 2 * pad, 18 * u), Owner.You, new Color(0.21f, 0.88f, 1f));
            if (showAi) Bar(new Rect(pad, pad, w - 2 * pad, 14 * u), Owner.Ai, new Color(1f, 0.44f, 0.71f));

            int n = _sys.SlotCount;
            float bw = (w - pad * (n + 1)) / n;
            for (int s = 0; s < n; s++)
            {
                var id = _sys.CardIdAt(Owner.You, s);
                var card = SpellBook.CardOf(id);
                float cd = _sys.CooldownLeft(Owner.You, s);
                string label = $"{card?.Icon} {card?.Name}\n{_sys.Cost(Owner.You, s)} ⚡  x{_sys.Power(Owner.You, s):0.00}"
                               + (cd > 0f ? $"\n{cd:0.0}s" : "");
                GUI.enabled = _sys.CanCast(Owner.You, s);
                if (GUI.Button(new Rect(pad + s * (bw + pad), y, bw, bh), label, _btn)) _sys.TryCast(Owner.You, s);
            }
            GUI.enabled = true;
            if (_last.Length > 0) GUI.Label(new Rect(pad, y - 54 * u, w - 2 * pad, 24 * u), _last, _lbl);
        }

        void Bar(Rect r, Owner o, Color c)
        {
            float f = _sys.MaxEnergy > 0f ? Mathf.Clamp01(_sys.Energy(o) / _sys.MaxEnergy) : 0f;
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * f, r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x + 4, r.y - 3, r.width, r.height + 6), $"{(o == Owner.You ? "Toi" : "IA")} {_sys.Energy(o):0}", _lbl);
        }
    }
}
