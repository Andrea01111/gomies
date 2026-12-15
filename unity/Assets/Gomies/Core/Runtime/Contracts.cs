using UnityEngine;

namespace Gomies.Core
{
    /// <summary>
    /// Simulation de l'arène (implémentée par le module Arena).
    /// La phase de chute appelle LandDrop quand un Gomie atterrit.
    /// </summary>
    public interface IArenaSim
    {
        /// <summary>Fait apparaître un Gomie dans l'arène. popVy : vitesse verticale initiale (petit saut).</summary>
        void Spawn(Owner owner, int tier, Vector3 position, float popVy = 0f);

        /// <summary>
        /// Atterrissage d'un Gomie lâché. Gère la règle « chute PILE sur un Gomie = fusion »
        /// (arenaSim.landDrop). Retourne true si l'atterrissage a déclenché une fusion.
        /// </summary>
        bool LandDrop(Owner owner, int tier, Vector3 position, Vector3 velocity);

        /// <summary>Nombre de Gomies vivants par palier pour un camp (taille = Tiers.Count).</summary>
        int[] CountByTier(Owner owner);

        /// <summary>Meilleur palier vivant d'un camp (-1 si aucun).</summary>
        int BestTier(Owner owner);

        /// <summary>Rayon courant de la cuvette (centre = origine du monde).</summary>
        float Radius { get; }
    }

    /// <summary>Cadrages de la caméra (main.js _updateCamera).</summary>
    public enum CameraMode
    {
        Deck,    // plateau de départ : plan large
        Fall,    // derrière le Gomie en chute (cap + inclinaison au doigt)
        Arena,   // plan fixe sur la cuvette
    }

    /// <summary>
    /// Ce que la caméra suit. Implémenté par le pilote du Gomie du joueur
    /// (module Character / Fall). CameraRig.SetTarget(target).
    /// </summary>
    public interface ICameraTarget
    {
        Vector3 Position { get; }
        /// <summary>Cap horizontal en radians (0 = la caméra regarde vers -Z, derrière = +Z).</summary>
        float Heading { get; }
        /// <summary>Inclinaison du bras caméra en radians (slide vertical), 0 = neutre.</summary>
        float Pitch { get; }
        CameraMode Mode { get; }
    }

    /// <summary>Accès au bonus de niveau des cartes de sorts pour la partie en cours.</summary>
    public interface ISpellLevels
    {
        /// <summary>Multiplicateur de puissance d'une carte (1 + 6 % par niveau au-dessus de 1).</summary>
        float SpellMultiplier(Owner owner, string cardId);
    }
}
