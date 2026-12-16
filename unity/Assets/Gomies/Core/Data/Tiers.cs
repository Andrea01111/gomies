// Chaîne d'évolution des Gomies : portage 1:1 de TIERS (prototype/js/config.js).
// C# pur (pas de UnityEngine) pour être utilisable par Gomies.Arena.Core
// et, plus tard, par le serveur du duel en ligne.
namespace Gomies.Core
{
    public readonly struct TierAttack
    {
        public readonly float Damage;
        public readonly float Cooldown;
        public readonly float Range;

        public TierAttack(float damage, float cooldown, float range)
        {
            Damage = damage; Cooldown = cooldown; Range = range;
        }
    }

    public sealed class TierDef
    {
        public readonly int Index;
        public readonly string Name;
        /// <summary>Échelle VISUELLE (rayon du modèle). Rayon de collision = R * Tiers.HitR.</summary>
        public readonly float R;
        public readonly float Hp;
        /// <summary>Null pour les paliers qui n'attaquent pas (0 et 1).</summary>
        public readonly TierAttack? Attack;
        /// <summary>Points gagnés quand on CRÉE ce palier.</summary>
        public readonly int Points;

        public TierDef(int index, string name, float r, float hp, TierAttack? attack, int points)
        {
            Index = index; Name = name; R = r; Hp = hp; Attack = attack; Points = points;
        }

        public float HitRadius => R * Tiers.HitR;
    }

    public static class Tiers
    {
        /// <summary>Rayon de collision = TierDef.R * HitR (le modèle mesure 2.07 de haut pour 0.81 de large).</summary>
        public const float HitR = 0.42f;

        /// <summary>Palier lâché dans le tube.</summary>
        public const int DropTier = 0;

        public static readonly TierDef[] All =
        {
            new TierDef(0, "P'tit Gom", 0.90f, 9999f, null, 0),
            new TierDef(1, "Gomit",     1.02f, 70f,   null, 2),
            new TierDef(2, "Gomie",     1.18f, 110f,  new TierAttack(9f,  4.2f, 10.5f), 4),
            new TierDef(3, "Gomax",     1.38f, 160f,  new TierAttack(12f, 3.9f, 12.0f), 7),
            new TierDef(4, "Goméga",    1.62f, 220f,  new TierAttack(16f, 3.6f, 13.5f), 11),
            new TierDef(5, "Gomzilla",  1.90f, 300f,  new TierAttack(21f, 3.2f, 15.0f), 16),
            new TierDef(6, "GOMYSSAH",  2.25f, 400f,  new TierAttack(27f, 2.8f, 16.5f), 22),
        };

        public static int Count => All.Length;

        /// <summary>Index du GOMYSSAH (victoire immédiate).</summary>
        public static int FinalTier => All.Length - 1;

        public static TierDef Get(int tier)
        {
            if (tier < 0) tier = 0;
            if (tier >= All.Length) tier = All.Length - 1;
            return All[tier];
        }

        /// <summary>Accessoire GLB porté à chaque palier (TIER_ACCESSORY d'assets.js). Null = aucun.</summary>
        public static readonly string[] Accessory = { null, "antenna", "hat", "glasses", "crown", "crown", "halo" };
    }
}
