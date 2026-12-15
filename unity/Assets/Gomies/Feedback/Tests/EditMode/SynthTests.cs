using System;
using Gomies.Feedback.Data;
using NUnit.Framework;

namespace Gomies.Feedback.Tests
{
    /// <summary>Synthé procédural (C# pur) : sons valides, déterministes, boucles sans couture.</summary>
    public class SynthTests
    {
        const int Rate = 22050;

        static float Rms(float[] d, int from, int to)
        {
            double s = 0;
            for (int i = from; i < to; i++) s += d[i] * d[i];
            return (float)Math.Sqrt(s / Math.Max(1, to - from));
        }

        [Test]
        public void ToutesLesRecettesSontAudiblesEtBornees()
        {
            foreach (var id in SfxRecipes.All)
            for (int v = 0; v < SfxRecipes.Variants(id); v++)
            {
                var d = SfxRecipes.Render(id, v, Rate);
                Assert.Greater(d.Length, Rate / 50, $"{id}/{v} trop court");
                float peak = 0f;
                foreach (var x in d)
                {
                    Assert.IsFalse(float.IsNaN(x) || float.IsInfinity(x), $"{id}/{v} NaN");
                    peak = Math.Max(peak, Math.Abs(x));
                }
                Assert.LessOrEqual(peak, 1f, $"{id}/{v} sature");
                Assert.Greater(peak, 0.02f, $"{id}/{v} silencieux");
            }
        }

        [Test]
        public void LesSonsCourtsFinissentEnSilence()
        {
            foreach (var id in SfxRecipes.All)
            {
                if (SfxRecipes.IsLoop(id)) continue;
                var d = SfxRecipes.Render(id, 0, Rate);
                Assert.Less(Rms(d, d.Length - Rate / 100, d.Length), 0.01f, $"{id} coupé net (clic en fin)");
            }
        }

        [Test]
        public void RenduDeterministe()
        {
            CollectionAssert.AreEqual(SfxRecipes.Render(SfxId.Splat, 0, Rate), SfxRecipes.Render(SfxId.Splat, 0, Rate));
            CollectionAssert.AreEqual(MusicComposer.Render(MusicTrack.Menu, 8000), MusicComposer.Render(MusicTrack.Menu, 8000));
        }

        /// <summary>Fréquence dominante estimée par passages à zéro sur la partie tenue.</summary>
        static float ZeroCrossHz(float[] d, int from, int to)
        {
            int z = 0;
            for (int i = from + 1; i < to; i++) if ((d[i - 1] < 0f) != (d[i] < 0f)) z++;
            return z * 0.5f * Rate / (to - from);
        }

        [Test]
        public void LePlipDescendAvecLePalier()
        {
            float prev = float.MaxValue;
            for (int t = 1; t < SfxRecipes.PlipHz.Length; t++)
            {
                var d = SfxRecipes.Render(SfxId.Plip, t, Rate);
                float hz = ZeroCrossHz(d, 0, (int)(0.03f * Rate));
                Assert.Less(hz, prev, $"palier {t}");
                prev = hz;
            }
        }

        [Test]
        public void EnveloppeCommeWebAudio()
        {
            Assert.AreEqual(0.0001f, SynthBuffer.Envelope(0f, 0.3f, 0.2f), 1e-6f);
            Assert.AreEqual(0.3f, SynthBuffer.Envelope(0.005f, 0.3f, 0.2f), 1e-4f);
            Assert.AreEqual(0.0001f, SynthBuffer.Envelope(0.2f, 0.3f, 0.2f), 1e-5f);
            Assert.AreEqual(0f, SynthBuffer.Envelope(0.25f, 0.3f, 0.2f));
            Assert.AreEqual(62f, SynthBuffer.Glide(0.16f, 200f, 62f, 0.16f), 1e-3f);
            Assert.AreEqual(62f, SynthBuffer.Glide(0.2f, 200f, 62f, 0.16f), 1e-3f);
        }

        [Test]
        public void BoucleDeVentSansCouture()
        {
            var d = SfxRecipes.Render(SfxId.Wind, 0, Rate);
            Assert.AreEqual(2f, d.Length / (float)Rate, 0.01f);
            // le saut entre la fin et le début reste dans l'ordre d'un pas normal
            float maxStep = 0f;
            for (int i = 1; i < d.Length; i++) maxStep = Math.Max(maxStep, Math.Abs(d[i] - d[i - 1]));
            Assert.LessOrEqual(Math.Abs(d[0] - d[d.Length - 1]), maxStep * 1.01f);
            // niveau stable sur toute la boucle (fondu à puissance constante)
            float a = Rms(d, 0, Rate / 4), b = Rms(d, Rate, Rate + Rate / 4);
            Assert.AreEqual(1f, a / b, 0.35f);
        }

        [Test]
        public void MusiquesBouclentSurDesMesuresEntieres()
        {
            foreach (MusicTrack t in new[] { MusicTrack.Menu, MusicTrack.Match })
            {
                var spec = MusicComposer.SpecFor(t);
                var d = MusicComposer.Render(t, 8000);
                float expected = spec.Bars * 4 * 60f / spec.Bpm;
                Assert.AreEqual(expected, d.Length / 8000f, 0.01f, t.ToString());
                float peak = 0f; foreach (var x in d) peak = Math.Max(peak, Math.Abs(x));
                Assert.That(peak, Is.InRange(0.3f, 1f), t.ToString());
                // pas de trou : chaque demi-seconde contient du son
                for (int i = 0; i + 4000 <= d.Length; i += 4000)
                    Assert.Greater(Rms(d, i, i + 4000), 0.005f, $"{t} silence à {i / 8000f:0.0}s");
            }
        }

        [Test]
        public void BiquadPasseBasAttenueLesAigus()
        {
            var lo = new Biquad(FilterType.Lowpass, 500f, 0.7071f, Rate);
            var hi = new Biquad(FilterType.Lowpass, 500f, 0.7071f, Rate);
            float eLo = 0f, eHi = 0f;
            for (int i = 0; i < Rate / 10; i++)
            {
                float yl = lo.Process((float)Math.Sin(2 * Math.PI * 100 * i / Rate));
                float yh = hi.Process((float)Math.Sin(2 * Math.PI * 5000 * i / Rate));
                if (i > 500) { eLo += yl * yl; eHi += yh * yh; }
            }
            Assert.Greater(eLo, eHi * 50f);
        }
    }
}
