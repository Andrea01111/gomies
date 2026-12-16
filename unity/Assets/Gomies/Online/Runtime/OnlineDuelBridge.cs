// ============================================================
// GOMIES — Pont entre le flux de match Unity et la synchro du duel
// (DuelPeer). Participant de match (IMatchParticipant) créé par
// OnlineBootstrap. Ne fait rien hors classé en ligne.
//  · Classé contre un humain : ouvre la session vers le relais, met
//    l'arène en réplique chez l'invité, branche GameEvents ↔ réseau,
//    cale le GO sur l'heure du serveur, envoie le rapport de fin.
//  · Classé contre un bot (ticket émis par le serveur) : journalise la
//    partie et l'envoie à l'arbitre du serveur (SubmitSolo).
// ============================================================
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Online
{
    [DisallowMultipleComponent]
    public sealed class OnlineDuelBridge : MonoBehaviour, IMatchParticipant, IDuelGame
    {
        enum Kind { None, Solo, Duel }

        Kind _kind;
        MatchSetup _setup;
        DuelSession _session;
        DuelPeer _peer;
        readonly DuelLog _soloLog = new DuelLog();
        SeatMap _soloMap = new SeatMap(DuelSeat.A, false);
        IMatchContext _ctx;
        ISpellCaster _caster;
        ICameraTarget _localTarget;
        readonly int[] _landed = new int[2];
        readonly bool[] _exhaustedSent = new bool[2];
        float _ox, _oy, _oz;
        bool _replaying, _reported;
        IGomieView _ghost;
        Transform _ghostFallback;
        float _ghostSeen = -10f;
        Vector3 _ghostTarget;

        public static OnlineDuelBridge Instance { get; private set; }
        /// <summary>Dernier verdict reçu (écran de fin, debug).</summary>
        public DuelVerdict LastVerdict { get; private set; }

        OnlineDuelClient Client => OnlineBootstrap.Duels;

        void Awake() => Instance = this;

        void OnEnable()
        {
            MatchParticipants.Register(this);
            GameEvents.GomieLanded += OnLanded;
            GameEvents.GomieSpawned += OnSpawned;
            GameEvents.GomieMerged += OnMerged;
            GameEvents.GomieDied += OnDied;
            GameEvents.ScoreAdded += OnScore;
            GameEvents.MatchEnded += OnMatchEnded;
        }

        void OnDisable()
        {
            MatchParticipants.Unregister(this);
            GameEvents.GomieLanded -= OnLanded;
            GameEvents.GomieSpawned -= OnSpawned;
            GameEvents.GomieMerged -= OnMerged;
            GameEvents.GomieDied -= OnDied;
            GameEvents.ScoreAdded -= OnScore;
            GameEvents.MatchEnded -= OnMatchEnded;
            Teardown();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        // ============================================================
        //  IMatchParticipant
        // ============================================================
        public void MatchSetup(MatchSetup s)
        {
            Teardown();
            _setup = s;
            _reported = false;
            Array.Clear(_landed, 0, 2);
            Array.Clear(_exhaustedSent, 0, 2);
            _soloLog.Clear();
            var ticket = Client?.LastTicket;
            if (s == null || !s.Ranked || ticket == null || ticket.matchId != s.matchId) { _kind = Kind.None; return; }
            Services.TryGet(out _ctx);
            Services.TryGet(out _caster);
            if (ticket.VsBot)
            {
                _kind = Kind.Solo;
                Client.Open(ticket);
                return;
            }
            _kind = Kind.Duel;
            _session = Client.Open(ticket);
            Services.TryGet<INetArena>(out var arena);
            if (arena == null) Debug.LogWarning("[Gomies.Online] Pas d'INetArena dans la scène : le duel en ligne n'aura pas d'arène partagée.");
            else arena.GetOrigin(out _ox, out _oy, out _oz);
            var cfg = OnlineBootstrap.Config;
            _peer = new DuelPeer(_session, arena, this, SystemClock.Instance, cfg == null || cfg.mirrorGuest);
            if (cfg != null) _peer.Buffer.DelayMs = cfg.interpolationDelayMs;
            _peer.MatchTime = () => _ctx != null && _setup != null && _setup.Timed ? _setup.duration - _ctx.TimeLeft : Time.timeSinceLevelLoad;
            _session.Started += OnStarted;
            if (_ctx != null) _ctx.Decided += OnDecided;
            if (_caster != null) _caster.SpellCast += OnSpellCast;
            _ = Connect(_session);
        }

        async Task Connect(DuelSession session)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await session.Connect(cts.Token);
                session.Ready();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gomies.Online] Connexion au duel impossible : " + e.Message);
                // personne en face : partie annulée côté client, le serveur tranchera (abandon de l'absent)
                if (session == _session) _ctx?.Conclude(Owner.Ai, MatchReasonsWire.Forfeit);
            }
        }

        void OnStarted(long goAtLocal)
        {
            float goIn = (goAtLocal - SystemClock.Instance.NowMs) / 1000f;
            _ctx?.SyncStart(goIn);
        }

        public void MatchGo()
        {
            _localTarget = FindLocalTarget();
        }

        public void MatchPause(bool paused) { }

        public void MatchStop()
        {
            // quitter en pleine partie = abandon (le classé compte une défaite)
            if (_kind == Kind.Duel && _peer != null && !_peer.Ended) _peer.Forfeit();
            HideGhost();
        }

        // ============================================================
        void Update()
        {
            OnlineBootstrap.Simulation?.Tick();
            if (_kind != Kind.Duel || _session == null) return;
            _session.Tick();
            _peer?.Tick();
            if (_localTarget != null && _ctx != null && _ctx.Running && (_ctx.Phase == MatchPhase.Fall || _ctx.Phase == MatchPhase.Deck))
            {
                var p = _localTarget.Position;
                _peer?.OnLocalGhost(new V3(p.x, p.y, p.z), _localTarget.Heading, _ctx.Phase);
            }
            AnimateGhost();
        }

        // ---- GameEvents → journal (hôte / partie solo) ----
        void OnLanded(Owner o, int tier, Vector3 p) { Count(o); Local(DuelEventKind.Landed, o, tier, 0, p); }
        void OnSpawned(Owner o, int tier, Vector3 p) => Local(DuelEventKind.Spawned, o, tier, 0, p);
        void OnMerged(Owner o, int tier, Vector3 p) => Local(DuelEventKind.Merged, o, tier, 0, p);
        void OnDied(Owner o, int tier, Vector3 p) => Local(DuelEventKind.Died, o, tier, 0, p);
        void OnScore(Owner o, int pts, Vector3 p) => Local(DuelEventKind.Score, o, 0, pts, p);

        V3 ToArena(Vector3 p) => new V3(p.x - _ox, p.y - _oy, p.z - _oz);
        Vector3 FromArena(V3 p) => new Vector3(p.x + _ox, p.y + _oy, p.z + _oz);

        void Local(DuelEventKind kind, Owner o, int tier, int value, Vector3 p)
        {
            if (_replaying || _ctx == null || !_ctx.Running) return;
            if (_kind == Kind.Duel) _peer?.OnLocalEvent(kind, o, tier, value, ToArena(p));
            else if (_kind == Kind.Solo)
                _soloLog.Add(new DuelEvent
                {
                    t = _setup.Timed ? _setup.duration - _ctx.TimeLeft : 0f, kind = kind, seat = _soloMap.SeatOf(o),
                    tier = (byte)Mathf.Clamp(tier, 0, Tiers.FinalTier), value = value, pos = ToArena(p),
                });
        }

        // le camp distant n'a pas de chute locale : on signale nous-mêmes la fin de ses lâchers
        void Count(Owner o)
        {
            if (_kind != Kind.Duel || o != Owner.Ai || _setup == null || _setup.fallsPerPlayer <= 0) return;
            if (++_landed[(int)o] >= _setup.fallsPerPlayer && !_exhaustedSent[(int)o])
            {
                _exhaustedSent[(int)o] = true;
                _ctx?.NotifyDropsExhausted(o);
            }
        }

        void OnDecided(Owner winner, string reason)
        {
            if (_peer == null || _ctx == null) return;
            _peer.OnLocalDecided(winner, reason, _ctx.Score(Owner.You), _ctx.Score(Owner.Ai));
        }

        void OnSpellCast(Owner o, int slot, string cardId)
        {
            if (o == Owner.You) _peer?.OnLocalCast(slot);
        }

        // ---- fin : rapport à l'arbitre ----
        async void OnMatchEnded(MatchResult result)
        {
            if (_reported || _kind == Kind.None || result == null || result.matchId != _setup?.matchId) return;
            _reported = true;
            try
            {
                if (_kind == Kind.Solo)
                {
                    var rep = new DuelReport
                    {
                        matchId = result.matchId, seat = DuelSeat.A, winner = result.win ? DuelSeat.A : DuelSeat.B, reason = result.reason ?? "",
                        scoreA = result.scoreYou, scoreB = result.scoreAi, duration = result.duration,
                        eventCount = _soloLog.Count, eventsHash = _soloLog.Hash(),
                        perfects = result.stats?.perfects ?? 0, kills = result.stats?.kills ?? 0,
                    };
                    rep.events.AddRange(_soloLog.Events);
                    LastVerdict = await Client.SubmitSolo(rep, CancellationToken.None);
                }
                else if (_session != null)
                {
                    LastVerdict = await _session.Report(_peer.BuildReport(result), 8000, CancellationToken.None);
                }
            }
            catch (Exception e) { Debug.LogWarning("[Gomies.Online] Rapport de fin non envoyé : " + e.Message); }
            finally
            {
                if (LastVerdict != null && !string.IsNullOrEmpty(LastVerdict.note)) Debug.Log("[Gomies.Online] Arbitre : " + LastVerdict.note);
                Teardown();
            }
        }

        void Teardown()
        {
            if (_ctx != null) _ctx.Decided -= OnDecided;
            if (_caster != null) _caster.SpellCast -= OnSpellCast;
            if (_session != null) _session.Started -= OnStarted;
            _peer?.Dispose();
            _peer = null;
            _session = null;
            Client?.Close();
            HideGhost();
            _kind = Kind.None;
        }

        // ============================================================
        //  IDuelGame
        // ============================================================
        public void Replay(DuelEventKind kind, Owner owner, int tier, int value, V3 pos)
        {
            var p = FromArena(pos);
            _replaying = true;
            try
            {
                switch (kind)
                {
                    case DuelEventKind.Landed:
                        // nos propres atterrissages sont déjà annoncés par notre chute
                        if (owner == Owner.You) break;
                        Count(owner);
                        GameEvents.RaiseGomieLanded(owner, tier, p);
                        break;
                    case DuelEventKind.Spawned: GameEvents.RaiseGomieSpawned(owner, tier, p); break;
                    case DuelEventKind.Merged: GameEvents.RaiseGomieMerged(owner, tier, p); break;
                    case DuelEventKind.Died: GameEvents.RaiseGomieDied(owner, tier, p); break;
                    case DuelEventKind.Score: GameEvents.RaiseScoreAdded(owner, value, p); break;
                    case DuelEventKind.Stat:
                        if (owner == Owner.Ai) _ctx?.RecordStat(owner, (MatchStat)tier, value);
                        break;
                }
            }
            finally { _replaying = false; }
        }

        public void Conclude(Owner winner, string reason) => _ctx?.Conclude(winner, reason);

        public bool CastRemote(int slot) => _caster != null && _caster.TryCast(Owner.Ai, slot);

        public void ShowGhost(V3 pos, float heading, MatchPhase phase)
        {
            if (phase != MatchPhase.Fall && phase != MatchPhase.Deck) { HideGhost(); return; }
            _ghostTarget = new Vector3(pos.x, pos.y, pos.z);
            _ghostSeen = Time.time;
            if (_ghost == null && _ghostFallback == null)
            {
                if (Services.TryGet<IGomieViewFactory>(out var f))
                {
                    _ghost = f.Create(Owner.Ai, Tiers.DropTier, 0, transform);
                    if (_ghost?.Root != null) _ghost.Root.position = _ghostTarget;
                }
                else
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(go.GetComponent<Collider>());
                    go.name = "OpponentGhost";
                    go.transform.SetParent(transform, false);
                    go.transform.localScale = Vector3.one * 0.9f;
                    go.transform.position = _ghostTarget;
                    var r = go.GetComponent<Renderer>();
                    var sh = Shader.Find("Universal Render Pipeline/Unlit");
                    if (sh != null) r.sharedMaterial = new Material(sh) { color = Palette.OwnerColor(Owner.Ai) };
                    _ghostFallback = go.transform;
                }
            }
            var root = _ghost?.Root ?? _ghostFallback;
            if (root != null) root.rotation = Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f);
        }

        void AnimateGhost()
        {
            var root = _ghost?.Root ?? _ghostFallback;
            if (root == null) return;
            if (Time.time - _ghostSeen > 1f) { HideGhost(); return; }
            root.position = Vector3.Lerp(root.position, _ghostTarget, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }

        void HideGhost()
        {
            _ghost?.Dispose();
            _ghost = null;
            if (_ghostFallback != null) Destroy(_ghostFallback.gameObject);
            _ghostFallback = null;
        }

        static ICameraTarget FindLocalTarget()
        {
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (mb is ICameraTarget t && mb.isActiveAndEnabled) return t;
            return null;
        }

        // ---- état du lien (petit bandeau, pas d'UI dédiée pour l'instant) ----
        void OnGUI()
        {
            if (_kind != Kind.Duel || _session == null) return;
            string msg = null;
            switch (_session.State)
            {
                case DuelLinkState.Connecting: msg = "Connexion au duel…"; break;
                case DuelLinkState.Waiting: msg = _session.StartAtLocal < 0 ? "En attente de l'adversaire…" : "Adversaire déconnecté…"; break;
                case DuelLinkState.Reconnecting: msg = "Connexion perdue, reconnexion…"; break;
                case DuelLinkState.Live when _session.Clock.SmoothedRtt > 250f: msg = $"Connexion lente ({_session.Clock.SmoothedRtt:0} ms)"; break;
            }
            if (msg == null) return;
            var r = new Rect(0, Screen.height * 0.12f, Screen.width, 40);
            GUI.Label(r, msg, new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(18, Screen.height / 40) });
        }
    }
}
