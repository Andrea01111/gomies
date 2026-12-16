using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// Raccourcis de style en chaîne (`new VisualElement().Row().Pad(20).Bg(c)`).
    /// Toute l'interface est construite en C# (pas d'UXML/USS) : un seul endroit à lire,
    /// et le compilateur vérifie tout.
    /// </summary>
    public static class Ui
    {
        // ------------------------------------------------------------------ mise en page
        public static T Row<T>(this T e, Justify j = Justify.FlexStart, Align a = Align.Center) where T : VisualElement
        {
            e.style.flexDirection = FlexDirection.Row;
            e.style.justifyContent = j;
            e.style.alignItems = a;
            return e;
        }

        public static T Col<T>(this T e, Justify j = Justify.FlexStart, Align a = Align.Stretch) where T : VisualElement
        {
            e.style.flexDirection = FlexDirection.Column;
            e.style.justifyContent = j;
            e.style.alignItems = a;
            return e;
        }

        public static T Wrap<T>(this T e) where T : VisualElement { e.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap; return e; }
        public static T Grow<T>(this T e, float g = 1f) where T : VisualElement { e.style.flexGrow = g; e.style.flexShrink = 1; e.style.flexBasis = 0; return e; }
        public static T NoShrink<T>(this T e) where T : VisualElement { e.style.flexShrink = 0; return e; }
        public static T W<T>(this T e, float w) where T : VisualElement { e.style.width = w; return e; }
        public static T H<T>(this T e, float h) where T : VisualElement { e.style.height = h; return e; }
        public static T WPct<T>(this T e, float pct) where T : VisualElement { e.style.width = Length.Percent(pct); return e; }
        public static T HPct<T>(this T e, float pct) where T : VisualElement { e.style.height = Length.Percent(pct); return e; }
        public static T Size<T>(this T e, float w, float h) where T : VisualElement { e.style.width = w; e.style.height = h; return e; }
        public static T MinH<T>(this T e, float h) where T : VisualElement { e.style.minHeight = h; return e; }
        public static T SelfCenter<T>(this T e) where T : VisualElement { e.style.alignSelf = Align.Center; return e; }

        public static T Pad<T>(this T e, float all) where T : VisualElement => e.Pad(all, all, all, all);
        public static T Pad<T>(this T e, float v, float h) where T : VisualElement => e.Pad(v, h, v, h);
        public static T Pad<T>(this T e, float t, float r, float b, float l) where T : VisualElement
        {
            e.style.paddingTop = t; e.style.paddingRight = r; e.style.paddingBottom = b; e.style.paddingLeft = l;
            return e;
        }

        public static T Mar<T>(this T e, float all) where T : VisualElement => e.Mar(all, all, all, all);
        public static T Mar<T>(this T e, float v, float h) where T : VisualElement => e.Mar(v, h, v, h);
        public static T Mar<T>(this T e, float t, float r, float b, float l) where T : VisualElement
        {
            e.style.marginTop = t; e.style.marginRight = r; e.style.marginBottom = b; e.style.marginLeft = l;
            return e;
        }

        public static T Abs<T>(this T e, float? left = null, float? top = null, float? right = null, float? bottom = null) where T : VisualElement
        {
            e.style.position = Position.Absolute;
            if (left.HasValue) e.style.left = left.Value;
            if (top.HasValue) e.style.top = top.Value;
            if (right.HasValue) e.style.right = right.Value;
            if (bottom.HasValue) e.style.bottom = bottom.Value;
            return e;
        }

        /// <summary>Remplit le parent (position absolue sur les 4 bords).</summary>
        public static T Fill<T>(this T e) where T : VisualElement => e.Abs(0, 0, 0, 0);

        public static T Center<T>(this T e) where T : VisualElement
        {
            e.style.justifyContent = Justify.Center;
            e.style.alignItems = Align.Center;
            return e;
        }

        // ------------------------------------------------------------------ apparence
        public static T Bg<T>(this T e, Color c) where T : VisualElement { e.style.backgroundColor = c; return e; }

        public static T BgGrad<T>(this T e, Color top, Color bottom) where T : VisualElement
        {
            e.style.backgroundImage = new StyleBackground(UiTheme.Vertical(top, bottom));
            return e;
        }

        public static T BgGrad<T>(this T e, Color top, Color mid, Color bottom) where T : VisualElement
        {
            e.style.backgroundImage = new StyleBackground(UiTheme.Vertical(top, mid, bottom));
            return e;
        }

        public static T Radius<T>(this T e, float r) where T : VisualElement
        {
            e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
            return e;
        }

        public static T Border<T>(this T e, float w, Color c) where T : VisualElement
        {
            e.style.borderTopWidth = w; e.style.borderRightWidth = w; e.style.borderBottomWidth = w; e.style.borderLeftWidth = w;
            e.style.borderTopColor = c; e.style.borderRightColor = c; e.style.borderBottomColor = c; e.style.borderLeftColor = c;
            return e;
        }

        /// <summary>Relief « bouton de jeu » : bord inférieur épais plus sombre.</summary>
        public static T Lip<T>(this T e, float w, Color c) where T : VisualElement
        {
            e.style.borderBottomWidth = w;
            e.style.borderBottomColor = c;
            return e;
        }

        public static T Opacity<T>(this T e, float a) where T : VisualElement { e.style.opacity = a; return e; }
        public static T Clip<T>(this T e) where T : VisualElement { e.style.overflow = Overflow.Hidden; return e; }
        public static T NoPick<T>(this T e) where T : VisualElement { e.pickingMode = PickingMode.Ignore; return e; }

        public static T Show<T>(this T e, bool visible) where T : VisualElement
        {
            e.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            return e;
        }

        public static T With<T>(this T e, params VisualElement[] children) where T : VisualElement
        {
            foreach (var c in children) if (c != null) e.Add(c);
            return e;
        }

        public static T Tap<T>(this T e, Action onTap, bool pressScale = true) where T : VisualElement
        {
            e.AddManipulator(new TapManipulator(onTap, pressScale));
            return e;
        }

        // ------------------------------------------------------------------ texte
        public static Label Text(string text, float size, Color? color = null, bool outline = true, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            size *= UiTheme.TextScale;
            l.style.fontSize = size;
            l.style.color = color ?? UiTheme.Text;
            l.style.unityTextAlign = align;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginTop = 0; l.style.marginBottom = 0; l.style.marginLeft = 0; l.style.marginRight = 0;
            l.style.paddingTop = 0; l.style.paddingBottom = 0; l.style.paddingLeft = 0; l.style.paddingRight = 0;
            if (outline) l.Outlined(size);
            return l;
        }

        /// <summary>Contour sombre + ombre portée (lisibilité sur le ciel).</summary>
        public static Label Outlined(this Label l, float size)
        {
            l.style.unityTextOutlineWidth = Mathf.Clamp(size * 0.06f, 1.5f, 6f);
            l.style.unityTextOutlineColor = UiTheme.Outline;
            l.style.textShadow = new TextShadow
            {
                offset = new Vector2(0f, Mathf.Clamp(size * 0.08f, 2f, 8f)),
                blurRadius = 0f,
                color = new Color(0.1f, 0.08f, 0.2f, 0.55f),
            };
            return l;
        }

        public static Label Plain(this Label l)
        {
            l.style.unityTextOutlineWidth = 0f;
            l.style.textShadow = new TextShadow { color = Color.clear };
            return l;
        }

        public static Label Title(string text, float size = UiTheme.FontL) =>
            Text(text, size, UiTheme.Text, true, TextAnchor.MiddleLeft);

        // ------------------------------------------------------------------ blocs
        public static VisualElement Panel(Color? bg = null, float radius = UiTheme.Radius) =>
            new VisualElement().Bg(bg ?? UiTheme.Panel).Radius(radius).Pad(28);

        /// <summary>Gros bouton de jeu : face en dégradé, relief dessous, texte contouré.</summary>
        public static VisualElement Button(string text, Color top, Color bottom, Color lip, Action onTap, float fontSize = UiTheme.FontL,
            IconKind icon = IconKind.None, Color? textColor = null)
        {
            var b = new VisualElement().Row(Justify.Center).BgGrad(top, bottom).Radius(34).Lip(12, lip).Pad(16, 40, 16, 40);
            if (icon != IconKind.None) b.Add(new Icon(icon, fontSize * 1.3f).Mar(0, 18, 0, 0));
            var l = Text(text, fontSize, textColor ?? UiTheme.Text);
            l.name = "label";
            b.Add(l);
            b.AddManipulator(new TapManipulator(onTap, true, pressed =>
            {
                b.style.translate = new Translate(0, pressed ? 8 : 0, 0);
                b.style.borderBottomWidth = pressed ? 4 : 12;
            }));
            return b;
        }

        public static VisualElement GoldButton(string text, Action onTap, float fontSize = UiTheme.FontL, IconKind icon = IconKind.None) =>
            Button(text, UiTheme.GoldTop, UiTheme.GoldBottom, UiTheme.GoldLip, onTap, fontSize, icon, UiTheme.Ink).NoOutlineLabel();

        public static VisualElement GreenButton(string text, Action onTap, float fontSize = UiTheme.FontL, IconKind icon = IconKind.None) =>
            Button(text, UiTheme.GreenTop, UiTheme.GreenBottom, UiTheme.GreenLip, onTap, fontSize, icon);

        public static VisualElement BlueButton(string text, Action onTap, float fontSize = UiTheme.FontL, IconKind icon = IconKind.None) =>
            Button(text, UiTheme.BlueTop, UiTheme.BlueBottom, UiTheme.BlueLip, onTap, fontSize, icon);

        public static VisualElement GreyButton(string text, Action onTap, float fontSize = UiTheme.FontL, IconKind icon = IconKind.None) =>
            Button(text, UiTheme.Grey, IconArt.Darker(UiTheme.Grey, 0.85f), UiTheme.GreyLip, onTap, fontSize, icon);

        static VisualElement NoOutlineLabel(this VisualElement b)
        {
            var l = b.Q<Label>("label");
            if (l != null)
            {
                l.Plain();
                l.style.textShadow = new TextShadow { offset = new Vector2(0, 3), color = new Color(1, 1, 1, 0.45f) };
            }
            return b;
        }

        public static void SetButtonText(VisualElement button, string text)
        {
            var l = button.Q<Label>("label");
            if (l != null) l.text = text;
        }

        public static void SetEnabled(VisualElement button, bool enabled)
        {
            button.SetEnabled(enabled);
            button.style.opacity = enabled ? 1f : 0.5f;
        }

        /// <summary>Pastille sombre « icône + valeur » (or, gemmes, prix).</summary>
        public static VisualElement Pill(IconKind icon, string text, out Label label, float fontSize = UiTheme.FontM, Color? bg = null)
        {
            var p = new VisualElement().Row(Justify.Center).Bg(bg ?? UiTheme.Pill).Radius(fontSize).Pad(6, 26, 6, 12);
            p.Add(new Icon(icon, fontSize * 1.35f).Mar(0, 12, 0, 0));
            label = Text(text, fontSize);
            p.Add(label);
            return p;
        }

        /// <summary>Prix « valeur + icône » (ou texte seul si icon = None).</summary>
        public static VisualElement Price(string text, IconKind icon, float fontSize = UiTheme.FontM, Color? color = null)
        {
            var p = new VisualElement().Row(Justify.Center).Bg(new Color(0.12f, 0.12f, 0.25f, 0.75f)).Radius(fontSize).Pad(4, 22, 4, 22);
            p.Add(Text(text, fontSize, color ?? UiTheme.Gold));
            if (icon != IconKind.None) p.Add(new Icon(icon, fontSize * 1.1f).Mar(0, 0, 0, 8));
            return p.NoPick();
        }

        /// <summary>Pastille rouge de notification (coin supérieur droit du parent).</summary>
        public static Label Badge(VisualElement parent, float size = 54f)
        {
            var l = Text("", size * 0.62f);
            l.Abs(null, -size * 0.25f, -size * 0.25f, null).Size(size, size).Radius(size * 0.5f).Bg(UiTheme.Red).Border(4, Color.white);
            l.style.display = DisplayStyle.None;
            parent.Add(l);
            return l;
        }

        public static void SetBadge(Label badge, int count)
        {
            badge.text = count > 9 ? "9+" : count.ToString();
            badge.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public static VisualElement Spacer(float h) => new VisualElement().H(h).NoShrink().NoPick();

        public static ScrollView Scroll()
        {
            var s = new ScrollView(ScrollViewMode.Vertical);
            s.touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic;
            s.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            s.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            s.style.flexGrow = 1;
            s.contentContainer.style.paddingLeft = UiTheme.Margin;
            s.contentContainer.style.paddingRight = UiTheme.Margin;
            s.contentContainer.style.paddingTop = 30;
            s.contentContainer.style.paddingBottom = 60;
            return s;
        }

        public static List<T> Repeat<T>(int n, Func<int, T> make)
        {
            var l = new List<T>(n);
            for (int i = 0; i < n; i++) l.Add(make(i));
            return l;
        }
    }

    /// <summary>
    /// Barre de progression (piste sombre + remplissage en dégradé + texte centré).
    /// </summary>
    public sealed class Bar : VisualElement
    {
        readonly VisualElement _fill;
        readonly Label _label;
        float _value;

        public Label Label => _label;

        public Bar(float height, Color top, Color bottom, float fontSize = 0f)
        {
            pickingMode = PickingMode.Ignore;
            this.H(height).Bg(UiTheme.Track).Radius(height * 0.5f).Clip();
            style.flexShrink = 0;
            _fill = new VisualElement().NoPick().Abs(0, 0, null, 0).BgGrad(top, bottom).Radius(height * 0.5f);
            _fill.style.width = Length.Percent(0);
            Add(_fill);
            if (fontSize > 0f)
            {
                _label = Ui.Text("", fontSize).Fill();
                Add(_label);
            }
        }

        public float Value => _value;

        public Bar Set(float t, string text = null)
        {
            _value = Mathf.Clamp01(t);
            _fill.style.width = Length.Percent(_value * 100f);
            _fill.style.display = _value > 0.001f ? DisplayStyle.Flex : DisplayStyle.None;
            if (_label != null && text != null) _label.text = text;
            return this;
        }

        public void SetColors(Color top, Color bottom) => _fill.BgGrad(top, bottom);

        /// <summary>Anime le remplissage de la valeur courante à `to`.</summary>
        public void AnimateTo(float to, float duration = 0.6f, float delay = 0f)
        {
            float from = _value;
            Tween.Run(this, duration, t => Set(Mathf.Lerp(from, to, t)), Tween.OutCubic, delay: delay);
        }
    }
}
