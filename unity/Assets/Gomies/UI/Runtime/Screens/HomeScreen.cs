using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Accueil (onglet Combat) : ligue, Gomie en 3D, COMBAT, duel IA / entraînement, coffre gratuit, 4 emplacements de coffres.</summary>
    public sealed class HomeScreen : MetaScreen
    {
        readonly VisualElement _league, _stage, _free, _slotsRow;
        readonly Icon _leagueIcon;
        readonly Label _leagueName, _leagueNext, _aiLevel;
        readonly Bar _leagueBar;
        readonly ChestSlotView[] _slots = new ChestSlotView[Catalog.ChestSlots];
        IVisualElementScheduledItem _freePulse;

        public override VisualElement PreviewHost => _stage;

        public HomeScreen(MetaUI app) : base(app)
        {
            Root.Col().Pad(30, UiTheme.Margin, 24, UiTheme.Margin);

            // ---- bannière de ligue
            _league = Ui.Panel().Row().Border(6, UiTheme.Green).Pad(20, 30).NoShrink().Tap(() => app.OpenPage(new LeaguesPage(app)));
            _leagueIcon = new Icon(IconKind.Candy, 130);
            var col = new VisualElement().Col().Grow().Mar(0, 0, 0, 26);
            _leagueName = Ui.Text("", UiTheme.FontL, null, true, TextAnchor.MiddleLeft);
            _leagueBar = new Bar(40, UiTheme.Gold, UiTheme.GoldBottom, UiTheme.FontXs).Mar(10, 0, 8, 0);
            _leagueNext = Ui.Text("", UiTheme.FontS, UiTheme.TextDim, true, TextAnchor.MiddleLeft);
            col.With(_leagueName, _leagueBar, _leagueNext);
            _league.With(_leagueIcon, col);

            // ---- scène 3D (aperçu du Gomie équipé)
            _stage = new VisualElement().Grow().Mar(10, 0).Tap(() => app.Preview?.Poke(), false);
            _stage.style.minHeight = 380;

            // ---- COMBAT
            var fight = Ui.GoldButton(Loc.T("home.fight"), app.StartMatch, UiTheme.FontXl * 1.15f, IconKind.Swords).WPct(74).SelfCenter().NoShrink();
            fight.style.paddingTop = 30; fight.style.paddingBottom = 30;
            _aiLevel = Ui.Text("", UiTheme.FontS, UiTheme.TextDim).Mar(14, 0, 10, 0);

            // ---- modes amicaux : duel contre l'IA, entraînement
            var modes = new VisualElement().Row(Justify.Center).NoShrink().Mar(18, 0, 0, 0);
            modes.With(
                Ui.BlueButton(Loc.T("home.duel"), () => app.ShowPopup(new DuelPopup(app)), UiTheme.FontM, IconKind.Bolt).Mar(0, 14, 0, 0),
                Ui.GreyButton(Loc.T("home.training"), () => app.ShowPopup(new TrainingPopup(app)), UiTheme.FontM, IconKind.Coral).Mar(0, 0, 0, 14));

            // ---- coffre gratuit
            _free = Ui.GreenButton(Loc.T("home.free_chest"), ClaimFree, UiTheme.FontM, IconKind.Gift).WPct(60).SelfCenter().NoShrink().Mar(6, 0, 22, 0);

            // ---- emplacements
            _slotsRow = new VisualElement().Row(Justify.SpaceBetween, Align.Stretch).H(310).NoShrink();
            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i] = new ChestSlotView(app, i);
                _slotsRow.Add(_slots[i].Root);
            }

            Root.With(_league, _stage, fight, modes, _aiLevel, _free, _slotsRow);
            Tween.Pulse(fight, 0.025f, 3f);
        }

        void ClaimFree()
        {
            var p = App.Profile;
            long now = Fmt.NowMs();
            if (now < p.freeChestAt)
            {
                App.Toast(Loc.T("home.next_free_in", Fmt.Duration(p.freeChestAt - now)));
                return;
            }
            App.Act(MetaActions.ClaimFree, null, res => App.ShowPopup(new ChestReveal(App, res.chest, res.loot)));
        }

        public override void Refresh(PlayerProfile p)
        {
            var league = Rules.LeagueFor(p.trophies);
            var next = Rules.NextLeague(p.trophies);
            var lc = UiTheme.LeagueColor(league);
            _league.Border(6, lc);
            _leagueIcon.Set(UiTheme.LeagueIcon(league.Id));
            _leagueName.text = Names.League(league);
            if (next != null)
            {
                float t = (p.trophies - league.Min) / (float)(next.Min - league.Min);
                _leagueBar.Set(t, Fmt.Num(p.trophies) + " / " + Fmt.Num(next.Min));
                _leagueNext.text = Loc.T("home.next_league", Names.League(next));
            }
            else
            {
                _leagueBar.Set(1f, Fmt.Num(p.trophies));
                _leagueNext.text = Loc.T("home.max_league");
            }
            _aiLevel.text = Loc.T("home.ai_info", league.AiLevel, Loc.Pct(Mathf.RoundToInt(Catalog.LevelBonus * 100)));
            Tick(Fmt.NowMs());
        }

        public override void Tick(long now)
        {
            var p = App.Profile;
            if (p == null) return;
            bool freeReady = now >= p.freeChestAt;
            Ui.SetButtonText(_free, freeReady ? Loc.T("home.free_chest") : Loc.T("home.free_chest_in", Fmt.Duration(p.freeChestAt - now)));
            _free.style.opacity = freeReady ? 1f : 0.65f;
            if (freeReady && _freePulse == null) _freePulse = Tween.Pulse(_free, 0.04f, 5f);
            else if (!freeReady && _freePulse != null) { _freePulse.Pause(); _freePulse = null; _free.style.scale = new Scale(Vector3.one); }
            foreach (var s in _slots) s.Refresh(p, now);
        }
    }

    /// <summary>Un emplacement de coffre : vide, verrouillé, en ouverture (compte à rebours) ou prêt.</summary>
    public sealed class ChestSlotView
    {
        public VisualElement Root { get; }
        readonly MetaUI _app;
        readonly int _index;
        readonly Icon _icon;
        readonly Label _top, _bottom;
        readonly VisualElement _gems;
        readonly Label _gemsLabel;
        Rules.ChestStateKind _state = (Rules.ChestStateKind)(-1);
        string _type;
        IVisualElementScheduledItem _pulse;

        public ChestSlotView(MetaUI app, int index)
        {
            _app = app;
            _index = index;
            Root = new VisualElement().Grow().Col(Justify.Center, Align.Center).Mar(0, 8).Radius(34).Bg(UiTheme.Slot).Pad(14, 6).Tap(OnTap);
            _top = Ui.Text("", UiTheme.FontXs);
            _icon = new Icon(IconKind.Chest, 130);
            _bottom = Ui.Text("", UiTheme.FontS);
            _gems = Ui.Pill(IconKind.Gem, "0", out _gemsLabel, UiTheme.FontXs).Mar(6, 0, 0, 0);
            Root.With(_top, _icon, _bottom, _gems);
        }

        public void Refresh(PlayerProfile p, long now)
        {
            var slot = p.chests[_index];
            var state = Rules.ChestState(slot, now);
            if (state != _state || slot.type != _type)
            {
                _state = state;
                _type = slot.type;
                Restyle(slot);
            }
            if (state == Rules.ChestStateKind.Unlocking)
            {
                long left = slot.unlockAt - now;
                _top.text = Fmt.Duration(left);
                _gemsLabel.text = Rules.GemsToOpen(left).ToString();
            }
        }

        void Restyle(ChestSlot slot)
        {
            _pulse?.Pause();
            _pulse = null;
            Root.style.scale = new Scale(Vector3.one);
            Root.Border(0, Color.clear);
            _gems.Show(false);
            bool empty = _state == Rules.ChestStateKind.Empty;
            _icon.Show(!empty);
            Root.style.opacity = 1f;

            switch (_state)
            {
                case Rules.ChestStateKind.Empty:
                    Root.Bg(new Color(0.45f, 0.36f, 0.75f, 0.35f));
                    _top.text = "";
                    _bottom.text = Loc.T("slot.empty");
                    _bottom.style.color = UiTheme.TextDim;
                    break;
                case Rules.ChestStateKind.Locked:
                    Root.Bg(UiTheme.Slot).Border(6, UiTheme.GoldBottom);
                    _icon.Set(IconKind.Chest, UiTheme.ChestColor(slot.type));
                    _top.text = Fmt.Duration(Rules.ChestDurationMs(slot.type));
                    _bottom.text = Loc.T("slot.unlock");
                    _bottom.style.color = UiTheme.Text;
                    break;
                case Rules.ChestStateKind.Unlocking:
                    Root.Bg(UiTheme.PanelDark).Border(6, UiTheme.Blue);
                    _icon.Set(IconKind.Chest, UiTheme.ChestColor(slot.type));
                    _bottom.text = Loc.T("slot.open");
                    _bottom.style.color = UiTheme.Text;
                    _gems.Show(true);
                    break;
                case Rules.ChestStateKind.Ready:
                    Root.BgGrad(UiTheme.GreenTop, UiTheme.GreenBottom).Border(6, Color.white);
                    _icon.Set(IconKind.Chest, UiTheme.ChestColor(slot.type));
                    _top.text = Loc.T("slot.ready");
                    _bottom.text = Loc.T("slot.open_now");
                    _bottom.style.color = UiTheme.Text;
                    _pulse = Tween.Pulse(Root, 0.045f, 5f);
                    break;
            }
            if (_state != Rules.ChestStateKind.Ready) Root.style.backgroundImage = StyleKeyword.None;
        }

        void OnTap()
        {
            var p = _app.Profile;
            long now = Fmt.NowMs();
            var slot = p.chests[_index];
            switch (Rules.ChestState(slot, now))
            {
                case Rules.ChestStateKind.Empty:
                    _app.Toast(Loc.T("slot.win_to_get"));
                    break;
                case Rules.ChestStateKind.Ready:
                    Open(false);
                    break;
                default:
                    _app.ShowPopup(new ChestInfoPopup(_app, _index));
                    break;
            }
        }

        void Open(bool pay)
        {
            _app.Act(MetaActions.OpenChest, new ActionArgs { slot = _index, pay = pay },
                res => _app.ShowPopup(new ChestReveal(_app, res.chest, res.loot)));
        }
    }
}
