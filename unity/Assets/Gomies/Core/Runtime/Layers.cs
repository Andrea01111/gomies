namespace Gomies.Core
{
    /// <summary>
    /// Couches physiques. Écrites dans ProjectSettings/TagManager par le menu
    /// Gomies > Setup. Utiliser ces constantes, jamais LayerMask.NameToLayer en dur.
    /// </summary>
    public static class Layers
    {
        public const int Gomie = 6;
        public const int ArenaFloor = 7;
        public const int Tube = 8;
        public const int Obstacle = 9;
        public const int Platform = 10;
        public const int Trigger = 11;

        public static readonly (int index, string name)[] All =
        {
            (Gomie, "Gomie"),
            (ArenaFloor, "ArenaFloor"),
            (Tube, "Tube"),
            (Obstacle, "Obstacle"),
            (Platform, "Platform"),
            (Trigger, "Trigger"),
        };

        public static int Mask(params int[] layers)
        {
            int m = 0;
            foreach (var l in layers) m |= 1 << l;
            return m;
        }
    }
}
