// Réglages (variables d'environnement), boucle de temps du serveur,
// vérificateur d'identité de production à brancher.
using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Online.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gomies.ServerHost
{
    /// <summary>
    /// GOMIES_SECRET       clé HMAC des jetons de salle (≥ 32 caractères ; obligatoire hors développement)
    /// GOMIES_PUBLIC_URL   adresse publique du serveur, ex. https://api.gomies.example (sert à annoncer wss://…/duel)
    /// GOMIES_RELAY_URL    adresse du relais si elle diffère (relais sur d'autres nœuds)
    /// GOMIES_DEV_IDENTITY true = accepte « sim:&lt;sujet&gt; » comme identité Apple/Google (défaut : vrai en Development)
    /// </summary>
    public sealed class ServerSettings
    {
        public byte[] Secret;
        public bool GeneratedSecret;
        public string RelayUrl;
        public bool DevIdentity;

        public static ServerSettings From(IConfiguration cfg, IHostEnvironment env)
        {
            var s = new ServerSettings();
            string secret = cfg["GOMIES_SECRET"];
            if (string.IsNullOrEmpty(secret))
            {
                if (!env.IsDevelopment())
                    throw new InvalidOperationException("GOMIES_SECRET est obligatoire hors développement (ASPNETCORE_ENVIRONMENT=Development pour un essai local).");
                s.Secret = RandomNumberGenerator.GetBytes(32);
                s.GeneratedSecret = true;
            }
            else
            {
                if (secret.Length < 32) throw new InvalidOperationException("GOMIES_SECRET doit faire au moins 32 caractères.");
                s.Secret = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
            }

            string pub = (cfg["GOMIES_PUBLIC_URL"] ?? "http://localhost:5080").TrimEnd('/');
            string relay = cfg["GOMIES_RELAY_URL"];
            s.RelayUrl = !string.IsNullOrEmpty(relay) ? relay
                : (pub.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? "wss://" + pub.Substring(8)
                : pub.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "ws://" + pub.Substring(7) : pub) + "/duel";

            string dev = cfg["GOMIES_DEV_IDENTITY"];
            s.DevIdentity = string.IsNullOrEmpty(dev) ? env.IsDevelopment() : dev == "1" || dev.Equals("true", StringComparison.OrdinalIgnoreCase);
            return s;
        }
    }

    /// <summary>Fait avancer le matchmaking (paires, bots) et le relais (délais, abandons, arbitrage) 20 fois par seconde.</summary>
    public sealed class ServerTicker : BackgroundService
    {
        readonly GameServer _game;
        readonly ILogger<ServerTicker> _log;
        public ServerTicker(GameServer game, ILogger<ServerTicker> log) { _game = game; _log = log; }

        protected override async Task ExecuteAsync(CancellationToken stop)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
            while (await timer.WaitForNextTickAsync(stop))
            {
                try { _game.Tick(); }
                catch (Exception e) { _log.LogError(e, "Tick du serveur"); }
            }
        }
    }

    /// <summary>
    /// Production tant que Sign in with Apple / Google ne sont pas branchés : refuse tout,
    /// les joueurs restent en compte invité. À remplacer par la vérification du JWT
    /// (clés JWKS du fournisseur, iss, aud = identifiant de l'app, exp) — voir README.
    /// </summary>
    public sealed class UnconfiguredIdentityVerifier : IIdentityVerifier
    {
        readonly ILogger _log;
        public UnconfiguredIdentityVerifier(ILogger log) { _log = log; }

        public bool Verify(string provider, string credential, out string subject)
        {
            subject = null;
            _log.LogWarning("Connexion {Provider} refusée : vérification d'identité non configurée.", provider);
            return false;
        }
    }
}
