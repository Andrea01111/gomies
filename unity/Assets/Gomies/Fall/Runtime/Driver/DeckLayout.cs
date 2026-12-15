using UnityEngine;

namespace Gomies.Fall
{
    /// <summary>
    /// Emplacements du plateau de départ (fall.js deckSlot) : le joueur 0
    /// côté caméra (+Z), les autres répartis sur le cercle deckSlotR.
    /// </summary>
    public static class DeckLayout
    {
        public struct SlotInfo { public float x, z, a; public Vector3 Position(float y) => new Vector3(x, y, z); }

        public static SlotInfo Slot(int i, int n, FallConfig cfg)
        {
            float a = Mathf.PI / 2f + i / (float)Mathf.Max(1, n) * Mathf.PI * 2f;
            float r = cfg.tube.deckSlotR;
            return new SlotInfo { x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r, a = a };
        }
    }
}
