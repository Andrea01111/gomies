// ============================================================
// GOMIES — Arbitre du duel (anti-triche de base), exécuté par le
// SERVEUR. Le client ne décide jamais de ses récompenses : le serveur
// rejoue le journal d'événements (observé par le relais pour un duel
// en ligne, envoyé par le client pour un duel contre un bot) et vérifie
// qu'il est possible, puis en tire le vainqueur et les scores.
// Vérifications : horodatage croissant et dans la durée de la partie,
// lâchers ≤ quota, montée de palier progressive (pas de palier créé
// sans le palier précédent), points d'une fusion = barème Tiers, cadence
// de fusions humainement possible, GOMYSSAH réellement obtenu,
// atterrissages de l'invité bien joués par l'hôte, scores annoncés =
// scores rejoués. C# pur, testé hors Unity.
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Online
{
    /// <summary>Rapport de fin envoyé par un client.</summary>
    public sealed class DuelReport
    {
        public string matchId = "";
        /// <summary>Siège de l'auteur du rapport.</summary>
        public DuelSeat seat;
        /// <summary>Vainqueur annoncé.</summary>
        public DuelSeat winner;
        public string reason = "";
        public int scoreA, scoreB;
        public float duration;
        /// <summary>Nombre d'événements vus et empreinte FNV-1a (DuelLog.Hash) : l'invité confirme ce qu'il a reçu.</summary>
        public int eventCount;
        public uint eventsHash;
        // statistiques que le journal ne porte pas toujours (bornées par l'arbitre)
        public int perfects, kills, pads, bonus;
        public float dmg;
        /// <summary>Journal complet (duel contre un bot : c'est la seule source ; en ligne : vide, le relais a le sien).</summary>
        public readonly List<DuelEvent> events = new List<DuelEvent>();
    }

    public enum VerdictStatus : byte
    {
        /// <summary>Journal valide : résultat confirmé.</summary>
        Confirmed = 0,
        /// <summary>Abandon ou déconnexion : victoire de l'autre siège.</summary>
        Forfeit = 1,
        /// <summary>Journal impossible : le tricheur présumé perd, la partie ne rapporte rien à personne d'autre que l'adversaire.</summary>
        Rejected = 2,
        /// <summary>Partie annulée (aucun journal exploitable) : ni gain ni perte.</summary>
        Void = 3,
    }

    public sealed class DuelVerdict
    {
        public string matchId = "";
        public VerdictStatus status;
        public DuelSeat winner;
        public string reason = "";
        public int scoreA, scoreB;
        /// <summary>Raison lisible du rejet (journal serveur, support).</summary>
        public string note = "";

        public bool Counts => status != VerdictStatus.Void;

        /// <summary>Résultat vu d'un siège, prêt pour Rules.ApplyMatch.</summary>
        public MatchResult ResultFor(DuelSeat seat, DuelStats stats, string opponentName, float duration)
        {
            bool a = seat == DuelSeat.A;
            return new MatchResult
            {
                win = Counts && winner == seat,
                reason = status == VerdictStatus.Forfeit || status == VerdictStatus.Rejected ? MatchReasonsWire.Forfeit : reason,
                scoreYou = a ? scoreA : scoreB,
                scoreAi = a ? scoreB : scoreA,
                stats = stats?.ToMatchStats(seat) ?? new MatchStats(),
                mode = GameMode.Ranked.Key(),
                opponent = opponentName ?? "",
                duration = duration,
                matchId = matchId,
                online = true,
            };
        }
    }

    /// <summary>Raisons de fin (mêmes chaînes que MatchReasons du module Match, sans en dépendre).</summary>
    public static class MatchReasonsWire
    {
        public const string Gomyssah = "GOMYSSAH";
        public const string Score = "SCORE";
        public const string Overtime = "OT";
        public const string Forfeit = "forfeit";
    }

    /// <summary>Statistiques rejouées du journal, par siège.</summary>
    public sealed class DuelStats
    {
        public readonly int[] fusions = new int[2], drops = new int[2], best = { -1, -1 }, score = new int[2];
        public readonly int[] perfects = new int[2], kills = new int[2], pads = new int[2], bonus = new int[2];
        public readonly float[] dmg = new float[2];

        public MatchStats ToMatchStats(DuelSeat s)
        {
            int i = (int)s;
            return new MatchStats
            {
                fusions = fusions[i], drops = drops[i], best = best[i], perfects = perfects[i],
                kills = kills[i], pads = pads[i], bonus = bonus[i], dmg = dmg[i],
            };
        }
    }

    /// <summary>Limites de l'arbitre (valeurs prudentes : un humain doué doit toujours passer).</summary>
    public sealed class RefereeLimits
    {
        public float duration = 180f;
        /// <summary>Prolongation maximale acceptée après le temps réglementaire (s).</summary>
        public float overtimeMax = 90f;
        /// <summary>Tolérance d'horloge (s).</summary>
        public float slack = 5f;
        public int fallsPerPlayer = 8;
        /// <summary>Jumeaux offerts, parasites, fusions en vol : apparitions max par siège.</summary>
        public int maxSpawns = 200;
        /// <summary>Fusions max par fenêtre glissante de 1 s.</summary>
        public int maxMergesPerSecond = 4;
        /// <summary>Points max d'un seul événement de score (GOMYSSAH = 22, avec de la marge pour un futur bonus).</summary>
        public int maxPointsPerEvent = 30;
        /// <summary>Écart toléré entre les atterrissages envoyés par l'invité et ceux joués par l'hôte.</summary>
        public int landingTolerance = 1;

        public static RefereeLimits For(MatchSetup s) => new RefereeLimits
        {
            duration = s.duration > 0f ? s.duration : 3600f,
            fallsPerPlayer = s.fallsPerPlayer,
        };
    }

    public static class DuelReferee
    {
        /// <summary>
        /// Rejoue un journal. Rend null s'il est plausible (stats remplies), sinon la raison du rejet
        /// et le siège fautif (le seul qui peut l'avoir écrit : l'hôte en ligne, le joueur contre un bot).
        /// </summary>
        public static string Replay(IReadOnlyList<DuelEvent> events, RefereeLimits lim, DuelStats st)
        {
            var alive = new int[2, Tiers.Count];
            var spawns = new int[2];
            var mergeTimes = new[] { new Queue<float>(), new Queue<float>() };
            float maxT = lim.duration + lim.overtimeMax + lim.slack;
            float last = 0f;
            for (int k = 0; k < events.Count; k++)
            {
                var e = events[k];
                int s = (int)e.seat;
                if (e.t < last - 0.25f) return $"horodatage en arrière (#{k})";
                if (e.t < -lim.slack || e.t > maxT) return $"événement hors partie à {e.t:0.0} s (#{k})";
                last = Math.Max(last, e.t);
                if (e.tier >= Tiers.Count) return $"palier {e.tier} inconnu (#{k})";
                switch (e.kind)
                {
                    case DuelEventKind.Landed:
                        st.drops[s]++;
                        if (lim.fallsPerPlayer > 0 && st.drops[s] > lim.fallsPerPlayer) return $"siège {e.seat} : {st.drops[s]} lâchers pour {lim.fallsPerPlayer} autorisés";
                        alive[s, e.tier]++;
                        break;
                    case DuelEventKind.Spawned:
                        if (++spawns[s] > lim.maxSpawns) return $"siège {e.seat} : trop d'apparitions";
                        // une apparition au-dessus du palier lâché exige le palier précédent (fusion en vol)
                        if (e.tier > Tiers.DropTier + 1 && alive[s, e.tier - 1] <= 0 && st.best[s] < e.tier - 1)
                            return $"siège {e.seat} : apparition palier {e.tier} sans palier {e.tier - 1}";
                        alive[s, e.tier]++;
                        break;
                    case DuelEventKind.Merged:
                    {
                        int t = e.tier;
                        if (t <= Tiers.DropTier) return $"fusion vers le palier {t} (#{k})";
                        if (alive[s, t - 1] <= 0) return $"siège {e.seat} : palier {t} créé sans palier {t - 1} (#{k})";
                        // on ne retire que le Gomie indispensable (le palier t-1) : une paire en consomme un
                        // second, une chute pile le Gomie lâché ; en retirer trop rejetterait des parties honnêtes
                        alive[s, t - 1]--;
                        alive[s, t]++;
                        st.fusions[s]++;
                        st.best[s] = Math.Max(st.best[s], t);
                        var q = mergeTimes[s];
                        q.Enqueue(e.t);
                        while (q.Count > 0 && q.Peek() < e.t - 1f) q.Dequeue();
                        if (q.Count > lim.maxMergesPerSecond) return $"siège {e.seat} : {q.Count} fusions en 1 s";
                        break;
                    }
                    case DuelEventKind.Died:
                        if (alive[s, e.tier] > 0) alive[s, e.tier]--;
                        break;
                    case DuelEventKind.Score:
                        if (e.value < 0 || e.value > lim.maxPointsPerEvent) return $"siège {e.seat} : {e.value} points d'un coup";
                        st.score[s] += e.value;
                        break;
                    case DuelEventKind.Stat:
                        switch ((MatchStat)e.tier)
                        {
                            case MatchStat.Perfect: st.perfects[s]++; break;
                            case MatchStat.Kill: st.kills[s]++; break;
                            case MatchStat.Pad: st.pads[s]++; break;
                            case MatchStat.Bonus: st.bonus[s]++; break;
                            case MatchStat.Damage: st.dmg[s] += e.value / 10f; break;
                        }
                        break;
                }
            }
            for (int s = 0; s < 2; s++)
                if (st.perfects[s] > st.drops[s]) st.perfects[s] = st.drops[s];
            return null;
        }

        /// <summary>Vainqueur selon le journal rejoué (même règle que MatchFlow).</summary>
        static DuelSeat? Decide(DuelStats st, IReadOnlyList<DuelEvent> events, out string reason)
        {
            for (int k = 0; k < events.Count; k++)
                if (events[k].kind == DuelEventKind.Merged && events[k].tier >= Tiers.FinalTier)
                {
                    reason = MatchReasonsWire.Gomyssah;
                    return events[k].seat;
                }
            reason = MatchReasonsWire.Score;
            if (st.score[0] == st.score[1]) return null;
            return st.score[0] > st.score[1] ? DuelSeat.A : DuelSeat.B;
        }

        /// <summary>
        /// Duel en ligne. hostLog : événements de l'hôte tels que le relais les a fait passer.
        /// guestLandings : atterrissages envoyés par l'invité (vus par le relais).
        /// reports : rapports reçus (0, 1 ou 2). forfeit : siège qui a abandonné / ne s'est pas reconnecté.
        /// </summary>
        public static DuelVerdict JudgeOnline(string matchId, IReadOnlyList<DuelEvent> hostLog, int guestLandings,
            DuelReport reportA, DuelReport reportB, DuelSeat? forfeit, RefereeLimits lim, out DuelStats stats)
        {
            stats = new DuelStats();
            var v = new DuelVerdict { matchId = matchId };
            string bad = Replay(hostLog, lim, stats);
            v.scoreA = stats.score[0];
            v.scoreB = stats.score[1];
            if (bad != null)
            {
                // seul l'hôte écrit le journal : c'est lui le fautif
                v.status = VerdictStatus.Rejected; v.winner = DuelSeat.B; v.note = "journal de l'hôte : " + bad;
                return v;
            }
            int playedB = stats.drops[1];
            if (playedB + lim.landingTolerance < guestLandings)
            {
                v.status = VerdictStatus.Rejected; v.winner = DuelSeat.B;
                v.note = $"l'hôte a ignoré des atterrissages de l'invité ({playedB}/{guestLandings})";
                return v;
            }
            if (forfeit.HasValue)
            {
                v.status = VerdictStatus.Forfeit; v.winner = forfeit.Value == DuelSeat.A ? DuelSeat.B : DuelSeat.A;
                v.reason = MatchReasonsWire.Forfeit;
                return v;
            }
            var win = Decide(stats, hostLog, out string reason);
            var claim = reportA ?? reportB;
            if (!win.HasValue)
            {
                // égalité au journal : prolongation décidée par un score que le journal porte forcément
                if (claim == null) { v.status = VerdictStatus.Void; v.note = "égalité sans rapport"; return v; }
                win = claim.winner;
                reason = MatchReasonsWire.Overtime;
            }
            v.status = VerdictStatus.Confirmed;
            v.winner = win.Value;
            v.reason = reason;
            // désaccords : notés pour le support, sans changer le verdict (le journal fait foi)
            var notes = new List<string>();
            if (reportA != null && reportA.winner != v.winner) notes.Add("A annonce " + reportA.winner);
            if (reportB != null && reportB.winner != v.winner) notes.Add("B annonce " + reportB.winner);
            if (reportB != null && reportB.eventCount != hostLog.Count) notes.Add($"B a reçu {reportB.eventCount}/{hostLog.Count} événements");
            else if (reportB != null && reportB.eventsHash != DuelLog.Hash(hostLog)) notes.Add("empreinte du journal différente chez B");
            v.note = string.Join(" ; ", notes);
            return v;
        }

        /// <summary>Partie contre un bot (ticket émis par le serveur) : le journal du joueur est la seule source.</summary>
        public static DuelVerdict JudgeSolo(string matchId, DuelReport report, RefereeLimits lim, out DuelStats stats)
        {
            stats = new DuelStats();
            var v = new DuelVerdict { matchId = matchId };
            if (report == null) { v.status = VerdictStatus.Void; v.note = "aucun rapport"; return v; }
            string bad = Replay(report.events, lim, stats);
            v.scoreA = stats.score[0];
            v.scoreB = stats.score[1];
            if (bad != null) { v.status = VerdictStatus.Rejected; v.winner = DuelSeat.B; v.note = bad; return v; }
            if (report.scoreA != stats.score[0] || report.scoreB != stats.score[1])
            {
                v.status = VerdictStatus.Rejected; v.winner = DuelSeat.B;
                v.note = $"scores annoncés {report.scoreA}-{report.scoreB}, rejoués {stats.score[0]}-{stats.score[1]}";
                return v;
            }
            if (report.reason == MatchReasonsWire.Forfeit)
            {
                // contre un bot, seul le joueur (siège A) peut abandonner : un « abandon du bot » serait une victoire gratuite
                v.status = VerdictStatus.Forfeit; v.winner = DuelSeat.B; v.reason = MatchReasonsWire.Forfeit;
                return v;
            }
            var win = Decide(stats, report.events, out string reason);
            if (!win.HasValue) { win = report.winner; reason = MatchReasonsWire.Overtime; }
            if (win.Value != report.winner)
            {
                v.status = VerdictStatus.Rejected; v.winner = DuelSeat.B; v.note = "vainqueur annoncé contraire au journal";
                return v;
            }
            v.status = VerdictStatus.Confirmed; v.winner = win.Value; v.reason = reason;
            // stats déclarées : bornées par ce que le journal permet
            stats.perfects[0] = Math.Min(Math.Max(stats.perfects[0], report.perfects), stats.drops[0]);
            return v;
        }
    }

    /// <summary>Journal d'une partie, tenu par l'hôte (et par le relais, octet pour octet).</summary>
    public sealed class DuelLog
    {
        public readonly List<DuelEvent> Events = new List<DuelEvent>();
        uint _hash = FnvOffset;

        const uint FnvOffset = 2166136261u;
        const uint FnvPrime = 16777619u;

        public int Count => Events.Count;
        public uint Hash() => _hash;

        public void Add(DuelEvent e)
        {
            Events.Add(e);
            _hash = Mix(_hash, e);
        }

        public void Clear() { Events.Clear(); _hash = FnvOffset; }

        public static uint Hash(IReadOnlyList<DuelEvent> events)
        {
            uint h = FnvOffset;
            for (int i = 0; i < events.Count; i++) h = Mix(h, events[i]);
            return h;
        }

        static uint Mix(uint h, DuelEvent e)
        {
            // la position n'entre pas dans l'empreinte (arrondis différents selon la plateforme)
            h = Byte(h, (byte)e.kind);
            h = Byte(h, (byte)e.seat);
            h = Byte(h, e.tier);
            h = Int(h, e.value);
            h = Int(h, (int)Math.Round(e.t * 10f));
            return h;
        }

        static uint Byte(uint h, byte b) => (h ^ b) * FnvPrime;
        static uint Int(uint h, int v) { for (int i = 0; i < 4; i++) h = Byte(h, (byte)(v >> (8 * i))); return h; }
    }
}
