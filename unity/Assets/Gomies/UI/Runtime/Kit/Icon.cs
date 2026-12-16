using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Icônes du jeu, dessinées en vectoriel (Painter2D) : nettes à toutes les tailles, sans texture ni emoji.</summary>
    public enum IconKind
    {
        None,
        Coin, Gem, Trophy, Star, Hex,
        Shield, Bolt, Magnet, Burst,
        Chest, Gift,
        Shop, Cards, Swords, Quest, Person,
        Lock, Check, ArrowUp, Clock, Pencil, Close, Back,
        Candy, Coral, Castle, Balloon, Crown,
        Antenna, Hat, Glasses, Halo, NoAccessory,
        Gear, Globe, Eye, Text,
        Share,
    }

    /// <summary>
    /// Élément icône. La couleur `Tint` sert aux icônes teintées (coffres, badge de niveau, flèche).
    /// Le dessin occupe le plus grand carré centré dans l'élément (repère 100 × 100, y vers le bas).
    /// </summary>
    public sealed class Icon : VisualElement
    {
        public IconKind Kind { get; private set; }
        public Color Tint { get; private set; }

        public Icon(IconKind kind, float size, Color? tint = null)
        {
            pickingMode = PickingMode.Ignore;
            style.width = size;
            style.height = size;
            style.flexShrink = 0;
            Kind = kind;
            Tint = tint ?? IconArt.DefaultTint(kind);
            generateVisualContent += OnGenerate;
        }

        public Icon Set(IconKind kind, Color? tint = null)
        {
            Kind = kind;
            Tint = tint ?? IconArt.DefaultTint(kind);
            MarkDirtyRepaint();
            return this;
        }

        void OnGenerate(MeshGenerationContext ctx)
        {
            var painter = PainterOf(ctx);
            if (painter == null || Kind == IconKind.None) return;
            var r = contentRect;
            float s = Mathf.Min(r.width, r.height);
            if (s <= 1f) return;
            var pen = new Pen(painter, new Vector2(r.x + (r.width - s) * 0.5f, r.y + (r.height - s) * 0.5f), s);
            IconArt.Draw(Kind, pen, Tint);
        }

        static Painter2D PainterOf(MeshGenerationContext ctx)
        {
#if UNITY_2022_1_OR_NEWER
            return ctx.painter2D;
#else
            return null; // Painter2D n'existe qu'à partir de Unity 2022.1 (le projet vise Unity 6)
#endif
        }
    }

    /// <summary>Crayon en coordonnées normalisées (0..100) au-dessus de Painter2D.</summary>
    public sealed class Pen
    {
        readonly Painter2D _p;
        readonly Vector2 _o;
        readonly float _k;

        public Pen(Painter2D painter, Vector2 origin, float size)
        {
            _p = painter; _o = origin; _k = size / 100f;
        }

        public Vector2 P(float x, float y) => _o + new Vector2(x * _k, y * _k);
        public float L(float v) => v * _k;

        void FillPath(Color c)
        {
            _p.ClosePath();
            _p.fillColor = c;
            _p.Fill();
        }

        void StrokePath(Color c, float w, bool round = true)
        {
            _p.strokeColor = c;
            _p.lineWidth = L(w);
            _p.lineJoin = round ? LineJoin.Round : LineJoin.Miter;
            _p.lineCap = round ? LineCap.Round : LineCap.Butt;
            _p.Stroke();
        }

        public void Poly(Color c, params float[] xy)
        {
            _p.BeginPath();
            _p.MoveTo(P(xy[0], xy[1]));
            for (int i = 2; i + 1 < xy.Length; i += 2) _p.LineTo(P(xy[i], xy[i + 1]));
            FillPath(c);
        }

        public void Line(Color c, float w, params float[] xy) => Lines(c, w, false, true, xy);

        public void Lines(Color c, float w, bool closed, bool round, params float[] xy)
        {
            _p.BeginPath();
            _p.MoveTo(P(xy[0], xy[1]));
            for (int i = 2; i + 1 < xy.Length; i += 2) _p.LineTo(P(xy[i], xy[i + 1]));
            if (closed) _p.ClosePath();
            StrokePath(c, w, round);
        }

        public void Circle(float x, float y, float r, Color c)
        {
            _p.BeginPath();
            _p.Arc(P(x, y), L(r), Angle.Degrees(0f), Angle.Degrees(360f));
            FillPath(c);
        }

        public void Ring(float x, float y, float r, float w, Color c)
        {
            _p.BeginPath();
            _p.Arc(P(x, y), L(r), Angle.Degrees(0f), Angle.Degrees(360f));
            _p.ClosePath();
            StrokePath(c, w);
        }

        /// <summary>Arc tracé (angles en degrés, 0 = +x, 90 = bas). clockwise = angles croissants.</summary>
        public void Arc(float x, float y, float r, float a0, float a1, float w, Color c, bool clockwise = true, bool round = true)
        {
            _p.BeginPath();
            _p.Arc(P(x, y), L(r), Angle.Degrees(a0), Angle.Degrees(a1), clockwise ? ArcDirection.Clockwise : ArcDirection.CounterClockwise);
            StrokePath(c, w, round);
        }

        /// <summary>Secteur plein (demi-disque, etc.).</summary>
        public void Pie(float x, float y, float r, float a0, float a1, Color c)
        {
            _p.BeginPath();
            _p.MoveTo(P(x, y));
            _p.Arc(P(x, y), L(r), Angle.Degrees(a0), Angle.Degrees(a1));
            FillPath(c);
        }

        public void RoundRect(float x, float y, float w, float h, float r, Color c, float stroke = 0f, Color strokeColor = default)
        {
            r = Mathf.Min(r, Mathf.Min(w, h) * 0.5f);
            _p.BeginPath();
            _p.MoveTo(P(x + r, y));
            _p.LineTo(P(x + w - r, y));
            _p.ArcTo(P(x + w, y), P(x + w, y + r), L(r));
            _p.LineTo(P(x + w, y + h - r));
            _p.ArcTo(P(x + w, y + h), P(x + w - r, y + h), L(r));
            _p.LineTo(P(x + r, y + h));
            _p.ArcTo(P(x, y + h), P(x, y + h - r), L(r));
            _p.LineTo(P(x, y + r));
            _p.ArcTo(P(x, y), P(x + r, y), L(r));
            _p.ClosePath();
            _p.fillColor = c;
            _p.Fill();
            if (stroke > 0f) StrokePath(strokeColor, stroke);
        }

        void EllipsePath(float cx, float cy, float rx, float ry)
        {
            const float k = 0.5523f;
            _p.BeginPath();
            _p.MoveTo(P(cx + rx, cy));
            _p.BezierCurveTo(P(cx + rx, cy + ry * k), P(cx + rx * k, cy + ry), P(cx, cy + ry));
            _p.BezierCurveTo(P(cx - rx * k, cy + ry), P(cx - rx, cy + ry * k), P(cx - rx, cy));
            _p.BezierCurveTo(P(cx - rx, cy - ry * k), P(cx - rx * k, cy - ry), P(cx, cy - ry));
            _p.BezierCurveTo(P(cx + rx * k, cy - ry), P(cx + rx, cy - ry * k), P(cx + rx, cy));
            _p.ClosePath();
        }

        public void Ellipse(float cx, float cy, float rx, float ry, Color c)
        {
            EllipsePath(cx, cy, rx, ry);
            _p.fillColor = c;
            _p.Fill();
        }

        public void EllipseRing(float cx, float cy, float rx, float ry, float w, Color c)
        {
            EllipsePath(cx, cy, rx, ry);
            StrokePath(c, w);
        }

        public void Star(float cx, float cy, float ro, float ri, int n, Color c, float rotDeg = -90f)
        {
            _p.BeginPath();
            for (int i = 0; i < n * 2; i++)
            {
                float a = (rotDeg + i * 180f / n) * Mathf.Deg2Rad;
                float r = (i % 2 == 0) ? ro : ri;
                var pt = P(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
                if (i == 0) _p.MoveTo(pt); else _p.LineTo(pt);
            }
            FillPath(c);
        }

        public void RegularPoly(float cx, float cy, float r, int n, Color c, float rotDeg = -90f)
        {
            _p.BeginPath();
            for (int i = 0; i < n; i++)
            {
                float a = (rotDeg + i * 360f / n) * Mathf.Deg2Rad;
                var pt = P(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
                if (i == 0) _p.MoveTo(pt); else _p.LineTo(pt);
            }
            FillPath(c);
        }

        /// <summary>Chemin libre : build(painter, P) puis remplissage.</summary>
        public void Shape(Color c, Action<Painter2D, Func<float, float, Vector2>> build, float stroke = 0f, Color strokeColor = default)
        {
            _p.BeginPath();
            build(_p, P);
            _p.ClosePath();
            _p.fillColor = c;
            _p.Fill();
            if (stroke > 0f) StrokePath(strokeColor, stroke);
        }
    }

    /// <summary>Le dessin de chaque icône (repère 100 × 100).</summary>
    public static class IconArt
    {
        static Color H(int rgb, float a = 1f)
        {
            var c = Gomies.Core.Palette.Hex(rgb);
            c.a = a;
            return c;
        }

        static readonly Color Ink = H(0x2B2140);
        static readonly Color Gold = H(0xFFC93C);
        static readonly Color GoldDeep = H(0xE0951A);
        static readonly Color Shine = new Color(1f, 1f, 1f, 0.55f);

        public static Color DefaultTint(IconKind k)
        {
            switch (k)
            {
                case IconKind.Chest: return H(0xC98A4B);
                case IconKind.Hex: return H(0x35C8FF);
                case IconKind.ArrowUp: return Ink;
                case IconKind.Person: return H(0x2F7BFF);
                default: return Color.white;
            }
        }

        public static Color Darker(Color c, float k = 0.72f) => new Color(c.r * k, c.g * k, c.b * k, c.a);
        public static Color Lighter(Color c, float k = 0.35f) => Color.Lerp(c, Color.white, k);

        public static void Draw(IconKind kind, Pen d, Color tint)
        {
            switch (kind)
            {
                case IconKind.Coin:
                    d.Circle(50, 53, 44, GoldDeep);
                    d.Circle(50, 48, 44, Gold);
                    d.Ring(50, 48, 31, 5, GoldDeep);
                    d.Star(50, 48, 18, 8, 5, GoldDeep);
                    d.Arc(50, 48, 37, 200, 250, 6, Shine);
                    break;

                case IconKind.Gem:
                    d.Poly(H(0x1E7FD6), 20, 36, 36, 14, 64, 14, 80, 36, 50, 90);
                    d.Poly(H(0x6CCBFF), 36, 14, 64, 14, 58, 36, 42, 36);
                    d.Poly(H(0x2FA8FF), 20, 36, 42, 36, 50, 90);
                    d.Poly(H(0x47B7FF), 42, 36, 58, 36, 50, 90);
                    d.Poly(H(0x1F8FE8), 58, 36, 80, 36, 50, 90);
                    d.Poly(H(0xB8E6FF), 20, 36, 36, 14, 42, 36);
                    d.Line(Shine, 4, 40, 20, 34, 30);
                    break;

                case IconKind.Trophy:
                    d.Ring(22, 34, 11, 6, GoldDeep);
                    d.Ring(78, 34, 11, 6, GoldDeep);
                    d.RoundRect(26, 14, 48, 24, 3, Gold);
                    d.Pie(50, 37, 24, 0, 180, Gold);
                    d.RoundRect(44, 58, 12, 16, 2, GoldDeep);
                    d.RoundRect(30, 72, 40, 14, 4, H(0x8A5A12));
                    d.RoundRect(36, 75, 28, 6, 2, Gold);
                    d.Line(Shine, 5, 36, 20, 36, 40);
                    break;

                case IconKind.Star:
                    d.Star(50, 55, 48, 21, 5, GoldDeep);
                    d.Star(50, 51, 46, 20, 5, Gold);
                    d.Star(44, 40, 12, 5, 5, Shine);
                    break;

                case IconKind.Hex:
                    d.RegularPoly(50, 52, 48, 6, Darker(tint), -90);
                    d.RegularPoly(50, 48, 46, 6, tint, -90);
                    d.RegularPoly(50, 40, 30, 6, new Color(1, 1, 1, 0.18f), -90);
                    break;

                case IconKind.Shield:
                    d.Shape(H(0x7FA3B5), (p, P) =>
                    {
                        p.MoveTo(P(50, 6)); p.LineTo(P(88, 19));
                        p.BezierCurveTo(P(88, 58), P(74, 80), P(50, 94));
                        p.BezierCurveTo(P(26, 80), P(12, 58), P(12, 19));
                    }, 5, H(0x3E5D70));
                    d.Shape(H(0xD8EAF2), (p, P) =>
                    {
                        p.MoveTo(P(50, 16)); p.LineTo(P(78, 26));
                        p.BezierCurveTo(P(78, 56), P(68, 72), P(50, 83));
                    });
                    d.Shape(H(0xA9C4D2), (p, P) =>
                    {
                        p.MoveTo(P(50, 16)); p.LineTo(P(22, 26));
                        p.BezierCurveTo(P(22, 56), P(32, 72), P(50, 83));
                    });
                    break;

                case IconKind.Bolt:
                    d.Shape(H(0xFFD400), (p, P) =>
                    {
                        p.MoveTo(P(62, 4)); p.LineTo(P(22, 56)); p.LineTo(P(46, 56)); p.LineTo(P(36, 96));
                        p.LineTo(P(80, 40)); p.LineTo(P(56, 40)); p.LineTo(P(70, 4));
                    }, 4, H(0xE08A00));
                    d.Line(Shine, 4, 58, 12, 34, 46);
                    break;

                case IconKind.Magnet:
                    d.Arc(50, 48, 26, 180, 0, 20, H(0xA82A22), false, false);
                    d.Arc(50, 44, 26, 180, 0, 20, H(0xE8463C), false, false);
                    d.RoundRect(14, 10, 20, 36, 2, H(0xE8463C));
                    d.RoundRect(66, 10, 20, 36, 2, H(0xC9352C));
                    d.RoundRect(14, 8, 20, 14, 2, H(0xDDE3EA));
                    d.RoundRect(66, 8, 20, 14, 2, H(0xB9C2CC));
                    break;

                case IconKind.Burst:
                    d.Star(50, 50, 49, 26, 11, H(0xFF6A1F), -80);
                    d.Star(50, 50, 36, 18, 11, H(0xFFB01F), -64);
                    d.Star(50, 50, 22, 12, 9, H(0xFFEA6B), -90);
                    d.Circle(50, 50, 9, Color.white);
                    break;

                case IconKind.Chest:
                {
                    var dark = Darker(tint, 0.6f);
                    var metal = H(0x5A3B22);
                    d.RoundRect(10, 40, 80, 48, 8, dark);
                    d.RoundRect(13, 42, 74, 42, 6, tint);
                    d.Shape(Lighter(tint, 0.25f), (p, P) =>
                    {
                        p.MoveTo(P(10, 44)); p.LineTo(P(10, 30));
                        p.BezierCurveTo(P(10, 14), P(90, 14), P(90, 30));
                        p.LineTo(P(90, 44));
                    }, 4, dark);
                    d.RoundRect(10, 40, 80, 8, 2, metal);
                    d.RoundRect(22, 22, 9, 66, 2, metal);
                    d.RoundRect(69, 22, 9, 66, 2, metal);
                    d.RoundRect(40, 38, 20, 22, 4, Gold, 3, GoldDeep);
                    d.Circle(50, 47, 3.5f, Ink);
                    d.Poly(Ink, 48, 48, 52, 48, 53, 55, 47, 55);
                    d.Line(new Color(1, 1, 1, 0.45f), 4, 36, 24, 62, 24);
                    break;
                }

                case IconKind.Gift:
                    d.RoundRect(14, 44, 72, 44, 6, H(0xE8468F));
                    d.RoundRect(17, 46, 66, 38, 5, H(0xFF5FA8));
                    d.RoundRect(10, 32, 80, 16, 6, H(0xFF8CC2));
                    d.RoundRect(43, 32, 14, 56, 2, Gold);
                    d.EllipseRing(37, 22, 11, 8, 7, Gold);
                    d.EllipseRing(63, 22, 11, 8, 7, Gold);
                    d.Circle(50, 28, 6, GoldDeep);
                    break;

                case IconKind.Shop:
                    d.Arc(50, 36, 17, 180, 360, 7, H(0x8A5A12));
                    d.RoundRect(16, 34, 68, 58, 10, H(0xE0951A));
                    d.RoundRect(16, 32, 68, 54, 10, Gold);
                    d.Circle(34, 46, 4, H(0x8A5A12));
                    d.Circle(66, 46, 4, H(0x8A5A12));
                    d.Poly(H(0x2FA8FF), 40, 60, 46, 54, 54, 54, 60, 60, 50, 74);
                    break;

                case IconKind.Cards:
                    d.Poly(H(0x6F3FD0), 14, 24, 54, 12, 70, 74, 30, 86);
                    d.Poly(H(0x9B5BFF), 16, 26, 52, 15, 66, 71, 31, 82);
                    d.RoundRect(38, 18, 46, 66, 7, Color.white, 4, Ink);
                    d.Star(61, 51, 15, 7, 5, H(0xFF5FA8));
                    break;

                case IconKind.Swords:
                {
                    var blade = H(0xDDE6EE);
                    var edge = H(0x8FA2B5);
                    d.Line(edge, 11, 16, 16, 72, 72);
                    d.Line(edge, 11, 84, 16, 28, 72);
                    d.Line(blade, 6, 16, 16, 72, 72);
                    d.Line(blade, 6, 84, 16, 28, 72);
                    d.Line(Gold, 8, 58, 78, 78, 58);
                    d.Line(Gold, 8, 22, 58, 42, 78);
                    d.Line(H(0x7A4A22), 9, 70, 70, 86, 86);
                    d.Line(H(0x7A4A22), 9, 30, 70, 14, 86);
                    break;
                }

                case IconKind.Quest:
                    d.RoundRect(18, 14, 64, 78, 9, H(0xC9A46A));
                    d.RoundRect(21, 16, 58, 72, 7, H(0xF7E7C6));
                    d.RoundRect(37, 7, 26, 14, 5, H(0x8A5A12));
                    for (int i = 0; i < 3; i++)
                    {
                        float y = 38 + i * 17;
                        d.Line(H(0x2FBF6A), 5, 29, y, 33, y + 4, 40, y - 4);
                        d.Line(H(0xB89A70), 5, 47, y, 70, y);
                    }
                    break;

                case IconKind.Person:
                    d.Circle(50, 30, 19, tint);
                    d.Shape(tint, (p, P) =>
                    {
                        p.MoveTo(P(14, 92));
                        p.BezierCurveTo(P(14, 50), P(86, 50), P(86, 92));
                    });
                    d.Circle(44, 24, 6, Shine);
                    break;

                case IconKind.Lock:
                    d.Arc(50, 44, 17, 180, 360, 9, H(0xC9D6E8), true, false);
                    d.RoundRect(22, 42, 56, 46, 9, GoldDeep);
                    d.RoundRect(24, 42, 52, 42, 8, Gold);
                    d.Circle(50, 58, 6, Ink);
                    d.Poly(Ink, 47, 60, 53, 60, 55, 72, 45, 72);
                    break;

                case IconKind.Gear:
                {
                    // roue dentée : 8 dents trapézoïdales autour d'un disque, moyeu creux
                    var body = H(0xB9C6E4);
                    var deep = H(0x6F7FA8);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        const float w0 = 0.20f, w1 = 0.13f;
                        d.Poly(deep,
                            50 + 30 * Mathf.Cos(a - w0), 50 + 30 * Mathf.Sin(a - w0),
                            50 + 46 * Mathf.Cos(a - w1), 50 + 46 * Mathf.Sin(a - w1),
                            50 + 46 * Mathf.Cos(a + w1), 50 + 46 * Mathf.Sin(a + w1),
                            50 + 30 * Mathf.Cos(a + w0), 50 + 30 * Mathf.Sin(a + w0));
                        d.Poly(body,
                            50 + 30 * Mathf.Cos(a - w0 * 0.8f), 50 + 30 * Mathf.Sin(a - w0 * 0.8f),
                            50 + 42 * Mathf.Cos(a - w1 * 0.8f), 50 + 42 * Mathf.Sin(a - w1 * 0.8f),
                            50 + 42 * Mathf.Cos(a + w1 * 0.8f), 50 + 42 * Mathf.Sin(a + w1 * 0.8f),
                            50 + 30 * Mathf.Cos(a + w0 * 0.8f), 50 + 30 * Mathf.Sin(a + w0 * 0.8f));
                    }
                    d.Circle(50, 50, 34, deep);
                    d.Circle(50, 50, 30, body);
                    d.Circle(50, 50, 13, deep);
                    d.Circle(50, 50, 9, H(0x3A4E7A));
                    break;
                }

                case IconKind.Globe:
                    d.Circle(50, 50, 42, H(0x1B5BB0));
                    d.Circle(50, 50, 37, H(0x35A8FF));
                    d.Poly(H(0x59E38B), 30, 26, 46, 22, 50, 34, 40, 44, 42, 56, 30, 60, 22, 46);
                    d.Poly(H(0x59E38B), 58, 50, 74, 46, 80, 58, 70, 74, 60, 70);
                    d.Ring(50, 50, 37, 4, new Color(1f, 1f, 1f, 0.55f));
                    d.Line(new Color(1f, 1f, 1f, 0.55f), 4, 13, 50, 87, 50);
                    d.Line(new Color(1f, 1f, 1f, 0.55f), 4, 50, 13, 50, 87);
                    break;

                case IconKind.Eye:
                    d.Poly(Color.white, 8, 50, 22, 32, 50, 24, 78, 32, 92, 50, 78, 68, 50, 76, 22, 68);
                    d.Circle(50, 50, 20, H(0x35A8FF));
                    d.Circle(50, 50, 10, Ink);
                    d.Circle(56, 44, 5, Color.white);
                    break;

                case IconKind.Text:
                    // « Aa » stylisé : grand A + petit a
                    d.Line(tint, 11, 10, 86, 32, 16, 54, 86);
                    d.Line(tint, 9, 20, 62, 44, 62);
                    d.Ring(74, 70, 13, 8, tint);
                    d.Line(tint, 8, 87, 56, 87, 86);
                    break;

                case IconKind.Check:
                    d.Line(H(0x1E9E52), 18, 18, 54, 40, 76, 84, 28);
                    d.Line(H(0x59E38B), 11, 18, 52, 40, 74, 84, 26);
                    break;

                case IconKind.ArrowUp:
                    d.Poly(tint, 50, 10, 90, 52, 65, 52, 65, 90, 35, 90, 35, 52, 10, 52);
                    break;

                case IconKind.Clock:
                    d.Circle(50, 50, 44, H(0x3A4E7A));
                    d.Circle(50, 50, 36, Color.white);
                    d.Line(Ink, 8, 50, 50, 50, 26);
                    d.Line(Ink, 8, 50, 50, 66, 58);
                    d.Circle(50, 50, 6, H(0xFF5A6E));
                    break;

                case IconKind.Pencil:
                    d.Poly(H(0xFFC93C), 22, 70, 66, 26, 78, 38, 34, 82);
                    d.Poly(H(0xFF8CC2), 66, 26, 74, 18, 86, 30, 78, 38);
                    d.Poly(H(0xF7E7C6), 22, 70, 34, 82, 16, 88);
                    d.Poly(Ink, 16, 88, 20, 78, 26, 84);
                    break;

                case IconKind.Share: // trois nœuds reliés (partage)
                    d.Line(tint, 9, 70, 24, 30, 50, 70, 76);
                    d.Circle(30, 50, 15, tint);
                    d.Circle(70, 24, 15, tint);
                    d.Circle(70, 76, 15, tint);
                    break;

                case IconKind.Close:
                    d.Line(tint, 14, 26, 26, 74, 74);
                    d.Line(tint, 14, 74, 26, 26, 74);
                    break;

                case IconKind.Back:
                    d.Line(tint, 14, 62, 18, 30, 50, 62, 82);
                    break;

                case IconKind.Candy:
                    d.Poly(H(0xFFD3E6), 30, 50, 6, 30, 12, 50, 6, 70);
                    d.Poly(H(0xFFD3E6), 70, 50, 94, 30, 88, 50, 94, 70);
                    d.Circle(50, 50, 25, H(0xE8384F));
                    d.Arc(50, 50, 15, 0, 300, 7, Color.white);
                    d.Circle(41, 40, 5, Shine);
                    break;

                case IconKind.Coral:
                {
                    var c = H(0xFF7F8F);
                    d.Line(c, 11, 50, 90, 50, 46, 46, 18);
                    d.Line(c, 10, 50, 66, 30, 46, 26, 24);
                    d.Line(c, 10, 50, 58, 70, 38, 76, 18);
                    d.Line(c, 8, 30, 50, 16, 42);
                    d.Line(c, 8, 70, 44, 84, 38);
                    d.RoundRect(28, 84, 44, 10, 5, H(0xE85A75));
                    break;
                }

                case IconKind.Castle:
                {
                    var wall = H(0xFF8CC2);
                    var deep = H(0xD2418B);
                    d.RoundRect(12, 32, 22, 58, 3, deep);
                    d.RoundRect(66, 32, 22, 58, 3, deep);
                    d.RoundRect(26, 46, 48, 44, 3, wall);
                    d.Poly(H(0x9B5BFF), 10, 34, 23, 12, 36, 34);
                    d.Poly(H(0x9B5BFF), 64, 34, 77, 12, 90, 34);
                    for (int i = 0; i < 4; i++) d.RoundRect(28 + i * 12, 38, 8, 10, 1, wall);
                    d.Pie(50, 76, 11, 180, 360, H(0x5A2A4A));
                    d.RoundRect(39, 76, 22, 14, 0, H(0x5A2A4A));
                    break;
                }

                case IconKind.Balloon:
                    d.Line(H(0xE8EEF6), 3, 50, 74, 46, 84, 54, 92, 50, 98);
                    d.Poly(H(0x7A4BE0), 44, 78, 56, 78, 50, 70);
                    d.Shape(H(0x9B5BFF), (p, P) =>
                    {
                        p.MoveTo(P(50, 74));
                        p.BezierCurveTo(P(16, 56), P(18, 6), P(50, 6));
                        p.BezierCurveTo(P(82, 6), P(84, 56), P(50, 74));
                    });
                    d.Ellipse(38, 26, 7, 11, Shine);
                    break;

                case IconKind.Crown:
                    d.Poly(GoldDeep, 12, 80, 12, 28, 32, 50, 50, 20, 68, 50, 88, 28, 88, 80);
                    d.Poly(Gold, 16, 74, 16, 36, 32, 54, 50, 28, 68, 54, 84, 36, 84, 74);
                    d.RoundRect(12, 72, 76, 14, 4, GoldDeep);
                    d.Circle(50, 62, 6, H(0xFF5FA8));
                    d.Circle(30, 64, 4, H(0x2FA8FF));
                    d.Circle(70, 64, 4, H(0x59E38B));
                    d.Circle(12, 26, 5, Gold); d.Circle(50, 17, 5, Gold); d.Circle(88, 26, 5, Gold);
                    break;

                case IconKind.Antenna:
                    d.Line(H(0x3E5D70), 6, 50, 90, 50, 34);
                    d.Circle(50, 26, 16, H(0xFF5FA8));
                    d.Circle(45, 21, 5, Shine);
                    d.RoundRect(34, 84, 32, 10, 4, H(0x3E5D70));
                    break;

                case IconKind.Hat:
                    d.Ellipse(50, 78, 44, 12, H(0x2B2140));
                    d.RoundRect(26, 22, 48, 58, 8, H(0x3B2E5A));
                    d.RoundRect(26, 60, 48, 12, 0, H(0xFF5FA8));
                    d.Line(new Color(1, 1, 1, 0.25f), 5, 34, 28, 34, 54);
                    break;

                case IconKind.Glasses:
                    d.Ring(28, 54, 17, 7, Ink);
                    d.Ring(72, 54, 17, 7, Ink);
                    d.Circle(28, 54, 13, new Color(0.55f, 0.85f, 1f, 0.6f));
                    d.Circle(72, 54, 13, new Color(0.55f, 0.85f, 1f, 0.6f));
                    d.Arc(50, 56, 8, 200, 340, 6, Ink);
                    d.Line(Shine, 4, 22, 48, 28, 44);
                    break;

                case IconKind.Halo:
                    d.EllipseRing(50, 54, 40, 15, 12, GoldDeep);
                    d.EllipseRing(50, 50, 40, 15, 9, H(0xFFE27A));
                    break;

                case IconKind.NoAccessory:
                    d.Ring(50, 50, 34, 9, new Color(1, 1, 1, 0.7f));
                    d.Line(new Color(1, 1, 1, 0.7f), 9, 26, 74, 74, 26);
                    break;
            }
        }
    }
}
