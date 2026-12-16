using System;
using Gomies.Core;

namespace Gomies.Options
{
    /// <summary>Réglages du joueur, propres à l'appareil (sérialisables JsonUtility).</summary>
    [Serializable]
    public sealed class PlayerOptions
    {
        public int version = 1;
        /// <summary>Code de langue, ou "" (<see cref="Languages.Auto"/>) = langue de l'appareil.</summary>
        public string language = Languages.Auto;
        public float textScale = 1f;
        public ColorVision colorVision = ColorVision.Normal;
        public bool reduceMotion;
        public bool reduceShake;
        public bool haptics = true;

        public PlayerOptions Clone() => (PlayerOptions)MemberwiseClone();
    }

    /// <summary>Quels réglages diffèrent entre deux états (pour ne reconstruire que le nécessaire).</summary>
    [Flags]
    public enum OptionsChange
    {
        None = 0,
        Language = 1,
        TextScale = 2,
        ColorVision = 4,
        Motion = 8,
        Shake = 16,
        Haptics = 32,
        /// <summary>Changements qui demandent de reconstruire l'interface.</summary>
        Layout = Language | TextScale | ColorVision,
    }

    /// <summary>Règles pures des réglages : validation, langue effective, comparaison.</summary>
    public static class OptionsRules
    {
        /// <summary>Tailles de texte proposées (petit, normal, grand, très grand).</summary>
        public static readonly float[] TextScales = { 0.9f, 1f, 1.15f, 1.3f };
        public static readonly string[] TextScaleKeys = { "settings.text.small", "settings.text.normal", "settings.text.large", "settings.text.xlarge" };

        /// <summary>Copie valide : langue inconnue → auto, taille ramenée au palier le plus proche, mode daltonien borné.</summary>
        public static PlayerOptions Sanitize(PlayerOptions o)
        {
            var r = o?.Clone() ?? new PlayerOptions();
            if (r.language == null || (r.language != Languages.Auto && !Languages.IsSupported(r.language))) r.language = Languages.Auto;
            else if (r.language != Languages.Auto) r.language = Languages.Get(r.language).Code;
            r.textScale = TextScales[TextScaleIndex(r.textScale)];
            if (!Enum.IsDefined(typeof(ColorVision), r.colorVision)) r.colorVision = ColorVision.Normal;
            if (r.version < 1) r.version = 1;
            return r;
        }

        public static int TextScaleIndex(float scale)
        {
            if (float.IsNaN(scale) || float.IsInfinity(scale)) return 1;
            int best = 1;
            for (int i = 0; i < TextScales.Length; i++)
                if (Math.Abs(TextScales[i] - scale) < Math.Abs(TextScales[best] - scale)) best = i;
            return best;
        }

        /// <summary>Langue affichée : celle choisie, sinon celle de l'appareil (indices : SystemLanguage, culture…).</summary>
        public static string EffectiveLanguage(PlayerOptions o, params string[] deviceHints)
        {
            if (o != null && o.language != Languages.Auto && Languages.IsSupported(o.language)) return Languages.Get(o.language).Code;
            return Languages.Resolve(deviceHints);
        }

        public static OptionsChange Diff(PlayerOptions a, PlayerOptions b, string langA, string langB)
        {
            var c = OptionsChange.None;
            if (langA != langB) c |= OptionsChange.Language;
            if (Math.Abs(a.textScale - b.textScale) > 0.001f) c |= OptionsChange.TextScale;
            if (a.colorVision != b.colorVision) c |= OptionsChange.ColorVision;
            if (a.reduceMotion != b.reduceMotion) c |= OptionsChange.Motion;
            if (a.reduceShake != b.reduceShake) c |= OptionsChange.Shake;
            if (a.haptics != b.haptics) c |= OptionsChange.Haptics;
            return c;
        }

        /// <summary>Clé du nom affiché d'un mode daltonien.</summary>
        public static string ColorVisionKey(ColorVision v)
        {
            switch (v)
            {
                case ColorVision.Protanopia: return "settings.cv.protan";
                case ColorVision.Deuteranopia: return "settings.cv.deutan";
                case ColorVision.Tritanopia: return "settings.cv.tritan";
                default: return "settings.cv.off";
            }
        }
    }
}
