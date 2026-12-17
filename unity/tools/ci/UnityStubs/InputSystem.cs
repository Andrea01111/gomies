// Surface MINIMALE de com.unity.inputsystem utilisée par Gomies, pour compiler hors éditeur
// (tools/ci/ci.py compile). Corps vides : rien n'est exécuté. Ajouter ici une API au besoin.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.InputSystem
{
    public enum Key
    {
        None, Space, Enter, Tab, Backquote, Quote, Semicolon, Comma, Period, Slash, Backslash, LeftBracket, RightBracket,
        Minus, Equals, A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
        Digit1, Digit2, Digit3, Digit4, Digit5, Digit6, Digit7, Digit8, Digit9, Digit0,
        LeftShift, RightShift, LeftAlt, RightAlt, LeftCtrl, RightCtrl, LeftMeta, RightMeta, ContextMenu, Escape,
        LeftArrow, RightArrow, UpArrow, DownArrow, Backspace,
    }

    public enum TouchPhase { None, Began, Moved, Ended, Canceled, Stationary }

    public abstract class InputControl { public string name => null; }
    public abstract class InputControl<T> : InputControl where T : struct { public T ReadValue() => default; }

    public class ButtonControl : InputControl<float>
    {
        public bool isPressed => false;
        public bool wasPressedThisFrame => false;
        public bool wasReleasedThisFrame => false;
    }
    public class KeyControl : ButtonControl { public Key keyCode => Key.None; }
    public class Vector2Control : InputControl<Vector2> { }
    public class TouchControl : InputControl<Vector2>
    {
        public ButtonControl press => null;
        public Vector2Control position => null;
        public Vector2Control delta => null;
    }

    public class InputDevice : InputControl { public static InputDevice current => null; }
    public class Pointer : InputDevice
    {
        public static new Pointer current => null;
        public Vector2Control position => null;
        public Vector2Control delta => null;
        public ButtonControl press => null;
    }
    public class Mouse : Pointer
    {
        public static new Mouse current => null;
        public ButtonControl leftButton => null;
        public ButtonControl rightButton => null;
        public Vector2Control scroll => null;
    }
    public class Touchscreen : Pointer
    {
        public static new Touchscreen current => null;
        public TouchControl primaryTouch => null;
        public IReadOnlyList<TouchControl> touches => null;
    }
    public class Keyboard : InputDevice
    {
        public static new Keyboard current => null;
        public KeyControl this[Key key] => null;
        public KeyControl anyKey => null;
        public KeyControl spaceKey => null;
        public KeyControl enterKey => null;
        public KeyControl escapeKey => null;
        public KeyControl tabKey => null;
        public KeyControl backspaceKey => null;
        public KeyControl leftShiftKey => null;
        public KeyControl rightShiftKey => null;
        public KeyControl leftCtrlKey => null;
        public KeyControl rightCtrlKey => null;
        public KeyControl leftArrowKey => null;
        public KeyControl rightArrowKey => null;
        public KeyControl upArrowKey => null;
        public KeyControl downArrowKey => null;
        public KeyControl aKey => null;
        public KeyControl bKey => null;
        public KeyControl cKey => null;
        public KeyControl dKey => null;
        public KeyControl eKey => null;
        public KeyControl fKey => null;
        public KeyControl gKey => null;
        public KeyControl hKey => null;
        public KeyControl iKey => null;
        public KeyControl jKey => null;
        public KeyControl kKey => null;
        public KeyControl lKey => null;
        public KeyControl mKey => null;
        public KeyControl nKey => null;
        public KeyControl oKey => null;
        public KeyControl pKey => null;
        public KeyControl qKey => null;
        public KeyControl rKey => null;
        public KeyControl sKey => null;
        public KeyControl tKey => null;
        public KeyControl uKey => null;
        public KeyControl vKey => null;
        public KeyControl wKey => null;
        public KeyControl xKey => null;
        public KeyControl yKey => null;
        public KeyControl zKey => null;
        public KeyControl f1Key => null;
        public KeyControl f2Key => null;
        public KeyControl f3Key => null;
        public KeyControl f4Key => null;
        public KeyControl digit0Key => null;
        public KeyControl digit1Key => null;
        public KeyControl digit2Key => null;
        public KeyControl digit3Key => null;
        public KeyControl digit4Key => null;
        public KeyControl digit5Key => null;
        public KeyControl digit6Key => null;
        public KeyControl digit7Key => null;
        public KeyControl digit8Key => null;
        public KeyControl digit9Key => null;
    }
    public class Gamepad : InputDevice { public static new Gamepad current => null; }
}

namespace UnityEngine.InputSystem.EnhancedTouch
{
    public static class EnhancedTouchSupport
    {
        public static bool enabled => false;
        public static void Enable() { }
        public static void Disable() { }
    }

    public struct Touch
    {
        public static IReadOnlyList<Touch> activeTouches => Array.Empty<Touch>();
        public int touchId => 0;
        public UnityEngine.InputSystem.TouchPhase phase => default;
        public Vector2 screenPosition => default;
        public Vector2 startScreenPosition => default;
        public Vector2 delta => default;
        public bool isInProgress => false;
    }
}

namespace UnityEngine.InputSystem.UI
{
    public class InputSystemUIInputModule : UnityEngine.EventSystems.BaseInputModule { }
}
