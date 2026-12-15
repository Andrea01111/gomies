using System;

namespace Gomies.Core
{
    /// <summary>
    /// Sorts en partie (implémenté par le module Spells, Services.Get&lt;ISpellCaster&gt;()).
    /// Pour le HUD et les IA des autres modules, sans référencer Gomies.Spells.
    /// Les deux camps ont la même main (emplacements 0..SlotCount-1), à des niveaux différents.
    /// </summary>
    public interface ISpellCaster
    {
        /// <summary>Partie en cours (énergie qui se recharge, sorts lançables).</summary>
        bool Running { get; }
        int SlotCount { get; }
        float MaxEnergy { get; }
        float Energy(Owner owner);
        /// <summary>Id de la carte (Catalog.Cards[].Id) à cet emplacement.</summary>
        string CardIdAt(Owner owner, int slot);
        int Cost(Owner owner, int slot);
        /// <summary>Multiplicateur de niveau figé pour la partie (1 = niveau 1).</summary>
        float Power(Owner owner, int slot);
        float CooldownLeft(Owner owner, int slot);
        /// <summary>true si TryCast réussirait maintenant (bouton actif).</summary>
        bool CanCast(Owner owner, int slot);
        bool TryCast(Owner owner, int slot);
        /// <summary>Gain d'énergie hors règles standard (bonus d'arène, pads…).</summary>
        void AddEnergy(Owner owner, float amount);
        /// <summary>(camp, emplacement, id de carte) après un lancement réussi.</summary>
        event Action<Owner, int, string> SpellCast;
    }
}
