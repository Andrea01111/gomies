// ============================================================
// GOMIES — Test de charge. Chaque joueur virtuel fait le parcours réel :
// compte invité → profil → action → file classée → relevé du ticket →
// relais WebSocket (présentation, prêt, GO, fantômes 10 Hz, instantanés
// 10 Hz côté hôte, ping 1 Hz) → fin, rapports, verdict → profil relu
// (la partie doit déjà y être comptée : résultat appliqué au verdict).
//
//   dotnet run -c Release --project server/loadtest -- [url] [joueurs] [secondes de duel] [montée en s]
//   défaut : http://localhost:5080 200 20 10
// Lancer le serveur avec des limites relevées (tous les joueurs ont la même IP), voir README.
// ============================================================
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Online;
using Gomies.ServerHost;

string url = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5080";
int players = args.Length > 1 ? int.Parse(args[1]) : 200;
int duelSeconds = args.Length > 2 ? int.Parse(args[2]) : 20;
int rampSeconds = args.Length > 3 ? int.Parse(args[3]) : 10;
if (players % 2 == 1) players++;

var json = ServerJson.Instance;
var http = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 512 }) { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(30) };
var lat = new ConcurrentDictionary<string, ConcurrentBag<double>>();
var errors = new ConcurrentDictionary<string, int>();
var verdicts = new ConcurrentDictionary<string, int>();
long wsIn = 0, wsOut = 0;
int done = 0, counted = 0;

void Err(string what) => errors.AddOrUpdate(what, 1, (_, n) => n + 1);

async Task<T> Call<T>(string name, HttpMethod method, string path, object body, string token) where T : class
{
    var req = new HttpRequestMessage(method, path);
    if (body != null) req.Content = new StringContent(json.ToJson(body), Encoding.UTF8, "application/json");
    if (token != null) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
    var sw = Stopwatch.StartNew();
    using var res = await http.SendAsync(req);
    string text = await res.Content.ReadAsStringAsync();
    lat.GetOrAdd(name, _ => new ConcurrentBag<double>()).Add(sw.Elapsed.TotalMilliseconds);
    if (!res.IsSuccessStatusCode) { Err($"{name} HTTP {(int)res.StatusCode}"); return null; }
    return json.FromJson<T>(text);
}

async Task Player(int n)
{
    try
    {
        var auth = await Call<AuthReply>("auth/guest", HttpMethod.Post, "/auth/guest", new GuestBody { deviceId = "load-" + Guid.NewGuid().ToString("N") }, null);
        if (auth?.session == null) return;
        string tok = auth.session.token;
        var me = await Call<RuleResultWire>("GET /me", HttpMethod.Get, "/me", null, tok);
        await Call<RuleResultWire>("action rename", HttpMethod.Post, "/me/actions/rename", new ActionArgs { name = "Charge" + n }, tok);
        var q = await Call<QueueReply>("queue", HttpMethod.Post, "/matchmaking/queue", new DuelRequest { botAfter = 60f }, tok);
        if (q == null) return;
        var searchSw = Stopwatch.StartNew();
        DuelTicket t = null;
        while (t == null && searchSw.Elapsed.TotalSeconds < 90)
        {
            await Task.Delay(500);
            var poll = await Call<PollReply>("poll ticket", HttpMethod.Get, "/matchmaking/tickets/" + q.ticketId, null, tok);
            if (poll?.status == "matched") t = poll.ticket;
            else if (poll != null && poll.status != "searching") { Err("ticket " + poll.status); return; }
        }
        if (t == null) { Err("pas d'adversaire"); return; }
        lat.GetOrAdd("attente adversaire", _ => new ConcurrentBag<double>()).Add(searchSw.Elapsed.TotalMilliseconds);
        if (t.VsBot) { Err("bot au lieu d'un humain"); return; }
        var v = await Duel(t);
        if (v == null) return;
        verdicts.AddOrUpdate(v.status.ToString(), 1, (_, k) => k + 1);
        var after = await Call<RuleResultWire>("GET /me", HttpMethod.Get, "/me", null, tok);
        if (after?.profile != null && after.profile.stats.played == me.profile.stats.played + 1) Interlocked.Increment(ref counted);
        else Err("partie absente du profil après le verdict");
    }
    catch (Exception e) { Err(e.GetType().Name + " " + e.Message.Split('\n')[0]); }
    finally { Interlocked.Increment(ref done); }
}

async Task<DuelVerdict> Duel(DuelTicket t)
{
    using var ws = new ClientWebSocket();
    var sw = Stopwatch.StartNew();
    await ws.ConnectAsync(new Uri(t.relayUrl), CancellationToken.None);
    lat.GetOrAdd("ws connexion", _ => new ConcurrentBag<double>()).Add(sw.Elapsed.TotalMilliseconds);
    var send = new SemaphoreSlim(1, 1);
    async Task Send(DuelPacket p)
    {
        var b = PacketCodec.Encode(p);
        await send.WaitAsync();
        try { await ws.SendAsync(b, WebSocketMessageType.Binary, true, CancellationToken.None); Interlocked.Increment(ref wsOut); }
        finally { send.Release(); }
    }
    var welcome = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var start = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
    var verdict = new TaskCompletionSource<DuelVerdict>(TaskCreationOptions.RunContinuationsAsynchronously);
    var pings = new ConcurrentDictionary<long, long>();
    var reader = Task.Run(async () =>
    {
        var buf = new byte[64 * 1024];
        while (ws.State == WebSocketState.Open)
        {
            WebSocketReceiveResult r;
            int len = 0;
            do { r = await ws.ReceiveAsync(new ArraySegment<byte>(buf, len, buf.Length - len), CancellationToken.None); len += r.Count; }
            while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close);
            if (r.MessageType == WebSocketMessageType.Close) break;
            Interlocked.Increment(ref wsIn);
            var p = PacketCodec.Decode(buf, 0, len);
            switch (p.kind)
            {
                case PacketKind.Welcome: welcome.TrySetResult(true); break;
                case PacketKind.Start: start.TrySetResult(p.serverTime); break;
                case PacketKind.Pong: lat.GetOrAdd("ws ping relais", _ => new ConcurrentBag<double>()).Add((Stopwatch.GetTimestamp() - p.clientTime) * 1000.0 / Stopwatch.Frequency); break;
                case PacketKind.Verdict: verdict.TrySetResult(p.verdict); break;
                case PacketKind.Error: Err("relais : " + p.text); verdict.TrySetResult(null); break;
            }
        }
        verdict.TrySetResult(null);
    });
    await Send(DuelPacket.Hello(t.matchId, t.roomToken));
    if (await Task.WhenAny(welcome.Task, Task.Delay(10_000)) != welcome.Task) { Err("pas d'accueil du relais"); return null; }
    await Send(DuelPacket.Ready());
    if (await Task.WhenAny(start.Task, Task.Delay(40_000)) != start.Task) { Err("pas de GO"); return null; }
    await Task.Delay(4000); // compte à rebours

    bool host = t.seat == DuelSeat.A;
    var rng = new Random();
    for (int tick = 0; tick < duelSeconds * 10; tick++)
    {
        await Send(DuelPacket.GhostOf(new V3((float)rng.NextDouble(), 10f, 0f), 0f, MatchPhase.Fall));
        if (host) await Send(new DuelPacket { kind = PacketKind.Snapshot });
        if (tick % 10 == 0) await Send(DuelPacket.Ping(Stopwatch.GetTimestamp()));
        await Task.Delay(100);
    }
    if (host) await Send(DuelPacket.EndOf(DuelSeat.A, "SCORE", 0, 0));
    await Send(DuelPacket.ReportOf(new DuelReport
    {
        matchId = t.matchId, seat = t.seat, winner = DuelSeat.A, reason = "SCORE", duration = duelSeconds, eventsHash = DuelLog.Hash(new List<DuelEvent>()),
    }));
    var vsw = Stopwatch.StartNew();
    var v = await Task.WhenAny(verdict.Task, Task.Delay(30_000)) == verdict.Task ? verdict.Task.Result : null;
    lat.GetOrAdd("verdict après rapport", _ => new ConcurrentBag<double>()).Add(vsw.Elapsed.TotalMilliseconds);
    if (v == null) Err("pas de verdict");
    try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "fin", CancellationToken.None); } catch { }
    return v;
}

Console.WriteLine($"Charge : {players} joueurs ({players / 2} duels) sur {url}, duel {duelSeconds} s, montée {rampSeconds} s");
var total = Stopwatch.StartNew();
var tasks = new List<Task>();
for (int i = 0; i < players; i++)
{
    int k = i;
    tasks.Add(Task.Run(() => Player(k)));
    if (rampSeconds > 0) await Task.Delay(rampSeconds * 1000 / players);
}
var progress = Task.Run(async () =>
{
    while (done < players) { await Task.Delay(5000); Console.WriteLine($"  {total.Elapsed.TotalSeconds,5:0}s  terminés {done}/{players}  ws reçus {wsIn} envoyés {wsOut}"); }
});
await Task.WhenAll(tasks);

static double P(List<double> s, double q) => s.Count == 0 ? 0 : s[Math.Min(s.Count - 1, (int)Math.Ceiling(q * s.Count) - 1)];
Console.WriteLine($"\nDurée {total.Elapsed.TotalSeconds:0.0} s — {players} joueurs, parties comptées dans le profil : {counted}/{players}");
Console.WriteLine($"Paquets WebSocket : {wsOut} envoyés, {wsIn} reçus");
Console.WriteLine($"{"étape",-24}{"n",7}{"p50 ms",10}{"p95 ms",10}{"p99 ms",10}{"max ms",10}");
foreach (var kv in lat.OrderBy(k => k.Key))
{
    var s = kv.Value.ToList(); s.Sort();
    Console.WriteLine($"{kv.Key,-24}{s.Count,7}{P(s, .5),10:0.0}{P(s, .95),10:0.0}{P(s, .99),10:0.0}{s[^1],10:0.0}");
}
Console.WriteLine("Verdicts : " + string.Join(", ", verdicts.Select(k => $"{k.Key} {k.Value}")));
Console.WriteLine(errors.IsEmpty ? "Erreurs : aucune" : "Erreurs :\n  " + string.Join("\n  ", errors.Select(k => $"{k.Value} × {k.Key}")));
return errors.IsEmpty && counted == players ? 0 : 1;
sealed class GuestBody { public string deviceId; }
