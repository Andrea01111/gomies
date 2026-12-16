using System.Collections.Generic;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;
using UnityEngine;

namespace Gomies.UI
{
    /// <summary>
    /// Charte de l'interface (style « jeu mobile bonbon » : ciel bleu → lavande,
    /// panneaux ardoise translucides, gros boutons à relief, texte blanc contouré).
    /// Tailles en pixels de référence (1080 × 1920, mise à l'échelle par la largeur).
    /// </summary>
    public static class UiTheme
    {
        // ---- fond
        public static readonly Color SkyTop = Palette.Hex(0x4FB0F5);
        public static readonly Color SkyMid = Palette.Hex(0x9CB5F6);
        public static readonly Color SkyBottom = Palette.Hex(0xAE8CF7);

        // ---- barres
        public static readonly Color TopBar = Palette.Hex(0x3C5C8E);
        public static readonly Color TopBarDeep = Palette.Hex(0x2C456E);
        public static readonly Color Nav = Palette.Hex(0x3A2A58);
        public static readonly Color NavActive = Palette.Hex(0x7B6058);

        // ---- panneaux
        public static readonly Color Panel = new Color(0.20f, 0.25f, 0.45f, 0.62f);
        public static readonly Color PanelSoft = new Color(1f, 1f, 1f, 0.16f);
        public static readonly Color PanelDark = new Color(0.12f, 0.10f, 0.24f, 0.72f);
        public static readonly Color Slot = new Color(0.45f, 0.36f, 0.75f, 0.62f);
        public static readonly Color Pill = Palette.Hex(0x243756);
        public static readonly Color Track = new Color(0.15f, 0.20f, 0.33f, 0.85f);
        public static readonly Color Dim = new Color(0.07f, 0.05f, 0.16f, 0.72f);

        // ---- textes
        public static readonly Color Text = Color.white;
        public static readonly Color TextDim = new Color(1f, 1f, 1f, 0.72f);
        public static readonly Color Ink = Palette.Ink;
        public static readonly Color Outline = new Color(0.10f, 0.08f, 0.20f, 0.85f);

        // ---- accents
        public static readonly Color Gold = Palette.Hex(0xFFC93C);
        public static readonly Color GoldTop = Palette.Hex(0xFFD54A);
        public static readonly Color GoldBottom = Palette.Hex(0xFFA93A);
        public static readonly Color GoldLip = Palette.Hex(0xC9770F);
        public static readonly Color Green = Palette.Hex(0x59E38B);
        public static readonly Color GreenTop = Palette.Hex(0x7BEA8F);
        public static readonly Color GreenBottom = Palette.Hex(0x3FCF74);
        public static readonly Color GreenLip = Palette.Hex(0x23935A);
        public static readonly Color Blue = Palette.Hex(0x35A8FF);
        public static readonly Color BlueTop = Palette.Hex(0x5CC2FF);
        public static readonly Color BlueBottom = Palette.Hex(0x2B86F0);
        public static readonly Color BlueLip = Palette.Hex(0x1B5BB0);
        public static readonly Color Grey = Palette.Hex(0x5A5878);
        public static readonly Color GreyLip = Palette.Hex(0x3A3852);
        public static readonly Color Pink = Palette.Hex(0xFF6FB5);
        public static readonly Color Purple = Palette.Hex(0xB491FF);
        public static readonly Color Red = Palette.Hex(0xFF4F6E);
        public static readonly Color CardTop = Palette.Hex(0x9FD4F8);
        public static readonly Color CardBottom = Palette.Hex(0x4E5A86);

        // ---- typographie (multipliées par TextScale dans Ui.Text : réglage « Taille du texte »)
        public const float FontXs = 30f;
        public const float FontS = 36f;
        public const float FontM = 44f;
        public const float FontL = 56f;
        public const float FontXl = 76f;
        public const float FontTitle = 120f;

        /// <summary>Facteur de taille du texte (réglages d'accessibilité), appliqué à chaque Label créé par Ui.Text.</summary>
        public static float TextScale = 1f;

        // ---- dimensions
        public const float Margin = 40f;
        public const float Radius = 36f;
        public const float TopBarHeight = 170f;
        public const float NavHeight = 200f;

        public static Color Parse(string hex, Color fallback = default)
        {
            return ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
        }

        public static Color RarityColor(Rarity r) => Parse(Catalog.Rarities[r].Color, Color.white);
        public static string RarityName(Rarity r) => Names.Rarity(r);
        public static Color LeagueColor(LeagueDef l) => Parse(l.Color, Green);
        public static Color ChestColor(string type) => Catalog.Chests.TryGetValue(type, out var c) ? Parse(c.Color, Gold) : Gold;

        public static IconKind CardIcon(string cardId)
        {
            switch (cardId)
            {
                case "shield": return IconKind.Shield;
                case "turbo": return IconKind.Bolt;
                case "magnet": return IconKind.Magnet;
                case "wave": return IconKind.Burst;
                default: return IconKind.Star;
            }
        }

        public static IconKind LeagueIcon(string leagueId)
        {
            switch (leagueId)
            {
                case "prairie": return IconKind.Candy;
                case "lagon": return IconKind.Coral;
                case "chateau": return IconKind.Castle;
                case "ciel": return IconKind.Balloon;
                case "olympe": return IconKind.Crown;
                default: return IconKind.Trophy;
            }
        }

        public static IconKind AccessoryIcon(SkinDef s)
        {
            switch (s.Asset)
            {
                case "antenna": return IconKind.Antenna;
                case "hat": return IconKind.Hat;
                case "glasses": return IconKind.Glasses;
                case "crown": return IconKind.Crown;
                case "halo": return IconKind.Halo;
                default: return IconKind.NoAccessory;
            }
        }

        public static IconKind CurrencyIcon(Currency c) => c == Currency.Gems ? IconKind.Gem : IconKind.Coin;

        public static IconKind QuestIcon(QuestGoal g)
        {
            switch (g)
            {
                case QuestGoal.Play: return IconKind.Swords;
                case QuestGoal.Win: return IconKind.Trophy;
                case QuestGoal.Fusions: return IconKind.Star;
                case QuestGoal.Perfects: return IconKind.Check;
                case QuestGoal.Kills: return IconKind.Burst;
                case QuestGoal.ReachTier: return IconKind.Crown;
                case QuestGoal.Upgrade: return IconKind.ArrowUp;
                case QuestGoal.OpenChests: return IconKind.Chest;
                default: return IconKind.Quest;
            }
        }

        // ---------------------------------------------------------------- dégradés
        static readonly Dictionary<string, Texture2D> Gradients = new Dictionary<string, Texture2D>();

        /// <summary>Texture de dégradé vertical (mise en cache), pour style.backgroundImage.</summary>
        public static Texture2D Vertical(Color top, Color bottom) => Vertical(top, bottom, bottom);

        public static Texture2D Vertical(Color top, Color mid, Color bottom)
        {
            string key = ColorUtility.ToHtmlStringRGBA(top) + ColorUtility.ToHtmlStringRGBA(mid) + ColorUtility.ToHtmlStringRGBA(bottom);
            if (Gradients.TryGetValue(key, out var tex) && tex != null) return tex;
            const int h = 64;
            tex = new Texture2D(1, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
                name = "GomiesGradient",
            };
            for (int y = 0; y < h; y++)
            {
                float t = 1f - y / (h - 1f); // y = 0 en bas de la texture
                var c = t < 0.5f ? Color.Lerp(top, mid, t * 2f) : Color.Lerp(mid, bottom, (t - 0.5f) * 2f);
                tex.SetPixel(0, y, c);
            }
            tex.Apply(false, true);
            Gradients[key] = tex;
            return tex;
        }
    }
}
