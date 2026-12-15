// ============================================================
// GOMIES — Arène · contrat de la VUE d'un Gomie dans la cuvette.
// Implémenté par ArenaGomieView (capsule procédurale) et, à
// l'intégration, par un adaptateur autour de l'IGomieView du module
// Character (voir unity/Assets/Gomies/Arena/README.md).
// La vue est un enfant du GameObject du Rigidbody : elle suit la
// position et la rotation du corps toute seule.
// ============================================================
using Gomies.Core;
using UnityEngine;

namespace Gomies.Arena
{
    public interface IArenaGomieVisual
    {
        // appelé une fois quand l'arène prend le Gomie en charge
        void Setup(Owner owner, int tier, int candyIndex, bool parasite, float visualRadius, float bodyRadius);
        void SquashKick(float k);
        void Stretch(float k);
        void Wobble(float k);
        void SetHp(float frac);
        void SetShield(bool on);
        // chaque pas fixe : vitesse (monde) et contact au sol
        void Animate(float dt, Vector3 velocity, bool grounded);
        // fusion : compression progressive (k = 0 → 1)
        void Collapse(float k);
        // le Gomie quitte l'arène : libère ce qui n'est pas enfant du corps
        void Release();
    }
}
