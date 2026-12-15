// ============================================================
// GOMIES — FallGestures : commandes 1 doigt de la CHUTE, en C# pur
// (portage de js/controls.js). Temps et positions injectés : aucune
// dépendance à l'Input System, testable en EditMode.
//
//   - TAP (doigt court, quasi immobile)   = saut
//   - double tap                           = plongeon
//   - SLIDE GAUCHE/DROITE                  = le Gomie TOURNE (cap),
//                                            la caméra suit derrière lui
//   - SLIDE HAUT/BAS                       = SEULE la caméra s'incline
//   - doigt maintenu (ou slide horizontal) = le Gomie avance devant lui
//
// Un geste est verrouillé sur un axe dès qu'il dépasse le seuil : un
// slide vertical ne fait jamais tourner le Gomie, et inversement.
// Positions en points « dp » (px écran × referenceDpi / dpi), y vers le
// HAUT (repère écran Unity). Cap en convention ICameraTarget : glisser
// à droite = tourner à droite = cap CROISSANT (repère main gauche).
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace Gomies.Character
{
    public enum GestureAction { None, Jump, Dive }

    public sealed class FallGestures
    {
        sealed class Touch
        {
            public Vector2 p0, p;
            public float t0;
            public char axis;   // '\0' | 'h' | 'v'
            public float moved;
        }

        readonly Dictionary<int, Touch> _g = new Dictionary<int, Touch>();
        float _lastTap = -10f;
        ControlsTuning _c;

        /// <summary>Cap (rad). 0 = face à -Z (dos à la caméra).</summary>
        public float Heading;
        /// <summary>Inclinaison caméra (rad), sens du prototype : slide vers le bas = positif.</summary>
        public float CamPitch;

        public FallGestures(ControlsTuning c) { _c = c; }

        public ControlsTuning Tuning { get => _c; set => _c = value; }
        public int ActiveCount => _g.Count;

        public void Reset()
        {
            Heading = 0f;
            CamPitch = 0f;
            _g.Clear();
        }

        public void Down(int id, Vector2 dp, float time)
        {
            _g[id] = new Touch { p0 = dp, p = dp, t0 = time, axis = '\0', moved = 0f };
        }

        /// <returns>true si le geste était suivi.</returns>
        public bool Move(int id, Vector2 dp)
        {
            if (!_g.TryGetValue(id, out var p)) return false;
            Vector2 d = dp - p.p;
            p.p = dp;
            p.moved = Mathf.Max(p.moved, (dp - p.p0).magnitude);
            if (p.axis == '\0' && p.moved > _c.slop)
            {
                Vector2 tot = dp - p.p0;
                p.axis = Mathf.Abs(tot.x) >= Mathf.Abs(tot.y) ? 'h' : 'v';
            }
            if (p.axis == 'h')
                Heading = GomieMotor.WrapAngle(Heading + d.x * _c.turnPerPx);
            else if (p.axis == 'v')
                // y écran Unity vers le haut : le « dy » du prototype (vers le bas) vaut -d.y
                CamPitch = Mathf.Clamp(CamPitch - d.y * _c.pitchPerPx, -_c.pitchMax, _c.pitchMax);
            return true;
        }

        /// <summary>Fin d'un geste : renvoie l'action déclenchée (tap = saut, 2 taps = plongeon).</summary>
        public GestureAction Up(int id, float time)
        {
            if (!_g.TryGetValue(id, out var p)) return GestureAction.None;
            _g.Remove(id);
            float held = time - p.t0;
            if (p.axis != '\0' || p.moved > _c.slop || held > _c.tapMax) return GestureAction.None;
            if (time - _lastTap < _c.doubleTap)
            {
                _lastTap = -10f;
                return GestureAction.Dive;
            }
            _lastTap = time;
            return GestureAction.Jump;
        }

        public void Cancel(int id) => _g.Remove(id);

        /// <summary>Intention d'avancer au doigt (0 ou 1).</summary>
        public float ForwardTouch(float time)
        {
            foreach (var p in _g.Values)
            {
                if (p.axis == 'v') continue;   // caméra seulement
                if (p.axis == 'h' || time - p.t0 > _c.holdToGo) return 1f;
            }
            return 0f;
        }

        /// <summary>
        /// Combine clavier + doigts. turnKeys : +1 = droite, -1 = gauche ;
        /// fwdKeys : +1 avance, -1 recule. Renvoie l'entrée MONDE (x = X, y = Z).
        /// </summary>
        public Vector2 Resolve(float turnKeys, float fwdKeys, float dt, float time)
        {
            Heading = GomieMotor.WrapAngle(Heading + turnKeys * _c.keyTurnSpeed * dt);
            float fwd = fwdKeys;
            if (fwd == 0f) fwd = ForwardTouch(time);
            if (fwd == 0f) return Vector2.zero;
            float s = fwd * _c.forward;
            Vector3 f = GomieMotor.Forward(Heading);
            return new Vector2(f.x * s, f.z * s);
        }
    }
}
