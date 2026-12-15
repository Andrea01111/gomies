// ============================================================
// GOMIES — Sorts · branchement sur la chute et l'arène.
// Seul assembly autorisé à voir Gomies.Fall ET Gomies.Arena : la colle
// entre modules de gameplay, sans qu'ils se référencent entre eux.
//  · effets : Bouclier/Turbo → FallDriver, Aimant/Onde → ArenaRules,
//    avec les valeurs du lanceur (niveau de carte / ligue) ;
//  · énergie : chute parfaite (FallPhase.Event), bonus et pads
//    (ArenaSimBehaviour.EnergyGained) ;
//  · IA : ArenaSimBehaviour.CastSpell et FallPhase.CastSpell passent
//    par l'énergie et la main de l'IA ;
//  · retour « sort lancé » (GameFeedback.SpellCast) pour l'audio/FX.
// Créé tout seul au lancement (BeforeSceneLoad), suit les instances
// FallPhase / ArenaSimBehaviour qui apparaissent et disparaissent.
// ============================================================
using Gomies.Arena;
using Gomies.Arena.Core;
using Gomies.Core;
using Gomies.Fall;
using UnityEngine;

namespace Gomies.Spells
{
    [DefaultExecutionOrder(-40)]
    public sealed class SpellBridge : MonoBehaviour
    {
        public SpellEffects Effects { get; private set; }

        FallPhase _fall;
        ArenaSimBehaviour _arena;
        ISpellCaster _caster;
        float _scanT;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            var go = new GameObject("[SpellBridge]") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<SpellBridge>();
        }

        void Awake()
        {
            Effects = new SpellEffects()
                .Register("shield", o => CanFall(o, shield: true), (o, p) => CastFall(o, p, shield: true))
                .Register("turbo", o => CanFall(o, shield: false), (o, p) => CastFall(o, p, shield: false))
                .Register("magnet", CanMagnet, (o, p) => _arena.Rules.Magnet(o, p.Duration))
                .Register("wave", CanWave, CastWave);
            Services.Register<ISpellEffects>(Effects);
        }

        void OnDestroy()
        {
            Services.Unregister<ISpellEffects>(Effects);
            Bind(null, null);
        }

        void Update()
        {
            // l'arène a son singleton ; la chute se cherche au plus 2×/s
            var arena = ArenaSimBehaviour.Instance;
            var fall = _fall;
            _scanT -= Time.unscaledDeltaTime;
            if (!fall && _scanT <= 0f) { _scanT = 0.5f; fall = Find<FallPhase>(); }
            Services.TryGet(out ISpellCaster caster);
            if (arena != _arena || fall != _fall || caster != _caster) Bind(fall, arena, caster);
        }

        void Bind(FallPhase fall, ArenaSimBehaviour arena, ISpellCaster caster = null)
        {
            if (_caster != null) _caster.SpellCast -= OnSpellCast;
            if (_fall)
            {
                _fall.Event -= OnFallEvent;
                _fall.CastSpell = null;
            }
            if (_arena)
            {
                _arena.EnergyGained -= OnArenaEnergy;
                _arena.CastSpell = null;
            }
            _fall = fall;
            _arena = arena;
            _caster = caster;
            if (_caster != null) _caster.SpellCast += OnSpellCast;
            if (_fall)
            {
                _fall.Event += OnFallEvent;
                _fall.CastSpell = _caster != null ? CastForFallAi : (System.Func<Owner, FallSpell, bool>)null; // sans système de sorts : sorts directs (bac à sable)
            }
            if (_arena)
            {
                _arena.EnergyGained += OnArenaEnergy;
                _arena.CastSpell = CastForArenaAi;
            }
        }

        // ---------- effets : chute ----------

        FallDriver Driver(Owner o) => !_fall ? null : o == Owner.You ? _fall.You : _fall.Ai;

        bool CanFall(Owner o, bool shield)
        {
            var d = Driver(o);
            return d != null && d.State == FallState.Falling && (shield ? d.ShieldT : d.TurboT) <= 0f;
        }

        // FallDriver lit FallConfig.match.*Duration au lancement : on prête la
        // valeur du lanceur le temps de l'appel (meta/index.js withSpell).
        bool CastFall(Owner o, SpellParams p, bool shield)
        {
            var d = Driver(o);
            var cfg = _fall.config ? _fall.config : FallConfig.Active;
            if (d == null || cfg == null) return false;
            var m = cfg.match;
            float saved = shield ? m.shieldDuration : m.turboDuration;
            try
            {
                if (shield) m.shieldDuration = p.Duration; else m.turboDuration = p.Duration;
                return shield ? d.CastShield() : d.CastTurbo();
            }
            finally
            {
                if (shield) m.shieldDuration = saved; else m.turboDuration = saved;
            }
        }

        // ---------- effets : arène ----------

        bool CanMagnet(Owner o) => _arena && _arena.Rules.Counts(o).Total > 0;

        bool CanWave(Owner o) => _arena && _arena.Rules.Biggest(o) != null;

        // ArenaRules.Wave lit Config.Spells (copie propre à la partie) au lancement.
        bool CastWave(Owner o, SpellParams p)
        {
            var s = _arena.Rules.Config.Spells;
            float dmg = s.WaveDamage, push = s.WavePush, radius = s.WaveRadius;
            try
            {
                s.WaveDamage = p.Damage;
                s.WavePush = p.Push;
                if (p.Radius > 0f) s.WaveRadius = p.Radius;
                return _arena.Rules.Wave(o);
            }
            finally
            {
                s.WaveDamage = dmg; s.WavePush = push; s.WaveRadius = radius;
            }
        }

        // ---------- énergie et IA ----------

        void OnFallEvent(FallEvent e)
        {
            if (e.Kind == FallEventKind.Landed && e.Perfect && _caster is SpellSystem sys) sys.Caster.OnPerfectFall(e.Owner);
        }

        void OnArenaEnergy(Owner o, float amount) => _caster?.AddEnergy(o, amount);

        bool CastForArenaAi(Owner o, ArenaSpell spell) => CastCard(o, spell == ArenaSpell.Magnet ? "magnet" : "wave");

        // l'IA de chute ne lance que les cartes de sa main, au prix de son énergie
        bool CastForFallAi(Owner o, FallSpell spell) => CastCard(o, spell == FallSpell.Shield ? "shield" : "turbo");

        bool CastCard(Owner o, string id)
        {
            if (_caster == null || !_caster.Running) return false;
            for (int i = 0; i < _caster.SlotCount; i++)
                if (_caster.CardIdAt(o, i) == id) return _caster.TryCast(o, i);
            return false;
        }

        void OnSpellCast(Owner o, int slot, string cardId)
        {
            Vector3 pos;
            var d = cardId == "shield" || cardId == "turbo" ? Driver(o) : null;
            if (d != null && d.Body) pos = d.Body.position;
            else if (_arena) pos = _arena.transform.position;
            else pos = Vector3.zero;
            GameFeedback.RaiseSpellCast(pos, Palette.OwnerColor(o));
        }

        static T Find<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return FindAnyObjectByType<T>();
#else
            return FindObjectOfType<T>();
#endif
        }
    }
}
