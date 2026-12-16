// ============================================================
// GOMIES — Profil de l'adversaire IA (niveaux de difficulté).
// C# pur : lu par la chute (FallAiPilot ← FallConfig.ai), l'arène
// (ArenaAi ← ArenaAiConfig) et le flux de match. « Normal » reprend
// exactement CFG.ai du prototype (difficulté modérée, symétrique).
// ============================================================
using System;

namespace Gomies.Core
{
    /// <summary>Niveau choisi par le joueur (duel IA, entraînement) ou déduit de la ligue (classé).</summary>
    public enum AiDifficulty : byte
    {
        /// <summary>Entraînement : l'IA ne lâche rien et ne lance aucun sort (cible immobile).</summary>
        Mannequin = 0,
        Facile = 1,
        Normal = 2,
        Difficile = 3,
        Expert = 4,
    }

    [Serializable]
    public sealed class AiProfile
    {
        public AiDifficulty difficulty = AiDifficulty.Normal;

        // ---- chute (prototype CFG.ai, FallConfig.ai) ----
        /// <summary>s entre deux recalculs de cible pendant la chute.</summary>
        public float reaction = 0.22f;
        /// <summary>Probabilité de rater un passage d'obstacle.</summary>
        public float mistake = 0.14f;
        /// <summary>Amplitude du bruit de pilotage.</summary>
        public float drift = 0.55f;
        /// <summary>0..1 précision du pilotage (et envie de plonger).</summary>
        public float skill = 0.85f;
        /// <summary>Probabilité de viser PILE (anticipe le manège).</summary>
        public float landSkill = 0.5f;
        /// <summary>Écart (u) d'une visée ratée : [min, max].</summary>
        public float landErrorMin = 1.2f, landErrorMax = 2.8f;

        // ---- arène (ArenaAiConfig) ----
        /// <summary>s entre deux rapprochements de paires.</summary>
        public float dragEvery = 4.5f;
        /// <summary>u/s² de rapprochement d'une paire.</summary>
        public float pullAccel = 7f;
        /// <summary>s entre deux décisions de sort.</summary>
        public float spellEvery = 0.7f;

        // ---- flux de match ----
        /// <summary>Délai (s) avant de sauter du plateau, au GO et après chaque atterrissage.</summary>
        public float jumpDelay;
        /// <summary>false = l'IA ne joue pas (mannequin d'entraînement).</summary>
        public bool active = true;

        public AiProfile Clone() => (AiProfile)MemberwiseClone();

        /// <summary>Interpolation champ par champ (t = 0 → a, 1 → b). La difficulté vient du plus proche.</summary>
        public static AiProfile Lerp(AiProfile a, AiProfile b, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float L(float x, float y) => x + (y - x) * t;
            return new AiProfile
            {
                difficulty = t < 0.5f ? a.difficulty : b.difficulty,
                reaction = L(a.reaction, b.reaction),
                mistake = L(a.mistake, b.mistake),
                drift = L(a.drift, b.drift),
                skill = L(a.skill, b.skill),
                landSkill = L(a.landSkill, b.landSkill),
                landErrorMin = L(a.landErrorMin, b.landErrorMin),
                landErrorMax = L(a.landErrorMax, b.landErrorMax),
                dragEvery = L(a.dragEvery, b.dragEvery),
                pullAccel = L(a.pullAccel, b.pullAccel),
                spellEvery = L(a.spellEvery, b.spellEvery),
                jumpDelay = L(a.jumpDelay, b.jumpDelay),
                active = t < 0.5f ? a.active : b.active,
            };
        }

        /// <summary>Indice de force 0..1 (pour l'affichage et les tests d'ordre).</summary>
        public float Strength =>
            active ? (skill + landSkill + (1f - mistake) + Clamp01(1f - reaction * 2f) + Clamp01(1f - dragEvery / 10f)) / 5f : 0f;

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }

    public static class AiProfiles
    {
        /// <summary>Profil d'un niveau de difficulté. Normal = valeurs du prototype.</summary>
        public static AiProfile For(AiDifficulty d)
        {
            switch (d)
            {
                case AiDifficulty.Mannequin:
                    return new AiProfile { difficulty = d, active = false, reaction = 1f, mistake = 1f, drift = 1f, skill = 0f, landSkill = 0f,
                        landErrorMin = 3f, landErrorMax = 5f, dragEvery = 999f, pullAccel = 0f, spellEvery = 999f, jumpDelay = 999f };
                case AiDifficulty.Facile:
                    return new AiProfile { difficulty = d, reaction = 0.45f, mistake = 0.32f, drift = 0.9f, skill = 0.55f, landSkill = 0.18f,
                        landErrorMin = 2.0f, landErrorMax = 3.6f, dragEvery = 6.5f, pullAccel = 5f, spellEvery = 2.2f, jumpDelay = 1.2f };
                case AiDifficulty.Difficile:
                    return new AiProfile { difficulty = d, reaction = 0.15f, mistake = 0.09f, drift = 0.35f, skill = 0.92f, landSkill = 0.65f,
                        landErrorMin = 0.9f, landErrorMax = 2.2f, dragEvery = 3.5f, pullAccel = 8f, spellEvery = 0.5f, jumpDelay = 0.35f };
                case AiDifficulty.Expert:
                    return new AiProfile { difficulty = d, reaction = 0.11f, mistake = 0.04f, drift = 0.22f, skill = 0.98f, landSkill = 0.8f,
                        landErrorMin = 0.6f, landErrorMax = 1.6f, dragEvery = 2.8f, pullAccel = 9f, spellEvery = 0.4f, jumpDelay = 0.15f };
                default:
                    return new AiProfile { difficulty = AiDifficulty.Normal, jumpDelay = 0.6f };
            }
        }

        /// <summary>
        /// Profil continu sur une échelle 0..1 (0 = Facile, 1/3 = Normal, 2/3 = Difficile, 1 = Expert).
        /// Utilisé par le matchmaking : la force suit les trophées de l'adversaire.
        /// </summary>
        public static AiProfile AtRating(float rating)
        {
            rating = rating < 0f ? 0f : rating > 1f ? 1f : rating;
            float x = rating * 3f;
            int i = x >= 3f ? 2 : (int)x;
            return AiProfile.Lerp(For((AiDifficulty)(i + 1)), For((AiDifficulty)(i + 2)), x - i);
        }
    }
}
