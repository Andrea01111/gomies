// ============================================================
// GOMIES — Duel simulé sans physique (abstraction de la chute + de
// l'arène). Sert à :
//  · vérifier hors éditeur que les niveaux de difficulté sont ordonnés
//    (Expert bat Facile, Normal ≈ Normal) ;
//  · faire tourner la boucle complète menu → partie → fin dans le banc
//    d'essai du module Match quand la chute et l'arène ne sont pas dans
//    la scène (SimulatedMatchParticipant).
// Modèle : chaque lâcher prend (jumpDelay + durée de chute) ; à
// l'atterrissage, visée PILE avec la proba landSkill (le Gomie visé
// monte d'un palier, l'adversaire reçoit un parasite qui le ralentit),
// sinon un P'tit Gom (+ jumeau si chute parfaite). Dans l'arène, l'IA
// rapproche une paire toutes les dragEvery s (filet de sécurité : 8 s).
// ============================================================
using System;
using Gomies.Core;

namespace Gomies.Match
{
    public sealed class HeadlessDuel
    {
        public const float SafetyMerge = 8f;     // paire collée → fusion seule (arène)
        public const float StartDelay = 1.7f;    // FallConfig.startDelay
        public const float ParasiteSlow = 2f;    // retard de fusion par parasite reçu
        public const int PreciseBonus = 2;       // ArenaConfig.Score.Precise
        public const int PerfectBonus = 3;       // CFG.score.perfectFall
        public const int CapPerPlayer = 14;

        sealed class Side
        {
            public AiProfile p;
            public readonly int[] counts = new int[Tiers.Count];
            public int drops;
            public float dropT, mergeT, slow;
            public int Total { get { int n = 0; foreach (var c in counts) n += c; return n; } }
        }

        readonly Side[] _s = new Side[OwnerUtil.Count];
        readonly MatchRng _rng;
        readonly int _fallsPerPlayer;
        bool _started;

        /// <summary>(camp, palier, chute pile ?)</summary>
        public event Action<Owner, int, bool> Landed;
        /// <summary>(camp, nouveau palier) : fusion en arène ou chute pile.</summary>
        public event Action<Owner, int> Merged;
        public event Action<Owner, int> Scored;
        public event Action<Owner, MatchStat> Stat;
        public event Action<Owner> Exhausted;

        public HeadlessDuel(AiProfile you, AiProfile ai, uint seed, int fallsPerPlayer)
        {
            _s[0] = new Side { p = you ?? AiProfiles.For(AiDifficulty.Normal) };
            _s[1] = new Side { p = ai ?? AiProfiles.For(AiDifficulty.Normal) };
            _rng = new MatchRng(seed);
            _fallsPerPlayer = fallsPerPlayer;
        }

        public int Count(Owner o, int tier) => _s[(int)o].counts[tier];
        public int Total(Owner o) => _s[(int)o].Total;
        public int Drops(Owner o) => _s[(int)o].drops;

        public int BestTier(Owner o)
        {
            var c = _s[(int)o].counts;
            for (int t = c.Length - 1; t >= 0; t--) if (c[t] > 0) return t;
            return -1;
        }

        /// <summary>GO : premiers lâchers.</summary>
        public void Go()
        {
            _started = true;
            foreach (var s in _s)
            {
                s.dropT = s.p.jumpDelay + FallTime(s.p);
                s.mergeT = MergeDelay(s.p);
            }
        }

        static float FallTime(AiProfile p) => 9f - 3f * p.skill;
        static float MergeDelay(AiProfile p) => Math.Min(p.active ? p.dragEvery : SafetyMerge, SafetyMerge);

        public void Step(float dt)
        {
            if (!_started || dt <= 0f) return;
            for (int i = 0; i < _s.Length; i++) StepSide((Owner)i, _s[i], dt);
        }

        void StepSide(Owner me, Side s, float dt)
        {
            // ---- chute ----
            bool canDrop = s.p.active && (_fallsPerPlayer <= 0 || s.drops < _fallsPerPlayer);
            if (canDrop && s.Total < CapPerPlayer)
            {
                s.dropT -= dt;
                if (s.dropT <= 0f)
                {
                    Land(me, s);
                    s.dropT = StartDelay + s.p.jumpDelay + FallTime(s.p);
                    if (_fallsPerPlayer > 0 && s.drops >= _fallsPerPlayer) Exhausted?.Invoke(me);
                }
            }

            // ---- arène : rapprocher une paire (la plus basse) ----
            s.mergeT -= dt;
            if (s.mergeT <= 0f)
            {
                s.mergeT = MergeDelay(s.p) + s.slow;
                s.slow = 0f;
                for (int t = 0; t < Tiers.FinalTier; t++)
                {
                    if (s.counts[t] < 2) continue;
                    s.counts[t] -= 2;
                    s.counts[t + 1]++;
                    Merged?.Invoke(me, t + 1);
                    Scored?.Invoke(me, Tiers.Get(t + 1).Points);
                    break;
                }
            }
        }

        void Land(Owner me, Side s)
        {
            s.drops++;
            var p = s.p;
            int target = -1;
            for (int t = Tiers.FinalTier - 1; t >= 0; t--) if (s.counts[t] > 0) { target = t; break; }
            bool precise = target >= 0 && _rng.Chance(p.landSkill * (1f - 0.5f * p.mistake));
            if (precise)
            {
                s.counts[target]--;
                s.counts[target + 1]++;
                Landed?.Invoke(me, Tiers.DropTier, true);
                Merged?.Invoke(me, target + 1);
                Scored?.Invoke(me, Tiers.Get(target + 1).Points + PreciseBonus);
                _s[(int)me.Opponent()].slow += ParasiteSlow;   // pression : parasite chez l'adversaire
                return;
            }
            s.counts[Tiers.DropTier]++;
            Landed?.Invoke(me, Tiers.DropTier, false);
            if (_rng.Chance(0.25f * p.skill))
            {
                s.counts[Tiers.DropTier]++;   // chute parfaite : jumeau
                Stat?.Invoke(me, MatchStat.Perfect);
                Scored?.Invoke(me, PerfectBonus);
            }
        }

        /// <summary>Branche le duel simulé directement sur un MatchFlow (tests, équilibrage).</summary>
        public void Bind(MatchFlow flow)
        {
            Landed += (o, t, hit) => flow.OnLanded(o, t);
            Merged += flow.OnMerged;
            Scored += flow.OnScore;
            Stat += (o, k) => flow.Record(o, k);
            Exhausted += flow.OnExhausted;
            flow.Go += Go;
        }

        /// <summary>Joue une partie entière, sans rendu. Le joueur est piloté par le profil `you`.</summary>
        public static MatchResult Run(AiProfile you, AiProfile ai, uint seed, MatchConfig cfg = null, float dt = 0.1f)
        {
            var flow = new MatchFlow(cfg);
            var setup = new MatchSetup { seed = seed, ai = ai, duration = flow.Config.duration, fallsPerPlayer = flow.Config.fallsPerPlayer };
            var duel = new HeadlessDuel(you, ai, seed, setup.fallsPerPlayer);
            duel.Bind(flow);
            flow.Start(setup);
            float guard = flow.Config.countdown + flow.Config.duration + flow.Config.endingTime + 600f;
            for (float t = 0f; t < guard && flow.State != FlowState.Ended; t += dt)
            {
                if (flow.Playing) duel.Step(dt);
                flow.Tick(dt);
            }
            if (flow.State != FlowState.Ended) flow.Forfeit();   // prolongation sans fin : ne devrait pas arriver
            return flow.Result;
        }
    }
}
