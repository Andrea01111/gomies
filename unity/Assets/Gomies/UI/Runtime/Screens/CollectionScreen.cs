using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Collection : deck de sorts (niveaux, amélioration) et apparence du Gomie (couleurs, accessoires).</summary>
    public sealed class CollectionScreen : MetaScreen
    {
        readonly ScrollView _scroll;
        readonly VisualElement _cards, _stage, _colors, _accs;

        public override VisualElement PreviewHost => _stage;

        public CollectionScreen(MetaUI app) : base(app)
        {
            _scroll = Ui.Scroll();
            Root.Add(_scroll);
            _scroll.Add(Ui.Title(Loc.T("collection.deck")).Mar(10, 0, 8, 10));
            _scroll.Add(Ui.Text(Loc.T("collection.deck_info", Loc.Pct(Mathf.RoundToInt(Catalog.LevelBonus * 100))),
                UiTheme.FontS, UiTheme.TextDim, true, TextAnchor.MiddleLeft).Mar(0, 0, 26, 10));
            _cards = new VisualElement().Row(Justify.SpaceBetween, Align.Stretch).Mar(0, 0, 40, 0);
            _scroll.Add(_cards);

            _scroll.Add(Ui.Title(Loc.T("collection.look")).Mar(10, 0, 10, 10));
            _stage = new VisualElement().H(560).Mar(0, 0, 10, 0).Tap(() => app.Preview?.Poke(), false);
            _scroll.Add(_stage);
            _scroll.Add(Ui.Text(Loc.T("collection.colors"), UiTheme.FontM, UiTheme.TextDim, true, TextAnchor.MiddleLeft).Mar(10, 0, 14, 10));
            _colors = new VisualElement().Row().Wrap();
            _scroll.Add(_colors);
            _scroll.Add(Ui.Text(Loc.T("collection.accessories"), UiTheme.FontM, UiTheme.TextDim, true, TextAnchor.MiddleLeft).Mar(30, 0, 14, 10));
            _accs = new VisualElement().Row().Wrap();
            _scroll.Add(_accs);
        }

        public override void Refresh(PlayerProfile p)
        {
            _cards.Clear();
            foreach (var c in Catalog.Cards) _cards.Add(CardTile(App, p, c));
            _colors.Clear();
            _accs.Clear();
            foreach (var s in Catalog.Skins)
                (s.Kind == SkinKind.Color ? _colors : _accs).Add(SkinTiles.Tile(App, p, s, 3));
        }

        public override void OnReselect() => _scroll.scrollOffset = Vector2.zero;

        public static VisualElement CardTile(MetaUI app, PlayerProfile p, CardDef card)
        {
            var st = p.Card(card.Id);
            int level = st?.level ?? 1;
            var cost = Rules.UpgradeCostFor(card, level);
            var tile = new VisualElement().Col(Justify.FlexStart, Align.Center).Grow().Mar(0, 8).Radius(34)
                .BgGrad(UiTheme.CardTop, UiTheme.CardBottom).Border(7, UiTheme.RarityColor(card.Rarity)).Pad(22, 8, 18, 8)
                .Tap(() => app.ShowPopup(new CardDetailPopup(app, card)));
            tile.style.minHeight = 330;
            tile.Add(new Icon(UiTheme.CardIcon(card.Id), 130));
            tile.Add(Ui.Text(Loc.T("common.level_short", level), UiTheme.FontS).Bg(new Color(0.15f, 0.15f, 0.3f, 0.8f)).Radius(26).Pad(2, 18).Mar(6, 0, 8, 0));
            var bar = new Bar(38, UiTheme.GreenTop, UiTheme.GreenBottom, UiTheme.FontXs).WPct(92).Mar(0, 0, 8, 0);
            if (cost != null)
            {
                int have = st?.count ?? 0;
                bar.Set(have / (float)cost.cards, Fmt.Num(have) + "/" + Fmt.Num(cost.cards));
                if (have < cost.cards) bar.SetColors(UiTheme.BlueTop, UiTheme.BlueBottom);
            }
            else bar.Set(1f, Loc.T("common.max"));
            tile.Add(bar);
            tile.Add(Ui.Text(Names.Card(card), UiTheme.FontS));

            if (MetaQuery.CanUpgrade(p, card))
            {
                var up = new VisualElement().Abs(null, -22, -18, null).Size(78, 78).Center().Radius(39).Bg(UiTheme.Green).Border(5, Color.white)
                    .With(new Icon(IconKind.ArrowUp, 44)).NoPick();
                tile.Add(up);
                Tween.Pulse(up, 0.08f, 6f);
            }
            return tile;
        }
    }

    /// <summary>Tuiles d'apparence (partagées entre Collection et Boutique).</summary>
    public static class SkinTiles
    {
        public static VisualElement Tile(MetaUI app, PlayerProfile p, SkinDef s, int perRow)
        {
            bool owned = p.skins.owned.Contains(s.Id);
            bool equipped = owned && (p.skins.color == s.Id || p.skins.acc == s.Id);
            var tile = new VisualElement().Col(Justify.Center, Align.Center).Radius(32).Bg(UiTheme.Slot).Pad(20, 8).Mar(8);
            tile.style.width = Length.Percent(100f / perRow - 3f);
            tile.style.minHeight = 250;
            if (equipped) tile.Border(7, UiTheme.Gold);

            if (s.Kind == SkinKind.Color)
            {
                var c = Palette.Hex(s.Hex);
                var sw = new VisualElement().Size(110, 110).Radius(55).Bg(IconArt.Darker(c, 0.75f)).Mar(0, 0, 12, 0);
                sw.Add(new VisualElement().Abs(0, 0, 0, 10).Radius(55).Bg(c));
                tile.Add(sw);
            }
            else tile.Add(new Icon(UiTheme.AccessoryIcon(s), 110).Mar(0, 0, 12, 0));

            tile.Add(Ui.Text(Names.Skin(s), UiTheme.FontS).Mar(0, 0, 8, 0));
            if (equipped) tile.Add(Ui.Text(Loc.T("skin.equipped"), UiTheme.FontS, UiTheme.Gold));
            else if (owned) tile.Add(Ui.Text(Loc.T("skin.equip"), UiTheme.FontS, UiTheme.Green));
            else if (s.Unlock != null) tile.Add(new VisualElement().Row(Justify.Center).With(new Icon(IconKind.Lock, 40).Mar(0, 8, 0, 0), Ui.Text(Names.SkinUnlock(s), UiTheme.FontXs, UiTheme.TextDim)));
            else tile.Add(Ui.Price(Fmt.Num(s.Price), UiTheme.CurrencyIcon(s.Currency), UiTheme.FontS));

            tile.Tap(() => OnTap(app, s));
            return tile;
        }

        static void OnTap(MetaUI app, SkinDef s)
        {
            var p = app.Profile;
            if (p.skins.owned.Contains(s.Id))
            {
                if (p.skins.color != s.Id && p.skins.acc != s.Id) app.Act(MetaActions.EquipSkin, new ActionArgs { skinId = s.Id });
                app.Preview?.Poke();
                return;
            }
            if (s.Unlock != null) { app.Toast(Loc.T("skin.unlocks_in", Names.SkinUnlock(s)), true); return; }
            app.ShowPopup(Popups.Confirm(app, Names.Skin(s), Loc.T(s.Currency == Currency.Gems ? "skin.buy_gems" : "skin.buy_gold", s.Price),
                Fmt.Num(s.Price), UiTheme.CurrencyIcon(s.Currency),
                () => app.Act(MetaActions.BuySkin, new ActionArgs { skinId = s.Id }, _ =>
                {
                    app.Toast(Loc.T("skin.unlocked", Names.Skin(s)));
                    Accessibility.Haptic();
                    app.Act(MetaActions.EquipSkin, new ActionArgs { skinId = s.Id });
                })));
        }
    }
}
