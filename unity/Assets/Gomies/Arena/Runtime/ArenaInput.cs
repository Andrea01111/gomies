// ============================================================
// GOMIES — Arène · glisser-fusionner au doigt (main.js _onPointer*).
// Appuyer sur un de SES Gomies le saisit, glisser le déplace dans la
// cuvette, RELÂCHER sur un Gomie identique du même camp = FUSION.
// Aide au doigt : si le relâché tombe à côté, le jumeau le plus proche
// du Gomie glissé (au contact) est pris comme cible.
// À activer pendant la phase Arena (le module Fall garde le doigt en chute).
// ============================================================
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Gomies.Arena
{
    public sealed class ArenaInput : MonoBehaviour
    {
        [SerializeField] ArenaSimBehaviour arena;
        [SerializeField] Camera cam;
        [SerializeField] Owner player = Owner.You;
        [Tooltip("Distance max (u) entre le doigt et un Gomie pour le saisir quand le rayon le rate.")]
        [SerializeField] float pickAssist = 2.2f;

        public bool Dragging => arena != null && arena.Rules.Dragged != null;

        bool _down;
        readonly RaycastHit[] _hits = new RaycastHit[16];

        void Awake()
        {
            if (arena == null) arena = GetComponent<ArenaSimBehaviour>();
            if (arena == null) arena = ArenaSimBehaviour.Instance;
        }

        void Update()
        {
            if (arena == null || arena.Rules == null) return;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            if (!ReadPointer(out var pos, out bool pressed, out bool held, out bool released)) return;

            if (pressed) { _down = true; Begin(pos); }
            else if (held && _down) Move(pos);
            if (released && _down) { _down = false; End(pos); }
        }

        static bool ReadPointer(out Vector2 pos, out bool pressed, out bool held, out bool released)
        {
#if ENABLE_INPUT_SYSTEM
            var p = Pointer.current;
            if (p == null) { pos = default; pressed = held = released = false; return false; }
            pos = p.position.ReadValue();
            pressed = p.press.wasPressedThisFrame;
            held = p.press.isPressed;
            released = p.press.wasReleasedThisFrame;
            return true;
#else
            pos = Input.mousePosition;
            pressed = Input.GetMouseButtonDown(0);
            held = Input.GetMouseButton(0);
            released = Input.GetMouseButtonUp(0);
            return true;
#endif
        }

        ArenaGomie PickAt(Vector2 screen, ArenaGomie exclude)
        {
            var ray = cam.ScreenPointToRay(screen);
            int n = Physics.RaycastNonAlloc(ray, _hits, 200f, 1 << Layers.Gomie, QueryTriggerInteraction.Ignore);
            ArenaGomie best = null;
            float bd = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (!arena.TryGetArenaGomie(_hits[i].collider, out var g)) continue;
                if (g == exclude || g.Owner != player || g.IsParasite) continue;
                if (_hits[i].distance < bd) { bd = _hits[i].distance; best = g; }
            }
            if (best == null && Floor(screen, out var w))
            {
                var o = arena.transform.position;
                var s = arena.Rules.ClosestTo(player, w.x - o.x, w.z - o.z, pickAssist);
                var g = s != null ? s.Handle as ArenaGomie : null;
                if (g != exclude) best = g;
            }
            return best;
        }

        // point du sol (plan horizontal de l'arène) sous le doigt
        bool Floor(Vector2 screen, out Vector3 world)
        {
            var ray = cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, arena.transform.position);
            if (plane.Raycast(ray, out float t)) { world = ray.GetPoint(t); return true; }
            world = default;
            return false;
        }

        void Begin(Vector2 screen)
        {
            var g = PickAt(screen, null);
            if (g == null) return;
            arena.Rules.DragStart(g.State);
            arena.NetDragStart(g.State);
        }

        void Move(Vector2 screen)
        {
            if (!Dragging || !Floor(screen, out var w)) return;
            var o = arena.transform.position;
            arena.Rules.DragMove(w.x - o.x, w.z - o.z);
            arena.NetDragMove(w.x - o.x, w.z - o.z);
        }

        void End(Vector2 screen)
        {
            var dragged = arena.Rules.Dragged;
            if (dragged == null) return;
            var target = PickAt(screen, dragged.Handle as ArenaGomie);
            GomieState t = target != null ? target.State : null;
            if (t == null || t.Tier != dragged.Tier) t = TwinInContact(dragged) ?? t;
            if (arena.Replica)
            {
                // duel en ligne (invité) : la fusion se joue chez l'hôte, pas dans la réplique
                arena.Rules.DragEnd(null);
                arena.NetDragEnd(dragged, t);
                return;
            }
            arena.Rules.DragEnd(t);
        }

        // jumeau (même camp, même palier) au contact du Gomie glissé
        GomieState TwinInContact(GomieState d)
        {
            GomieState best = null;
            float bd = float.MaxValue;
            foreach (var g in arena.Rules.Gomies)
            {
                if (g == d || g.Dead || g.Parasite || g.Owner != d.Owner || g.Tier != d.Tier) continue;
                float dist = ArenaMath.Hypot(g.Position.x - d.Position.x, g.Position.z - d.Position.z);
                float reach = (g.R + d.R) * 0.75f;
                if (dist < reach && dist < bd) { bd = dist; best = g; }
            }
            return best;
        }

        void OnDisable()
        {
            _down = false;
            if (arena != null && arena.Rules != null) arena.Rules.DragEnd(null);
        }
    }
}
