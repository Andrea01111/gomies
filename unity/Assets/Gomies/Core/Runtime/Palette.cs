using UnityEngine;

namespace Gomies.Core
{
    /// <summary>Couleurs du jeu (COLORS et CANDY de prototype/js/config.js).</summary>
    public static class Palette
    {
        // couleurs des camps : suivent le mode daltonien des réglages (OwnerColors)
        public static Color You => Hex(OwnerColors.Main(Owner.You, Accessibility.ColorVision));
        public static Color YouDeep => Hex(OwnerColors.Deep(Owner.You, Accessibility.ColorVision));
        public static Color Ai => Hex(OwnerColors.Main(Owner.Ai, Accessibility.ColorVision));
        public static Color AiDeep => Hex(OwnerColors.Deep(Owner.Ai, Accessibility.ColorVision));
        public static readonly Color Gold = Hex(0xFFC93C);
        public static readonly Color Ink = Hex(0x2B2140);
        public static readonly Color Cream = Hex(0xFFF6E9);
        public static readonly Color Mint = Hex(0x4FE08A);
        public static readonly Color Sky = Hex(0x9ED8FF);
        /// <summary>Gelée turquoise du personnage de référence (Images/Personnage/image.jpeg).</summary>
        public static readonly Color Jelly = Hex(0x2596A4);

        /// <summary>Palette bonbon : chaque Gomie reçoit une couleur aléatoire, le camp se lit à l'outline/anneau.</summary>
        public static readonly Color[] Candy =
        {
            Hex(0x2FA8FF), // bleu
            Hex(0xFFD400), // jaune
            Hex(0xFF5FA8), // rose
            Hex(0x9B5BFF), // violet
            Hex(0xFF8A1F), // orange
            Hex(0x21E0CE), // turquoise
        };

        public static Color OwnerColor(Owner o) => o == Owner.You ? You : Ai;

        public static Color RandomCandy() => Candy[Random.Range(0, Candy.Length)];

        public static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
