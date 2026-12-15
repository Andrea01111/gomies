// ============================================================
// GOMIES — Serveur de jeu (ASP.NET Core minimal API, .NET 8).
//  · HTTP  : comptes (/auth/*), profil autoritatif (/me*), matchmaking,
//            rapport des parties contre un bot (/duels/solo-report).
//  · WS    : /duel = relais des duels (protocole binaire PacketCodec).
//  · Toute la logique vient des sources partagées avec Unity
//    (GameServer, DuelRelay, DuelReferee, Rules) : ce fichier ne fait
//    que l'exposer. Architecture et contrat : README.md.
// ============================================================
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.RateLimiting;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Online;
using Gomies.Online.Server;
using Gomies.ServerHost;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrEmpty(builder.Configuration["ASPNETCORE_URLS"]) && string.IsNullOrEmpty(builder.Configuration["urls"]))
    builder.WebHost.UseUrls("http://0.0.0.0:5080");
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 512 * 1024);

var settings = ServerSettings.From(builder.Configuration, builder.Environment);
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(sp =>
{
    var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Gomies");
    var opts = new GameServerOptions
    {
        Secret = settings.Secret,
        RelayUrl = settings.RelayUrl,
        Identity = settings.DevIdentity ? new DevIdentityVerifier() : new UnconfiguredIdentityVerifier(log),
    };
    var server = new GameServer(opts);
    server.Log = m => log.LogInformation("{Message}", m);
    return server;
});
builder.Services.AddHostedService<ServerTicker>();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // par adresse IP : 300 requêtes/min au total, 20/min sur la création de comptes
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetFixedWindowLimiter(Ip(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("auth", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(Ip(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
app.UseRateLimiter();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

var game = app.Services.GetRequiredService<GameServer>();
var json = ServerJson.Instance;
var logger = app.Logger;
if (settings.GeneratedSecret) logger.LogWarning("GOMIES_SECRET absent : clé aléatoire (les jetons de salle ne survivent pas à un redémarrage, un seul nœud possible).");
if (settings.DevIdentity) logger.LogWarning("Identités de développement actives : « sim:<sujet> » est accepté pour Apple/Google. À couper en production.");
logger.LogInformation("Relais des duels annoncé : {Relay}", settings.RelayUrl);

// ------------------------------------------------------------ santé
app.MapGet("/health", () => Results.Text("{\"ok\":true}", "application/json"));

// ------------------------------------------------------------ comptes
app.MapPost("/auth/guest", async (HttpRequest req) =>
{
    var b = await Body<GuestBody>(req);
    return Auth(game.Accounts.Guest(b?.deviceId));
}).RequireRateLimiting("auth");

app.MapPost("/auth/signin", async (HttpRequest req) =>
{
    var b = await Body<ProviderBody>(req);
    return Auth(game.Accounts.SignIn(b?.provider, b?.credential));
}).RequireRateLimiting("auth");

app.MapPost("/auth/link", async (HttpRequest req) =>
{
    var b = await Body<ProviderBody>(req);
    return Auth(game.Accounts.Link(Bearer(req), b?.provider, b?.credential));
}).RequireRateLimiting("auth");

app.MapPost("/auth/refresh", async (HttpRequest req) =>
{
    var b = await Body<RefreshBody>(req);
    return Auth(game.Accounts.Refresh(b?.refreshToken));
}).RequireRateLimiting("auth");

// ------------------------------------------------------------ profil (le serveur fait foi)
app.MapGet("/me", (HttpRequest req) =>
    Account(req) is string id ? Json(game.GetProfile(id)) : Results.Unauthorized());

app.MapPost("/me/actions/{action}", async (HttpRequest req, string action) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    var args = await Body<ActionArgs>(req) ?? new ActionArgs();
    var result = await game.Run(id, action, args);
    return Json(result, string.IsNullOrEmpty(result.error) ? 200 : 400);
});

app.MapPost("/me/import", async (HttpRequest req) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    var local = await Body<PlayerProfile>(req);
    if (local == null) return Json(new RuleResultWire { error = "Profil illisible" }, 400);
    return Json(game.Import(id, local));
});

// ------------------------------------------------------------ matchmaking
app.MapPost("/matchmaking/queue", async (HttpRequest req) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    var r = await Body<DuelRequest>(req) ?? new DuelRequest();
    var t = game.Queue(id, r);
    return Json(new QueueReply { ticketId = t.id });
});

app.MapGet("/matchmaking/tickets/{ticketId}", (HttpRequest req, string ticketId) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    var t = game.Matchmaking.Get(ticketId, id);
    var reply = t == null ? new PollReply { status = "expired" } : t.status switch
    {
        TicketStatus.Matched => new PollReply { status = "matched", ticket = t.result },
        TicketStatus.Cancelled => new PollReply { status = "cancelled" },
        TicketStatus.Expired => new PollReply { status = "expired" },
        _ => new PollReply { status = "searching" },
    };
    return Json(reply);
});

app.MapDelete("/matchmaking/tickets/{ticketId}", (HttpRequest req, string ticketId) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    game.Matchmaking.Cancel(ticketId, id);
    return Results.NoContent();
});

// ------------------------------------------------------------ partie contre un bot : l'arbitre rejoue le journal
app.MapPost("/duels/solo-report", async (HttpRequest req) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    var blob = await Body<Blob>(req);
    DuelPacket p;
    try { p = PacketCodec.Decode(Convert.FromBase64String(blob?.data ?? "")); }
    catch (FormatException) { return Json(new Blob { error = "Rapport illisible" }, 400); }
    if (p.kind != PacketKind.Report || p.report == null) return Json(new Blob { error = "Rapport attendu" }, 400);
    var v = game.SubmitSolo(id, p.report);
    if (v == null) return Json(new Blob { error = "Partie inconnue" }, 404);
    var reply = PacketCodec.Encode(new DuelPacket { kind = PacketKind.Verdict, verdict = v });
    return Json(new Blob { data = Convert.ToBase64String(reply) });
});

// ------------------------------------------------------------ relais des duels (WebSocket binaire)
// L'authentification se fait dans le premier paquet (Hello : matchId + jeton de siège signé).
app.Map("/duel", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    var peer = new WebSocketPeer(ws, Ip(ctx));
    var reason = await peer.Run(game.Relay, logger, ctx.RequestAborted);
    logger.LogDebug("{Peer} fermé : {Reason}", peer.Id, reason);
});

app.Run();

// ============================================================
static string Ip(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "?";

static string Bearer(HttpRequest req)
{
    string h = req.Headers.Authorization;
    return h != null && h.StartsWith("Bearer ", StringComparison.Ordinal) ? h.Substring(7).Trim() : null;
}

string Account(HttpRequest req) => Bearer(req) is string t ? game.Accounts.Authenticate(t) : null;

IResult Json(object value, int status = 200) => Results.Text(json.ToJson(value), "application/json", Encoding.UTF8, status);

IResult Auth(AuthReply r)
{
    if (r == null) return Json(AuthReply.Fail("Refusé", false), 400);
    return Json(r, r.Ok ? 200 : 400);
}

async Task<T> Body<T>(HttpRequest req) where T : class
{
    using var reader = new StreamReader(req.Body, Encoding.UTF8);
    var text = await reader.ReadToEndAsync();
    return json.FromJson<T>(text);
}

// ============================================================
sealed class GuestBody { public string deviceId; }
sealed class ProviderBody { public string provider; public string credential; }
sealed class RefreshBody { public string refreshToken; }
sealed class Blob { public string data = ""; public string error = ""; }
