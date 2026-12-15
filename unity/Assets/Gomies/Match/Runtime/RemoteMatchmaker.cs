// ============================================================
// GOMIES — Squelette du matchmaking en ligne (duel en ligne, plus tard).
// Même contrat que LocalMatchmaker : MatchRequest → MatchTicket.
//   POST {base}/matchmaking/queue          corps : MatchRequest → { ticketId }
//   GET  {base}/matchmaking/tickets/{id}   → { status: "searching"|"matched"|"expired", ticket }
//   DELETE {base}/matchmaking/tickets/{id} (annulation)
// Le serveur choisit la graine commune et renvoie opponent.isBot = false
// pour un vrai joueur (true s'il complète avec un bot après le délai).
// Non branché par défaut : MatchDirector.Instance.Matchmaker = new RemoteMatchmaker(url, token).
// ============================================================
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Gomies.Match
{
    public sealed class RemoteMatchmaker : IMatchmaker
    {
        [Serializable] sealed class QueueResponse { public string ticketId; public string error; }
        [Serializable] sealed class PollResponse { public string status; public MatchTicket ticket; public string error; }

        readonly string _base;
        readonly string _token;
        public float PollEvery = 1f;
        public float Timeout = 60f;

        public RemoteMatchmaker(string baseUrl, string token)
        {
            _base = baseUrl.TrimEnd('/');
            _token = token;
        }

        public async Task<MatchTicket> FindMatch(MatchRequest request, CancellationToken ct)
        {
            var q = JsonUtility.FromJson<QueueResponse>(await Call("POST", "/matchmaking/queue", JsonUtility.ToJson(request)));
            if (!string.IsNullOrEmpty(q.error)) throw new InvalidOperationException(q.error);
            string path = "/matchmaking/tickets/" + UnityWebRequest.EscapeURL(q.ticketId);
            float waited = 0f;
            try
            {
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var r = JsonUtility.FromJson<PollResponse>(await Call("GET", path, null));
                    if (!string.IsNullOrEmpty(r.error)) throw new InvalidOperationException(r.error);
                    if (r.status == "matched" && r.ticket != null) return r.ticket;
                    if (r.status == "expired" || waited > Timeout) throw new TimeoutException("Aucun adversaire trouvé");
                    await Task.Delay(TimeSpan.FromSeconds(PollEvery), ct);
                    waited += PollEvery;
                }
            }
            catch (OperationCanceledException)
            {
                _ = Call("DELETE", path, null);   // meilleur effort
                throw;
            }
        }

        async Task<string> Call(string method, string path, string body)
        {
            using var req = new UnityWebRequest(_base + path, method);
            req.downloadHandler = new DownloadHandlerBuffer();
            if (body != null) req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + _token);
            var op = req.SendWebRequest();
            var tcs = new TaskCompletionSource<bool>();
            op.completed += _ => tcs.TrySetResult(true);
            await tcs.Task;
            if (req.result != UnityWebRequest.Result.Success && req.responseCode == 0)
                throw new InvalidOperationException("Réseau indisponible : " + req.error);
            return req.downloadHandler.text;
        }
    }
}
