// ============================================================
// GOMIES — Sorts · données de gameplay des cartes de sorts.
// Les cartes (nom, rareté, niveaux) vivent dans Meta.Data/Catalog ;
// ici : ce que chaque carte FAIT en partie (zone, coût, recharge,
// valeurs de base) et quelles valeurs le niveau de la carte renforce.
// Valeurs de base = CFG.spells / CFG.energy du prototype ; coûts et
// recharges différenciés = équilibrage de base (voir Spells/README.md).
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Meta;

namespace Gomies.Spells
{
    /// <summary>Où un sort agit.</summary>
    public enum SpellZone
    {
        Fall,   // sur son Gomie en chute (Bouclier, Turbo)
        Arena,  // sur ses Gomies / l'adversaire dans la cuvette (Aimant, Onde)
    }

    /// <summary>Valeurs d'un sort que le niveau de la carte peut renforcer.</summary>
    [Flags]
    public enum SpellStat
    {
        None = 0,
        Duration = 1,
        Damage = 2,
        Push = 4,
        Radius = 8,
    }

    public sealed class SpellDef
    {
        /// <summary>Id de la carte (Catalog.Cards[].Id).</summary>
        public string CardId;
        /// <summary>Emplacement dans la main (Catalog.Cards[].Slot).</summary>
        public int Slot;
        public SpellZone Zone;
        /// <summary>Énergie dépensée (jauge 0..SpellBalance.EnergyMax).</summary>
        public int Cost;
        /// <summary>Verrou de l'emplacement après un lancement (s), anti double-tap et anti-rafale.</summary>
        public float Cooldown;

        // valeurs de base au niveau 1 (0 = sans objet)
        public float Duration, Damage, Push, Radius;

        /// <summary>Valeurs multipliées par le bonus de niveau (miroir de Catalog.Cards[].Boost).</summary>
        public SpellStat Boosted;

        public CardDef Card => SpellBook.CardOf(CardId);
    }

    public static class SpellBook
    {
        /// <summary>
        /// Les 4 sorts du prototype. Coûts : 35 partout dans le prototype ;
        /// ici échelonnés selon l'impact (Turbo &lt; Bouclier &lt; Aimant &lt; Onde),
        /// la moyenne reste ~34 pour garder le tempo de la v0.4.
        /// </summary>
        public static readonly SpellDef[] All =
        {
            new SpellDef
            {
                CardId = "shield", Slot = 0, Zone = SpellZone.Fall, Cost = 30, Cooldown = 1f,
                Duration = 3.5f, Boosted = SpellStat.Duration,
            },
            new SpellDef
            {
                CardId = "turbo", Slot = 1, Zone = SpellZone.Fall, Cost = 25, Cooldown = 1f,
                Duration = 3.0f, Boosted = SpellStat.Duration,
            },
            new SpellDef
            {
                CardId = "magnet", Slot = 2, Zone = SpellZone.Arena, Cost = 35, Cooldown = 1.5f,
                Duration = 3.0f, Boosted = SpellStat.Duration,
            },
            new SpellDef
            {
                CardId = "wave", Slot = 3, Zone = SpellZone.Arena, Cost = 45, Cooldown = 4f,
                Damage = 12f, Push = 22f, Radius = 8.5f, Boosted = SpellStat.Damage | SpellStat.Push,
            },
        };

        /// <summary>Correspondance clés de boost du prototype (CFG.spells.*) → valeur renforcée.</summary>
        public static readonly IReadOnlyDictionary<string, SpellStat> BoostKeys = new Dictionary<string, SpellStat>
        {
            { "shieldDuration", SpellStat.Duration },
            { "turboDuration", SpellStat.Duration },
            { "magnetDuration", SpellStat.Duration },
            { "ondeDmg", SpellStat.Damage },
            { "ondePush", SpellStat.Push },
            { "ondeRadius", SpellStat.Radius },
        };

        public static SpellDef Get(string cardId)
        {
            foreach (var s in All) if (s.CardId == cardId) return s;
            return null;
        }

        public static SpellDef AtSlot(int slot)
        {
            foreach (var s in All) if (s.Slot == slot) return s;
            return null;
        }

        public static CardDef CardOf(string cardId)
        {
            foreach (var c in Catalog.Cards) if (c.Id == cardId) return c;
            return null;
        }

        /// <summary>Plus petit coût de la main (pour l'équilibrage et l'IA).</summary>
        public static int CheapestCost
        {
            get
            {
                int m = int.MaxValue;
                foreach (var s in All) m = Math.Min(m, s.Cost);
                return m;
            }
        }
    }
}
