// Service de parrainage (C# pur) : implémente IReferralService (Core) en reliant
// le backend (le code existe-t-il ? combien d'amis confirmés ?) et le profil (récompenses,
// via les règles pures Gomies.Meta.Referral exécutées par la méta).
using System;
using System.Threading.Tasks;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;

namespace Gomies.Referral
{
    public sealed class BackendReply
    {
        public string error;
        public bool Ok => error == null;
        public static readonly BackendReply Success = new BackendReply();
        public static BackendReply Fail(string e) => new BackendReply { error = e };
    }

    public sealed class CodeLookup
    {
        public string error;
        public bool found;
        public string ownerId, ownerName;
    }

    public sealed class ReferralStats
    {
        public string error;
        public int joined, confirmed;
    }

    /// <summary>
    /// Ce que seul un serveur peut garantir : unicité des codes, un parrain par compte,
    /// comptage des filleuls confirmés. SimulatedReferralBackend (local) / RemoteReferralBackend (HTTP).
    /// </summary>
    public interface IReferralBackend
    {
        Task<BackendReply> Register(string playerId, string code, string name);
        Task<CodeLookup> Lookup(string code);
        Task<BackendReply> Attach(string playerId, string code);
        Task<BackendReply> ReportQualified(string playerId);
        Task<ReferralStats> Stats(string playerId);
    }

    /// <summary>Accès au profil et aux actions de la méta (MetaStore côté Unity, faux profil en test).</summary>
    public interface IReferralProfilePort
    {
        PlayerProfile Profile { get; }
        event Action<PlayerProfile> Changed;
        Task<RuleResult> Redeem(string code);
        Task<RuleResult> Claim(int confirmed);
        Task<RuleResult> MarkQualified();
    }

    public sealed class ReferralService : IReferralService
    {
        public const string DefaultLinkBase = "https://gomies.app/i/";

        readonly IReferralBackend _backend;
        readonly IReferralProfilePort _port;
        readonly Func<long> _now;
        readonly string _linkBase;
        ReferralStats _stats = new ReferralStats();
        string _pending = "";
        string _registeredFor;
        bool _busy, _reporting, _refreshing;

        public ReferralSnapshot Snapshot { get; private set; }
        public event Action<ReferralSnapshot> Changed;

        public ReferralService(IReferralBackend backend, IReferralProfilePort port, Func<long> nowMs, string linkBase = null)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _port = port ?? throw new ArgumentNullException(nameof(port));
            _now = nowMs ?? throw new ArgumentNullException(nameof(nowMs));
            _linkBase = string.IsNullOrEmpty(linkBase) ? DefaultLinkBase : linkBase;
            _port.Changed += OnProfileChanged;
            Publish();
        }

        public string LinkFor(string code) => _linkBase + Meta.Referrals.Normalize(code);

        /// <summary>Code extrait d'un lien d'invitation (…/i/CODE ou ?code=CODE), "" si absent ou invalide.</summary>
        public static string CodeFromLink(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            string candidate = null;
            int q = url.IndexOf("code=", StringComparison.OrdinalIgnoreCase);
            if (q >= 0)
            {
                candidate = url.Substring(q + 5);
                int amp = candidate.IndexOf('&');
                if (amp >= 0) candidate = candidate.Substring(0, amp);
            }
            else
            {
                string path = url.Split('?', '#')[0].TrimEnd('/');
                int slash = path.LastIndexOf('/');
                if (slash >= 0) candidate = path.Substring(slash + 1);
            }
            candidate = Uri.UnescapeDataString(candidate ?? "");
            return Meta.Referrals.Validate(candidate) == null ? Meta.Referrals.Normalize(candidate) : "";
        }

        /// <summary>Lien d'invitation ouvert (deep link) : code proposé à la saisie.</summary>
        public void SetPendingFromLink(string url)
        {
            string code = CodeFromLink(url);
            if (code.Length == 0) return;
            _pending = code;
            Publish();
        }

        void OnProfileChanged(PlayerProfile p)
        {
            Publish();
            if (p == null) return;
            if (_registeredFor != p.id && !_refreshing) _ = Refresh(); // premier chargement : publie le code, lit les amis
            else if (Meta.Referrals.NeedsQualifyReport(p)) _ = ReportQualified();
        }

        void Publish()
        {
            var p = _port.Profile;
            if (p == null) { Snapshot = null; return; }
            long now = _now();
            string code = Meta.Referrals.CodeFor(p.id);
            var st = p.referral ?? new ReferralState();
            bool canRedeem = Meta.Referrals.CanRedeem(p, now);
            int confirmed = _stats.confirmed;
            Snapshot = new ReferralSnapshot
            {
                myCode = Meta.Referrals.Display(code),
                inviteLink = LinkFor(code),
                referredBy = Meta.Referrals.Display(st.referredBy ?? ""),
                canRedeem = canRedeem,
                redeemUntil = canRedeem ? Meta.Referrals.RedeemDeadline(p) : 0,
                joined = _stats.joined,
                confirmed = confirmed,
                rewarded = st.rewardedInvites,
                claimable = Meta.Referrals.PendingInvites(p, confirmed) + Meta.Referrals.PendingMilestones(p, confirmed),
                nextMilestone = Meta.Referrals.NextMilestone(confirmed),
                pendingCode = canRedeem ? Meta.Referrals.Display(_pending) : "",
            };
            Changed?.Invoke(Snapshot);
        }

        async Task EnsureRegistered(PlayerProfile p)
        {
            if (_registeredFor == p.id) return;
            var r = await _backend.Register(p.id, Meta.Referrals.CodeFor(p.id), p.name);
            if (r.Ok) _registeredFor = p.id;
        }

        async Task ReportQualified()
        {
            var p = _port.Profile;
            if (_reporting || p == null || !Meta.Referrals.NeedsQualifyReport(p)) return;
            _reporting = true;
            try
            {
                var r = await _backend.ReportQualified(p.id);
                if (r.Ok) await _port.MarkQualified();
            }
            finally { _reporting = false; }
        }

        public async Task<ReferralSnapshot> Refresh()
        {
            var p = _port.Profile;
            if (p == null) return null;
            _refreshing = true;
            try
            {
                await EnsureRegistered(p);
                await ReportQualified();
                var s = await _backend.Stats(p.id);
                if (s != null && s.error == null) _stats = s;
            }
            finally { _refreshing = false; }
            Publish();
            return Snapshot;
        }

        public async Task<ReferralResult> Redeem(string input)
        {
            var p = _port.Profile;
            if (p == null) return ReferralResult.Fail("Profil pas encore chargé");
            string err = Meta.Referrals.CheckRedeem(p, input, _now());
            if (err != null) return ReferralResult.Fail(err, Snapshot);
            if (_busy) return ReferralResult.Fail("Patiente un instant…", Snapshot);
            _busy = true;
            try
            {
                string code = Meta.Referrals.Normalize(input);
                await EnsureRegistered(p);
                var look = await _backend.Lookup(code);
                if (look == null || look.error != null) return ReferralResult.Fail(look?.error ?? "Serveur injoignable", Snapshot);
                if (!look.found) return ReferralResult.Fail("Ce code n'existe pas", Snapshot);
                if (look.ownerId == p.id) return ReferralResult.Fail("C'est ton propre code !", Snapshot);
                var attach = await _backend.Attach(p.id, code);
                if (!attach.Ok) return ReferralResult.Fail(attach.error, Snapshot);

                var res = await _port.Redeem(code);
                if (!res.Ok) return ReferralResult.Fail(res.error, Snapshot);
                _pending = "";
                Publish();
                return new ReferralResult
                {
                    gold = res.loot?.gold ?? 0, gems = res.loot?.gems ?? 0,
                    chests = string.IsNullOrEmpty(res.chest) ? Array.Empty<string>() : new[] { res.chest },
                    snapshot = Snapshot,
                };
            }
            finally { _busy = false; }
        }

        public async Task<ReferralResult> Claim()
        {
            var p = _port.Profile;
            if (p == null) return ReferralResult.Fail("Profil pas encore chargé");
            if (_busy) return ReferralResult.Fail("Patiente un instant…", Snapshot);
            _busy = true;
            try
            {
                var s = await _backend.Stats(p.id);
                if (s == null || s.error != null) return ReferralResult.Fail(s?.error ?? "Serveur injoignable", Snapshot);
                _stats = s;
                var chests = Meta.Referrals.ChestsFor(p, s.confirmed);
                var res = await _port.Claim(s.confirmed);
                if (!res.Ok) { Publish(); return ReferralResult.Fail(res.error, Snapshot); }
                Publish();
                return new ReferralResult { gold = res.loot?.gold ?? 0, gems = res.loot?.gems ?? 0, chests = chests.ToArray(), snapshot = Snapshot };
            }
            finally { _busy = false; }
        }

        public string InviteText(string context = null)
        {
            var p = _port.Profile;
            if (p == null) return null;
            string code = Meta.Referrals.CodeFor(p.id);
            string display = Meta.Referrals.Display(code), link = LinkFor(code);
            // texte envoyé aux amis : langue du joueur (français sans table chargée)
            return context == "clip"
                ? Loc.Format(Loc.Or("referral.invite_clip", "Défie-moi avec mon code {0} : {1} #Gomies"), display, link)
                : Loc.Format(Loc.Or("referral.invite", "Viens jouer à Gomies avec moi ! Avec mon code {0}, tu reçois {2} gemmes et un coffre : {1}"),
                    display, link, Meta.Referrals.WelcomeGems);
        }
    }
}
