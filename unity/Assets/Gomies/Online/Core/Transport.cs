// ============================================================
// GOMIES — Couche de transport du duel, derrière une interface pour
// pouvoir la simuler. En jeu : WebSocketTransport (module Online,
// Runtime). En test et en mode simulé : LoopbackNetwork, un réseau en
// mémoire avec latence, gigue et coupures réglables, piloté par une
// horloge manuelle (tests déterministes) ou réelle (mode simulé en jeu).
// ============================================================
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Gomies.Online
{
    /// <summary>Horloge en millisecondes (réelle ou manuelle).</summary>
    public interface IClock
    {
        long NowMs { get; }
    }

    public sealed class SystemClock : IClock
    {
        public static readonly SystemClock Instance = new SystemClock();
        public long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    public sealed class ManualClock : IClock
    {
        public long NowMs { get; set; }
        public ManualClock(long start = 1_000_000) { NowMs = start; }
        public void Advance(long ms) => NowMs += ms;
    }

    /// <summary>
    /// Liaison fiable et ordonnée (WebSocket). Les messages reçus sont mis en file et
    /// livrés par Poll(), appelé sur le fil principal (Update) : aucun rappel ne part d'un autre fil.
    /// </summary>
    public interface INetTransport : IDisposable
    {
        bool Connected { get; }
        Task Connect(string url, CancellationToken ct);
        void Send(byte[] data);
        /// <summary>Livre les messages arrivés (Received) et la fermeture éventuelle (Closed).</summary>
        void Poll();
        void Close(string reason);
        event Action<byte[]> Received;
        /// <summary>Connexion perdue ou fermée (raison lisible).</summary>
        event Action<string> Closed;
    }

    /// <summary>Côté serveur : une connexion entrante (relais).</summary>
    public interface IPeerLink
    {
        string Id { get; }
        void Send(byte[] data);
        void Close(string reason);
    }

    /// <summary>Serveur qui accepte des connexions (relais en mémoire, ou adaptateur ASP.NET).</summary>
    public interface IRelayEndpoint
    {
        void OnConnected(IPeerLink peer);
        void OnReceived(IPeerLink peer, byte[] data);
        void OnDisconnected(IPeerLink peer, string reason);
    }

    /// <summary>
    /// Réseau en mémoire : un client LoopbackTransport parle à un IRelayEndpoint.
    /// Les messages sont retardés de latencyMs ± jitterMs (ordre conservé, comme TCP).
    /// Pump() livre ce qui est dû côté serveur ; le client livre dans son Poll().
    /// </summary>
    public sealed class LoopbackNetwork
    {
        readonly IClock _clock;
        readonly Random _rng;
        readonly List<Pending> _toServer = new List<Pending>();
        int _nextPeer;

        public IRelayEndpoint Server { get; set; }
        /// <summary>Latence aller (ms).</summary>
        public int LatencyMs = 40;
        public int JitterMs = 10;
        public IClock Clock => _clock;

        struct Pending { public long at; public Peer peer; public byte[] data; public bool connect; public string close; }

        public LoopbackNetwork(IClock clock, int seed = 1)
        {
            _clock = clock ?? SystemClock.Instance;
            _rng = new Random(seed);
        }

        long Due(long lastDue)
        {
            long at = _clock.NowMs + LatencyMs + (JitterMs > 0 ? _rng.Next(-JitterMs, JitterMs + 1) : 0);
            return Math.Max(at, lastDue); // jamais avant le message précédent (ordre TCP)
        }

        public LoopbackTransport CreateClient() => new LoopbackTransport(this);

        /// <summary>Livre au serveur les messages arrivés. À appeler à chaque image / pas de test.</summary>
        public void Pump()
        {
            long now = _clock.NowMs;
            int i = 0;
            while (i < _toServer.Count)
            {
                var p = _toServer[i];
                if (p.at > now) { i++; continue; }
                _toServer.RemoveAt(i);
                if (Server == null) continue;
                if (p.connect) Server.OnConnected(p.peer);
                else if (p.close != null) Server.OnDisconnected(p.peer, p.close);
                else if (!p.peer.ServerClosed) Server.OnReceived(p.peer, p.data);
            }
        }

        /// <summary>Coupe brutalement un client (test de reconnexion).</summary>
        public void Drop(LoopbackTransport client) => client.Kill("connexion perdue");

        // ---- liaison serveur ↔ client ----
        internal sealed class Peer : IPeerLink
        {
            readonly LoopbackNetwork _net;
            internal readonly LoopbackTransport Client;
            internal bool ServerClosed;
            internal long LastToServer, LastToClient;
            public string Id { get; }

            internal Peer(LoopbackNetwork net, LoopbackTransport client, string id) { _net = net; Client = client; Id = id; }

            public void Send(byte[] data)
            {
                if (ServerClosed) return;
                LastToClient = _net.Due(LastToClient);
                Client.Enqueue(LastToClient, data, null);
            }

            public void Close(string reason)
            {
                if (ServerClosed) return;
                ServerClosed = true;
                LastToClient = _net.Due(LastToClient);
                Client.Enqueue(LastToClient, null, reason ?? "fermé par le serveur");
            }
        }

        internal Peer Open(LoopbackTransport client)
        {
            var peer = new Peer(this, client, "peer-" + (++_nextPeer));
            peer.LastToServer = Due(0);
            _toServer.Add(new Pending { at = peer.LastToServer, peer = peer, connect = true });
            return peer;
        }

        internal void ToServer(Peer peer, byte[] data, string close)
        {
            peer.LastToServer = Due(peer.LastToServer);
            _toServer.Add(new Pending { at = peer.LastToServer, peer = peer, data = data, close = close });
        }
    }

    public sealed class LoopbackTransport : INetTransport
    {
        readonly LoopbackNetwork _net;
        LoopbackNetwork.Peer _peer;
        readonly List<(long at, byte[] data, string close)> _inbox = new List<(long, byte[], string)>();

        public bool Connected { get; private set; }
        public event Action<byte[]> Received;
        public event Action<string> Closed;
        /// <summary>Le prochain Connect échoue (test « serveur injoignable »).</summary>
        public bool FailNextConnect;

        internal LoopbackTransport(LoopbackNetwork net) { _net = net; }

        public Task Connect(string url, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (FailNextConnect) { FailNextConnect = false; throw new InvalidOperationException("Serveur injoignable"); }
            _inbox.Clear();
            _peer = _net.Open(this);
            Connected = true;
            return Task.CompletedTask;
        }

        public void Send(byte[] data)
        {
            if (!Connected) return;
            _net.ToServer(_peer, data, null);
        }

        internal void Enqueue(long at, byte[] data, string close) => _inbox.Add((at, data, close));

        internal void Kill(string reason)
        {
            if (!Connected) return;
            Connected = false;
            _net.ToServer(_peer, null, reason);
            _inbox.Clear();
            Closed?.Invoke(reason);
        }

        public void Poll()
        {
            long now = _net.Clock.NowMs;
            while (_inbox.Count > 0 && _inbox[0].at <= now)
            {
                var m = _inbox[0];
                _inbox.RemoveAt(0);
                if (m.close != null)
                {
                    Connected = false;
                    _inbox.Clear();
                    Closed?.Invoke(m.close);
                    return;
                }
                if (Connected) Received?.Invoke(m.data);
            }
        }

        public void Close(string reason)
        {
            if (!Connected) return;
            Connected = false;
            _net.ToServer(_peer, null, reason ?? "fermé");
            _inbox.Clear();
        }

        public void Dispose() => Close("dispose");
    }
}
