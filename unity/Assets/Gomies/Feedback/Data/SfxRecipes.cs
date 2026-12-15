using System;

namespace Gomies.Feedback.Data
{
    /// <summary>Sons du jeu. Les valeurs sont stables (utilisées dans FeedbackLibrary pour remplacer un son par un fichier).</summary>
    public enum SfxId
    {
        Boing = 0,     // rebond gélatineux (impacts, obstacles, Attraper)
        Plip = 1,      // fusion, une variante par palier (0..6)
        Splat = 2,     // éclaboussure (atterrissage, mort, pression)
        Pew = 3,       // tir
        Ding = 4,      // points marqués
        Tick = 5,      // compte à rebours
        Go = 6,        // départ / prolongation
        Win = 7,
        Lose = 8,
        Spell = 9,
        Jackpot = 10,  // fusion finale (GOMYSSAH)
        UiTap = 20,
        UiConfirm = 21,
        UiBack = 22,
        UiError = 23,
        UiReward = 24,
        UiCoin = 25,
        Wind = 40,     // boucle de vent de chute
    }

    /// <summary>
    /// Recettes des sons, portées 1:1 de prototype/js/utils.js (Sfx) quand elles
    /// existent ; les sons d'interface, le jackpot et le vent en boucle sont nouveaux.
    /// Chaque son est rendu à force 1 : l'AudioManager module ensuite volume et
    /// hauteur (boing(s) du prototype ≈ hauteur s, volume s).
    /// </summary>
    public static class SfxRecipes
    {
        public static readonly SfxId[] All =
        {
            SfxId.Boing, SfxId.Plip, SfxId.Splat, SfxId.Pew, SfxId.Ding, SfxId.Tick, SfxId.Go,
            SfxId.Win, SfxId.Lose, SfxId.Spell, SfxId.Jackpot,
            SfxId.UiTap, SfxId.UiConfirm, SfxId.UiBack, SfxId.UiError, SfxId.UiReward, SfxId.UiCoin,
            SfxId.Wind,
        };

        /// <summary>Fréquence du plip par palier (prototype : 660, 545, 435, 345, 275 pour 1..5).</summary>
        public static readonly float[] PlipHz = { 660f, 660f, 545f, 435f, 345f, 275f, 220f };

        public static int Variants(SfxId id) => id == SfxId.Plip ? PlipHz.Length : 1;

        public static bool IsLoop(SfxId id) => id == SfxId.Wind;

        /// <summary>Rend un son. variant = palier pour Plip, ignoré sinon.</summary>
        public static float[] Render(SfxId id, int variant, int sampleRate)
        {
            SynthBuffer b;
            switch (id)
            {
                case SfxId.Boing:
                    b = new SynthBuffer(sampleRate, 0.3f);
                    b.Tone(Wave.Triangle, 200f, 0f, 0.22f, 0.34f, 62f, 0.16f);
                    b.Tone(Wave.Sine, 96f, 0f, 0.12f, 0.16f, 70f, 0.1f);
                    break;

                case SfxId.Plip:
                {
                    float f = PlipHz[Math.Max(0, Math.Min(variant, PlipHz.Length - 1))];
                    b = new SynthBuffer(sampleRate, 0.25f, seed: 0xA11CEu + (uint)variant);
                    b.Tone(Wave.Sine, f, 0f, 0.16f, 0.34f, f * 1.6f, 0.09f);
                    b.Tone(Wave.Sine, f * 2f, 0.03f, 0.12f, 0.1f, f * 2.8f, 0.08f);
                    b.Noise(0f, 0.06f, 0.06f, 1400f);
                    // gros paliers : sous-grave « gloup » en plus
                    if (variant >= 4) b.Tone(Wave.Sine, f * 0.5f, 0f, 0.22f, 0.08f * (variant - 3), f * 0.35f, 0.2f);
                    break;
                }

                case SfxId.Splat:
                    b = new SynthBuffer(sampleRate, 0.2f, seed: 0x5917u);
                    b.Noise(0f, 0.14f, 0.3f, 750f);
                    b.Tone(Wave.Sine, 150f, 0f, 0.1f, 0.12f, 60f, 0.09f);
                    break;

                case SfxId.Pew:
                    b = new SynthBuffer(sampleRate, 0.22f);
                    b.Tone(Wave.Saw, 860f, 0f, 0.16f, 0.09f, 260f, 0.15f);
                    break;

                case SfxId.Ding:
                    b = new SynthBuffer(sampleRate, 0.42f);
                    b.Tone(Wave.Sine, 988f, 0f, 0.34f, 0.22f);
                    b.Tone(Wave.Sine, 1319f, 0.05f, 0.3f, 0.14f);
                    break;

                case SfxId.Tick:
                    b = new SynthBuffer(sampleRate, 0.1f);
                    b.Tone(Wave.Square, 640f, 0f, 0.06f, 0.16f);
                    break;

                case SfxId.Go:
                    b = new SynthBuffer(sampleRate, 0.32f);
                    b.Tone(Wave.Square, 830f, 0f, 0.22f, 0.18f);
                    b.Tone(Wave.Sine, 1245f, 0.02f, 0.26f, 0.12f);
                    break;

                case SfxId.Win:
                {
                    b = new SynthBuffer(sampleRate, 0.85f);
                    float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
                    for (int i = 0; i < notes.Length; i++)
                    {
                        b.Tone(Wave.Sine, notes[i], i * 0.13f, 0.3f, 0.2f);
                        b.Tone(Wave.Triangle, notes[i] * 2f, i * 0.13f, 0.22f, 0.05f);
                    }
                    break;
                }

                case SfxId.Lose:
                {
                    b = new SynthBuffer(sampleRate, 0.85f);
                    float[] notes = { 392f, 311f, 262f, 196f };
                    for (int i = 0; i < notes.Length; i++)
                        b.Tone(Wave.Triangle, notes[i], i * 0.17f, 0.26f, 0.16f, notes[i] * 0.99f, 0.24f);
                    break;
                }

                case SfxId.Spell:
                    b = new SynthBuffer(sampleRate, 0.26f, seed: 0x5BE11u);
                    b.Tone(Wave.Sine, 520f, 0f, 0.2f, 0.14f, 1040f, 0.18f);
                    b.Noise(0f, 0.1f, 0.05f, 2600f, FilterType.Highpass);
                    break;

                case SfxId.Jackpot:
                {
                    // arpège montant + cloches + pluie d'étincelles : l'apparition du GOMYSSAH
                    b = new SynthBuffer(sampleRate, 1.5f, seed: 0x6A7u);
                    int[] midi = { 72, 76, 79, 84, 88, 91 };
                    for (int i = 0; i < midi.Length; i++)
                    {
                        float f = SynthBuffer.MidiToHz(midi[i]);
                        b.Bell(f, i * 0.07f, 0.7f, 0.16f);
                        b.Tone(Wave.Triangle, f * 0.5f, i * 0.07f, 0.18f, 0.05f);
                    }
                    b.Bell(SynthBuffer.MidiToHz(96), 0.45f, 1.0f, 0.12f, 0.6f);
                    b.Tone(Wave.Sine, 110f, 0f, 0.5f, 0.12f, 55f, 0.45f);
                    for (int i = 0; i < 10; i++) b.Noise(0.4f + i * 0.08f, 0.05f, 0.03f, 6500f, FilterType.Highpass);
                    break;
                }

                case SfxId.UiTap:
                    b = new SynthBuffer(sampleRate, 0.08f);
                    b.Tone(Wave.Sine, 880f, 0f, 0.05f, 0.18f, 1180f, 0.03f);
                    break;

                case SfxId.UiConfirm:
                    b = new SynthBuffer(sampleRate, 0.26f);
                    b.Tone(Wave.Sine, 660f, 0f, 0.1f, 0.18f);
                    b.Tone(Wave.Sine, 990f, 0.07f, 0.16f, 0.18f);
                    b.Tone(Wave.Triangle, 1980f, 0.07f, 0.1f, 0.03f);
                    break;

                case SfxId.UiBack:
                    b = new SynthBuffer(sampleRate, 0.2f);
                    b.Tone(Wave.Sine, 990f, 0f, 0.08f, 0.15f);
                    b.Tone(Wave.Sine, 660f, 0.06f, 0.12f, 0.15f);
                    break;

                case SfxId.UiError:
                    b = new SynthBuffer(sampleRate, 0.3f);
                    b.Tone(Wave.Square, 196f, 0f, 0.09f, 0.08f, 180f);
                    b.Tone(Wave.Square, 165f, 0.12f, 0.14f, 0.08f, 150f);
                    break;

                case SfxId.UiReward:
                {
                    b = new SynthBuffer(sampleRate, 0.9f, seed: 0xBEEFu);
                    int[] midi = { 79, 83, 86, 91 };
                    for (int i = 0; i < midi.Length; i++) b.Bell(SynthBuffer.MidiToHz(midi[i]), i * 0.06f, 0.5f, 0.15f, 0.5f);
                    b.Noise(0.2f, 0.3f, 0.025f, 7000f, FilterType.Highpass);
                    break;
                }

                case SfxId.UiCoin:
                    b = new SynthBuffer(sampleRate, 0.3f);
                    b.Tone(Wave.Square, 1319f, 0f, 0.06f, 0.07f);
                    b.Tone(Wave.Square, 1760f, 0.06f, 0.2f, 0.07f);
                    break;

                case SfxId.Wind:
                {
                    // bruit passe-bande 420 Hz, Q 0.55 (_buildWind) ; boucle de 2 s sans couture
                    b = new SynthBuffer(sampleRate, 2.5f, seed: 0x3141u);
                    var f = new Biquad(FilterType.Bandpass, 420f, 0.55f, sampleRate);
                    for (int i = 0; i < 2048; i++) f.Process(b.NextNoise()); // chauffe du filtre
                    for (int i = 0; i < b.Data.Length; i++) b.Data[i] = f.Process(b.NextNoise()) * 0.9f;
                    return b.LoopCrossfade(0.5f);
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(id), id, null);
            }
            b.Master(1f);
            return b.Data;
        }
    }
}
