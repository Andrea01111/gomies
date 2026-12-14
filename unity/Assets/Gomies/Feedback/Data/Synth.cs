using System;

namespace Gomies.Feedback.Data
{
    public enum Wave { Sine, Triangle, Square, Saw }

    public enum FilterType { Lowpass, Highpass, Bandpass }

    /// <summary>
    /// Petit synthétiseur hors ligne (C# pur, sans Unity) : rend des sons dans un
    /// tampon mono, avec les mêmes briques que le Sfx WebAudio du prototype
    /// (prototype/js/utils.js) : oscillateur à glissando exponentiel, bruit
    /// filtré (biquad RBJ), enveloppe attaque/release exponentielle.
    /// Utilisé au démarrage pour fabriquer les AudioClip (aucun fichier audio
    /// à licencier) et testable hors éditeur.
    /// </summary>
    public sealed class SynthBuffer
    {
        public readonly int SampleRate;
        public readonly float[] Data;
        /// <summary>Si vrai, ce qui dépasse la fin revient au début (boucles musicales sans couture).</summary>
        public readonly bool Wrap;

        uint _rng;

        public SynthBuffer(int sampleRate, float seconds, bool wrap = false, uint seed = 0x9E3779B9u)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            SampleRate = sampleRate;
            Data = new float[Math.Max(1, (int)Math.Ceiling(seconds * sampleRate))];
            Wrap = wrap;
            _rng = seed == 0 ? 1u : seed;
        }

        public float Duration => Data.Length / (float)SampleRate;

        /// <summary>Bruit blanc déterministe dans [-1, 1] (xorshift32).</summary>
        public float NextNoise()
        {
            uint x = _rng;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            _rng = x;
            return (x / (float)uint.MaxValue) * 2f - 1f;
        }

        /// <summary>Valeur de l'enveloppe WebAudio : 0.0001 → peak (rampe expo sur attack) → 0.0001 à dur.</summary>
        public static float Envelope(float t, float peak, float dur, float attack = 0.005f)
        {
            if (t < 0f || t > dur) return 0f;
            const float floor = 0.0001f;
            peak = Math.Max(peak, 0.0002f);
            attack = Math.Min(attack, dur * 0.5f);
            if (t < attack) return floor * (float)Math.Pow(peak / floor, t / attack);
            float k = (t - attack) / Math.Max(1e-6f, dur - attack);
            return peak * (float)Math.Pow(floor / peak, k);
        }

        /// <summary>Fréquence instantanée : f0 → f1 en rampe exponentielle sur rampT, puis tenue.</summary>
        public static float Glide(float t, float f0, float f1, float rampT)
        {
            if (rampT <= 0f || f1 <= 0f || t >= rampT) return f1 > 0f ? f1 : f0;
            return f0 * (float)Math.Pow(Math.Max(f1, 1f) / f0, t / rampT);
        }

        public static float Osc(Wave w, double phase)
        {
            double p = phase - Math.Floor(phase);
            switch (w)
            {
                case Wave.Sine: return (float)Math.Sin(p * 2.0 * Math.PI);
                case Wave.Triangle: return (float)(p < 0.5 ? 4.0 * p - 1.0 : 3.0 - 4.0 * p);
                case Wave.Square: return p < 0.5 ? 1f : -1f;
                default: return (float)(2.0 * p - 1.0);
            }
        }

        void Add(int i, float v)
        {
            if (i < 0) return;
            if (i >= Data.Length)
            {
                if (!Wrap) return;
                i %= Data.Length;
            }
            Data[i] += v;
        }

        /// <summary>
        /// Oscillateur (port de Sfx._osc) : démarre à t0, dure dur, glisse de f0 à f1 en rampT.
        /// f1 &lt;= 0 : fréquence fixe.
        /// </summary>
        public void Tone(Wave wave, float f0, float t0, float dur, float peak,
                         float f1 = 0f, float rampT = 0f, float attack = 0.005f)
        {
            int start = (int)Math.Round(t0 * SampleRate);
            int n = (int)Math.Ceiling(dur * SampleRate);
            if (rampT <= 0f) rampT = dur;
            double phase = 0;
            float dt = 1f / SampleRate;
            for (int k = 0; k < n; k++)
            {
                float t = k * dt;
                float f = f1 > 0f ? Glide(t, f0, f1, rampT) : f0;
                Add(start + k, Osc(wave, phase) * Envelope(t, peak, dur, attack));
                phase += f * dt;
            }
        }

        /// <summary>Bruit blanc filtré (port de Sfx._noise).</summary>
        public void Noise(float t0, float dur, float peak, float cutoff,
                          FilterType type = FilterType.Lowpass, float q = 0.7071f, float attack = 0.004f)
        {
            int start = (int)Math.Round(t0 * SampleRate);
            int n = (int)Math.Ceiling(dur * SampleRate);
            var f = new Biquad(type, cutoff, q, SampleRate);
            float dt = 1f / SampleRate;
            for (int k = 0; k < n; k++)
                Add(start + k, f.Process(NextNoise()) * Envelope(k * dt, peak, dur, attack));
        }

        /// <summary>Note « cloche » : sinus + harmoniques, décroissance exponentielle (musique).</summary>
        public void Bell(float freq, float t0, float dur, float peak, float bright = 0.35f)
        {
            int start = (int)Math.Round(t0 * SampleRate);
            int n = (int)Math.Ceiling(dur * SampleRate);
            float dt = 1f / SampleRate;
            float decay = 5.5f / dur;
            for (int k = 0; k < n; k++)
            {
                float t = k * dt;
                double ph = freq * t;
                float a = (float)Math.Exp(-decay * t) * Math.Min(1f, t / 0.004f);
                float v = Osc(Wave.Sine, ph) + bright * Osc(Wave.Sine, ph * 2.0) * (float)Math.Exp(-decay * 2f * t)
                        + bright * 0.4f * Osc(Wave.Sine, ph * 3.0) * (float)Math.Exp(-decay * 3f * t);
                Add(start + k, v * a * peak);
            }
        }

        /// <summary>Note tenue avec attaque/relâchement linéaires (nappes, basse).</summary>
        public void Pad(Wave wave, float freq, float t0, float dur, float peak, float attack, float release, float detune = 0f)
        {
            int start = (int)Math.Round(t0 * SampleRate);
            int n = (int)Math.Ceiling((dur + release) * SampleRate);
            float dt = 1f / SampleRate;
            for (int k = 0; k < n; k++)
            {
                float t = k * dt;
                float a = t < attack ? t / attack : t < dur ? 1f : Math.Max(0f, 1f - (t - dur) / release);
                float v = Osc(wave, freq * t);
                if (detune != 0f) v = 0.5f * (v + Osc(wave, freq * (1f + detune) * t + 0.37));
                Add(start + k, v * a * peak);
            }
        }

        /// <summary>Grosse caisse : sinus qui plonge (120 → 45 Hz).</summary>
        public void Kick(float t0, float peak)
        {
            Tone(Wave.Sine, 125f, t0, 0.2f, peak, 44f, 0.12f, 0.002f);
            Noise(t0, 0.012f, peak * 0.25f, 3000f);
        }

        public void Snare(float t0, float peak)
        {
            Noise(t0, 0.13f, peak, 1900f, FilterType.Bandpass, 0.8f);
            Tone(Wave.Triangle, 230f, t0, 0.07f, peak * 0.45f, 180f);
        }

        public void Hat(float t0, float peak, float dur = 0.035f) =>
            Noise(t0, dur, peak, 7000f, FilterType.Highpass);

        /// <summary>Saturation douce + gain final : garde le tampon dans [-1, 1].</summary>
        public void Master(float gain)
        {
            for (int i = 0; i < Data.Length; i++)
            {
                float x = Data[i] * gain;
                // tanh rationnel : transparent sous ~0.5, sature en douceur au-delà
                Data[i] = x <= -3f ? -1f : x >= 3f ? 1f : x * (27f + x * x) / (27f + 9f * x * x);
            }
        }

        /// <summary>Fond enchaîné des extrémités pour une boucle sans clic (bruit stationnaire).</summary>
        public float[] LoopCrossfade(float fadeSeconds)
        {
            int f = Math.Min(Data.Length / 2, (int)(fadeSeconds * SampleRate));
            int len = Data.Length - f;
            var o = new float[len];
            Array.Copy(Data, o, len);
            for (int i = 0; i < f; i++)
            {
                float k = i / (float)f;
                // puissance constante : le bruit non corrélé garde son niveau
                o[i] = Data[i] * (float)Math.Sin(k * Math.PI * 0.5) + Data[len + i] * (float)Math.Cos(k * Math.PI * 0.5);
            }
            return o;
        }

        public float Peak()
        {
            float m = 0f;
            for (int i = 0; i < Data.Length; i++) m = Math.Max(m, Math.Abs(Data[i]));
            return m;
        }

        public static float MidiToHz(int midi) => 440f * (float)Math.Pow(2.0, (midi - 69) / 12.0);
    }

    /// <summary>Filtre biquad (Audio EQ Cookbook, R. Bristow-Johnson).</summary>
    public struct Biquad
    {
        float _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;

        public Biquad(FilterType type, float cutoff, float q, int sampleRate)
        {
            cutoff = Math.Max(10f, Math.Min(cutoff, sampleRate * 0.45f));
            double w = 2.0 * Math.PI * cutoff / sampleRate;
            double cs = Math.Cos(w), alpha = Math.Sin(w) / (2.0 * Math.Max(0.05f, q));
            double b0, b1, b2;
            switch (type)
            {
                case FilterType.Highpass: b0 = (1 + cs) / 2; b1 = -(1 + cs); b2 = (1 + cs) / 2; break;
                case FilterType.Bandpass: b0 = alpha; b1 = 0; b2 = -alpha; break; // gain 0 dB au pic
                default: b0 = (1 - cs) / 2; b1 = 1 - cs; b2 = (1 - cs) / 2; break;
            }
            double a0 = 1 + alpha;
            _b0 = (float)(b0 / a0); _b1 = (float)(b1 / a0); _b2 = (float)(b2 / a0);
            _a1 = (float)(-2 * cs / a0); _a2 = (float)((1 - alpha) / a0);
            _x1 = _x2 = _y1 = _y2 = 0f;
        }

        public float Process(float x)
        {
            float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            return y;
        }
    }
}
