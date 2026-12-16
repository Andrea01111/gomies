// ============================================================
// GOMIES — Service de duel en ligne côté client (IOnlineDuelService) :
// file d'attente du serveur, ticket, puis session vers le relais. La
// partie elle-même est branchée par OnlineDuelBridge (Runtime) quand le
// flux de match démarre avec ce matchId.
// ============================================================
using System;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Online
{
    [Serializable]
    public sealed class QueueReply
    {
        public string ticketId = "";
        public string error = "";
    }

    [Serializable]
    public sealed class PollReply
    {
        /// <summary>"searching", "matched", "cancelled", "expired".</summary>
        public string status = "searching";
        public DuelTicket ticket;
        public string error = "";
        /// <summary>Joueurs en file (affichage « 12 joueurs en recherche »).</summary>
        public int queued;
    }

    /// <summary>API du serveur pour le duel (HTTP en jeu, appel direct en simulé).</summary>
    public interface IDuelApi
    {
        Task<QueueReply> Queue(DuelRequest request, CancellationToken ct);
        Task<PollReply> Poll(string ticketId, CancellationToken ct);
        Task Cancel(string ticketId);
        /// <summary>Partie contre un bot : rapport (journal complet) → verdict de l'arbitre.</summary>
        Task<DuelVerdict> SubmitSolo(DuelReport report, CancellationToken ct);
    }

    public sealed class OnlineDuelClient : IOnlineDuelService
    {
        readonly IDuelApi _api;
        readonly Func<INetTransport> _transport;
        readonly IClock _clock;
        readonly Func<float, CancellationToken, Task> _wait;
        DuelLinkState _state = DuelLinkState.Closed;

        public float PollEverySeconds = 1f;
        public float TimeoutSeconds = 90f;

        public bool Available => _api != null;
        public DuelTicket Active { get; private set; }
        public DuelSession Session { get; private set; }
        public DuelLinkState LinkState => Session?.State ?? _state;
        public float RttMs => Session != null && Session.Clock.Synced ? Session.Clock.SmoothedRtt : -1f;
        public event Action<DuelLinkState> LinkChanged;
        /// <summary>Dernier ticket reçu (le pont le compare au MatchSetup).</summary>
        public DuelTicket LastTicket { get; private set; }

        public OnlineDuelClient(IDuelApi api, Func<INetTransport> transport, IClock clock = null, Func<float, CancellationToken, Task> wait = null)
        {
            _api = api;
            _transport = transport;
            _clock = clock ?? SystemClock.Instance;
            _wait = wait ?? ((s, ct) => Task.Delay(TimeSpan.FromSeconds(s), ct));
        }

        public async Task<DuelTicket> FindDuel(DuelRequest request, CancellationToken ct)
        {
            var q = await _api.Queue(request, ct);
            if (!string.IsNullOrEmpty(q.error)) throw new InvalidOperationException(q.error);
            float waited = 0f;
            try
            {
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var r = await _api.Poll(q.ticketId, ct);
                    if (!string.IsNullOrEmpty(r.error)) throw new InvalidOperationException(r.error);
                    if (r.status == "matched" && r.ticket != null)
                    {
                        LastTicket = r.ticket;
                        return r.ticket;
                    }
                    if (r.status == "expired" || r.status == "cancelled" || waited > TimeoutSeconds)
                        throw new TimeoutException("Aucun adversaire trouvé");
                    await _wait(PollEverySeconds, ct);
                    waited += PollEverySeconds;
                }
            }
            catch (OperationCanceledException)
            {
                _ = _api.Cancel(q.ticketId); // meilleur effort
                throw;
            }
        }

        /// <summary>Ouvre la session vers le relais pour un ticket contre un humain (appelé par le pont).</summary>
        public DuelSession Open(DuelTicket ticket)
        {
            Close();
            Active = ticket;
            if (ticket.VsBot) return null;
            Session = new DuelSession(_transport(), _clock, ticket);
            Session.StateChanged += s => LinkChanged?.Invoke(s);
            return Session;
        }

        public Task<DuelVerdict> SubmitSolo(DuelReport report, CancellationToken ct) => _api.SubmitSolo(report, ct);

        public void Close()
        {
            Session?.Dispose();
            Session = null;
            Active = null;
            _state = DuelLinkState.Closed;
        }
    }
}
