using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Options.Tests
{
    public class LanguagesTests
    {
        [TestCase("French", "fr")]
        [TestCase("english", "en")]
        [TestCase("Spanish", "es")]
        [TestCase("fr-CA", "fr")]
        [TestCase("es_MX", "es")]
        [TestCase("en-GB", "en")]
        [TestCase("Español", "es")]
        [TestCase("German", "en")]   // non disponible → anglais
        [TestCase("", "en")]
        [TestCase(null, "en")]
        public void Resolve_DeviceLanguage(string hint, string expected) => Assert.AreEqual(expected, Languages.Resolve(hint));

        [Test] public void Resolve_FirstRecognisedHintWins()
        {
            Assert.AreEqual("es", Languages.Resolve("Unknown", "es-ES", "fr"));
            Assert.AreEqual("fr", Languages.Resolve("French", "es-ES"));
        }

        [Test] public void Registry_IsConsistent()
        {
            Assert.IsNotNull(Languages.Get(Languages.Base));
            Assert.IsNotNull(Languages.Get(Languages.DeviceFallback));
            Assert.AreEqual("Español", Languages.Get("ES").NativeName);
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var l in Languages.All) Assert.IsTrue(seen.Add(l.Code), "code en double : " + l.Code);
        }
    }

    public class OptionsRulesTests
    {
        [Test] public void Sanitize_DefaultsAndClamps()
        {
            var d = OptionsRules.Sanitize(null);
            Assert.AreEqual(Languages.Auto, d.language);
            Assert.AreEqual(1f, d.textScale);
            Assert.IsTrue(d.haptics);

            var o = OptionsRules.Sanitize(new PlayerOptions { language = "de", textScale = 9f, colorVision = (ColorVision)42, version = 0 });
            Assert.AreEqual(Languages.Auto, o.language);
            Assert.AreEqual(1.3f, o.textScale);
            Assert.AreEqual(ColorVision.Normal, o.colorVision);
            Assert.AreEqual(1, o.version);

            Assert.AreEqual("es", OptionsRules.Sanitize(new PlayerOptions { language = "ES" }).language);
            Assert.AreEqual(Languages.Auto, OptionsRules.Sanitize(new PlayerOptions { language = null }).language);
            Assert.AreEqual(1f, OptionsRules.Sanitize(new PlayerOptions { textScale = float.NaN }).textScale);
            Assert.AreEqual(0.9f, OptionsRules.Sanitize(new PlayerOptions { textScale = 0.2f }).textScale);
        }

        [Test] public void Sanitize_DoesNotModifyInput()
        {
            var o = new PlayerOptions { textScale = 5f };
            OptionsRules.Sanitize(o);
            Assert.AreEqual(5f, o.textScale);
        }

        [Test] public void EffectiveLanguage_ChoiceBeatsDevice()
        {
            Assert.AreEqual("fr", OptionsRules.EffectiveLanguage(new PlayerOptions(), "French"));
            Assert.AreEqual("en", OptionsRules.EffectiveLanguage(new PlayerOptions(), "Japanese"));
            Assert.AreEqual("es", OptionsRules.EffectiveLanguage(new PlayerOptions { language = "es" }, "French"));
            Assert.AreEqual("fr", OptionsRules.EffectiveLanguage(null, "fr-BE"));
        }

        [Test] public void Diff_ReportsEachChange()
        {
            var a = new PlayerOptions();
            var b = a.Clone();
            Assert.AreEqual(OptionsChange.None, OptionsRules.Diff(a, b, "fr", "fr"));
            b.textScale = 1.15f; b.reduceShake = true; b.haptics = false;
            var c = OptionsRules.Diff(a, b, "fr", "en");
            Assert.AreEqual(OptionsChange.Language | OptionsChange.TextScale | OptionsChange.Shake | OptionsChange.Haptics, c);
            Assert.AreNotEqual(OptionsChange.None, c & OptionsChange.Layout);
            Assert.AreEqual(OptionsChange.None, OptionsRules.Diff(a, new PlayerOptions { reduceMotion = true }, "fr", "fr") & OptionsChange.Layout);
        }

        [Test] public void TextScaleKeys_MatchScales() => Assert.AreEqual(OptionsRules.TextScales.Length, OptionsRules.TextScaleKeys.Length);
    }

    public class ColorVisionTests
    {
        static readonly ColorVision[] Deficits = { ColorVision.Protanopia, ColorVision.Deuteranopia, ColorVision.Tritanopia };

        /// <summary>Avec le mode adapté, les deux camps restent bien distincts pour la vision simulée correspondante.</summary>
        [Test] public void AdaptedTeamColors_StayDistinct([ValueSource(nameof(Deficits))] ColorVision v)
        {
            double d = ColorVisionSim.DeltaE(OwnerColors.Main(Owner.You, v), OwnerColors.Main(Owner.Ai, v), v);
            Assert.Greater(d, 40, v + " : ΔE " + d.ToString("0.0"));
            double deep = ColorVisionSim.DeltaE(OwnerColors.Deep(Owner.You, v), OwnerColors.Deep(Owner.Ai, v), v);
            Assert.Greater(deep, 25, v + " (foncé) : ΔE " + deep.ToString("0.0"));
        }

        /// <summary>Le mode adapté sépare mieux les camps que les couleurs par défaut, pour ce déficit.</summary>
        [Test] public void AdaptedColors_BeatDefault([ValueSource(nameof(Deficits))] ColorVision v)
        {
            double adapted = ColorVisionSim.DeltaE(OwnerColors.Main(Owner.You, v), OwnerColors.Main(Owner.Ai, v), v);
            double normal = ColorVisionSim.DeltaE(OwnerColors.Main(Owner.You, ColorVision.Normal), OwnerColors.Main(Owner.Ai, ColorVision.Normal), v);
            Assert.GreaterOrEqual(adapted, normal, v + " : adapté " + adapted.ToString("0.0") + " < défaut " + normal.ToString("0.0"));
        }

        [Test] public void NormalMode_KeepsPrototypeColors()
        {
            Assert.AreEqual(0x35E0FF, OwnerColors.Main(Owner.You, ColorVision.Normal));
            Assert.AreEqual(0xFF6FB5, OwnerColors.Main(Owner.Ai, ColorVision.Normal));
        }

        [Test] public void Simulation_KeepsGreysGrey()
        {
            foreach (var v in Deficits)
            {
                var g = ColorVisionSim.Perceived(0x808080, v);
                Assert.AreEqual(g[0], g[1], 0.02);
                Assert.AreEqual(g[1], g[2], 0.02);
            }
        }
    }
}
