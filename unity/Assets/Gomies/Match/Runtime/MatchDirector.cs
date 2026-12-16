// ============================================================
// GOMIES — Directeur de match : la boucle menu → recherche → partie →
// fin → revanche/menu, reliée à la méta-progression.
//  · lance les modes (classé via IMatchmaker, duel IA, entraînement) ;
//  · fait tourner MatchFlow (C# pur) et le nourrit avec GameEvents ;
//  · pilote les IMatchParticipant (chute, arène…) et s'enregistre comme
//    IMatchContext (énergie, profil IA, stats) pour les modules ;
//  · ralenti de fin et pause via Time.timeScale ;
//  · fin de partie → GameEvents.MatchEnded → MetaStore (récompenses),
//    puis RewardsReady pour l'écran de fin.
// Sans chute ni arène dans la scène, un SimulatedMatchParticipant joue
// la partie à leur place (banc d'essai de la boucle).
// ============================================================
using System;
using System.Threading;
using Gomies.Core;
using Gomies.Meta;
using UnityEngine;

namespace Gomies.Match
{
    [DefaultExecutionOrder(-500)]
    public sealed class MatchDirector : MonoBehaviour, IMatchContext
    {
        [SerializeField] MatchConfig config = new MatchConfig();
        [Tooltip("Sans participant (chute/arène) dans la scène, simuler la partie (banc d'essai)")]
        [SerializeField] bool simulateWhenAlone = true;
        [Tooltip("Profil du joueur simulé quand aucun module ne joue pour lui (banc d'essai)")]
        [SerializeField] AiDifficulty simulatedPlayer = AiDifficulty.Normal;
        [Tooltip("Accélère l'attente du matchmaking local (0 = instantané)")]
        [SerializeField] float searchTimeScale = 1f;

        public static MatchDirector Instance { get; private set; }

        public MatchConfig Config => config;
        public MatchFlow Flow { get; private set; }
        /// <summary>
        /// Matchmaking imposé (tests). null = automatique : OnlineMatchmaker si le module Online a branché
        /// IOnlineDuelService (compte en ligne, serveur réel ou simulé), sinon LocalMatchmaker (bots hors ligne).
        /// </summary>
        public IMatchmaker Matchmaker { get; set; }
        LocalMatchmaker _localMatchmaker;
        OnlineMatchmaker _onlineMatchmaker;
        IOnlineDuelService _onlineService;

        public IMatchmaker CurrentMatchmaker()
        {
            if (Matchmaker != null) return Matchmaker;
            if (Services.TryGet<IOnlineDuelService>(out var svc) && svc.Available)
            {
                if (_onlineMatchmaker == null || _onlineService != svc) { _onlineService = svc; _onlineMatchmaker = new OnlineMatchmaker(svc); }
                return _onlineMatchmaker;
            }
            return _localMatchmaker ??= new LocalMatchmaker { WaitScale = searchTimeScale };
        }

        /// <summary>Partie décidée (vainqueur, raison) : le duel en ligne l'annonce à l'adversaire (IMatchContext.Decided).</summary>
        public event Action<Owner, string> Decided;
        public bool Searching { get; private set; }
        public MatchTicket LastTicket { get; private set; }
        public RuleResult LastRewards { get; private set; }
        public MatchResult LastResult { get; private set; }
        public AiDifficulty LastDuelDifficulty { get; private set; } = AiDifficulty.Normal;
        public TrainingOptions LastTraining { get; private set; } = new TrainingOptions();

        // ---- pour l'interface ----
        public event Action SearchStarted;
        public event Action<MatchTicket> OpponentFound;
        public event Action SearchCancelled;
        public event Action<MatchSetup> MatchStarting;
        public event Action<RuleResult> RewardsReady;
        /// <summary>Annonce au centre de l'écran : (titre, sous-titre, grande ?).</summary>
        public event Action<string, string, bool> Announce;
        public event Action<string> Error;

        CancellationTokenSource _search;
        MatchLauncher _launcher;
        SimulatedMatchParticipant _sim;
        uint _seedCounter;

        // ============================================================
        //  Cycle Unity
        // ============================================================
        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            Flow = new MatchFlow(config);
            _seedCounter = (uint)DateTime.UtcNow.Ticks;
            Flow.PhaseChanged += OnPhase;
            Flow.CountdownTick += n => { Announce?.Invoke(n.ToString(), null, true); GameFeedback.RaiseCountdown(n); };
            Flow.Go += OnGo;
            Flow.OvertimeStarted += () => { Announce?.Invoke("PROLONGATION !", "le prochain point gagne", true); GameFeedback.RaiseCountdown(0); };
            Flow.Decided += OnDecided;
            Flow.Decided += (w, r) => Decided?.Invoke(w, r);
            Flow.Finished += OnFinished;
        }

        async void Start()
        {
            try
            {
                var meta = MetaStore.Instance;
                if (!meta.Ready) await meta.Init();
                meta.MatchReported += OnMatchReported;
            }
            catch (Exception e) { Debug.LogException(e); Error?.Invoke("Profil indisponible : " + e.Message); }
        }

        void OnEnable()
        {
            Services.Register<IMatchContext>(this);
            Services.Register<IMatchLauncher>(_launcher ??= new MatchLauncher(this));
            GameEvents.ScoreAdded += OnScoreAdded;
            GameEvents.GomieMerged += OnGomieMerged;
            GameEvents.GomieSpawned += OnGomieSpawned;
            GameEvents.GomieLanded += OnGomieLanded;
        }

        void OnDisable()
        {
            Services.Unregister<IMatchContext>(this);
            if (_launcher != null) Services.Unregister<IMatchLauncher>(_launcher);
            GameEvents.ScoreAdded -= OnScoreAdded;
            GameEvents.GomieMerged -= OnGomieMerged;
            GameEvents.GomieSpawned -= OnGomieSpawned;
            GameEvents.GomieLanded -= OnGomieLanded;
            Time.timeScale = 1f;
        }

        void OnDestroy()
        {
            _search?.Cancel();
            if (MetaStore.Instance != null) MetaStore.Instance.MatchReported -= OnMatchReported;
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            Flow.Tick(Time.unscaledDeltaTime);
            Time.timeScale = !Flow.Running ? 1f : Flow.Paused ? 0f : Flow.TimeScale;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && Flow.State == FlowState.Playing) SetPaused(true);
        }

        // ============================================================
        //  Modes de jeu (appelés par l'interface)
        // ============================================================

        /// <summary>Combat classé : matchmaking (local simulé ou serveur), trophées.</summary>
        public async void PlayRanked()
        {
            if (Searching || Flow.Running) return;
            var meta = MetaStore.Instance;
            var request = MatchSetups.RequestFor(meta.Profile, NextSeed());
            _search = new CancellationTokenSource();
            Searching = true;
            SearchStarted?.Invoke();
            try
            {
                var ticket = await CurrentMatchmaker().FindMatch(request, _search.Token);
                Searching = false;
                LastTicket = ticket;
                OpponentFound?.Invoke(ticket);
                StartMatch(MatchSetups.Ranked(ticket, config));
            }
            catch (OperationCanceledException)
            {
                Searching = false;
                OnSearchCancelled();
            }
            catch (Exception e)
            {
                Searching = false;
                Debug.LogException(e);
                Error?.Invoke("Matchmaking indisponible");
                OnSearchCancelled();
            }
            finally
            {
                _search?.Dispose();
                _search = null;
            }
        }

        public void CancelSearch() => _search?.Cancel();

        // retour à l'accueil sans partie jouée : l'interface méta se réaffiche sur PhaseChanged(Home)
        void OnSearchCancelled()
        {
            SearchCancelled?.Invoke();
            GameEvents.RaisePhaseChanged(MatchPhase.Home);
        }

        /// <summary>Duel amical contre l'IA, difficulté au choix.</summary>
        public void PlayDuel(AiDifficulty difficulty)
        {
            if (Searching) return;
            LastDuelDifficulty = difficulty;
            StartMatch(MatchSetups.Duel(MetaStore.Instance.Profile, difficulty, config, NextSeed()));
        }

        public void PlayTraining(TrainingOptions options)
        {
            if (Searching) return;
            LastTraining = options ?? new TrainingOptions();
            StartMatch(MatchSetups.Training(MetaStore.Instance.Profile, LastTraining, config, NextSeed()));
        }

        /// <summary>Revanche dans le même mode (classé : nouvelle recherche).</summary>
        public void Rematch()
        {
            var mode = Flow.Setup?.mode ?? GameMode.Ranked;
            StopParticipants();
            Flow.Abort();
            switch (mode)
            {
                case GameMode.Duel: PlayDuel(LastDuelDifficulty); break;
                case GameMode.Training: PlayTraining(LastTraining); break;
                default: PlayRanked(); break;
            }
        }

        /// <summary>Retour au menu. En classé, quitter une partie en cours = abandon (défaite).</summary>
        public void QuitToMenu()
        {
            CancelSearch();
            if (Flow.Running && Flow.Setup != null && Flow.Setup.Ranked && Flow.State != FlowState.Ending)
            {
                Flow.Forfeit();          // → OnFinished → MatchEnded → méta
                Flow.Abort();
                return;
            }
            StopParticipants();
            Flow.Abort();
        }

        public void SetPaused(bool paused)
        {
            if (!Flow.Running) return;
            Flow.SetPaused(paused);
            foreach (var p in MatchParticipants.All) Safe(() => p.MatchPause(Flow.Paused));
        }

        public void TogglePause() => SetPaused(!Flow.Paused);

        // ============================================================
        //  Déroulé
        // ============================================================
        void StartMatch(MatchSetup setup)
        {
            LastRewards = null;
            LastResult = null;
            EnsureSimulation();
            MatchStarting?.Invoke(setup);
            Flow.Start(setup);                 // phase Deck → PhaseChanged
            foreach (var p in MatchParticipants.All) Safe(() => p.MatchSetup(setup));
        }

        void EnsureSimulation()
        {
            bool alone = true;
            foreach (var p in MatchParticipants.All) if (!(p is SimulatedMatchParticipant)) { alone = false; break; }
            if (alone && simulateWhenAlone && _sim == null)
            {
                _sim = gameObject.AddComponent<SimulatedMatchParticipant>();
                _sim.PlayerProfile = AiProfiles.For(simulatedPlayer);
            }
            else if (!alone && _sim != null)
            {
                Destroy(_sim);
                _sim = null;
            }
        }

        void OnPhase(MatchPhase phase) => GameEvents.RaisePhaseChanged(phase);

        void OnGo()
        {
            Announce?.Invoke("GO !", null, true);
            GameFeedback.RaiseCountdown(0);
            foreach (var p in MatchParticipants.All) Safe(() => p.MatchGo());
        }

        void OnDecided(Owner winner, string reason)
        {
            bool you = winner == Owner.You;
            string who = Flow.Setup?.opponent?.name ?? "IA";
            switch (reason)
            {
                case MatchReasons.Gomyssah:
                    Announce?.Invoke(you ? "GOMYSSAH !" : who.ToUpperInvariant() + " A GOMYSSAH !", you ? "évolution finale — victoire !" : "évolution finale adverse", true);
                    break;
                case MatchReasons.Overtime:
                    Announce?.Invoke(you ? "VICTOIRE !" : "DÉFAITE", "prolongation décisive", true);
                    break;
                case MatchReasons.Forfeit:
                    break;
                default:
                    Announce?.Invoke("TEMPS ÉCOULÉ !", $"toi {Flow.Score(Owner.You)} — {Flow.Score(Owner.Ai)} {who}", true);
                    break;
            }
            GameEvents.RaiseCameraShake(0.6f);
        }

        void OnFinished(MatchResult result)
        {
            LastResult = result;
            StopParticipants();
            Time.timeScale = 1f;
            // la méta (MetaStore) écoute MatchEnded ; l'entraînement n'y change rien (Rules.ApplyMatch)
            GameEvents.RaiseMatchEnded(result);
            if (!MetaStore.Instance.Ready) RewardsReady?.Invoke(null);
        }

        void OnMatchReported(RuleResult res)
        {
            LastRewards = res;
            RewardsReady?.Invoke(res);
        }

        void StopParticipants()
        {
            foreach (var p in MatchParticipants.All) Safe(p.MatchStop);
        }

        uint NextSeed()
        {
            _seedCounter = _seedCounter * 1664525u + 1013904223u;
            return _seedCounter == 0 ? 1u : _seedCounter;
        }

        static void Safe(Action a)
        {
            try { a(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        // ============================================================
        //  GameEvents → flux
        // ============================================================
        void OnScoreAdded(Owner o, int pts, Vector3 _) => Flow.OnScore(o, pts);
        void OnGomieMerged(Owner o, int tier, Vector3 _) => Flow.OnMerged(o, tier);
        void OnGomieSpawned(Owner o, int tier, Vector3 _) => Flow.OnSpawned(o, tier);
        void OnGomieLanded(Owner o, int tier, Vector3 _) => Flow.OnLanded(o, tier);

        // ============================================================
        //  IMatchContext
        // ============================================================
        public MatchSetup Setup => Flow.Running ? Flow.Setup : null;
        public MatchPhase Phase => Flow.Phase;
        public bool Running => Flow.Running;
        public bool Paused => Flow.Paused;
        public float TimeLeft => Flow.TimeLeft;
        public bool Overtime => Flow.Overtime;
        public int Score(Owner owner) => Flow.Score(owner);

        /// <summary>Énergie affichée : celle du module Spells (ISpellCaster) s'il est là, sinon celle du flux (banc d'essai).</summary>
        public float Energy(Owner owner) => Services.TryGet<ISpellCaster>(out var c) && c.Running ? c.Energy(owner) : Flow.Energy(owner);
        public float MaxEnergy => Services.TryGet<ISpellCaster>(out var c) && c.Running ? c.MaxEnergy : config.energy.max;
        public void RecordStat(Owner owner, MatchStat stat, float amount = 1f) => Flow.Record(owner, stat, amount);
        public bool TrySpendSpellEnergy(Owner owner) =>
            !(Services.TryGet<ISpellCaster>(out var c) && c.Running) && Flow.TrySpend(owner, config.energy.spellCost);
        public void NotifyDropsExhausted(Owner owner) => Flow.OnExhausted(owner);
        public void Conclude(Owner winner, string reason) => Flow.Conclude(winner, reason);
        public void SyncStart(float goIn) => Flow.SyncStart(goIn);
    }
}
