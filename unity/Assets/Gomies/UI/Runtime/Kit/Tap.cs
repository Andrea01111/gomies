using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// Tap tactile SANS capture du pointeur : on peut faire défiler une liste en partant
    /// d'un bouton (un glissé de plus de MaxMove annule le tap). Retour visuel : léger
    /// rétrécissement, ou callback `pressed` pour un rendu sur mesure.
    /// </summary>
    public sealed class TapManipulator : PointerManipulator
    {
        const float MaxMove = 28f;

        readonly Action _onTap;
        readonly bool _scale;
        readonly Action<bool> _pressed;
        int _pointer = -1;
        Vector2 _start;

        /// <summary>Appelé avant chaque tap (son, vibration…). Branché par MetaUI.</summary>
        public static Action Feedback;

        public TapManipulator(Action onTap, bool pressScale = true, Action<bool> pressed = null)
        {
            _onTap = onTap;
            _scale = pressScale;
            _pressed = pressed;
        }

        protected override void RegisterCallbacksOnTarget()
        {
            target.RegisterCallback<PointerDownEvent>(OnDown, TrickleDown.TrickleDown);
            target.RegisterCallback<PointerMoveEvent>(OnMove, TrickleDown.TrickleDown);
            target.RegisterCallback<PointerUpEvent>(OnUp, TrickleDown.TrickleDown);
            target.RegisterCallback<PointerLeaveEvent>(OnLeave);
            target.RegisterCallback<PointerCancelEvent>(OnCancel);
        }

        protected override void UnregisterCallbacksFromTarget()
        {
            target.UnregisterCallback<PointerDownEvent>(OnDown, TrickleDown.TrickleDown);
            target.UnregisterCallback<PointerMoveEvent>(OnMove, TrickleDown.TrickleDown);
            target.UnregisterCallback<PointerUpEvent>(OnUp, TrickleDown.TrickleDown);
            target.UnregisterCallback<PointerLeaveEvent>(OnLeave);
            target.UnregisterCallback<PointerCancelEvent>(OnCancel);
        }

        void OnDown(PointerDownEvent e)
        {
            if (_pointer != -1 || !e.isPrimary || !target.enabledInHierarchy) return;
            if (e.pointerType == UnityEngine.UIElements.PointerType.mouse && e.button != 0) return;
            _pointer = e.pointerId;
            _start = e.position;
            SetPressed(true);
        }

        void OnMove(PointerMoveEvent e)
        {
            if (e.pointerId != _pointer) return;
            if (((Vector2)e.position - _start).sqrMagnitude > MaxMove * MaxMove) Cancel();
        }

        void OnUp(PointerUpEvent e)
        {
            if (e.pointerId != _pointer) return;
            bool ok = ((Vector2)e.position - _start).sqrMagnitude <= MaxMove * MaxMove;
            Cancel();
            if (!ok || !target.enabledInHierarchy) return;
            Feedback?.Invoke();
            _onTap?.Invoke();
        }

        void OnLeave(PointerLeaveEvent e)
        {
            if (e.pointerId == _pointer) Cancel();
        }

        void OnCancel(PointerCancelEvent e)
        {
            if (e.pointerId == _pointer) Cancel();
        }

        void Cancel()
        {
            if (_pointer == -1) return;
            _pointer = -1;
            SetPressed(false);
        }

        void SetPressed(bool on)
        {
            if (_pressed != null) _pressed(on);
            else if (_scale) target.style.scale = new Scale(on ? new Vector3(0.94f, 0.94f, 1f) : Vector3.one);
        }
    }
}
