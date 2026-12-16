using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Profil : Gomie, pseudo (modifiable), statistiques, derniers duels, accès au chemin des ligues.</summary>
    public sealed class ProfileScreen : MetaScreen
    {
        readonly ScrollView _scroll;
        readonly VisualElement _stage, _stats, _history;
        readonly Label _name, _sub, _id;
        readonly VisualElement _lang;

        /// <summary>« Langue · Français » sur le raccourci du profil.</summary>
        static string LanguageLabel() => Loc.T("profile.language") + " · " + Loc.Info.NativeName;

        public override VisualElement PreviewHost => _stage;

        public ProfileScreen(MetaUI app) : base(app)
        {
            _scroll = Ui.Scroll();
            Root.Add(_scroll);

            var head = new VisualElement().Row().Mar(0, 0, 26, 0);
            _stage = new VisualElement().Size(340, 400).NoShrink().Tap(() => app.Preview?.Poke(), false);
            var who = new VisualElement().Col(Justify.Center, Align.FlexStart).Grow().Mar(0, 0, 0, 20);
            var nameBox = new VisualElement().Row().Bg(UiTheme.Panel).Radius(30).Pad(14, 26).Border(5, new Color(1, 1, 1, 0.25f))
                .Tap(() => app.ShowPopup(Popups.Rename(app)));
            _name = Ui.Text("", UiTheme.FontXl, null, true, TextAnchor.MiddleLeft);
            nameBox.With(_name, new Icon(IconKind.Pencil, 60).Mar(0, 0, 0, 16));
            _sub = Ui.Text("", UiTheme.FontM, null, true, TextAnchor.MiddleLeft).Mar(14, 0, 4, 0);
            _id = Ui.Text("", UiTheme.FontXs, UiTheme.TextDim, false, TextAnchor.MiddleLeft);
            who.With(nameBox, _sub, _id);
            head.With(_stage, who);
            _scroll.Add(head);

            _scroll.Add(Ui.Text(Loc.T("profile.local_notice"), UiTheme.FontS)
                .Bg(new Color(1f, 0.9f, 0.4f, 0.22f)).Border(4, new Color(1f, 0.85f, 0.3f, 0.8f)).Radius(30).Pad(16, 24).Mar(0, 0, 30, 0));

            _stats = new VisualElement().Row().Wrap();
            _scroll.Add(_stats);

            // langue (raccourci) + réglages complets
            var prefs = new VisualElement().Row(Justify.SpaceBetween, Align.Stretch).Mar(30, 0, 0, 0);
            _lang = Ui.BlueButton(LanguageLabel(), () => app.ShowPopup(SettingsPage.LanguagePopup(app)), UiTheme.FontM, IconKind.Globe).Grow().Mar(0, 16, 0, 0);
            prefs.With(_lang, Ui.BlueButton(Loc.T("profile.settings"), () => app.OpenPage(new SettingsPage(app)), UiTheme.FontM, IconKind.Gear).Grow());
            _scroll.Add(prefs);

            _scroll.Add(Ui.BlueButton(Loc.T("profile.leagues"), () => app.OpenPage(new LeaguesPage(app)), UiTheme.FontL, IconKind.Trophy).Mar(30, 0, 20, 0));
            _scroll.Add(Ui.GreenButton(Loc.T("profile.referral"), () => app.ShowPopup(new ReferralPopup(app)), UiTheme.FontL, IconKind.Gift).Mar(0, 0, 30, 0));

            _scroll.Add(Ui.Title(Loc.T("profile.history")).Mar(10, 0, 16, 10));
            _history = new VisualElement().Col();
            _scroll.Add(_history);

            _scroll.Add(Ui.GreyButton(Loc.T("profile.reset"), () => app.ShowPopup(Popups.Confirm(app, Loc.T("profile.reset_title"),
                Loc.T("profile.reset_msg"), Loc.T("profile.reset_yes"), IconKind.None, ResetProfile)), UiTheme.FontS).Mar(50, 120, 0, 120));
        }

        async void ResetProfile()
        {
            await App.Store.Reset();
            App.Toast(Loc.T("profile.reset_done"));
        }

        static VisualElement Stat(string value, string label, IconKind icon = IconKind.None)
        {
            var box = new VisualElement().Col(Justify.Center, Align.FlexStart).Radius(30).Bg(UiTheme.PanelSoft).Pad(22, 30).Mar(8);
            box.style.width = Length.Percent(47);
            var row = new VisualElement().Row();
            if (icon != IconKind.None) row.Add(new Icon(icon, 70).Mar(0, 12, 0, 0));
            row.Add(Ui.Text(value, UiTheme.FontXl, null, true, TextAnchor.MiddleLeft));
            box.With(row, Ui.Text(label.ToUpperInvariant(), UiTheme.FontXs, UiTheme.TextDim, false, TextAnchor.MiddleLeft));
            return box;
        }

        public override void Refresh(PlayerProfile p)
        {
            var league = Rules.LeagueFor(p.trophies);
            _name.text = p.name;
            _sub.text = Loc.T("profile.sub", p.level, Names.League(league));
            _id.text = Loc.T("profile.id", p.id);

            var s = p.stats;
            _stats.Clear();
            int rate = s.played > 0 ? Mathf.RoundToInt(100f * s.wins / s.played) : 0;
            _stats.With(
                Stat(Fmt.Num(p.trophies), Loc.T("stat.trophies"), IconKind.Trophy),
                Stat(Fmt.Num(p.bestTrophies), Loc.T("stat.record")),
                Stat(Fmt.Num(s.wins) + " / " + Fmt.Num(s.losses), Loc.T("stat.wins_losses")),
                Stat(Loc.Pct(rate), Loc.T("stat.win_rate")),
                Stat(Fmt.Num(s.fusions), Loc.T("stat.fusions")),
                Stat(Fmt.Num(s.gomyssah), Names.Tier(Tiers.FinalTier)),
                Stat(s.bestTier >= 0 ? Names.Tier(s.bestTier) : "—", Loc.T("stat.best_tier")),
                Stat(Fmt.Num(s.perfects), Loc.T("stat.perfects")),
                Stat(Fmt.Num(s.kills), Loc.T("stat.kills")),
                Stat(Fmt.Num(s.played), Loc.T("stat.played")));

            _history.Clear();
            if (p.history.Count == 0) _history.Add(Ui.Text(Loc.T("profile.no_history"), UiTheme.FontM, UiTheme.TextDim));
            long now = Fmt.NowMs();
            foreach (var h in p.history)
            {
                var row = new VisualElement().Row().Radius(26).Bg(UiTheme.Panel).Pad(16, 26).Mar(0, 0, 12, 0);
                row.style.borderLeftWidth = 14;
                row.style.borderLeftColor = h.win ? UiTheme.Green : UiTheme.Red;
                row.With(
                    Ui.Text(Loc.T(h.win ? "result.win" : "result.loss"), UiTheme.FontM, h.win ? UiTheme.Green : UiTheme.Pink, true, TextAnchor.MiddleLeft).W(220),
                    Ui.Text(h.scoreYou + " – " + h.scoreAi, UiTheme.FontM).W(200),
                    new VisualElement().Row().Grow().With(new Icon(IconKind.Trophy, 44), Ui.Text(Fmt.Signed(h.trophies), UiTheme.FontS).Mar(0, 0, 0, 8)),
                    Ui.Text(Fmt.Ago(h.at, now), UiTheme.FontXs, UiTheme.TextDim));
                _history.Add(row);
            }
        }

        public override void OnReselect() => _scroll.scrollOffset = Vector2.zero;
    }

    /// <summary>Chemin des ligues : 5 ligues, position du joueur, niveau des sorts de l'IA, récompense spéciale.</summary>
    public sealed class LeaguesPage : MetaPage
    {
        readonly ScrollView _scroll;

        public LeaguesPage(MetaUI app) : base(app, Loc.T("profile.leagues"))
        {
            _scroll = Ui.Scroll();
            Body.Add(_scroll);
        }

        public override void Refresh(PlayerProfile p)
        {
            _scroll.Clear();
            _scroll.Add(Ui.Text(Loc.T("leagues.intro"),
                UiTheme.FontS, UiTheme.TextDim, true, TextAnchor.MiddleLeft).Mar(0, 10, 30, 10));
            var current = Rules.LeagueFor(p.trophies);
            // de la plus haute à la plus basse, comme une route qui monte
            for (int i = Catalog.Leagues.Length - 1; i >= 0; i--)
            {
                var l = Catalog.Leagues[i];
                var next = i + 1 < Catalog.Leagues.Length ? Catalog.Leagues[i + 1] : null;
                bool reached = p.trophies >= l.Min;
                bool here = l.Id == current.Id;
                var color = UiTheme.LeagueColor(l);

                var row = Ui.Panel(here ? UiTheme.PanelDark : UiTheme.Panel).Row().Mar(0, 0, 0, 0).Pad(26, 30);
                row.style.borderLeftWidth = 18;
                row.style.borderLeftColor = color;
                if (here) row.Border(7, color);
                if (!reached) row.style.opacity = 0.62f;

                var icon = new Icon(UiTheme.LeagueIcon(l.Id), here ? 170 : 130);
                var col = new VisualElement().Col().Grow().Mar(0, 0, 0, 26);
                col.Add(Ui.Text(Names.League(l), here ? UiTheme.FontXl : UiTheme.FontL, null, true, TextAnchor.MiddleLeft));
                col.Add(new VisualElement().Row().Mar(8, 0, 0, 0).With(
                    new Icon(IconKind.Trophy, 48), Ui.Text(Fmt.Num(l.Min), UiTheme.FontM, UiTheme.Gold).Mar(0, 30, 0, 8),
                    Ui.Text(Loc.T("leagues.ai_level", l.AiLevel), UiTheme.FontS, UiTheme.TextDim)));
                if (l.Id == "olympe") col.Add(new VisualElement().Row().Mar(8, 0, 0, 0).With(new Icon(IconKind.Crown, 48), Ui.Text(Loc.T("leagues.crown"), UiTheme.FontS, UiTheme.Gold).Mar(0, 0, 0, 8)));
                if (here)
                {
                    var bar = new Bar(44, UiTheme.Gold, UiTheme.GoldBottom, UiTheme.FontXs).Mar(14, 0, 0, 0);
                    if (next != null) bar.Set((p.trophies - l.Min) / (float)(next.Min - l.Min), Fmt.Num(p.trophies) + " / " + Fmt.Num(next.Min));
                    else bar.Set(1f, Fmt.Num(p.trophies));
                    col.Add(bar);
                }
                row.With(icon, col);
                if (reached && !here) row.Add(new Icon(IconKind.Check, 80));
                if (!reached) row.Add(new Icon(IconKind.Lock, 80));
                _scroll.Add(row);
                if (i > 0) _scroll.Add(new VisualElement().W(14).H(50).SelfCenter().Bg(new Color(1, 1, 1, 0.35f)).Radius(7));
            }
        }
    }
}
