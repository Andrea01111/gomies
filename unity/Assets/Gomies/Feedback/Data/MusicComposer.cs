using System;

namespace Gomies.Feedback.Data
{
    public enum MusicTrack
    {
        None = 0,
        Menu = 1,   // accueil, boutique, coffres : calme, cloches
        Match = 2,  // partie : plus rapide, batterie et mélodie
    }

    /// <summary>
    /// Musique générée (C# pur) : boucles de 8 mesures, rendues une fois au
    /// démarrage, sans couture (les queues de notes reviennent au début).
    /// Style bonbon : basse triangle, nappe douce, arpèges de cloches, petite
    /// batterie et mélodie pentatonique répétée (motif A A' B A) pour la partie.
    /// Déterministe : même graine = même morceau.
    /// </summary>
    public static class MusicComposer
    {
        public sealed class Spec
        {
            public float Bpm;
            public int Bars = 8;
            /// <summary>Accords (fondamentale MIDI + qualité), un par mesure, répétés.</summary>
            public int[] Roots;
            public bool[] Minor;
            public bool Drums;
            public bool Lead;
            public uint Seed;
            public float Gain = 0.9f;
        }

        public static Spec SpecFor(MusicTrack track)
        {
            switch (track)
            {
                case MusicTrack.Menu:
                    // I – vi – IV – V en do majeur
                    return new Spec { Bpm = 92f, Roots = new[] { 48, 45, 41, 43 }, Minor = new[] { false, true, false, false },
                                      Drums = false, Lead = false, Seed = 0x6E3Eu, Gain = 0.85f };
                case MusicTrack.Match:
                    // vi – IV – I – V : plus d'élan
                    return new Spec { Bpm = 124f, Roots = new[] { 45, 41, 48, 43 }, Minor = new[] { true, false, false, false },
                                      Drums = true, Lead = true, Seed = 0x6A3Eu, Gain = 1.3f };
                default:
                    throw new ArgumentOutOfRangeException(nameof(track), track, null);
            }
        }

        public static float LengthSeconds(Spec s) => s.Bars * 4 * 60f / s.Bpm;

        public static float[] Render(MusicTrack track, int sampleRate) => Render(SpecFor(track), sampleRate);

        public static float[] Render(Spec s, int sampleRate)
        {
            float beat = 60f / s.Bpm;
            var b = new SynthBuffer(sampleRate, LengthSeconds(s), wrap: true, seed: s.Seed);
            var rng = new Random((int)s.Seed);

            // mélodie : 2 mesures de motif A, variante A', B, A
            int[] scale = { 0, 2, 4, 7, 9 }; // pentatonique majeure de do
            int[] motifA = MakeMotif(rng, 8), motifB = MakeMotif(rng, 8);

            for (int bar = 0; bar < s.Bars; bar++)
            {
                float t0 = bar * 4 * beat;
                int ci = bar % s.Roots.Length;
                int root = s.Roots[ci];
                bool minor = s.Minor[ci];
                int third = minor ? 3 : 4;
                int[] chord = { root, root + third, root + 7 };

                // basse : fondamentale / octave en croches pointées
                for (int k = 0; k < 4; k++)
                {
                    int n = k == 2 ? root + 12 : root;
                    b.Pad(Wave.Triangle, SynthBuffer.MidiToHz(n - 12), t0 + k * beat, beat * 0.55f, 0.16f, 0.01f, 0.06f);
                }

                // nappe : accord tenu, légèrement désaccordé
                foreach (int n in chord)
                    b.Pad(Wave.Sine, SynthBuffer.MidiToHz(n + 12), t0, 4 * beat * 0.98f, 0.035f, 0.35f, 0.4f, 0.004f);

                // arpège de cloches en croches (montée-descente)
                int[] arp = { 0, 1, 2, 1, 0, 1, 2, 1 };
                for (int k = 0; k < 8; k++)
                {
                    int n = chord[arp[k]] + 24 + (k >= 4 && k % 2 == 0 ? 12 : 0);
                    b.Bell(SynthBuffer.MidiToHz(n), t0 + k * beat * 0.5f, beat * 1.2f, s.Lead ? 0.045f : 0.07f);
                }

                if (s.Drums)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        float tb = t0 + k * beat;
                        if (k == 0 || k == 2) b.Kick(tb, 0.42f);
                        if (k == 1 || k == 3) b.Snare(tb, 0.16f);
                        b.Hat(tb + beat * 0.5f, 0.07f);
                        b.Hat(tb, 0.035f);
                    }
                    if (bar % 4 == 3) b.Kick(t0 + 3.5f * beat, 0.3f); // relance
                }
                else
                {
                    // menu : juste un léger shaker sur les temps faibles
                    for (int k = 0; k < 4; k++) b.Hat(t0 + (k + 0.5f) * beat, 0.025f, 0.05f);
                }

                if (s.Lead)
                {
                    int phrase = (bar / 2) % 4;        // A A' B A
                    int[] motif = phrase == 2 ? motifB : motifA;
                    int half = bar % 2;
                    for (int k = 0; k < 4; k++)
                    {
                        int step = motif[half * 4 + k];
                        if (step < 0) continue;     // silence
                        int deg = step + (phrase == 1 && half == 1 && k == 3 ? 1 : 0); // A' finit plus haut
                        int n = 72 + scale[deg % scale.Length] + 12 * (deg / scale.Length);
                        float f = SynthBuffer.MidiToHz(n);
                        float tn = t0 + k * beat;
                        b.Tone(Wave.Square, f, tn, beat * 0.8f, 0.035f, 0f, 0f, 0.01f);
                        b.Bell(f, tn, beat * 1.4f, 0.06f, 0.2f);
                    }
                }
            }

            // normalisation douce : crête vers ~0.8 puis saturation légère
            float peak = b.Peak();
            b.Master(peak > 1e-4f ? s.Gain * 0.8f / peak : 1f);
            return b.Data;
        }

        /// <summary>Motif de 8 noires : degrés de la gamme (0..6) ou -1 pour un silence.</summary>
        static int[] MakeMotif(Random rng, int len)
        {
            var m = new int[len];
            int deg = 2 + rng.Next(3);
            for (int i = 0; i < len; i++)
            {
                if (i % 4 == 3 && rng.NextDouble() < 0.5) { m[i] = -1; continue; }
                deg = Math.Max(0, Math.Min(6, deg + rng.Next(-2, 3)));
                m[i] = deg;
            }
            m[len - 1] = m[len - 1] < 0 ? -1 : 0; // retombe sur la tonique
            return m;
        }
    }
}
