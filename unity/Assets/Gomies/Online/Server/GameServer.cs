// ============================================================
// GOMIES — Serveur de jeu (logique pure, sans transport) : comptes,
// profils (source de vérité en ligne), matchmaking, salles de duel,
// arbitrage. Hébergé par server/ (ASP.NET Core : HTTP + WebSocket) ou
// en mémoire par le mode simulé (SimulatedOnline). Voir server/README.md.
//
// Anti-triche de base :
//  · le profil ne change que par les Rules exécutées ICI (le client
//    envoie des actions, jamais un profil) ;
//  · une partie classée ne compte que si le serveur a émis son ticket,
//    une seule fois, et son résultat vient de l'arbitre (journal du
//    relais en ligne, journal rejoué contre un bot), pas du client ;
//  · ce résultat est appliqué AU VERDICT, aux deux joueurs, sans
//    attendre leur rapport : couper l'appli ne fait pas esquiver une
//    défaite. Contre un bot, pas de rapport dans les temps = défaite ;
//  · parrainage : code d'un vrai compte, amis confirmés comptés ici ;
//  · le matchmaking lit les trophées du profil serveur, pas ceux annoncés ;
//  · duels amicaux contre l'IA : statistiques bornées et cadence limitée.
// ============================================================
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gomies.Core;
using Gomies.Meta;

namespace Gomies.Online.Server
{
    public sealed class GameServerOptions
    {
        /// <summary>Clé HMAC des jetons de salle (32 octets aléatoires en production, jamais dans le dépôt).</summary>
        public byte[] Secret = Guid.NewGuid().ToByteArray();
        /// <summary>Adresse publique du relais WebSocket (vide en simulé).</summary>
        public string RelayUrl = "";
        public float Duration = 180f;
        public int FallsPerPlayer = 8;
        /// <summary>Attente max d'un verdict quand le client rapporte une partie en ligne (ms).</summary>
        public int ReportWaitMs = 8000;
        /// <summary>Écart minimal entre deux résultats non classés d'un même compte (ms).</summary>
        public long FriendlyCooldownMs = 20_000;
        public IAccountRepository Accounts = new MemoryAccountRepository();
        public IProfileRepository Profiles = new MemoryProfileRepository();
        public IIdentityVerifier Identity = new DevIdentityVerifier();
        public ISessionRepository Sessions = new MemorySessionRepository();
        public IReferralLedger Referrals = new MemoryReferralLedger();
        /// <summary>Partie contre un bot sans rapport ce délai après la durée réglementaire : défaite (ms).</summary>
        public long SoloReportGraceMs = 300_000;
        /// <summary>Une partie jugée reste en mémoire ce délai (rapports tardifs), puis seul son résultat appliqué subsiste (ms).</summary>
        public long MatchRetentionMs = 600_000;
        /// <summary>Signalements de l'arbitre avant bannissement automatique (0 = jamais).</summary>
        public int AutoBanFlags;
        /// <summary>Choix de l'hôte (null = tirage au sort). Mode simulé : le rival local est toujours l'invité.</summary>
        public Func<string, string, bool> FirstIsHost;
    }

    public sealed class ProfileRecord
    {
        public PlayerProfile profile;
        public long revision;
        public bool imported;
        /// <summary>matchId → résultat déjà appliqué (rapport idempotent), sans le profil (rattaché à la lecture).</summary>
        public Dictionary<string, RuleResultWire> reported = new Dictionary<string, RuleResultWire>();
        /// <summary>Ordre d'arrivée de `reported`, pour n'en garder que les derniers.</summary>
        public List<string> reportedOrder = new List<string>();
        public long lastFriendlyAt = long.MinValue / 2;

        public const int MaxReported = 64;

        public void Remember(string matchId, RuleResultWire wire)
        {
            var copy = RuleResultWireCopy.WithoutProfile(wire);
            if (!reported.ContainsKey(matchId)) reportedOrder.Add(matchId);
            reported[matchId] = copy;
            while (reportedOrder.Count > MaxReported) { reported.Remove(reportedOrder[0]); reportedOrder.RemoveAt(0); }
        }

        /// <summary>Résultat déjà appliqué, avec le profil et la révision actuels.</summary>
        public RuleResultWire Recall(string matchId)
        {
            if (string.IsNullOrEmpty(matchId) || !reported.TryGetValue(matchId, out var w)) return null;
            var copy = RuleResultWireCopy.WithoutProfile(w);
            copy.profile = profile;
            copy.revision = revision;
            return copy;
        }
    }

    static class RuleResultWireCopy
    {
        public static RuleResultWire WithoutProfile(RuleResultWire w) => new RuleResultWire
        {
            error = w.error, warning = w.warning, revision = w.revision, fresh = w.fresh, pending = w.pending, chest = w.chest,
            hasLoot = w.hasLoot, loot = w.loot, hasRewards = w.hasRewards, rewards = w.rewards, events = w.events,
        };
    }

    public interface IProfileRepository
    {
        ProfileRecord Get(string accountId);
        void Save(string accountId, ProfileRecord record);
    }

    public sealed class MemoryProfileRepository : IProfileRepository
    {
        readonly Dictionary<string, ProfileRecord> _map = new Dictionary<string, ProfileRecord>();
        public ProfileRecord Get(string id) { lock (_map) return _map.TryGetValue(id, out var r) ? r : null; }
        public void Save(string id, ProfileRecord r) { lock (_map) _map[id] = r; }
    }

    /// <summary>Partie émise par le serveur, en attente de son verdict.</summary>
    sealed class IssuedMatch
    {
        public string matchId;
        public bool online;
        public string[] accounts = new string[2];
        public string[] names = new string[2];
        public MatchSetup setup;
        public DuelVerdict verdict;
        public DuelStats stats;
        public float duration;
        public long issuedAt, judgedAt = -1;
        public readonly TaskCompletionSource<bool> judged = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public sealed class GameServer
    {
        public readonly ServerAccounts Accounts;
        public readonly ServerMatchmaking Matchmaking;
        public readonly DuelRelay Relay;
        public readonly GameServerOptions Options;
        readonly IProfileRepository _profiles;
        readonly IClock _clock;
        readonly Random _rng = new Random();
        readonly IReferralLedger _referrals;
        readonly Dictionary<string, IssuedMatch> _matches = new Dictionary<string, IssuedMatch>();
        readonly object _lock = new object();
        long _nextPurge;

        /// <summary>Journal serveur (rejets de l'arbitre, désaccords) : Console en production.</summary>
        public Action<string> Log = _ => { };

        public GameServer(GameServerOptions options = null, IClock clock = null)
        {
            Options = options ?? new GameServerOptions();
            _clock = clock ?? SystemClock.Instance;
            _profiles = Options.Profiles;
            _referrals = Options.Referrals ?? new MemoryReferralLedger();
            Accounts = new ServerAccounts(Options.Accounts, Options.Identity, _clock, Options.Secret, Options.Sessions)
            {
                AutoBanFlags = Options.AutoBanFlags,
                Log = m => Log(m),
            };
            Matchmaking = new ServerMatchmaking(_clock) { PairFound = OnPair, BotFill = OnBot };
            Relay = new DuelRelay(_clock, Options.Secret);
            Relay.Judged += OnJudged;
        }

        public void Tick()
        {
            Matchmaking.Tick();
            Relay.Tick();
            ExpireMatches();
            long now = _clock.NowMs;
            if (now >= _nextPurge)
            {
                _nextPurge = now + 60_000;
                Accounts.Purge();
            }
        }

        /// <summary>Parties en mémoire (surveillance, tests).</summary>
        public int IssuedCount { get { lock (_lock) return _matches.Count; } }

        double Rand() { lock (_rng) return _rng.NextDouble(); }

        MatchSetup Defaults() => new MatchSetup { duration = Options.Duration, fallsPerPlayer = Options.FallsPerPlayer };

        // ============================================================
        //  Profils
        // ============================================================

        ProfileRecord Record(string accountId, out bool fresh)
        {
            var r = _profiles.Get(accountId);
            fresh = false;
            if (r == null)
            {
                long now = _clock.NowMs;
                var p = Rules.NewProfile(now, Rand);
                p.id = accountId;
                r = new ProfileRecord { profile = Quests.Refresh(Rules.RefreshShop(p, now, Rand), now, Rand), revision = 1 };
                _profiles.Save(accountId, r);
                _referrals.Register(Referrals.CodeFor(accountId), accountId);
            }
            fresh = !r.imported && r.profile.stats.played == 0 && r.profile.trophies == 0;
            return r;
        }

        public RuleResultWire GetProfile(string accountId)
        {
            lock (_lock)
            {
                var r = Record(accountId, out bool fresh);
                long now = _clock.NowMs;
                var p = Quests.Refresh(Rules.RefreshShop(r.profile, now, Rand), now, Rand);
                if (!ReferenceEquals(p, r.profile)) { r.profile = p; r.revision++; _profiles.Save(accountId, r); }
                return new RuleResultWire { profile = r.profile, revision = r.revision, fresh = fresh };
            }
        }

        /// <summary>Reprise unique d'une partie invitée hors ligne (bornée par ImportPolicy).</summary>
        public RuleResultWire Import(string accountId, PlayerProfile local)
        {
            lock (_lock)
            {
                var r = Record(accountId, out bool fresh);
                if (!fresh) return new RuleResultWire { profile = r.profile, revision = r.revision, error = "Ce compte a déjà une progression" };
                var p = ImportPolicy.Sanitize(local, _clock.NowMs, Rand);
                if (p == null) return new RuleResultWire { profile = r.profile, revision = r.revision, error = "Sauvegarde illisible" };
                p.id = accountId;
                r.profile = p;
                r.imported = true;
                r.revision++;
                _profiles.Save(accountId, r);
                return new RuleResultWire { profile = r.profile, revision = r.revision };
            }
        }

        public async Task<RuleResultWire> Run(string accountId, string action, ActionArgs args)
        {
            args ??= new ActionArgs();
            if (action == MetaActions.ReportMatch) return await Report(accountId, args.result);
            lock (_lock)
            {
                var r = Record(accountId, out _);
                switch (action)
                {
                    case MetaActions.RedeemReferral:
                    {
                        // le code doit être celui d'un vrai compte (le client sait fabriquer des codes bien formés)
                        string code = Referrals.Normalize(args.referralCode ?? "");
                        string owner = _referrals.OwnerOf(code);
                        if (owner == accountId) return Error(accountId, "C'est ton propre code !");
                        if (owner == null) return Error(accountId, "Code inconnu");
                        var res = Apply(accountId, r, action, args);
                        if (res.Ok) _referrals.Link(accountId, code);
                        return res;
                    }
                    case MetaActions.ReferralQualified:
                    {
                        // MarkQualified vérifie le niveau du profil SERVEUR
                        var res = Apply(accountId, r, action, args);
                        if (res.Ok) _referrals.Qualify(accountId);
                        return res;
                    }
                    case MetaActions.ClaimReferral:
                        // le nombre d'amis confirmés vient du registre, jamais de la requête
                        args.referralConfirmed = _referrals.CountQualified(Referrals.CodeFor(accountId));
                        break;
                }
                return Apply(accountId, r, action, args);
            }
        }

        RuleResultWire Apply(string accountId, ProfileRecord r, string action, ActionArgs args)
        {
            RuleResult res;
            if (string.IsNullOrEmpty(action) || action.Length > 64) return Error(accountId, "Action inconnue");
            try { res = ActionTable.Execute(r.profile, action, args, _clock.NowMs, Rand); }
            catch (ArgumentException e) { return new RuleResultWire { profile = r.profile, revision = r.revision, error = e.Message }; }
            catch (Exception e)
            {
                // arguments absurdes (index, null…) : refus propre, jamais d'erreur 500 ni de profil à moitié modifié
                Log($"[actions] {accountId} {action} : {e.GetType().Name} {e.Message}");
                return new RuleResultWire { profile = r.profile, revision = r.revision, error = "Action invalide" };
            }
            if (!res.Ok) return RuleResultWire.From(res, r.revision);
            res.profile = Rules.GrantLeagueUnlocks(res.profile);
            res.profile.id = accountId;
            r.profile = res.profile;
            r.revision++;
            _profiles.Save(accountId, r);
            return RuleResultWire.From(res, r.revision);
        }

        async Task<RuleResultWire> Report(string accountId, MatchResult claim)
        {
            if (claim == null) return Error(accountId, "Résultat manquant");
            bool ranked = GameModeUtil.Parse(claim.mode) == GameMode.Ranked;
            if (!ranked) return Friendly(accountId, claim);

            IssuedMatch m;
            lock (_lock)
            {
                var r = Record(accountId, out _);
                var again = r.Recall(claim.matchId);
                if (again != null) return again;
                if (string.IsNullOrEmpty(claim.matchId) || !_matches.TryGetValue(claim.matchId, out m))
                    return Error(accountId, "Partie classée inconnue du serveur");
                if (Array.IndexOf(m.accounts, accountId) < 0) return Error(accountId, "Cette partie n'est pas la tienne");
            }
            if (m.verdict == null && Options.ReportWaitMs > 0)
                await Task.WhenAny(m.judged.Task, Task.Delay(Options.ReportWaitMs));
            lock (_lock)
            {
                var r = Record(accountId, out _);
                var again = r.Recall(m.matchId);
                if (again != null) return again;
                if (m.verdict == null) return new RuleResultWire { profile = r.profile, revision = r.revision, pending = true, error = "Résultat en cours de validation" };
                return Settle(m, Array.IndexOf(m.accounts, accountId));
            }
        }

        /// <summary>
        /// Applique le verdict au profil d'un siège, une seule fois (appelé au verdict ; le rapport du client ne fait que relire).
        /// Appelant : sous _lock.
        /// </summary>
        RuleResultWire Settle(IssuedMatch m, int seat)
        {
            string accountId = m.accounts[seat];
            var r = Record(accountId, out _);
            var again = r.Recall(m.matchId);
            if (again != null) return again;
            RuleResultWire wire;
            if (!m.verdict.Counts)
            {
                wire = new RuleResultWire { profile = r.profile, revision = r.revision, hasRewards = true, warning = "Partie annulée : ni gain ni perte" };
            }
            else
            {
                float duration = m.duration > 0 ? m.duration : m.setup.duration;
                var result = m.verdict.ResultFor((DuelSeat)seat, m.stats, m.names[1 - seat], duration);
                wire = Apply(accountId, r, MetaActions.ReportMatch, new ActionArgs { result = result });
                if (m.verdict.status == VerdictStatus.Rejected && m.verdict.winner != (DuelSeat)seat)
                    wire.warning = "Résultat refusé par l'arbitre";
            }
            r.Remember(m.matchId, wire);
            _profiles.Save(accountId, r);
            return wire;
        }

        /// <summary>Verdict connu : profils des humains mis à jour tout de suite.</summary>
        void SettleAll(IssuedMatch m)
        {
            lock (_lock)
            {
                m.judgedAt = _clock.NowMs;
                for (int s = 0; s < 2; s++)
                    if (m.accounts[s] != null && m.accounts[s] != BotAccount) Settle(m, s);
            }
            m.judged.TrySetResult(true);
        }

        const string BotAccount = "bot";

        /// <summary>Bots sans rapport → défaite ; parties jugées anciennes → oubliées (leur résultat reste dans les profils).</summary>
        void ExpireMatches()
        {
            long now = _clock.NowMs;
            List<IssuedMatch> late = null;
            lock (_lock)
            {
                List<string> gone = null;
                foreach (var m in _matches.Values)
                {
                    if (m.verdict != null)
                    {
                        if (m.judgedAt >= 0 && now - m.judgedAt > Options.MatchRetentionMs) (gone ??= new List<string>()).Add(m.matchId);
                        continue;
                    }
                    long limit = (long)(m.setup.duration * 1000f) + Options.SoloReportGraceMs;
                    if (!m.online && now - m.issuedAt > limit)
                    {
                        // l'appli coupée en pleine défaite ne la fait pas disparaître
                        m.verdict = new DuelVerdict
                        {
                            matchId = m.matchId, status = VerdictStatus.Forfeit, winner = DuelSeat.B,
                            reason = MatchReasonsWire.Forfeit, note = "aucun rapport dans les temps",
                        };
                        m.stats = new DuelStats();
                        (late ??= new List<IssuedMatch>()).Add(m);
                    }
                    else if (m.online && now - m.issuedAt > limit + 3_600_000)
                    {
                        (gone ??= new List<string>()).Add(m.matchId); // salle perdue (ne devrait pas arriver : le relais tranche toujours)
                    }
                }
                if (gone != null) foreach (var id in gone) _matches.Remove(id);
            }
            if (late != null) foreach (var m in late) SettleAll(m);
        }

        RuleResultWire Friendly(string accountId, MatchResult claim)
        {
            lock (_lock)
            {
                var r = Record(accountId, out _);
                long now = _clock.NowMs;
                if (claim.mode == GameMode.Training.Key()) return new RuleResultWire { profile = r.profile, revision = r.revision, hasRewards = true };
                if (now - r.lastFriendlyAt < Options.FriendlyCooldownMs)
                    return Error(accountId, "Trop de parties d'un coup, réessaie dans un instant");
                r.lastFriendlyAt = now;
                // statistiques déclarées : bornées à ce qu'une partie permet
                var s = claim.stats ?? new MatchStats();
                int falls = Math.Max(1, Options.FallsPerPlayer);
                s.drops = Clamp(s.drops, 0, falls);
                s.perfects = Clamp(s.perfects, 0, s.drops);
                s.fusions = Clamp(s.fusions, 0, 40);
                s.best = Clamp(s.best, -1, Tiers.FinalTier);
                s.kills = Clamp(s.kills, 0, 40);
                claim.stats = s;
                claim.online = false;
                return Apply(accountId, r, MetaActions.ReportMatch, new ActionArgs { result = claim });
            }
        }

        RuleResultWire Error(string accountId, string why)
        {
            var r = Record(accountId, out _);
            return new RuleResultWire { profile = r.profile, revision = r.revision, error = why };
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        // ============================================================
        //  Matchmaking et duels
        // ============================================================

        public QueueTicket Queue(string accountId, DuelRequest req)
        {
            req ??= new DuelRequest();
            lock (_lock)
            {
                // les trophées viennent du profil serveur, pas de la requête
                var p = Record(accountId, out _).profile;
                req.trophies = p.trophies;
                req.level = p.level;
                req.playerName = string.IsNullOrEmpty(p.name) ? req.playerName : p.name;
            }
            return Matchmaking.Enqueue(accountId, req);
        }

        string NewMatchId() => "m_" + ServerAccounts.RandomToken(9);

        (DuelTicket a, DuelTicket b) OnPair(QueueTicket qa, QueueTicket qb)
        {
            string id = NewMatchId();
            uint seed = Matchmaking.NewSeed();
            // siège A (hôte) tiré au sort : un tricheur ne peut pas choisir d'être l'hôte
            bool swap = Options.FirstIsHost != null ? !Options.FirstIsHost(qa.accountId, qb.accountId) : (seed & 1) == 1;
            if (swap) (qa, qb) = (qb, qa);
            var accA = Accounts.Repository.Get(qa.accountId);
            var accB = Accounts.Repository.Get(qb.accountId);
            PlayerProfile pa, pb;
            lock (_lock) { pa = Record(qa.accountId, out _).profile; pb = Record(qb.accountId, out _).profile; }
            var cardA = ServerMatchmaking.Card(accA, qa.request, pa);
            var cardB = ServerMatchmaking.Card(accB, qb.request, pb);
            var setup = Defaults();
            setup.matchId = id; setup.seed = seed; setup.online = true;
            Relay.Open(id, setup, qa.accountId, qb.accountId, cardA, cardB);
            var m = new IssuedMatch { matchId = id, online = true, setup = setup, issuedAt = _clock.NowMs };
            m.accounts[0] = qa.accountId; m.accounts[1] = qb.accountId;
            m.names[0] = cardA.name; m.names[1] = cardB.name;
            lock (_lock) _matches[id] = m;
            DuelTicket T(DuelSeat seat, OpponentInfo opp, string acc) => new DuelTicket
            {
                matchId = id, seed = seed, seat = seat, opponent = opp, relayUrl = Options.RelayUrl,
                roomToken = Relay.SeatToken(id, seat, acc), duration = setup.duration, fallsPerPlayer = setup.fallsPerPlayer,
            };
            var ta = T(DuelSeat.A, cardB, qa.accountId);
            var tb = T(DuelSeat.B, cardA, qb.accountId);
            // l'appelant (ServerMatchmaking.Tick) range les tickets dans l'ordre reçu : on rend celui de qa d'origine en premier
            return swap ? (tb, ta) : (ta, tb);
        }

        DuelTicket OnBot(QueueTicket q)
        {
            string id = NewMatchId();
            var t = ServerMatchmaking.BotTicket(id, q.request, Matchmaking.NewSeed(), Defaults());
            var setup = Defaults();
            setup.matchId = id; setup.seed = t.seed;
            var m = new IssuedMatch { matchId = id, online = false, setup = setup, issuedAt = _clock.NowMs };
            m.accounts[0] = q.accountId; m.accounts[1] = BotAccount;
            m.names[0] = q.request.playerName; m.names[1] = t.opponent.name;
            lock (_lock) _matches[id] = m;
            return t;
        }

        /// <summary>Rapport d'une partie contre un bot (le serveur rejoue le journal).</summary>
        public DuelVerdict SubmitSolo(string accountId, DuelReport report)
        {
            if (report == null) return null;
            IssuedMatch m;
            lock (_lock)
            {
                if (!_matches.TryGetValue(report.matchId ?? "", out m) || m.online || m.accounts[0] != accountId) return null;
                if (m.verdict != null) return m.verdict;
                var lim = RefereeLimits.For(m.setup);
                m.verdict = DuelReferee.JudgeSolo(m.matchId, report, lim, out m.stats);
                // une partie ne se finit pas plus vite que le temps réel : journal daté au-delà du temps écoulé = fabriqué
                float elapsed = (_clock.NowMs - m.issuedAt) / 1000f;
                float last = 0f;
                if (report.events != null) foreach (var e in report.events) last = Math.Max(last, e.t);
                last = Math.Max(last, report.duration);
                if (m.verdict.status != VerdictStatus.Rejected && last > elapsed + lim.slack)
                {
                    m.verdict.status = VerdictStatus.Rejected;
                    m.verdict.winner = DuelSeat.B;
                    m.verdict.note = $"journal de {last:0.#} s rapporté {elapsed:0.#} s après le début";
                }
                m.duration = Math.Min(report.duration, elapsed);
            }
            if (m.verdict.status == VerdictStatus.Rejected)
            {
                Accounts.Flag(accountId);
                Log($"[arbitre] {m.matchId} ({accountId}) rejeté : {m.verdict.note}");
            }
            SettleAll(m);
            return m.verdict;
        }

        void OnJudged(DuelRoom room)
        {
            IssuedMatch m;
            lock (_lock) if (!_matches.TryGetValue(room.matchId, out m)) return;
            m.verdict = room.verdict;
            m.stats = room.stats;
            m.duration = room.startAt >= 0 ? Math.Max(0f, (room.endAt - room.startAt) / 1000f) : 0f;
            if (room.verdict.status == VerdictStatus.Rejected) Accounts.Flag(room.accounts[0]);
            if (!string.IsNullOrEmpty(room.verdict.note)) Log($"[arbitre] {room.matchId} : {room.verdict.status} — {room.verdict.note}");
            SettleAll(m);
        }

        /// <summary>Le compte a-t-il une partie émise en attente (tests, support) ?</summary>
        public bool Issued(string matchId) { lock (_lock) return _matches.ContainsKey(matchId); }
    }
}
