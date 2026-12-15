// ============================================================
// GOMIES — Sorts · système en partie (MonoBehaviour).
//  · fige les mains au début du match : niveau de chaque carte de la
//    collection pour toi, niveau de la ligue pour l'IA (ISpellLevels) ;
//  · recharge l'énergie (rattrapage si l'adversaire a mieux évolué) ;
//  · +énergie à chaque fusion (GameEvents.GomieMerged) ;
//  · expose ISpellCaster dans Services pour le HUD et les IA.
// Les effets viennent de Services.Get<ISpellEffects>() (Spells/Integration).
// ============================================================
using System;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Spells
{
    [DisallowMultipleComponent]
    public sealed class SpellSystem : MonoBehaviour, ISpellCaster
    {
        [Tooltip("Énergie et gains. Les coûts/recharges des sorts sont dans SpellBook.cs.")]
        [SerializeField] SpellBalance balance = new SpellBalance();
        [Tooltip("Démarre/arrête la partie sur GameEvents.PhaseChanged (Deck → début, End/Home → fin).")]
        [SerializeField] bool followMatchPhases = true;

        public static SpellSystem Instance { get; private set; }
        public SpellCaster Caster { get; private set; }

        public event Action<Owner, int, string> SpellCast;
        /// <summary>Version riche de SpellCast (valeurs effectives) pour les FX et annonces.</summary>
        public event Action<SpellCastInfo> SpellCastDetailed;

        void Awake()
        {
            Caster = new SpellCaster(balance.Clone());
            Caster.Cast += OnCast;
        }

        void OnEnable()
        {
            Instance = this;
            Services.Register<ISpellCaster>(this);
            GameEvents.PhaseChanged += OnPhase;
            GameEvents.GomieMerged += OnMerged;
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            Services.Unregister<ISpellCaster>(this);
            GameEvents.PhaseChanged -= OnPhase;
            GameEvents.GomieMerged -= OnMerged;
        }

        void Update()
        {
            if (!Caster.Running) return;
            int bestYou = -1, bestAi = -1;
            if (Services.TryGet<IArenaSim>(out var arena))
            {
                bestYou = arena.BestTier(Owner.You);
                bestAi = arena.BestTier(Owner.Ai);
            }
            Caster.Tick(Time.deltaTime, bestYou, bestAi);
        }

        // ---------- partie ----------

        /// <summary>Nouvelle partie : mains figées d'après la collection (joueur) et la ligue (IA).</summary>
        public void BeginMatch()
        {
            Services.TryGet<ISpellLevels>(out var levels);
            float max = Caster.Balance.MaxMultiplier;
            var you = SpellLoadout.Build(SpellBook.All, Multiplier(levels, Owner.You), max);
            var ai = SpellLoadout.Build(SpellBook.All, Multiplier(levels, Owner.Ai), max);
            Caster.Effects = ResolveEffects();
            Caster.BeginMatch(you, ai);
            if (Caster.Effects == null)
                Debug.LogWarning("[Gomies.Spells] Aucun ISpellEffects dans Services : les sorts ne feront rien (Spells/Integration absent ?).");
        }

        public void EndMatch() => Caster.EndMatch();

        static Func<string, float> Multiplier(ISpellLevels levels, Owner owner) =>
            levels == null ? (Func<string, float>)null : id => levels.SpellMultiplier(owner, id);

        static ISpellEffects ResolveEffects() => Services.TryGet<ISpellEffects>(out var fx) ? fx : null;

        void OnPhase(MatchPhase phase)
        {
            if (!followMatchPhases) return;
            if (phase == MatchPhase.Deck) BeginMatch();
            else if (phase == MatchPhase.End || phase == MatchPhase.Home) EndMatch();
        }

        void OnMerged(Owner owner, int tier, Vector3 pos) => Caster.OnMerge(owner);

        void OnCast(SpellCastInfo info)
        {
            SpellCast?.Invoke(info.Owner, info.Slot, info.Spell.CardId);
            SpellCastDetailed?.Invoke(info);
        }

        // ---------- ISpellCaster ----------

        public bool Running => Caster.Running;
        public int SlotCount => Caster.Loadout(Owner.You).Count;
        public float MaxEnergy => Caster.Balance.EnergyMax;
        public float Energy(Owner owner) => Caster.Energy[owner];
        public string CardIdAt(Owner owner, int slot) => Slot(owner, slot)?.CardId;
        public int Cost(Owner owner, int slot) => Slot(owner, slot)?.Cost ?? 0;
        public float Power(Owner owner, int slot) => Slot(owner, slot) != null ? Caster.Loadout(owner).Multiplier(slot) : 1f;
        public float CooldownLeft(Owner owner, int slot) => Caster.CooldownLeft(owner, slot);

        public bool CanCast(Owner owner, int slot)
        {
            if (Caster.Effects == null) Caster.Effects = ResolveEffects();
            return Caster.Check(owner, slot) == CastOutcome.Cast;
        }

        public bool TryCast(Owner owner, int slot)
        {
            if (Caster.Effects == null) Caster.Effects = ResolveEffects();
            return Caster.TryCast(owner, slot) == CastOutcome.Cast;
        }

        public void AddEnergy(Owner owner, float amount) => Caster.AddEnergy(owner, amount);

        SpellDef Slot(Owner owner, int slot)
        {
            var lo = Caster.Loadout(owner);
            return slot >= 0 && slot < lo.Count ? lo[slot] : null;
        }
    }
}
