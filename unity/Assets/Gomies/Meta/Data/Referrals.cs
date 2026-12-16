// PARRAINAGE (Referrals) : chaque compte a un code (dérivé de son id, avec une clé de contrôle).
// Le filleul saisit le code d'un parrain dans les 7 jours suivant la création de son compte :
// cadeau de bienvenue immédiat. Le parrain est récompensé quand le filleul atteint le niveau 3
// (« ami confirmé », pour décourager les faux comptes) : gemmes + or par ami, coffres aux paliers.
// Fonctions PURES comme Rules : ne modifient jamais le profil reçu.
// Ce qu'un client ne peut pas vérifier seul (le code existe, nombre d'amis confirmés) vient du
// backend de parrainage (Gomies.Referral) ; un futur serveur rejouera ces mêmes règles.
using System;
using System.Collections.Generic;
using System.Text;

namespace Gomies.Meta
{
    [Serializable]
    public sealed class ReferralState
    {
        /// <summary>Code du parrain saisi (forme courte sans tiret), "" = aucun.</summary>
        public string referredBy = "";
        public long redeemedAt;
        /// <summary>Filleul : le passage au niveau requis a été signalé au backend.</summary>
        public bool qualifiedReported;
        /// <summary>Parrain : amis confirmés déjà récompensés.</summary>
        public int rewardedInvites;
        /// <summary>Parrain : paliers déjà réclamés (dans l'ordre de Referrals.Milestones).</summary>
        public int milestonesClaimed;

        public ReferralState Clone() => (ReferralState)MemberwiseClone();
    }

    public sealed class ReferralMilestone
    {
        public int Friends;
        public string Chest;
        public int Gems;
    }

    public static class Referrals
    {
        /// <summary>32 symboles sans 0/O ni 1/I (lisibles à voix haute, sur un clip, sur une capture).</summary>
        public const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        public const int CodeLength = 8;
        public const long RedeemWindowMs = 7L * 24 * 3600 * 1000;
        /// <summary>Niveau de compte que le filleul doit atteindre pour compter comme ami confirmé.</summary>
        public const int QualifyLevel = 3;
        /// <summary>Plafond d'amis récompensés (au-delà : rien, anti-ferme de comptes).</summary>
        public const int MaxRewardedInvites = 20;

        public const int WelcomeGold = 200, WelcomeGems = 30;
        public const string WelcomeChest = "silver";
        public const int InviteGold = 100, InviteGems = 20;

        public static readonly ReferralMilestone[] Milestones =
        {
            new ReferralMilestone { Friends = 1, Chest = "silver" },
            new ReferralMilestone { Friends = 3, Chest = "gold" },
            new ReferralMilestone { Friends = 5, Chest = "magic" },
            new ReferralMilestone { Friends = 10, Chest = "magic", Gems = 100 },
        };

        static ReferralState State(PlayerProfile p) => p.referral ?? new ReferralState();

        // ---------------------------------------------------------------- codes

        /// <summary>Code (forme courte, 8 symboles) d'un compte : 7 symboles du hachage de l'id + 1 de contrôle.</summary>
        public static string CodeFor(string playerId)
        {
            ulong h = 14695981039346656037UL; // FNV-1a 64
            foreach (byte b in Encoding.UTF8.GetBytes(playerId ?? ""))
            {
                h ^= b;
                h *= 1099511628211UL;
            }
            var sb = new StringBuilder(CodeLength);
            for (int i = 0; i < CodeLength - 1; i++)
            {
                sb.Append(Alphabet[(int)(h & 31)]);
                h >>= 5;
            }
            sb.Append(Alphabet[Check(sb.ToString())]);
            return sb.ToString();
        }

        static int Check(string body)
        {
            int sum = 0;
            for (int i = 0; i < body.Length; i++) sum += (i + 1) * Alphabet.IndexOf(body[i]);
            return sum % 32;
        }

        /// <summary>Saisie → forme courte : majuscules, sans espaces ni tirets.</summary>
        public static string Normalize(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var sb = new StringBuilder(input.Length);
            foreach (char raw in input)
            {
                char c = char.ToUpperInvariant(raw);
                if (c == ' ' || c == '-' || c == '_' || c == '.') continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>null si le code est bien formé (longueur, alphabet, clé de contrôle), sinon le message.</summary>
        public static string Validate(string input)
        {
            string code = Normalize(input);
            if (code.Length != CodeLength) return "Le code fait " + CodeLength + " caractères";
            foreach (char c in code)
                if (Alphabet.IndexOf(c) < 0) return c == '0' || c == 'O' || c == '1' || c == 'I' ? "Pas de 0, O, 1 ni I dans un code" : "Caractère invalide : " + c;
            if (Alphabet[Check(code.Substring(0, CodeLength - 1))] != code[CodeLength - 1]) return "Code inconnu (faute de frappe ?)";
            return null;
        }

        /// <summary>Forme affichée "ABCD-EFGH".</summary>
        public static string Display(string code)
        {
            code = Normalize(code);
            return code.Length == CodeLength ? code.Substring(0, 4) + "-" + code.Substring(4) : code;
        }

        // ---------------------------------------------------------------- filleul

        public static long RedeemDeadline(PlayerProfile p) => p.createdAt + RedeemWindowMs;

        public static bool CanRedeem(PlayerProfile p, long now) =>
            string.IsNullOrEmpty(State(p).referredBy) && now <= RedeemDeadline(p);

        /// <summary>Le filleul saisit un code (déjà reconnu par le backend) : cadeau de bienvenue.</summary>
        /// <summary>Vérifications locales d'une saisie (avant d'interroger le backend). null = acceptable.</summary>
        public static string CheckRedeem(PlayerProfile profile, string input, long now)
        {
            string err = Validate(input);
            if (err != null) return err;
            if (Normalize(input) == CodeFor(profile.id)) return "C'est ton propre code !";
            if (!string.IsNullOrEmpty(State(profile).referredBy)) return "Tu as déjà un parrain";
            if (now > RedeemDeadline(profile)) return "Le code se saisit dans les 7 jours après l'inscription";
            return null;
        }

        public static RuleResult Redeem(PlayerProfile profile, string input, long now, Func<double> rng)
        {
            string err = CheckRedeem(profile, input, now);
            if (err != null) return RuleResult.Fail(profile, err);
            string code = Normalize(input);

            var p = profile.Clone();
            p.referral = State(profile).Clone();
            p.referral.referredBy = code;
            p.referral.redeemedAt = now;
            var loot = Rules.RollChest(WelcomeChest, rng);
            loot.gold += WelcomeGold;
            loot.gems += WelcomeGems;
            Apply(p, loot);
            p.updatedAt = now;
            return new RuleResult { profile = p, loot = loot, chest = WelcomeChest };
        }

        /// <summary>Filleul : niveau requis atteint, à signaler au backend (une seule fois).</summary>
        public static bool NeedsQualifyReport(PlayerProfile p) =>
            !string.IsNullOrEmpty(State(p).referredBy) && !State(p).qualifiedReported && p.level >= QualifyLevel;

        public static RuleResult MarkQualified(PlayerProfile profile, long now)
        {
            if (!NeedsQualifyReport(profile)) return RuleResult.Fail(profile, "Rien à signaler");
            var p = profile.Clone();
            p.referral = State(profile).Clone();
            p.referral.qualifiedReported = true;
            p.updatedAt = now;
            return RuleResult.Of(p);
        }

        // ---------------------------------------------------------------- parrain

        /// <summary>Amis confirmés pas encore récompensés (plafonné).</summary>
        public static int PendingInvites(PlayerProfile p, int confirmed) =>
            Math.Max(0, Math.Min(confirmed, MaxRewardedInvites) - State(p).rewardedInvites);

        /// <summary>Paliers atteints pas encore réclamés.</summary>
        public static int PendingMilestones(PlayerProfile p, int confirmed)
        {
            int reached = 0;
            foreach (var m in Milestones) if (confirmed >= m.Friends) reached++;
            return Math.Max(0, reached - State(p).milestonesClaimed);
        }

        /// <summary>Prochain palier (en amis confirmés), 0 si tous atteints.</summary>
        public static int NextMilestone(int confirmed)
        {
            foreach (var m in Milestones) if (confirmed < m.Friends) return m.Friends;
            return 0;
        }

        /// <summary>
        /// Réclame les récompenses de parrain pour `confirmed` amis confirmés (nombre fourni par le backend) :
        /// or + gemmes par ami, puis les coffres des paliers atteints (ouverts tout de suite).
        /// </summary>
        public static RuleResult Claim(PlayerProfile profile, int confirmed, long now, Func<double> rng)
        {
            int invites = PendingInvites(profile, confirmed), miles = PendingMilestones(profile, confirmed);
            if (invites == 0 && miles == 0) return RuleResult.Fail(profile, "Rien à réclamer pour l'instant");

            var p = profile.Clone();
            var st = p.referral = State(profile).Clone();
            var loot = new Loot { gold = invites * InviteGold, gems = invites * InviteGems };
            string bestChest = null;
            for (int i = st.milestonesClaimed; i < st.milestonesClaimed + miles; i++)
            {
                var m = Milestones[i];
                loot.gems += m.Gems;
                if (string.IsNullOrEmpty(m.Chest)) continue;
                var c = Rules.RollChest(m.Chest, rng);
                loot.gold += c.gold;
                loot.gems += c.gems;
                foreach (var kv in c.cards) loot.AddCards(kv.Key, kv.Value);
                bestChest = m.Chest;
            }
            st.rewardedInvites += invites;
            st.milestonesClaimed += miles;
            Apply(p, loot);
            p.updatedAt = now;
            return new RuleResult { profile = p, loot = loot, chest = bestChest };
        }

        /// <summary>Coffres ouverts par un Claim (pour l'affichage), dans l'ordre des paliers.</summary>
        public static List<string> ChestsFor(PlayerProfile before, int confirmed)
        {
            var list = new List<string>();
            int from = State(before).milestonesClaimed, n = PendingMilestones(before, confirmed);
            for (int i = from; i < from + n; i++) if (!string.IsNullOrEmpty(Milestones[i].Chest)) list.Add(Milestones[i].Chest);
            return list;
        }

        static void Apply(PlayerProfile p, Loot loot)
        {
            p.gold += loot.gold;
            p.gems += loot.gems;
            foreach (var kv in loot.cards)
            {
                var c = p.Card(kv.Key);
                if (c != null) c.count += kv.Value;
            }
        }
    }
}
