// ============================================================
// GOMIES — Session de duel côté client : connexion au relais de la
// salle, poignée de main, horloge commune, départ synchronisé,
// reconnexion automatique, rapport de fin et verdict du serveur.
// Pilotée par Tick(now) depuis le fil principal (Update).
// ============================================================
using System;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Online
{
    public sealed class DuelSession : IDisposable
    {
        public const int PingEveryMs = 1000;
        /// <summary>Sans nouvelles du relais pendant ce délai : connexion considérée perdue.</summary>
        public const int SilenceMs = 5000;
        /// <summary>Le relais garde le siège ce temps-là ; au-delà, abandon.</summary>
        public const int ReconnectWindowMs = 12000;
        public const int ReconnectEveryMs = 1000;

        readonly INetTransport _transport;
        readonly IClock _clock;
        readonly string _url;
        TaskCompletionSource<bool> _welcome;
        TaskCompletionSource<DuelVerdict> _verdict;
        long _lastPing, _lastHeard, _lostAt = -1, _nextRetry;
        bool _reconnecting, _disposed, _ready;

        public DuelTicket Ticket { get; }
        public DuelSeat Seat { get; private set; }
        public DuelLinkState State { get; private set; } = DuelLinkState.Connecting;
        public bool PeerPresent { get; private set; }
        public ClockSync Clock { get; } = new ClockSync();
        /// <summary>Heure locale du GO commun (-1 tant que le relais ne l'a pas fixée).</summary>
        public long StartAtLocal { get; private set; } = -1;
        public DuelVerdict Verdict { get; private set; }
        public string LastError { get; private set; }

        /// <summary>Paquets de jeu (Land, Snapshot, Event, Ghost, End…).</summary>
        public event Action<DuelPacket> Packet;
        public event Action<DuelLinkState> StateChanged;
        public event Action<bool> PeerChanged;
        public event Action<long> Started;
        /// <summary>Verdict du serveur (fin normale, ou abandon/déconnexion de l'adversaire en cours de partie).</summary>
        public event Action<DuelVerdict> VerdictReceived;

        public DuelSession(INetTransport transport, IClock clock, DuelTicket ticket, string url = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _clock = clock ?? SystemClock.Instance;
            Ticket = ticket ?? throw new ArgumentNullException(nameof(ticket));
            _url = url ?? ticket.relayUrl;
            Seat = ticket.seat;
            _transport.Received += OnBytes;
            _transport.Closed += OnClosed;
        }

        // ============================================================
        /// <summary>Se connecte et attend l'accueil du relais (Tick doit tourner pendant l'attente).</summary>
        public async Task Connect(CancellationToken ct)
        {
            SetState(DuelLinkState.Connecting);
            _welcome = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            await _transport.Connect(_url, ct);
            _lastHeard = _clock.NowMs;
            Send(DuelPacket.Hello(Ticket.matchId, Ticket.roomToken));
            using (ct.Register(() => _welcome.TrySetCanceled()))
                await _welcome.Task;
        }

        /// <summary>Scène chargée : le relais lance le compte à rebours quand les deux sont prêts.</summary>
        public void Ready()
        {
            _ready = true;
            Send(DuelPacket.Ready());
        }

        public void Send(DuelPacket p)
        {
            if (_disposed || !_transport.Connected) return;
            _transport.Send(PacketCodec.Encode(p));
        }

        public void Forfeit() => Send(DuelPacket.ForfeitNow());

        /// <summary>Envoie le rapport de fin et attend le verdict (timeout : verdict null, le profil se mettra à jour plus tard).</summary>
        public async Task<DuelVerdict> Report(DuelReport report, int timeoutMs, CancellationToken ct)
        {
            if (Verdict != null) return Verdict;
            _verdict ??= new TaskCompletionSource<DuelVerdict>(TaskCreationOptions.RunContinuationsAsynchronously);
            Send(DuelPacket.ReportOf(report));
            var done = await Task.WhenAny(_verdict.Task, Task.Delay(timeoutMs, ct));
            return done == _verdict.Task ? _verdict.Task.Result : Verdict;
        }

        public void Tick()
        {
            if (_disposed) return;
            _transport.Poll();
            long now = _clock.NowMs;
            if (State == DuelLinkState.Closed) return;

            if (_lostAt >= 0)
            {
                if (now - _lostAt > ReconnectWindowMs) { Fail("Connexion perdue"); return; }
                if (!_reconnecting && now >= _nextRetry) _ = Reconnect();
                return;
            }
            if (!_transport.Connected) return;
            if (now - _lastPing >= PingEveryMs)
            {
                _lastPing = now;
                Send(DuelPacket.Ping(now));
            }
            if (State != DuelLinkState.Connecting && now - _lastHeard > SilenceMs) Lost("Plus de nouvelles du serveur");
        }

        // ============================================================
        void OnBytes(byte[] data)
        {
            DuelPacket p;
            try { p = PacketCodec.Decode(data); }
            catch (FormatException e) { LastError = e.Message; return; }
            long now = _clock.NowMs;
            _lastHeard = now;
            switch (p.kind)
            {
                case PacketKind.Welcome:
                    Seat = p.seat;
                    SetPeer(p.flag);
                    Clock.OnPong(now, p.serverTime, now);
                    SetState(p.flag ? DuelLinkState.Live : DuelLinkState.Waiting);
                    if (_reconnecting && _ready) Send(DuelPacket.Ready());
                    _reconnecting = false;
                    _lostAt = -1;
                    _welcome?.TrySetResult(true);
                    break;
                case PacketKind.Peer:
                    SetPeer(p.flag);
                    SetState(p.flag ? DuelLinkState.Live : DuelLinkState.Waiting);
                    break;
                case PacketKind.Pong:
                    Clock.OnPong(p.clientTime, p.serverTime, now);
                    break;
                case PacketKind.Start:
                    StartAtLocal = Clock.ToLocal(p.serverTime);
                    Started?.Invoke(StartAtLocal);
                    break;
                case PacketKind.Verdict:
                    Verdict = p.verdict;
                    _verdict?.TrySetResult(p.verdict);
                    VerdictReceived?.Invoke(p.verdict);
                    break;
                case PacketKind.Error:
                    LastError = p.text;
                    _welcome?.TrySetException(new InvalidOperationException(p.text));
                    Fail(p.text);
                    break;
                default:
                    Packet?.Invoke(p);
                    break;
            }
        }

        void OnClosed(string reason)
        {
            if (_disposed || State == DuelLinkState.Closed) return;
            if (State == DuelLinkState.Connecting && !_reconnecting)
            {
                _welcome?.TrySetException(new InvalidOperationException(reason));
                Fail(reason);
                return;
            }
            Lost(reason);
        }

        void Lost(string reason)
        {
            if (_lostAt >= 0) return;
            LastError = reason;
            _lostAt = _clock.NowMs;
            _nextRetry = _lostAt;
            _transport.Close("reconnexion");
            SetState(DuelLinkState.Reconnecting);
        }

        async Task Reconnect()
        {
            _reconnecting = true;
            _nextRetry = _clock.NowMs + ReconnectEveryMs;
            try
            {
                await _transport.Connect(_url, CancellationToken.None);
                _lastHeard = _clock.NowMs;
                Send(DuelPacket.Hello(Ticket.matchId, Ticket.roomToken));
                // _reconnecting repasse à false à l'accueil (Welcome)
            }
            catch (Exception e)
            {
                LastError = e.Message;
                _reconnecting = false;
            }
        }

        void Fail(string reason)
        {
            LastError = reason;
            _lostAt = -1;
            SetState(DuelLinkState.Closed);
            _verdict?.TrySetResult(Verdict);
        }

        void SetPeer(bool present)
        {
            if (PeerPresent == present) return;
            PeerPresent = present;
            PeerChanged?.Invoke(present);
        }

        void SetState(DuelLinkState s)
        {
            if (State == s) return;
            State = s;
            StateChanged?.Invoke(s);
        }

        public void Dispose()
        {
            if (_disposed) return;
            if (_transport.Connected) Send(new DuelPacket { kind = PacketKind.Bye });
            _disposed = true;
            _transport.Received -= OnBytes;
            _transport.Closed -= OnClosed;
            _transport.Close("fin");
            _transport.Dispose();
            SetState(DuelLinkState.Closed);
        }
    }
}
