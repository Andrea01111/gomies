// Moments forts : score, fenêtre de temps autour de l'instant, regroupement en plans
// (deux moments rapprochés = un combo), et choix du montage final sous un budget de durée.
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Clips
{
    public sealed class HighlightMark
    {
        public double time;
        public HighlightKind kind;
        public int value;
        public string label;
        public float score;
    }

    /// <summary>Plan candidat au montage : [start, end] en secondes (horloge de capture).</summary>
    public sealed class HighlightSegment
    {
        public double start, end;
        public float score;
        public int marks;
        /// <summary>Moment le plus fort du plan (bandeau, texte de partage).</summary>
        public HighlightMark best;
        /// <summary>Plan protégé (victoire) : jamais retiré pour faire de la place.</summary>
        public bool sticky;

        public double Duration => end - start;
        public bool Contains(double t) => t >= start && t <= end;
    }

    /// <summary>Intervalle de temps retenu pour un export, avec son bandeau éventuel.</summary>
    public struct ClipSpan
    {
        public double start, end;
        public string label;
        public double Duration => end - start;
    }

    public static class HighlightRules
    {
        /// <summary>Score d'un moment : plus le palier est haut, plus il compte (GOMYSSAH et victoire en tête).</summary>
        public static float Score(HighlightKind kind, int value)
        {
            switch (kind)
            {
                case HighlightKind.Fusion:
                    if (value >= Tiers.FinalTier) return Score(HighlightKind.Gomyssah, value);
                    return 6f * (float)Math.Pow(Math.Max(1, value), 1.7);
                case HighlightKind.Gomyssah: return 220f;
                case HighlightKind.Victory: return 130f;
                case HighlightKind.Comeback: return 60f;
                case HighlightKind.Kill: return 22f;
                case HighlightKind.Perfect: return 16f;
                case HighlightKind.Defeat: return 8f;
                case HighlightKind.Spell: return 5f;
                default: return value > 0 ? value : 10f;
            }
        }

        /// <summary>Secondes gardées avant / après l'instant du moment.</summary>
        public static (float pre, float post) Window(HighlightKind kind)
        {
            switch (kind)
            {
                case HighlightKind.Gomyssah: return (3.2f, 2.8f);
                case HighlightKind.Victory: return (3.0f, 2.5f);
                case HighlightKind.Defeat: return (2.5f, 1.5f);
                case HighlightKind.Comeback: return (2.5f, 1.5f);
                case HighlightKind.Fusion: return (2.2f, 1.6f);
                case HighlightKind.Perfect: return (2.0f, 1.2f);
                case HighlightKind.Kill: return (1.8f, 1.4f);
                case HighlightKind.Spell: return (1.0f, 1.8f);
                default: return (2.0f, 1.5f);
            }
        }

        public static string Label(HighlightKind kind, int value)
        {
            switch (kind)
            {
                case HighlightKind.Fusion:
                    if (value >= Tiers.FinalTier) return ClipText.T("clip.hl.gomyssah", "GOMYSSAH !");
                    return ClipText.T("clip.hl.fusion", "Fusion en {0} !", Tiers.All[Math.Max(0, Math.Min(Tiers.Count - 1, value))].Name);
                case HighlightKind.Gomyssah: return ClipText.T("clip.hl.gomyssah", "GOMYSSAH !");
                case HighlightKind.Victory: return ClipText.T("clip.hl.victory", "Victoire !");
                case HighlightKind.Defeat: return ClipText.T("clip.hl.defeat", "Quel duel !");
                case HighlightKind.Comeback: return ClipText.T("clip.hl.comeback", "Remontada !");
                case HighlightKind.Kill: return ClipText.T("clip.hl.kill", "Élimination !");
                case HighlightKind.Perfect: return ClipText.T("clip.hl.perfect", "Chute parfaite !");
                case HighlightKind.Spell: return ClipText.T("clip.hl.spell", "Sort !");
                default: return ClipText.T("clip.hl.moment", "Moment fort !");
            }
        }
    }

    /// <summary>
    /// Liste des plans candidats. Ajouter un moment : on crée sa fenêtre, on la fusionne aux plans
    /// qui la chevauchent (combo : score majoré), puis on retire les plans les plus faibles si la
    /// durée conservée dépasse le budget (les images hors plans peuvent alors être libérées).
    /// </summary>
    public sealed class HighlightReelPlanner
    {
        public const float ComboBonus = 1.25f;
        readonly List<HighlightSegment> _segments = new List<HighlightSegment>();

        public IReadOnlyList<HighlightSegment> Segments => _segments;

        public void Clear() => _segments.Clear();

        public double RetainedSeconds
        {
            get { double t = 0; foreach (var s in _segments) t += s.Duration; return t; }
        }

        public bool Covers(double t)
        {
            for (int i = 0; i < _segments.Count; i++) if (_segments[i].Contains(t)) return true;
            return false;
        }

        public HighlightSegment Add(HighlightMark mark, double minTime, ClipSettings settings)
        {
            var (pre, post) = HighlightRules.Window(mark.kind);
            var seg = new HighlightSegment
            {
                start = Math.Max(minTime, mark.time - pre),
                end = mark.time + post,
                score = mark.score,
                marks = 1,
                best = mark,
                sticky = mark.kind == HighlightKind.Victory || mark.kind == HighlightKind.Defeat,
            };

            // fusion avec tous les plans qui chevauchent (ou presque) la nouvelle fenêtre
            for (int i = _segments.Count - 1; i >= 0; i--)
            {
                var s = _segments[i];
                if (s.start - settings.mergeGapSeconds > seg.end || seg.start - settings.mergeGapSeconds > s.end) continue;
                seg.start = Math.Min(seg.start, s.start);
                seg.end = Math.Max(seg.end, s.end);
                seg.score = (s.score + seg.score) * ComboBonus;
                seg.marks += s.marks;
                seg.sticky |= s.sticky;
                if (s.best.score > seg.best.score) seg.best = s.best;
                _segments.RemoveAt(i);
            }
            _segments.Add(seg);
            _segments.Sort((a, b) => a.start.CompareTo(b.start));

            while (RetainedSeconds > settings.maxRetainedSeconds && DropWeakest()) { }
            return _segments.Contains(seg) ? seg : null;
        }

        /// <summary>Retire le plan non protégé de plus faible score. false s'il n'y en a plus.</summary>
        public bool DropWeakest()
        {
            int idx = -1;
            for (int i = 0; i < _segments.Count; i++)
            {
                if (_segments[i].sticky) continue;
                if (idx < 0 || _segments[i].score < _segments[idx].score) idx = i;
            }
            if (idx < 0) return false;
            _segments.RemoveAt(idx);
            return true;
        }

        /// <summary>Meilleur plan (pour le texte de partage).</summary>
        public HighlightSegment Best
        {
            get
            {
                HighlightSegment b = null;
                foreach (var s in _segments)
                    if (b == null || s.best.score > b.best.score) b = s;
                return b;
            }
        }

        /// <summary>
        /// Montage : plans par score décroissant tant qu'ils tiennent dans maxSeconds, bornés aux images
        /// disponibles [first, last], remis dans l'ordre chronologique. Un plan trop long est recadré
        /// autour de son meilleur moment.
        /// </summary>
        public List<ClipSpan> PlanBest(double first, double last, float maxSeconds)
        {
            var spans = new List<ClipSpan>();
            if (last <= first) return spans;

            var ranked = new List<HighlightSegment>(_segments);
            ranked.Sort((a, b) =>
            {
                if (a.sticky != b.sticky) return a.sticky ? -1 : 1;
                return b.score.CompareTo(a.score);
            });

            double total = 0;
            foreach (var s in ranked)
            {
                double st = Math.Max(first, s.start), en = Math.Min(last, s.end);
                if (en - st < 0.4) continue;
                double room = maxSeconds - total;
                if (room < 0.4) break;
                if (en - st > room)
                {
                    if (spans.Count > 0) continue; // un plan déjà pris : on cherche un plus court qui tient
                    // seul plan, trop long : recadré autour du meilleur moment (60 % avant, 40 % après)
                    double peak = Math.Max(st, Math.Min(en, s.best.time));
                    double a = peak - room * 0.6, b = peak + room * 0.4;
                    if (a < st) { b += st - a; a = st; }
                    if (b > en) { a -= b - en; b = en; }
                    st = Math.Max(st, a); en = Math.Min(en, b);
                }
                spans.Add(new ClipSpan { start = st, end = en, label = s.best.label });
                total += en - st;
            }
            spans.Sort((a, b) => a.start.CompareTo(b.start));
            return spans;
        }
    }
}
