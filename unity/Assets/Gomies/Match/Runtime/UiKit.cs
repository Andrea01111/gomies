// ============================================================
// GOMIES — Petit kit uGUI construit par code (pas de prefab : le
// projet se monte sans éditeur). Panneaux arrondis générés, textes
// avec contour façon bonbon, boutons qui rebondissent.
// ============================================================
using System;
using Gomies.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gomies.Match
{
    public static class UiKit
    {
        static Font _font;
        static Sprite _rounded, _pill;

        public static Font Font => _font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static readonly Color Ink = Palette.Ink;
        public static readonly Color Cream = Palette.Cream;
        public static readonly Color Shade = new Color(0.10f, 0.06f, 0.18f, 0.78f);
        public static readonly Color Card = new Color(1f, 1f, 1f, 0.94f);

        /// <summary>Rectangle arrondi blanc 9-slice (rayon 24 px), généré une fois.</summary>
        public static Sprite Rounded => _rounded ??= MakeRounded(64, 24);
        public static Sprite Pill => _pill ??= MakeRounded(64, 31);

        static Sprite MakeRounded(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            int b = radius + 2;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Stretch(this RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        /// <summary>Ancre en fractions d'écran (0..1) + marge en px de référence.</summary>
        public static RectTransform Place(this RectTransform rt, float xMin, float yMin, float xMax, float yMax, float pad = 0f)
        {
            rt.anchorMin = new Vector2(xMin, yMin); rt.anchorMax = new Vector2(xMax, yMax);
            rt.offsetMin = new Vector2(pad, pad); rt.offsetMax = new Vector2(-pad, -pad);
            return rt;
        }

        public static Image Panel(Transform parent, string name, Color color, Sprite sprite = null)
        {
            var img = Rect(parent, name).gameObject.AddComponent<Image>();
            img.color = color;
            img.sprite = sprite ?? Rounded;
            img.type = Image.Type.Sliced;
            img.raycastTarget = true;
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter, bool outline = true)
        {
            var t = Rect(parent, "Text").gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            if (outline)
            {
                var o = t.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.85f);
                o.effectDistance = new Vector2(Mathf.Max(2f, size / 18f), -Mathf.Max(2f, size / 18f));
            }
            return t;
        }

        public static Button Button(Transform parent, string text, Color color, Action onClick, int fontSize = 44)
        {
            var img = Panel(parent, "Button · " + text, color, Pill);
            var shadow = img.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(0f, -8f);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.highlightedColor = new Color(1.08f, 1.08f, 1.08f);
            cb.pressedColor = new Color(0.82f, 0.82f, 0.82f);
            cb.disabledColor = new Color(0.55f, 0.55f, 0.6f, 0.7f);
            b.colors = cb;
            b.onClick.AddListener(() => { GameFeedback.RaiseUi(UiSound.Tap); onClick?.Invoke(); });
            img.gameObject.AddComponent<Squish>();
            var label = Label(img.transform, text, fontSize, Color.white);
            label.rectTransform.Stretch(8f);
            return b;
        }

        public static Text Caption(this Button b) => b.GetComponentInChildren<Text>();

        public static VerticalLayoutGroup Column(RectTransform rt, float spacing, int pad = 0)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(pad, pad, pad, pad);
            v.childAlignment = TextAnchor.MiddleCenter;
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup Row(RectTransform rt, float spacing)
        {
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            return h;
        }

        public static T Height<T>(this T c, float h) where T : Component
        {
            var le = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = h; le.minHeight = h;
            return c;
        }

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>Petit rebond au toucher (temps réel : marche en pause).</summary>
        sealed class Squish : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            float _target = 1f, _s = 1f;
            public void OnPointerDown(PointerEventData e) => _target = 0.93f;
            public void OnPointerUp(PointerEventData e) => _target = 1f;
            public void OnPointerExit(PointerEventData e) => _target = 1f;
            void Update()
            {
                _s = Mathf.Lerp(_s, _target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 22f));
                transform.localScale = new Vector3(_s, _s, 1f);
            }
        }
    }
}
