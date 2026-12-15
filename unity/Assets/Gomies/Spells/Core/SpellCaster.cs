// ============================================================
// GOMIES — Sorts · règles de lancement (main.js castSpell).
// Ordre des vérifications : partie en cours → emplacement → recharge →
// énergie → effet applicable. L'énergie n'est dépensée que si l'effet
// a réellement eu lieu (comme le prototype).
// C# pur : testable hors éditeur (Spells/Tests/EditMode).
// ============================================================
using System;
using Gomies.Core;

namespace Gomies.Spells
{
    public enum CastOutcome
    {
        Cast,           // lancé, énergie dépensée
        NotRunning,     // pas de partie en cours
        BadSlot,        // emplacement inexistant
        Cooldown,       // emplacement encore verrouillé
        NoEnergy,       // énergie insuffisante
        NotApplicable,  // rien à cibler (pas en chute, arène vide, effet non branché…)
    }

    public readonly struct SpellCastInfo
    {
        public readonly Owner Owner;
        public readonly int Slot;
        public readonly SpellDef Spell;
        public readonly SpellParams Params;

        public SpellCastInfo(Owner owner, int slot, SpellDef spell, SpellParams p)
        {
            Owner = owner; Slot = slot; Spell = spell; Params = p;
        }
    }

    public sealed class SpellCaster
    {
        readonly SpellLoadout[] _loadouts = new SpellLoadout[OwnerUtil.Count];
        readonly float[][] _cd = new float[OwnerUtil.Count][];

        public SpellBalance Balance { get; }
        public EnergyMeter Energy { get; }
        public ISpellEffects Effects { get; set; }
        public bool Running { get; private set; }

        /// <summary>Sort lancé (HUD, audio, annonces « BOUCLIER ! » / « IA : ONDE »).</summary>
        public event Action<SpellCastInfo> Cast;

        public SpellCaster(SpellBalance balance, ISpellEffects effects = null)
        {
            Balance = balance ?? new SpellBalance();
            Energy = new EnergyMeter(Balance);
            Effects = effects;
            var lv1 = SpellLoadout.AtLevel(1, Balance);
            for (int i = 0; i < OwnerUtil.Count; i++) SetLoadout((Owner)i, lv1);
        }

        public SpellLoadout Loadout(Owner o) => _loadouts[(int)o];

        /// <summary>Nouvelle partie : mains figées, énergie de départ, recharges remises à zéro.</summary>
        public void BeginMatch(SpellLoadout you, SpellLoadout ai)
        {
            SetLoadout(Owner.You, you ?? throw new ArgumentNullException(nameof(you)));
            SetLoadout(Owner.Ai, ai ?? throw new ArgumentNullException(nameof(ai)));
            Energy.Reset();
            Running = true;
        }

        public void EndMatch() => Running = false;

        public void Tick(float dt, int bestTierYou, int bestTierAi)
        {
            if (!Running || dt <= 0f) return;
            Energy.Tick(dt, bestTierYou, bestTierAi);
            foreach (var cds in _cd)
                for (int i = 0; i < cds.Length; i++) if (cds[i] > 0f) cds[i] = Math.Max(0f, cds[i] - dt);
        }

        public float CooldownLeft(Owner o, int slot)
        {
            var cds = _cd[(int)o];
            return slot >= 0 && slot < cds.Length ? cds[slot] : 0f;
        }

        /// <summary>Ce que donnerait TryCast, sans rien changer (boutons du HUD, IA).</summary>
        public CastOutcome Check(Owner o, int slot)
        {
            if (!Running) return CastOutcome.NotRunning;
            var lo = _loadouts[(int)o];
            if (slot < 0 || slot >= lo.Count) return CastOutcome.BadSlot;
            if (_cd[(int)o][slot] > 0f) return CastOutcome.Cooldown;
            var def = lo[slot];
            if (!Energy.CanAfford(o, def.Cost)) return CastOutcome.NoEnergy;
            if (Effects == null || !Effects.CanApply(o, def)) return CastOutcome.NotApplicable;
            return CastOutcome.Cast;
        }

        public CastOutcome TryCast(Owner o, int slot)
        {
            var r = Check(o, slot);
            if (r != CastOutcome.Cast) return r;
            var lo = _loadouts[(int)o];
            var def = lo[slot];
            var p = lo.Params(slot);
            if (!Effects.Apply(o, def, p)) return CastOutcome.NotApplicable;
            Energy.TrySpend(o, def.Cost);
            _cd[(int)o][slot] = def.Cooldown;
            Cast?.Invoke(new SpellCastInfo(o, slot, def, p));
            return CastOutcome.Cast;
        }

        public CastOutcome TryCast(Owner o, string cardId) => TryCast(o, _loadouts[(int)o].SlotOf(cardId));

        // ---- gains d'énergie (main.js _onMerge, perfect, _onPad) ----
        public void OnMerge(Owner o) { if (Running) Energy.Add(o, Balance.FromMerge); }
        public void OnPerfectFall(Owner o) { if (Running) Energy.Add(o, Balance.FromPerfect); }
        public void OnPad(Owner o) { if (Running) Energy.Add(o, Balance.FromPad); }
        public void AddEnergy(Owner o, float amount) { if (Running) Energy.Add(o, amount); }

        void SetLoadout(Owner o, SpellLoadout lo)
        {
            _loadouts[(int)o] = lo;
            _cd[(int)o] = new float[lo.Count];
        }
    }
}
