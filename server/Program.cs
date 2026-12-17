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
using System.Collections.Concurrent;
using System.Collections.Generic;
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
using Microsoft.AspNetCore.HttpOverrides;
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
// persistance : SQLite par défaut (GOMIES_DB), « memory » pour un essai jetable
SqliteStore store = settings.Database.Equals("memory", StringComparison.OrdinalIgnoreCase) ? null : new SqliteStore(settings.Database);
if (store != null) builder.Services.AddSingleton(store);
builder.Services.AddSingleton(sp =>
{
    var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Gomies");
    var opts = new GameServerOptions
    {
        Secret = settings.Secret,
        RelayUrl = settings.RelayUrl,
        Identity = settings.DevIdentity ? new DevIdentityVerifier() : new UnconfiguredIdentityVerifier(log),
        AutoBanFlags = settings.AutoBanFlags,
    };
    if (store != null) { opts.Accounts = store; opts.Profiles = store; opts.Sessions = store; opts.Referrals = store; }
    var server = new GameServer(opts);
    server.Log = m => log.LogWarning("{Message}", m);
    return server;
});
if (settings.TrustedProxies.Length > 0)
{
    // derrière un proxy : l'IP du joueur vient de X-Forwarded-For, seulement si la requête arrive d'un proxy connu
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownProxies.Clear();
        o.KnownNetworks.Clear();
        foreach (var p in settings.TrustedProxies)
        {
            int slash = p.IndexOf('/');
            if (slash > 0) o.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse(p.Substring(0, slash)), int.Parse(p.Substring(slash + 1))));
            else o.KnownProxies.Add(IPAddress.Parse(p));
        }
    });
}
builder.Services.AddHostedService<ServerTicker>();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // par adresse IP : GOMIES_RATE_IP requêtes/min au total, GOMIES_RATE_AUTH/min sur /auth/* ;
    // par compte : GOMIES_RATE_ACCOUNT/min (un tricheur ne contourne pas la limite en changeant d'IP,
    // et des joueurs derrière la même box / le même opérateur mobile ne se gênent pas)
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetFixedWindowLimiter(Ip(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.RateIp, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("auth", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(Ip(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.RateAuth, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("account", ctx =>
    {
        var g = ctx.RequestServices.GetRequiredService<GameServer>();
        string key = Bearer(ctx.Request) is string t && g.Accounts.Authenticate(t) is string id ? "acc:" + id : "ip:" + Ip(ctx);
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.RateAccount, Window = TimeSpan.FromMinutes(1) });
    });
});

var app = builder.Build();
if (settings.TrustedProxies.Length > 0) app.UseForwardedHeaders();
// jamais de trace de pile vers le client
app.UseExceptionHandler(e => e.Run(async ctx =>
{
    ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
    ctx.Response.ContentType = "application/json";
    await ctx.Response.WriteAsync("{\"error\":\"Erreur serveur\"}");
}));
app.UseRateLimiter();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

var game = app.Services.GetRequiredService<GameServer>();
var wsPerIp = new ConcurrentDictionary<string, int>();
var json = ServerJson.Instance;
var logger = app.Logger;
if (settings.GeneratedSecret) logger.LogWarning("GOMIES_SECRET absent : clé aléatoire (les jetons de salle ne survivent pas à un redémarrage, un seul nœud possible).");
if (settings.DevIdentity) logger.LogWarning("Identités de développement actives : « sim:<sujet> » est accepté pour Apple/Google. À couper en production.");
logger.LogInformation("Relais des duels annoncé : {Relay}", settings.RelayUrl);
logger.LogInformation("Stockage : {Store}", store != null ? "SQLite " + Path.GetFullPath(settings.Database) : "mémoire (perdu au redémarrage)");
if (store == null && !app.Environment.IsDevelopment()) logger.LogWarning("GOMIES_DB=memory hors développement : comptes et profils seront perdus au redémarrage.");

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

// déconnexion : oublie ce jeton de renouvellement, ou toutes les sessions du compte (« everywhere »)
app.MapPost("/auth/logout", async (HttpRequest req) =>
{
    var b = await Body<LogoutBody>(req);
    game.Accounts.Logout(b?.refreshToken, b?.everywhere ?? false);
    return Results.NoContent(); // même réponse que le jeton existe ou non
}).RequireRateLimiting("auth");

// ------------------------------------------------------------ profil (le serveur fait foi)
app.MapGet("/me", (HttpRequest req) =>
    Account(req) is string id ? Json(game.GetProfile(id)) : Results.Unauthorized()).RequireRateLimiting("account");

app.MapPost("/me/actions/{action}", async (HttpRequest req, string action) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    var args = await Body<ActionArgs>(req) ?? new ActionArgs();
    var result = await game.Run(id, action, args);
    return Json(result, string.IsNullOrEmpty(result.error) ? 200 : 400);
}).RequireRateLimiting("account");

app.MapPost("/me/import", async (HttpRequest req) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    var local = await Body<PlayerProfile>(req);
    if (local == null) return Json(new RuleResultWire { error = "Profil illisible" }, 400);
    return Json(game.Import(id, local));
}).RequireRateLimiting("account");

// ------------------------------------------------------------ matchmaking
app.MapPost("/matchmaking/queue", async (HttpRequest req) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    var r = await Body<DuelRequest>(req) ?? new DuelRequest();
    var t = game.Queue(id, r);
    return Json(new QueueReply { ticketId = t.id });
}).RequireRateLimiting("account");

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
}).RequireRateLimiting("account");

app.MapDelete("/matchmaking/tickets/{ticketId}", (HttpRequest req, string ticketId) =>
{
    if (Account(req) is not string id) return Results.Unauthorized();
    game.Matchmaking.Cancel(ticketId, id);
    return Results.NoContent();
}).RequireRateLimiting("account");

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
}).RequireRateLimiting("account");

// ------------------------------------------------------------ relais des duels (WebSocket binaire)
// L'authentification se fait dans le premier paquet (Hello : matchId + jeton de siège signé).
app.Map("/duel", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    string ip = Ip(ctx);
    // connexions simultanées par IP bornées (une partie = 1 connexion, reconnexions comprises)
    if (wsPerIp.AddOrUpdate(ip, 1, (_, n) => n + 1) > settings.WsPerIp)
    {
        Release(ip);
        ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return;
    }
    try
    {
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        var peer = new WebSocketPeer(ws, ip);
        var reason = await peer.Run(game.Relay, logger, ctx.RequestAborted);
        logger.LogDebug("{Peer} fermé : {Reason}", peer.Id, reason);
    }
    finally { Release(ip); }
});

// ------------------------------------------------------------ modération (GOMIES_ADMIN_KEY, en-tête X-Admin-Key)
if (settings.AdminKey != null)
{
    app.MapGet("/admin/accounts/{id}", (HttpRequest req, string id) =>
    {
        if (!Admin(req)) return Results.NotFound();
        var a = game.Accounts.Repository.Get(id);
        return a == null ? Results.NotFound() : Json(new AdminAccount { id = a.id, flags = a.flags, banned = a.banned, createdAt = a.createdAt, providers = a.identities.ConvertAll(i => i.Split(':')[0]).ToArray() });
    }).RequireRateLimiting("auth");

    app.MapPost("/admin/accounts/{id}/ban", async (HttpRequest req, string id) =>
    {
        if (!Admin(req)) return Results.NotFound();
        if (game.Accounts.Repository.Get(id) == null) return Results.NotFound();
        var b = await Body<BanBody>(req) ?? new BanBody();
        game.Accounts.Ban(id, b.banned, b.reason ?? "");
        return Results.NoContent();
    }).RequireRateLimiting("auth");
}

app.Run();
store?.Dispose();

// ============================================================
static string Ip(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "?";

static string Bearer(HttpRequest req)
{
    string h = req.Headers.Authorization;
    return h != null && h.Length < 512 && h.StartsWith("Bearer ", StringComparison.Ordinal) ? h.Substring(7).Trim() : null;
}

void Release(string ip)
{
    if (wsPerIp.AddOrUpdate(ip, 0, (_, n) => n - 1) <= 0) wsPerIp.TryRemove(new KeyValuePair<string, int>(ip, 0));
}

bool Admin(HttpRequest req)
{
    string k = req.Headers["X-Admin-Key"];
    return k != null && ServerAccounts.FixedEquals(k, settings.AdminKey);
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
sealed class LogoutBody { public string refreshToken; public bool everywhere; }
sealed class BanBody { public bool banned = true; public string reason; }
sealed class AdminAccount { public string id; public int flags; public bool banned; public long createdAt; public string[] providers; }
sealed class Blob { public string data = ""; public string error = ""; }
