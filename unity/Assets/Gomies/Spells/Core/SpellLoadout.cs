// ============================================================
// GOMIES — Sorts · la main d'un camp pour une partie.
// C'est ici que la collection « paie » en partie : chaque emplacement
// garde le multiplicateur de niveau de SA carte (joueur) ou de la ligue
// (IA), figé au début du match comme dans Clash Royale.
// ============================================================
using System;
using System.Collections.Generic;

namespace Gomies.Spells
{
    public sealed class SpellLoadout
    {
        readonly SpellDef[] _slots;
        readonly float[] _mult;
        readonly SpellParams[] _params;

        public int Count => _slots.Length;
        public SpellDef this[int slot] => _slots[slot];

        SpellLoadout(SpellDef[] slots, float[] mult, float maxMultiplier)
        {
            _slots = slots;
            _mult = mult;
            _params = new SpellParams[slots.Length];
            for (int i = 0; i < slots.Length; i++) _params[i] = SpellParams.For(slots[i], mult[i], maxMultiplier);
        }

        public float Multiplier(int slot) => _params[slot].Multiplier;
        public SpellParams Params(int slot) => _params[slot];

        public int SlotOf(string cardId)
        {
            for (int i = 0; i < _slots.Length; i++) if (_slots[i].CardId == cardId) return i;
            return -1;
        }

        /// <summary>
        /// Main construite à partir des sorts (rangés par Slot) et d'une fonction
        /// cardId → multiplicateur (ISpellLevels.SpellMultiplier). null = niveau 1.
        /// </summary>
        public static SpellLoadout Build(IEnumerable<SpellDef> spells, Func<string, float> multiplier, float maxMultiplier = float.MaxValue)
        {
            if (spells == null) throw new ArgumentNullException(nameof(spells));
            var list = new List<SpellDef>(spells);
            list.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            var mult = new float[list.Count];
            for (int i = 0; i < list.Count; i++) mult[i] = multiplier != null ? multiplier(list[i].CardId) : 1f;
            return new SpellLoadout(list.ToArray(), mult, maxMultiplier);
        }

        /// <summary>Main par défaut (SpellBook.All), toutes les cartes au même niveau.</summary>
        public static SpellLoadout AtLevel(int level, SpellBalance balance = null)
        {
            float k = Gomies.Meta.Rules.SpellMultiplier(level);
            return Build(SpellBook.All, _ => k, balance?.MaxMultiplier ?? float.MaxValue);
        }
    }
}
