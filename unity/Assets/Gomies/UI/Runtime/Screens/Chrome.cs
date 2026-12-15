using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Lectures dérivées du profil pour l'affichage (pastilles, états des boutons).</summary>
    public static class MetaQuery
    {
        public static bool CanUpgrade(PlayerProfile p, CardDef card)
        {
            var st = p.Card(card.Id);
            if (st == null) return false;
            var cost = Rules.UpgradeCostFor(card, st.level);
            return cost != null && st.count >= cost.cards && p.gold >= cost.gold;
        }

        public static int Upgradable(PlayerProfile p)
        {
            int n = 0;
            foreach (var c in Catalog.Cards) if (CanUpgrade(p, c)) n++;
            return n;
        }

        public static int ChestsToAct(PlayerProfile p, long now)
        {
            int n = now >= p.freeChestAt ? 1 : 0;
            foreach (var s in p.chests) if (Rules.ChestState(s, now) == Rules.ChestStateKind.Ready) n++;
            return n;
        }

        public static bool FreeShopGift(PlayerProfile p)
        {
            foreach (var o in p.shop.offers) if (o.price == 0 && !o.bought) return true;
            return false;
        }

        public static bool AnyUnlocking(PlayerProfile p, long now)
        {
            foreach (var s in p.chests) if (Rules.ChestState(s, now) == Rules.ChestStateKind.Unlocking) return true;
            return false;
        }
    }

    /// <summary>Barre du haut : niveau (hexagone + XP), pseudo, trophées, or, gemmes.</summary>
    public sealed class TopBar
    {
        public VisualElement Root { get; }
        readonly Label _level, _name, _trophies, _gold, _gems;
        readonly Bar _xp;
        int _shownGold = -1, _shownGems = -1;

        public TopBar(MetaUI app)
        {
            Root = new VisualElement().Row().H(UiTheme.TopBarHeight).NoShrink().Bg(UiTheme.TopBar).Lip(8, UiTheme.TopBarDeep).Pad(0, 30, 0, 30);

            var lvl = new VisualElement().Size(130, 150).Col(Justify.Center, Align.Center).Tap(() => app.SelectTab(MetaUI.TabProfile));
            var hex = new VisualElement().Size(120, 120).Center().With(new Icon(IconKind.Hex, 120).Fill());
            _level = Ui.Text("1", UiTheme.FontL);
            hex.Add(_level);
            _xp = new Bar(16, UiTheme.GreenTop, UiTheme.GreenBottom).W(110).Mar(4, 0, 0, 0);
            lvl.With(hex, _xp);

            var who = new VisualElement().Col(Justify.Center, Align.FlexStart).Grow().Mar(0, 10, 0, 18);
            _name = Ui.Text("…", UiTheme.FontL, null, true, TextAnchor.MiddleLeft);
            _name.style.whiteSpace = WhiteSpace.NoWrap;
            _name.style.overflow = Overflow.Hidden;
            _name.style.textOverflow = TextOverflow.Ellipsis;
            var tro = new VisualElement().Row().With(new Icon(IconKind.Trophy, 44));
            _trophies = Ui.Text("0", UiTheme.FontS, UiTheme.Gold).Mar(0, 0, 0, 8);
            tro.Add(_trophies);
            who.With(_name, tro);
            who.Tap(() => app.SelectTab(MetaUI.TabProfile), false);

            var gold = Ui.Pill(IconKind.Coin, "0", out _gold).Mar(0, 14, 0, 0).Tap(() => app.SelectTab(MetaUI.TabShop));
            var gems = Ui.Pill(IconKind.Gem, "0", out _gems).Tap(() => app.SelectTab(MetaUI.TabShop));
            _gold.style.minWidth = 110;
            _gems.style.minWidth = 90;

            Root.With(lvl, who, gold, gems);
        }

        public void Refresh(PlayerProfile p)
        {
            _level.text = p.level.ToString();
            _name.text = p.name;
            _trophies.text = Fmt.Num(p.trophies);
            int need = Catalog.XpForLevel(p.level);
            _xp.Set(p.level >= Catalog.MaxAccountLevel ? 1f : p.xp / (float)need);

            Animate(_gold, ref _shownGold, p.gold);
            Animate(_gems, ref _shownGems, p.gems);
        }

        static void Animate(Label l, ref int shown, int value)
        {
            if (shown < 0 || shown == value) l.text = Fmt.Num(value);
            else
            {
                Tween.Count(l, shown, value, 0.6f, Fmt.Num);
                if (value > shown) Tween.Pop(l, 0f, 0.3f);
            }
            shown = value;
        }
    }

    /// <summary>Barre d'onglets du bas (5 onglets, l'actif est surélevé).</summary>
    public sealed class NavBar
    {
        public VisualElement Root { get; }
        readonly VisualElement[] _tabs = new VisualElement[5];
        readonly Icon[] _icons = new Icon[5];
        readonly Label[] _labels = new Label[5];
        readonly Label[] _badges = new Label[5];

        static readonly string[] Keys = { "nav.shop", "nav.collection", "nav.home", "nav.quests", "nav.profile" };
        static readonly IconKind[] Icons = { IconKind.Shop, IconKind.Cards, IconKind.Swords, IconKind.Quest, IconKind.Person };

        public NavBar(MetaUI app)
        {
            Root = new VisualElement().Row(Justify.SpaceAround, Align.FlexEnd).H(UiTheme.NavHeight).NoShrink().Bg(UiTheme.Nav).Pad(0, 12, 10, 12);
            for (int i = 0; i < 5; i++)
            {
                int index = i;
                var tab = new VisualElement().Grow().Col(Justify.Center, Align.Center).H(UiTheme.NavHeight - 20).Radius(36).Mar(0, 6);
                _icons[i] = new Icon(Icons[i], 92);
                _labels[i] = Ui.Text(Loc.T(Keys[i]), UiTheme.FontXs, UiTheme.TextDim);
                var iconWrap = new VisualElement().With(_icons[i]);
                _badges[i] = Ui.Badge(iconWrap, 48);
                tab.With(iconWrap, _labels[i]);
                tab.Tap(() => app.SelectTab(index));
                _tabs[i] = tab;
                Root.Add(tab);
            }
        }

        public void SetActive(int index)
        {
            for (int i = 0; i < 5; i++)
            {
                bool on = i == index;
                _tabs[i].style.backgroundColor = on ? UiTheme.NavActive : Color.clear;
                _tabs[i].style.translate = new Translate(0, on ? -18 : 0, 0);
                _tabs[i].style.flexGrow = on ? 1.35f : 1f;
                _icons[i].style.width = _icons[i].style.height = on ? 112 : 92;
                _labels[i].style.color = on ? UiTheme.Text : UiTheme.TextDim;
                _labels[i].style.fontSize = (on ? UiTheme.FontS : UiTheme.FontXs) * UiTheme.TextScale;
            }
        }

        public void Refresh(PlayerProfile p)
        {
            long now = Fmt.NowMs();
            Ui.SetBadge(_badges[MetaUI.TabShop], MetaQuery.FreeShopGift(p) ? 1 : 0);
            Ui.SetBadge(_badges[MetaUI.TabCollection], MetaQuery.Upgradable(p));
            Ui.SetBadge(_badges[MetaUI.TabHome], MetaQuery.ChestsToAct(p, now));
            Ui.SetBadge(_badges[MetaUI.TabQuests], Quests.Claimable(p));
        }
    }
}
