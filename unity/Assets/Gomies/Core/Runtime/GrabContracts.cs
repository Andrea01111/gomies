// ============================================================
// GOMIES — Contrat ATTRAPER (js/grab.js), implémenté par Character
// (GrabSystem), utilisé par Fall (pilotes) et le HUD (bouton ✊).
//   Services.Get<IGrabService>()
// Le pilote fait Bind(owner, motor, view) quand son Gomie est en chute,
// Unbind(owner) quand il atterrit / fusionne ; Press(owner) sur
// IFallInput.ConsumeGrab(). Le service se met à jour seul après les
// FixedUpdate des pilotes (avant le pas physique).
// ============================================================
using System;

namespace Gomies.Core
{
    /// <summary>off (pas en chute) · idle · ready (à portée) · grab (je tiens) · held (je suis tenu).</summary>
    public enum GrabStatus { Off, Idle, Ready, Grab, Held }

    public enum GrabEnd { Drop, Time, Lost, Reset }

    public interface IGrabService
    {
        void Bind(Owner owner, IFallMotor motor, IGomieView view);
        void Unbind(Owner owner);
        /// <summary>Bouton ✊ : attraper si à portée, lâcher si je tiens, se débattre si je suis tenu.</summary>
        void Press(Owner owner);
        GrabStatus Status(Owner owner);
        /// <summary>Pas de fusion en vol pendant une prise (+ immunité courte après).</summary>
        bool FuseLocked(Owner owner);
        void ResetAll();

        /// <summary>(capteur, victime).</summary>
        event Action<Owner, Owner> Grabbed;
        /// <summary>(capteur, victime, raison).</summary>
        event Action<Owner, Owner, GrabEnd> Released;
    }
}
