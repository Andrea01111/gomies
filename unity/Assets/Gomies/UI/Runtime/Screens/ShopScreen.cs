using Gomies.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Boutique FICTIVE (démo, aucun paiement) : offres du jour, coffres, or, gemmes, apparences.</summary>
    public sealed class ShopScreen : MetaScreen
    {
        readonly ScrollView _scroll;
        readonly VisualElement _daily, _chests, _gold, _gems, _skins, _skinsTitle;
        readonly Label _renew;

        public ShopScreen(MetaUI app) : base(app)
        {
            _scroll = Ui.Scroll();
            Root.Add(_scroll);

            var notice = Ui.Text("Boutique fictive · aperçu du test fermé · aucun paiement réel", UiTheme.FontS)
                .Bg(new Color(1f, 0.9f, 0.4f, 0.22f)).Border(4, new Color(1f, 0.85f, 0.3f, 0.8f)).Radius(30).Pad(16, 24).Mar(0, 0, 30, 0);
            _scroll.Add(notice);

            var head = new VisualElement().Row(Justify.SpaceBetween).Mar(0, 10, 16, 10);
            _renew = Ui.Text("", UiTheme.FontS, UiTheme.TextDim);
            head.With(Ui.Title("Offres du jour"), _renew);
            _scroll.Add(head);
            _daily = new VisualElement().Row().Wrap().Mar(0, 0, 30, 0);
            _scroll.Add(_daily);

            _scroll.Add(Ui.Title("Coffres").Mar(10, 0, 16, 10));
            _chests = new VisualElement().Row().Wrap().Mar(0, 0, 30, 0);
            _scroll.Add(_chests);

            _scroll.Add(Ui.Title("Or").Mar(10, 0, 16, 10));
            _gold = new VisualElement().Row().Wrap().Mar(0, 0, 30, 0);
            _scroll.Add(_gold);

            _scroll.Add(Ui.Title("Gemmes").Mar(10, 0, 16, 10));
            _gems = new VisualElement().Row().Wrap().Mar(0, 0, 30, 0);
            _scroll.Add(_gems);

            _skinsTitle = Ui.Title("Apparence").Mar(10, 0, 16, 10);
            _scroll.Add(_skinsTitle);
            _skins = new VisualElement().Row().Wrap();
            _scroll.Add(_skins);
        }

        static VisualElement Tile(Color border, float widthPct = 47f)
        {
            var t = new VisualElement().Col(Justify.Center, Align.Center).Radius(36).BgGrad(UiTheme.CardTop, UiTheme.CardBottom)
                .Border(7, border).Pad(26, 12, 26, 12).Mar(10);
            t.style.width = Length.Percent(widthPct);
            t.style.minHeight = 300;
            return t;
        }

        public override void Refresh(PlayerProfile p)
        {
            // ---- offres du jour (cartes)
            _daily.Clear();
            for (int i = 0; i < p.shop.offers.Count; i++)
            {
                var o = p.shop.offers[i];
                var card = Rules.CardById(o.cardId);
                if (card == null) continue;
                int index = i;
                var t = Tile(UiTheme.RarityColor(card.Rarity));
                t.Add(new Icon(UiTheme.CardIcon(card.Id), 130));
                t.Add(Ui.Text(card.Name + " ×" + o.qty, UiTheme.FontM).Mar(12, 0, 12, 0));
                if (o.bought)
                {
                    t.Add(new VisualElement().Row(Justify.Center).With(new Icon(IconKind.Check, 50), Ui.Text("Acheté", UiTheme.FontS, UiTheme.TextDim).Mar(0, 0, 0, 8)));
                    t.style.opacity = 0.6f;
                }
                else if (o.price == 0)
                {
                    t.Add(Ui.Price("GRATUIT", IconKind.None, UiTheme.FontS));
                    Tween.Pulse(t, 0.03f, 4f);
                    t.Tap(() => App.Act(MetaActions.BuyDaily, new ActionArgs { index = index }, _ => App.Toast("Cadeau du jour récupéré !")));
                }
                else
                {
                    t.Add(Ui.Price(Fmt.Num(o.price), IconKind.Coin, UiTheme.FontS));
                    t.Tap(() => App.ShowPopup(Popups.Confirm(App, card.Name + " ×" + o.qty, "Acheter ces cartes pour " + Fmt.Num(o.price) + " or ?",
                        Fmt.Num(o.price), IconKind.Coin, () => App.Act(MetaActions.BuyDaily, new ActionArgs { index = index }, _ => App.Toast("Cartes ajoutées à ta collection !")))));
                }
                _daily.Add(t);
            }

            // ---- coffres
            _chests.Clear();
            foreach (var c in Catalog.ShopChests)
            {
                var def = Catalog.Chests[c.Chest];
                var offer = c;
                var t = Tile(UiTheme.ChestColor(def.Id));
                t.Add(new Icon(IconKind.Chest, 170, UiTheme.ChestColor(def.Id)));
                t.Add(Ui.Text(def.Name, UiTheme.FontM).Mar(10, 0, 6, 0));
                t.Add(Ui.Text("×" + def.Cards + " cartes", UiTheme.FontXs, UiTheme.TextDim).Mar(0, 0, 10, 0));
                t.Add(Ui.Price(Fmt.Num(c.Price), UiTheme.CurrencyIcon(c.Currency), UiTheme.FontS));
                t.Tap(() => App.ShowPopup(Popups.Confirm(App, def.Name, "Ouvrir ce coffre tout de suite pour " + offer.Price + " gemmes ?",
                    Fmt.Num(offer.Price), IconKind.Gem,
                    () => App.Act(MetaActions.BuyOffer, new ActionArgs { offerId = offer.Id }, res => App.ShowPopup(new ChestReveal(App, res.chest, res.loot))))));
                _chests.Add(t);
            }

            // ---- or
            _gold.Clear();
            foreach (var g in Catalog.ShopGold)
            {
                var offer = g;
                var t = Tile(UiTheme.Gold);
                var coins = new VisualElement().Size(190, 150);
                coins.Add(new Icon(IconKind.Coin, 110).Abs(10, 30));
                coins.Add(new Icon(IconKind.Coin, 110).Abs(70, 0));
                if (g.Qty >= 10000) coins.Add(new Icon(IconKind.Coin, 100).Abs(50, 48));
                t.Add(coins);
                t.Add(Ui.Text(Fmt.Num(g.Qty), UiTheme.FontL, UiTheme.Gold).Mar(8, 0, 10, 0));
                t.Add(Ui.Price(Fmt.Num(g.Price), IconKind.Gem, UiTheme.FontS));
                t.Tap(() => App.ShowPopup(Popups.Confirm(App, Fmt.Num(offer.Qty) + " or", "Échanger " + offer.Price + " gemmes contre " + Fmt.Num(offer.Qty) + " or ?",
                    Fmt.Num(offer.Price), IconKind.Gem, () => App.Act(MetaActions.BuyOffer, new ActionArgs { offerId = offer.Id }))));
                _gold.Add(t);
            }

            // ---- gemmes (achat fictif : crédité gratuitement en démo)
            _gems.Clear();
            foreach (var g in Catalog.ShopGems)
            {
                var offer = g;
                var t = Tile(UiTheme.Blue, 30.5f);
                t.style.minHeight = 280;
                t.Add(new Icon(IconKind.Gem, 120));
                t.Add(Ui.Text(Fmt.Num(g.Qty), UiTheme.FontL).Mar(6, 0, 8, 0));
                t.Add(Ui.Text(g.Label, UiTheme.FontXs, UiTheme.TextDim));
                t.Add(Ui.Text("démo : gratuit", UiTheme.FontXs, UiTheme.Green));
                t.Tap(() => App.Act(MetaActions.BuyOffer, new ActionArgs { offerId = offer.Id }, _ => App.Toast("Achat fictif : +" + offer.Qty + " gemmes")));
                _gems.Add(t);
            }

            // ---- apparences à acheter
            _skins.Clear();
            int n = 0;
            foreach (var s in Catalog.Skins)
            {
                if (s.Unlock != null || s.Price == 0 || p.skins.owned.Contains(s.Id)) continue;
                _skins.Add(SkinTiles.Tile(App, p, s, 2));
                n++;
            }
            _skinsTitle.Show(n > 0);
            Tick(Fmt.NowMs());
        }

        public override void Tick(long now)
        {
            _renew.text = "renouvelées dans " + Fmt.Duration(Fmt.MsToUtcMidnight(now));
        }

        public override void OnReselect() => _scroll.scrollOffset = Vector2.zero;
    }
}
