// ============================================================
// GOMIES — Sorts · effets en jeu.
// Le lanceur (SpellCaster) ne connaît ni la chute ni l'arène : il appelle
// ISpellEffects. SpellEffects est un registre cardId → effet ; le module
// d'intégration (Spells/Integration) y branche FallDriver et ArenaRules.
// Ajouter une carte = une entrée dans SpellBook + un Register ici.
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Spells
{
    public interface ISpellEffects
    {
        /// <summary>Le sort peut-il agir maintenant (Gomie en chute, Gomies dans l'arène…) ?</summary>
        bool CanApply(Owner owner, SpellDef spell);

        /// <summary>Applique le sort avec les valeurs du lanceur. false = rien ne s'est passé (pas d'énergie dépensée).</summary>
        bool Apply(Owner owner, SpellDef spell, SpellParams p);
    }

    public sealed class SpellEffects : ISpellEffects
    {
        struct Entry
        {
            public Func<Owner, bool> Can;
            public Func<Owner, SpellParams, bool> Apply;
        }

        readonly Dictionary<string, Entry> _map = new Dictionary<string, Entry>();

        /// <summary>Branche (ou remplace) l'effet d'une carte.</summary>
        public SpellEffects Register(string cardId, Func<Owner, bool> canApply, Func<Owner, SpellParams, bool> apply)
        {
            if (string.IsNullOrEmpty(cardId)) throw new ArgumentException("cardId vide", nameof(cardId));
            _map[cardId] = new Entry { Can = canApply ?? (_ => true), Apply = apply ?? throw new ArgumentNullException(nameof(apply)) };
            return this;
        }

        public bool Has(string cardId) => _map.ContainsKey(cardId);

        public bool CanApply(Owner owner, SpellDef spell) =>
            spell != null && _map.TryGetValue(spell.CardId, out var e) && e.Can(owner);

        public bool Apply(Owner owner, SpellDef spell, SpellParams p) =>
            spell != null && _map.TryGetValue(spell.CardId, out var e) && e.Can(owner) && e.Apply(owner, p);
    }
}
