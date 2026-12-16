using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// Écran de fin de partie : résultat, statistiques du duel, récompenses (trophées, or, XP,
    /// coffre, gemmes de record) avec compteurs animés, barre de niveau, REJOUER / MENU.
    /// </summary>
    public sealed class EndScreen
    {
        public VisualElement Root { get; }
        readonly MetaUI _app;
        readonly MatchResult _result;
        readonly RuleResult _report;
        readonly VisualElement _title, _stats, _rewards, _buttons, _share;
        readonly Bar _xpBar;
        readonly Label _lvl, _xpText;
        bool _eventsShown;

        /// <summary>Rapport dont les événements (niveau, ligue) restent à afficher (null s'ils l'ont été).</summary>
        public RuleResult Report => _eventsShown ? null : _report;

        public EndScreen(MetaUI app, MatchResult result, RuleResult report)
        {
            _app = app;
            _result = result ?? new MatchResult();
            _report = report;
            bool win = _result.win;
            var s = _result.stats ?? new MatchStats();
            var r = report?.rewards ?? new MatchRewards();

            Root = new VisualElement().Col(Justify.Center, Align.Center).Pad(60, UiTheme.Margin)
                .BgGrad(new Color(0.20f, 0.16f, 0.42f, 0.97f), new Color(0.14f, 0.10f, 0.30f, 0.98f));

            // ---- titre
            var title = Ui.Text(Loc.T(win ? "end.win" : "end.loss"), UiTheme.FontTitle * 1.25f, win ? UiTheme.Gold : UiTheme.Pink);
            string reason = _result.reason == "GOMYSSAH" ? Loc.T(win ? "end.reason_top_you" : "end.reason_top_ai", Names.Tier(Tiers.FinalTier))
                : Loc.T(_result.reason == "forfeit" ? "end.reason_forfeit" : "end.reason_time");
            _title = new VisualElement().Col(Justify.Center, Align.Center).Mar(0, 0, 40, 0)
                .With(title, Ui.Text(reason, UiTheme.FontM, UiTheme.TextDim).Mar(10, 0, 0, 0));

            // ---- statistiques du duel
            _stats = new VisualElement().Row(Justify.Center).Wrap().Mar(0, 0, 30, 0);
            _stats.With(
                Stat(Fmt.Num(_result.scoreYou) + " – " + Fmt.Num(_result.scoreAi), Loc.T("stat.final_score")),
                Stat(Fmt.Num(s.fusions), Loc.T("stat.fusions")),
                Stat(Fmt.Num(s.perfects), Loc.T("stat.perfects")),
                Stat(Fmt.Num(s.kills), Loc.T("stat.kills")),
                Stat(Fmt.Num(Mathf.RoundToInt(s.dmg)), Loc.T("stat.damage")),
                Stat(s.best >= 0 ? Names.Tier(s.best) : "—", Loc.T("stat.best_tier")));

            // ---- récompenses
            _rewards = new VisualElement().Row(Justify.Center).Wrap().Mar(0, 0, 30, 0);
            _rewards.Add(Reward(IconKind.Trophy, r.trophies, Loc.T("stat.trophies"), true));
            _rewards.Add(Reward(IconKind.Coin, r.gold, Loc.T("common.gold")));
            _rewards.Add(Reward(IconKind.Star, r.xp, Loc.T("common.xp")));
            if (r.gems > 0) _rewards.Add(Reward(IconKind.Gem, r.gems, Loc.T("end.record")));
            if (!string.IsNullOrEmpty(r.chest))
            {
                var box = RewardBox().With(new Icon(IconKind.Chest, 110, UiTheme.ChestColor(r.chest)),
                    Ui.Text("1", UiTheme.FontL), Ui.Text(Names.Chest(r.chest).ToUpperInvariant(), UiTheme.FontXs, UiTheme.TextDim, false));
                box.style.width = 330;
                _rewards.Add(box);
            }
            else if (win)
                _rewards.Add(RewardBox().With(new Icon(IconKind.Lock, 90), Ui.Text(Loc.T("end.slots_full"), UiTheme.FontXs, UiTheme.Pink)));

            // ---- niveau de compte
            var p = app.Profile;
            var lvlRow = new VisualElement().Row().WPct(92).Mar(0, 0, 40, 0);
            _lvl = Ui.Text(Loc.T("common.level_short", p?.level ?? 1), UiTheme.FontM, null, false).W(150);
            _xpBar = new Bar(40, UiTheme.GreenTop, UiTheme.GreenBottom).Grow();
            _xpText = Ui.Text("", UiTheme.FontM, null, false).W(200);
            lvlRow.With(_lvl, _xpBar, _xpText);

            // ---- boutons
            _buttons = new VisualElement().Row(Justify.Center);
            var again = Ui.GoldButton(Loc.T("end.again"), app.StartMatch, UiTheme.FontXl).Mar(0, 30, 0, 0);
            again.style.paddingLeft = 90; again.style.paddingRight = 90;
            _buttons.With(again, Ui.GreyButton(Loc.T("end.menu"), app.BackToMenu, UiTheme.FontXl));

            // ---- partage du clip des meilleurs moments (module Clips, via Core)
            if (ShareUi.ClipAvailable)
            {
                VisualElement share = null;
                share = Ui.BlueButton(Loc.T("share.clip"), () => ShareUi.ShareClip(app, share), UiTheme.FontL, IconKind.Share);
                _share = new VisualElement().Row(Justify.Center).Mar(0, 0, 30, 0).With(share);
            }

            Root.With(_title, _stats, _rewards, lvlRow);
            if (_share != null) Root.Add(_share);
            Root.Add(_buttons);
        }

        static VisualElement Stat(string value, string label)
        {
            var box = new VisualElement().Col(Justify.Center, Align.Center).Radius(30).Bg(new Color(1, 1, 1, 0.1f)).Pad(18, 20).Mar(10);
            box.style.width = Length.Percent(42);
            return box.With(Ui.Text(value, UiTheme.FontXl), Ui.Text(label.ToUpperInvariant(), UiTheme.FontXs, UiTheme.TextDim, false));
        }

        static VisualElement RewardBox() =>
            new VisualElement().Col(Justify.Center, Align.Center).Size(210, 230).Radius(32).Bg(new Color(0.35f, 0.25f, 0.25f, 0.65f)).Border(6, UiTheme.GoldBottom).Mar(10).Pad(10);

        static VisualElement Reward(IconKind icon, int amount, string label, bool signed = false)
        {
            var value = Ui.Text(signed ? Fmt.Signed(amount) : "+" + Fmt.Num(amount), UiTheme.FontL);
            value.name = "value";
            value.userData = amount;
            return RewardBox().With(new Icon(icon, 100), value, Ui.Text(label.ToUpperInvariant(), UiTheme.FontXs, UiTheme.TextDim, false));
        }

        /// <summary>Enchaînement des animations (titre, stats, récompenses comptées, XP), puis événements.</summary>
        public void Play()
        {
            Accessibility.Haptic();
            Tween.Pop(_title, 0f, 0.5f);
            int i = 0;
            foreach (var c in _stats.Children()) Tween.Pop(c, 0.25f + 0.06f * i++, 0.3f);
            i = 0;
            foreach (var c in _rewards.Children())
            {
                float delay = 0.7f + 0.12f * i++;
                Tween.Pop(c, delay, 0.35f);
                var v = c.Q<Label>("value");
                if (v?.userData is int amount && amount != 0)
                {
                    bool signed = v.text.StartsWith("-") || c == _rewards[0];
                    Tween.Count(v, 0, amount, 0.7f, n => signed ? Fmt.Signed(n) : "+" + Fmt.Num(n), delay);
                }
            }
            Tween.FadeIn(_buttons, 0.3f, 1.3f);
            if (_share != null) Tween.FadeIn(_share, 0.3f, 1.5f);

            // XP : de l'ancienne valeur à la nouvelle (repart de 0 après un passage de niveau)
            var p = _app.Profile;
            int xp = _report?.rewards?.xp ?? 0;
            bool leveled = false;
            if (_report != null) foreach (var e in _report.events) if (e.type == MetaEventType.LevelUp) leveled = true;
            if (p != null)
            {
                int need = Catalog.XpForLevel(p.level);
                float to = p.level >= Catalog.MaxAccountLevel ? 1f : p.xp / (float)need;
                float from = leveled ? 0f : Mathf.Max(0, p.xp - xp) / (float)need;
                _xpBar.Set(from);
                _xpBar.AnimateTo(to, 0.8f, 1.1f);
                _xpText.text = Fmt.Num(p.xp) + "/" + Fmt.Num(need);
            }

            Root.schedule.Execute(() =>
            {
                if (_eventsShown || Root.panel == null || _report == null) return;
                _eventsShown = true;
                _app.ShowEvents(_report);
            }).StartingIn(2000);
        }
    }
}
