// ============================================================
// GOMIES — Flux d'une partie (portage de l'automate de main.js :
// MENU → COUNTDOWN → PLAYING → ENDING → END), en C# pur.
//  · compte à rebours, chrono, prolongation (le 1er point gagne) ;
//  · victoire : premier GOMYSSAH, sinon score à la fin du temps ;
//  · énergie des sorts (recharge + rattrapage, fusion, chute parfaite) ;
//  · phases visibles Deck → Fall → Arena (quand les deux camps ont
//    épuisé leurs lâchers) → End ;
//  · statistiques et MatchResult pour la méta.
// Aucune dépendance Unity : MatchDirector le nourrit avec GameEvents,
// les tests et HeadlessDuel l'appellent directement.
// ============================================================
using System;
using Gomies.Core;

namespace Gomies.Match
{
    public enum FlowState
    {
        Idle,       // menu
        Countdown,  // plateau, « 3, 2, 1 »
        Playing,
        Ending,     // ralenti de victoire
        Ended,      // écran de fin
    }

    public static class MatchReasons
    {
        public const string Gomyssah = "GOMYSSAH";
        public const string Score = "SCORE";
        public const string Overtime = "OT";
        public const string Forfeit = "forfeit";
    }

    public sealed class MatchFlow
    {
        public MatchConfig Config { get; }
        public MatchSetup Setup { get; private set; }
        public FlowState State { get; private set; } = FlowState.Idle;
        public MatchPhase Phase { get; private set; } = MatchPhase.Home;
        public bool Paused { get; private set; }

        /// <summary>Échelle de temps à appliquer au jeu (ralenti pendant Ending).</summary>
        public float TimeScale => State == FlowState.Ending ? Config.endingTimeScale : 1f;
        public float TimeLeft { get; private set; }
        /// <summary>Temps de jeu écoulé depuis le GO (s, temps de jeu).</summary>
        public float Elapsed { get; private set; }
        public float CountdownLeft { get; private set; }
        public bool Overtime { get; private set; }

        public Owner Winner { get; private set; }
        public string Reason { get; private set; }
        public MatchResult Result { get; private set; }
        /// <summary>
        /// Duel en ligne, siège invité : la partie ne se décide pas ici (chrono, GOMYSSAH, prolongation)
        /// mais quand l'hôte l'annonce (Conclude), pour que les deux joueurs voient le même résultat.
        /// </summary>
        public bool Follower => Setup != null && Setup.online && Setup.seat == DuelSeat.B;

        readonly int[] _scores = new int[OwnerUtil.Count];
        readonly float[] _energy = new float[OwnerUtil.Count];
        readonly MatchStats[] _stats = new MatchStats[OwnerUtil.Count];
        readonly bool[] _exhausted = new bool[OwnerUtil.Count];
        float _endT;
        int _lastCount;

        // ---- événements (MatchDirector les relaie au HUD et aux modules) ----
        public event Action<MatchPhase> PhaseChanged;
        /// <summary>3, 2, 1 pendant le compte à rebours.</summary>
        public event Action<int> CountdownTick;
        public event Action Go;
        public event Action OvertimeStarted;
        /// <summary>Le vainqueur est connu : début du ralenti (winner, raison).</summary>
        public event Action<Owner, string> Decided;
        /// <summary>Fin du ralenti (ou abandon) : résultat prêt pour la méta.</summary>
        public event Action<MatchResult> Finished;

        public MatchFlow(MatchConfig config = null)
        {
            Config = config ?? new MatchConfig();
            for (int i = 0; i < _stats.Length; i++) _stats[i] = new MatchStats();
        }

        public bool Running => State == FlowState.Countdown || State == FlowState.Playing || State == FlowState.Ending;
        public bool Playing => State == FlowState.Playing && !Paused;
        public int Score(Owner o) => _scores[(int)o];
        public float Energy(Owner o) => _energy[(int)o];
        public MatchStats Stats(Owner o) => _stats[(int)o];
        public bool Exhausted(Owner o) => _exhausted[(int)o];

        // ============================================================
        //  Cycle de vie
        // ============================================================

        /// <summary>Nouvelle partie (ou revanche) : remise à zéro, plateau, compte à rebours.</summary>
        public void Start(MatchSetup setup)
        {
            Setup = setup ?? throw new ArgumentNullException(nameof(setup));
            Array.Clear(_scores, 0, _scores.Length);
            Array.Clear(_exhausted, 0, _exhausted.Length);
            for (int i = 0; i < _stats.Length; i++)
            {
                _stats[i] = new MatchStats();
                _energy[i] = Config.energy.start;
            }
            TimeLeft = setup.Timed ? setup.duration : float.PositiveInfinity;
            Elapsed = 0f;
            Overtime = false;
            Paused = false;
            Reason = null;
            Result = null;
            CountdownLeft = Config.countdown;
            _lastCount = -1;
            // duel en ligne : le compte à rebours attend l'heure du GO commune fixée par le serveur (SyncStart)
            WaitingStart = setup.online;
            State = FlowState.Countdown;
            SetPhase(MatchPhase.Deck);
        }

        /// <summary>Retour au menu sans résultat (entraînement, duel quitté).</summary>
        public void Abort()
        {
            if (State == FlowState.Idle) return;
            State = FlowState.Idle;
            Paused = false;
            SetPhase(MatchPhase.Home);
        }

        /// <summary>Abandon du joueur : défaite immédiate (sans ralenti).</summary>
        public void Forfeit()
        {
            if (!Running) return;
            Paused = false;
            Decide(Owner.You.Opponent(), MatchReasons.Forfeit);
            Finish();
        }

        public void SetPaused(bool paused)
        {
            if (State != FlowState.Countdown && State != FlowState.Playing) paused = false;
            Paused = paused;
        }

        /// <summary>Avance le flux. dt = temps réel (le ralenti de fin ne ralentit pas son propre minuteur).</summary>
        public void Tick(float dt)
        {
            if (Paused || dt <= 0f) return;
            switch (State)
            {
                case FlowState.Countdown: TickCountdown(dt); break;
                case FlowState.Playing: TickPlaying(dt); break;
                case FlowState.Ending:
                    _endT -= dt;
                    if (_endT <= 0f) Finish();
                    break;
            }
        }

        /// <summary>Duel en ligne : compte à rebours figé tant que le serveur n'a pas donné l'heure du GO.</summary>
        public bool WaitingStart { get; private set; }

        /// <summary>Le GO commun est dans goIn secondes (heure du serveur convertie en heure locale).</summary>
        public void SyncStart(float goIn)
        {
            if (State != FlowState.Countdown) return;
            WaitingStart = false;
            CountdownLeft = Math.Max(0f, goIn);
        }

        void TickCountdown(float dt)
        {
            if (WaitingStart) return;
            CountdownLeft -= dt;
            int n = (int)Math.Ceiling(CountdownLeft);
            // au-delà du compte à rebours normal (attente du GO commun) : rien à annoncer
            if (n != _lastCount && n >= 1 && n <= Math.Ceiling(Config.countdown))
            {
                _lastCount = n;
                CountdownTick?.Invoke(n);
            }
            if (CountdownLeft <= 0f)
            {
                CountdownLeft = 0f;
                State = FlowState.Playing;
                SetPhase(MatchPhase.Fall);
                Go?.Invoke();
            }
        }

        void TickPlaying(float dt)
        {
            Elapsed += dt;
            // énergie : rattrapage si l'adversaire a une meilleure évolution
            var e = Config.energy;
            for (int i = 0; i < OwnerUtil.Count; i++)
            {
                var me = (Owner)i;
                bool behind = _stats[i].best < _stats[(int)me.Opponent()].best;
                _energy[i] = Math.Min(e.max, _energy[i] + (behind ? e.regenCatchup : e.regen) * dt);
            }

            if (!Setup.Timed) return;
            TimeLeft -= dt;
            if (TimeLeft > 0f) return;
            TimeLeft = 0f;
            if (Overtime || Follower) return;
            int you = Score(Owner.You), ai = Score(Owner.Ai);
            if (you == ai && Config.overtime)
            {
                Overtime = true;
                OvertimeStarted?.Invoke();
            }
            else Decide(you >= ai ? Owner.You : Owner.Ai, MatchReasons.Score);
        }

        /// <summary>Fin imposée de l'extérieur (verdict de l'hôte en ligne, adversaire déconnecté).</summary>
        public void Conclude(Owner winner, string reason) => Decide(winner, reason, true);

        void Decide(Owner winner, string reason, bool external = false)
        {
            if (Follower && !external && reason != MatchReasons.Forfeit) return;
            if (State == FlowState.Ending || State == FlowState.Ended || State == FlowState.Idle) return;
            Winner = winner;
            Reason = reason;
            State = FlowState.Ending;
            _endT = Config.endingTime;
            Decided?.Invoke(winner, reason);
        }

        void Finish()
        {
            if (State == FlowState.Ended) return;
            State = FlowState.Ended;
            Result = BuildResult();
            SetPhase(MatchPhase.End);
            Finished?.Invoke(Result);
        }

        void SetPhase(MatchPhase p)
        {
            if (Phase == p) return;
            Phase = p;
            PhaseChanged?.Invoke(p);
        }

        /// <summary>Résultat vu du joueur (Owner.You), forme de rules.js applyMatch.</summary>
        public MatchResult BuildResult()
        {
            var s = _stats[(int)Owner.You];
            return new MatchResult
            {
                win = Reason != null && Winner == Owner.You,
                reason = Reason ?? MatchReasons.Forfeit,
                scoreYou = Score(Owner.You),
                scoreAi = Score(Owner.Ai),
                stats = new MatchStats
                {
                    fusions = s.fusions, perfects = s.perfects, kills = s.kills, dmg = s.dmg,
                    best = s.best, pads = s.pads, bonus = s.bonus, drops = s.drops,
                },
                mode = Setup != null ? Setup.mode.Key() : GameMode.Ranked.Key(),
                difficulty = Setup != null ? (int)Setup.ai.difficulty : (int)AiDifficulty.Normal,
                opponent = Setup?.opponent?.name ?? "IA",
                duration = Elapsed,
                matchId = Setup?.matchId ?? "",
                online = Setup != null && Setup.online,
            };
        }

        // ============================================================
        //  Entrées de jeu (GameEvents / IMatchContext)
        // ============================================================

        bool Live => State == FlowState.Playing;

        public void OnScore(Owner o, int points)
        {
            if (!Live || points == 0) return;
            _scores[(int)o] += points;
            if (Overtime && points > 0) Decide(o, MatchReasons.Overtime);
        }

        /// <summary>Fusion : NOUVEAU palier. Le GOMYSSAH termine la partie.</summary>
        public void OnMerged(Owner o, int newTier)
        {
            if (!Live) return;
            var s = _stats[(int)o];
            s.fusions++;
            if (newTier > s.best) s.best = newTier;
            AddEnergy(o, Config.energy.fromMerge);
            if (newTier >= Tiers.FinalTier) Decide(o, MatchReasons.Gomyssah);
        }

        /// <summary>Un Gomie apparaît (lâcher, jumeau) : suit le meilleur palier.</summary>
        public void OnSpawned(Owner o, int tier)
        {
            if (!Live) return;
            var s = _stats[(int)o];
            if (tier > s.best) s.best = tier;
        }

        /// <summary>Un lâcher touche l'arène.</summary>
        public void OnLanded(Owner o, int tier)
        {
            if (!Live) return;
            var s = _stats[(int)o];
            s.drops++;
            if (tier > s.best) s.best = tier;
            if (Setup.fallsPerPlayer > 0 && s.drops >= Setup.fallsPerPlayer) OnExhausted(o);
        }

        public void OnExhausted(Owner o)
        {
            _exhausted[(int)o] = true;
            if (Live && Phase == MatchPhase.Fall && _exhausted[0] && _exhausted[1]) SetPhase(MatchPhase.Arena);
        }

        public void Record(Owner o, MatchStat stat, float amount = 1f)
        {
            if (!Live) return;
            var s = _stats[(int)o];
            int n = (int)Math.Round(amount);
            switch (stat)
            {
                case MatchStat.Perfect: s.perfects += n; AddEnergy(o, Config.energy.fromPerfect * amount); break;
                case MatchStat.Kill: s.kills += n; break;
                case MatchStat.Damage: s.dmg += amount; break;
                case MatchStat.Pad: s.pads += n; break;
                case MatchStat.Bonus: s.bonus += n; break;
            }
        }

        public void AddEnergy(Owner o, float amount)
        {
            if (!Live || amount <= 0f) return;
            _energy[(int)o] = Math.Min(Config.energy.max, _energy[(int)o] + amount);
        }

        public bool TrySpend(Owner o, float cost)
        {
            if (!Playing || _energy[(int)o] < cost) return false;
            _energy[(int)o] -= cost;
            return true;
        }

        public bool CanCast(Owner o) => Playing && _energy[(int)o] >= Config.energy.spellCost;
    }
}
