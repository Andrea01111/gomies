// ============================================================
// GOMIES — Synchro de la partie entre les deux joueurs.
//  · Hôte (A) : l'arène locale simule tout. Il journalise ses
//    événements (DuelLog) et les envoie, envoie 10 instantanés/s,
//    applique les gestes de l'invité (atterrissage, fusion, glisser,
//    sort) au camp Owner.Ai, annonce la fin.
//  · Invité (B) : arène en réplique (INetArena.Replica), interpolée
//    100 ms dans le passé ; rejoue les événements de l'hôte comme des
//    GameEvents (scores, HUD, sons) ; envoie ses gestes ; la fin vient
//    de l'hôte (MatchFlow.Follower).
//  · Les deux : fantôme du Gomie adverse pendant la chute (10/s).
// C# pur : le module Online (Runtime) ne fait que brancher Unity.
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Online
{
    /// <summary>Ce que la synchro demande au jeu (implémenté par OnlineDuelBridge, ou un faux en test).</summary>
    public interface IDuelGame
    {
        /// <summary>Invité : rejoue un événement de l'hôte (GameEvents.Raise*, IMatchContext.RecordStat).</summary>
        void Replay(DuelEventKind kind, Owner owner, int tier, int value, V3 pos);
        /// <summary>Fin imposée (verdict de l'hôte, abandon, déconnexion).</summary>
        void Conclude(Owner winner, string reason);
        /// <summary>Hôte : sort lancé par le joueur distant (ISpellCaster.TryCast(Owner.Ai, slot)).</summary>
        bool CastRemote(int slot);
        /// <summary>Position du Gomie adverse pendant sa chute (affichage).</summary>
        void ShowGhost(V3 pos, float heading, MatchPhase phase);
    }

    public sealed class DuelPeer : IDisposable
    {
        public const int SnapshotEveryMs = 100;
        public const int GhostEveryMs = 100;

        readonly DuelSession _session;
        readonly INetArena _arena;
        readonly IDuelGame _game;
        readonly IClock _clock;
        readonly SnapshotBuffer _buffer = new SnapshotBuffer();
        readonly List<NetGomie> _capture = new List<NetGomie>(), _sample = new List<NetGomie>(), _wire = new List<NetGomie>();
        uint _tick;
        long _lastSnap, _lastGhost;
        bool _ended;

        public SeatMap Map { get; }
        public bool IsHost => Map.IsHost;
        /// <summary>Hôte : journal envoyé. Invité : journal reçu (empreinte comparée par l'arbitre).</summary>
        public DuelLog Log { get; } = new DuelLog();
        /// <summary>Invité : atterrissages envoyés à l'hôte.</summary>
        public int LandingsSent { get; private set; }
        /// <summary>Fin annoncée par l'hôte ou par le serveur.</summary>
        public bool Ended => _ended;
        public SnapshotBuffer Buffer => _buffer;

        /// <summary>Temps de partie (s depuis le GO), fourni par le flux de match.</summary>
        public Func<float> MatchTime = () => 0f;

        public DuelPeer(DuelSession session, INetArena arena, IDuelGame game, IClock clock, bool mirror = true)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _arena = arena;
            _game = game ?? throw new ArgumentNullException(nameof(game));
            _clock = clock ?? SystemClock.Instance;
            Map = new SeatMap(session.Seat, mirror);
            _session.Packet += OnPacket;
            _session.VerdictReceived += OnVerdict;
            if (_arena != null)
            {
                _arena.Replica = !IsHost;
                if (!IsHost)
                {
                    _arena.LocalLanding += OnLocalLanding;
                    _arena.LocalMerge += OnLocalMerge;
                    _arena.LocalDrag += OnLocalDrag;
                }
            }
        }

        // ============================================================
        //  Entrées locales
        // ============================================================

        /// <summary>Hôte : un événement de jeu vient d'arriver (GameEvents). L'invité ignore (sa réplique n'en produit pas).</summary>
        public void OnLocalEvent(DuelEventKind kind, Owner owner, int tier, int value, V3 pos)
        {
            if (!IsHost || _ended) return;
            var e = new DuelEvent
            {
                t = MatchTime(), kind = kind, seat = Map.SeatOf(owner),
                tier = (byte)Math.Max(0, Math.Min(Tiers.Count - 1, tier)), value = value, pos = pos,
            };
            Log.Add(e);
            _session.Send(DuelPacket.EventOf(e));
        }

        /// <summary>Hôte : la partie est décidée localement (MatchFlow.Decided).</summary>
        public void OnLocalDecided(Owner winner, string reason, int scoreYou, int scoreAi)
        {
            if (_ended) return;
            if (IsHost)
            {
                _ended = true;
                int a = Map.Local == DuelSeat.A ? scoreYou : scoreAi;
                int b = Map.Local == DuelSeat.A ? scoreAi : scoreYou;
                _session.Send(DuelPacket.EndOf(Map.SeatOf(winner), reason, a, b));
            }
            else if (reason == MatchReasonsWire.Forfeit && winner == Owner.Ai)
            {
                // l'invité abandonne
                _ended = true;
                _session.Forfeit();
            }
        }

        /// <summary>Abandon volontaire (bouton Abandonner).</summary>
        public void Forfeit()
        {
            if (_ended) return;
            _ended = true;
            _session.Forfeit();
        }

        /// <summary>Invité : sort lancé localement (ISpellCaster.SpellCast) → l'hôte l'exécute.</summary>
        public void OnLocalCast(int slot)
        {
            if (IsHost || _ended) return;
            _session.Send(DuelPacket.CastReq(slot));
        }

        /// <summary>Position du Gomie local en chute (envoyée 10 fois/s).</summary>
        public void OnLocalGhost(V3 pos, float heading, MatchPhase phase)
        {
            long now = _clock.NowMs;
            if (now - _lastGhost < GhostEveryMs) return;
            _lastGhost = now;
            _session.Send(DuelPacket.GhostOf(Map.ToWire(pos), Map.HeadingToWire(heading), phase));
        }

        void OnLocalLanding(NetLanding l)
        {
            if (_ended) return;
            LandingsSent++;
            _session.Send(DuelPacket.Land(Map.ToWire(l)));
        }

        void OnLocalMerge(int a, int b)
        {
            if (!_ended) _session.Send(DuelPacket.MergeReq(a, b));
        }

        void OnLocalDrag(NetDragPhase phase, int id, float x, float z, int releasedOn)
        {
            if (_ended) return;
            Map.ToWire(ref x, ref z);
            _session.Send(DuelPacket.DragReq(phase, id, x, z, releasedOn));
        }

        // ============================================================
        //  Boucle
        // ============================================================

        /// <summary>À appeler à chaque image après DuelSession.Tick().</summary>
        public void Tick()
        {
            long now = _clock.NowMs;
            if (_arena == null) return;
            if (IsHost)
            {
                if (_ended || now - _lastSnap < SnapshotEveryMs) return;
                _lastSnap = now;
                _arena.Capture(_capture);
                var p = new DuelPacket { kind = PacketKind.Snapshot, tick = ++_tick, arenaTime = _arena.Time };
                for (int i = 0; i < _capture.Count && i < PacketCodec.MaxGomies; i++) p.gomies.Add(Map.ToWire(_capture[i]));
                _session.Send(p);
            }
            else if (_buffer.Sample(now, _sample, out float arenaTime))
            {
                _arena.ApplySnapshot(_sample, arenaTime);
            }
        }

        // ============================================================
        //  Réception
        // ============================================================

        void OnPacket(DuelPacket p)
        {
            switch (p.kind)
            {
                case PacketKind.Snapshot when !IsHost:
                    _wire.Clear();
                    foreach (var g in p.gomies) _wire.Add(Map.FromWire(g));
                    _buffer.Add(p.tick, _clock.NowMs, p.arenaTime, _wire);
                    break;
                case PacketKind.Event when !IsHost:
                {
                    var e = p.ev;
                    Log.Add(e);
                    _game.Replay(e.kind, Map.OwnerOf(e.seat), e.tier, e.value, Map.FromWire(e.pos));
                    break;
                }
                case PacketKind.End when !IsHost:
                    if (_ended) break;
                    _ended = true;
                    _game.Conclude(Map.OwnerOf(p.seat), p.text);
                    break;
                case PacketKind.Forfeit:
                    // l'adversaire abandonne (relayé par le serveur)
                    if (_ended) break;
                    _ended = true;
                    _game.Conclude(Owner.You, MatchReasonsWire.Forfeit);
                    break;
                case PacketKind.Land when IsHost && !_ended:
                    _arena?.ApplyRemoteLanding(Map.FromWire(p.landing));
                    break;
                case PacketKind.Merge when IsHost && !_ended:
                    _arena?.ApplyRemoteMerge(Owner.Ai, p.idA, p.idB);
                    break;
                case PacketKind.Drag when IsHost && !_ended:
                    _arena?.ApplyRemoteDrag(Owner.Ai, p.dragPhase, p.idA, p.x, p.z, p.idB);
                    break;
                case PacketKind.Cast when IsHost && !_ended:
                    _game.CastRemote(p.slot);
                    break;
                case PacketKind.Ghost:
                {
                    var pos = Map.FromWire(p.pos);
                    _game.ShowGhost(pos, Map.HeadingToWire(p.heading), p.phase);
                    break;
                }
            }
        }

        void OnVerdict(DuelVerdict v)
        {
            if (_ended || v == null) return;
            // verdict pendant la partie = abandon ou déconnexion de quelqu'un
            _ended = true;
            if (v.status == VerdictStatus.Void) _game.Conclude(Owner.You, MatchReasonsWire.Forfeit);
            else _game.Conclude(Map.OwnerOf(v.winner), MatchReasonsWire.Forfeit);
        }

        /// <summary>Rapport de fin de ce client pour l'arbitre.</summary>
        public DuelReport BuildReport(MatchResult local)
        {
            var r = new DuelReport
            {
                matchId = _session.Ticket.matchId,
                seat = Map.Local,
                winner = local != null && local.win ? Map.Local : Map.Remote,
                reason = local?.reason ?? MatchReasonsWire.Forfeit,
                duration = local?.duration ?? 0f,
                eventCount = Log.Count,
                eventsHash = Log.Hash(),
            };
            if (local != null)
            {
                r.scoreA = Map.Local == DuelSeat.A ? local.scoreYou : local.scoreAi;
                r.scoreB = Map.Local == DuelSeat.A ? local.scoreAi : local.scoreYou;
                var s = local.stats ?? new MatchStats();
                r.perfects = s.perfects; r.kills = s.kills; r.dmg = s.dmg; r.pads = s.pads; r.bonus = s.bonus;
            }
            return r;
        }

        public void Dispose()
        {
            _session.Packet -= OnPacket;
            _session.VerdictReceived -= OnVerdict;
            if (_arena != null)
            {
                _arena.LocalLanding -= OnLocalLanding;
                _arena.LocalMerge -= OnLocalMerge;
                _arena.LocalDrag -= OnLocalDrag;
                _arena.Replica = false;
            }
        }
    }
}
