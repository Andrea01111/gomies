using System;
using System.Collections.Generic;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Fenêtres simples (confirmation, pseudo, niveau, ligue, duel de démonstration).</summary>
    public static class Popups
    {
        static Label Para(string text, float size = UiTheme.FontM, Color? color = null) =>
            Ui.Text(text, size, color ?? UiTheme.Text).Mar(0, 0, 24, 0);

        public static Popup Confirm(MetaUI app, string title, string message, string yes, IconKind priceIcon, Action onYes)
        {
            var p = new Popup(app, title);
            p.Body.Add(Para(message));
            var row = new VisualElement().Row(Justify.Center).Mar(16, 0, 0, 0);
            row.With(Ui.GreyButton(Loc.T("common.cancel"), p.Close, UiTheme.FontM).Mar(0, 20, 0, 0),
                     Ui.GreenButton(yes, () => { p.Close(); onYes(); }, UiTheme.FontM, priceIcon));
            p.Body.Add(row);
            return p;
        }

        public static Popup Rename(MetaUI app)
        {
            var p = new Popup(app, Loc.T("rename.title"));
            var field = new TextField { value = app.Profile.name, maxLength = 16 };
            field.style.fontSize = UiTheme.FontL * UiTheme.TextScale;
            field.style.width = Length.Percent(100);
            field.style.height = 120;
            field.style.marginBottom = 30;
            p.Body.With(Para(Loc.T("rename.hint"), UiTheme.FontS, UiTheme.TextDim), field,
                Ui.GreenButton(Loc.T("rename.ok"), () => app.Act(MetaActions.Rename, new ActionArgs { name = field.value }, _ => p.Close())));
            return p;
        }

        public static Popup LevelUp(MetaUI app, MetaEvent ev)
        {
            var p = new Popup(app, Loc.T("levelup.title"), UiTheme.Green);
            Accessibility.Haptic();
            var hex = new VisualElement().Size(260, 260).Center().With(new Icon(IconKind.Hex, 260).Fill(), Ui.Text(ev.level.ToString(), UiTheme.FontTitle));
            p.Body.With(hex.Mar(0, 0, 20, 0), Para(Loc.T("levelup.msg", ev.level)));
            var row = new VisualElement().Row(Justify.Center).Mar(0, 0, 30, 0);
            if (ev.rewardGold > 0) row.Add(Reward(IconKind.Coin, "+" + Fmt.Num(ev.rewardGold)));
            if (ev.rewardGems > 0) row.Add(Reward(IconKind.Gem, "+" + Fmt.Num(ev.rewardGems)));
            p.Body.With(row, Ui.GoldButton(Loc.T("common.great"), p.Close));
            p.Body.schedule.Execute(() => Tween.Pop(hex)).StartingIn(80);
            return p;
        }

        public static Popup NewLeague(MetaUI app, LeagueDef league)
        {
            var color = UiTheme.LeagueColor(league);
            var p = new Popup(app, Loc.T("league.new_title"), color);
            Accessibility.Haptic();
            var icon = new Icon(UiTheme.LeagueIcon(league.Id), 280);
            p.Body.With(icon.Mar(0, 0, 16, 0), Ui.Text(Names.League(league), UiTheme.FontXl).Mar(0, 0, 16, 0),
                Para(Loc.T("league.new_ai", league.AiLevel), UiTheme.FontM, UiTheme.TextDim));
            if (league.Id == "olympe") p.Body.Add(Para(Loc.T("league.crown_unlocked"), UiTheme.FontM, UiTheme.Gold));
            p.Body.Add(Ui.GoldButton(Loc.T("league.go"), p.Close));
            p.Body.schedule.Execute(() => Tween.Pop(icon)).StartingIn(80);
            return p;
        }

        public static VisualElement Reward(IconKind icon, string text, Color? color = null)
        {
            var box = new VisualElement().Col(Justify.Center, Align.Center).Size(210, 200).Radius(30).Bg(UiTheme.PanelDark).Border(5, UiTheme.GoldBottom).Mar(0, 10);
            box.With(new Icon(icon, 96), Ui.Text(text, UiTheme.FontL, color ?? UiTheme.Text));
            return box;
        }

        /// <summary>
        /// Sans flux de match (IMatchLauncher) : simule un résultat pour tester toute la boucle
        /// méta (récompenses, coffres, trophées, quêtes, écran de fin).
        /// </summary>
        public static Popup DemoMatch(MetaUI app)
        {
            var p = new Popup(app, Loc.T("demo.title"), UiTheme.Pink);
            p.Body.Add(Para(Loc.T("demo.msg"), UiTheme.FontM, UiTheme.TextDim));
            var row = new VisualElement().Row(Justify.Center);
            row.With(Ui.GreenButton(Loc.T("result.win"), () => { p.Close(); GameEvents.RaiseMatchEnded(Simulate(true)); }, UiTheme.FontM, IconKind.Trophy).Mar(0, 20, 0, 0),
                     Ui.GreyButton(Loc.T("result.loss"), () => { p.Close(); GameEvents.RaiseMatchEnded(Simulate(false)); }, UiTheme.FontM));
            p.Body.Add(row);
            return p;
        }

        static MatchResult Simulate(bool win)
        {
            var r = new System.Random();
            int best = win ? r.Next(3, Tiers.Count) : r.Next(1, 5);
            var res = new MatchResult
            {
                win = win,
                reason = win && best == Tiers.FinalTier ? "GOMYSSAH" : "time",
                stats = new MatchStats
                {
                    fusions = r.Next(4, 16), perfects = r.Next(0, 4), kills = r.Next(0, 7),
                    dmg = r.Next(40, 400), best = best, drops = r.Next(10, 20),
                },
            };
            int a = r.Next(20, 90), b = r.Next(10, 80);
            res.scoreYou = win ? Mathf.Max(a, b + 5) : Mathf.Min(a, b);
            res.scoreAi = win ? Mathf.Min(a, b) : Mathf.Max(a, b + 5);
            return res;
        }
    }

    /// <summary>Détail d'un coffre fermé : contenu possible, déverrouillage ou ouverture immédiate en gemmes.</summary>
    public sealed class ChestInfoPopup : Popup
    {
        readonly int _slot;
        readonly VisualElement _buttons;
        VisualElement _payBtn;

        public ChestInfoPopup(MetaUI app, int slot) : base(app, Names.Chest(app.Profile.chests[slot].type), UiTheme.ChestColor(app.Profile.chests[slot].type))
        {
            _slot = slot;
            var def = Catalog.Chests[app.Profile.chests[slot].type];
            var icon = new Icon(IconKind.Chest, 300, UiTheme.ChestColor(def.Id));
            Body.Add(icon.Mar(0, 0, 20, 0));

            var grid = new VisualElement().Row(Justify.Center).Wrap().Mar(0, 0, 24, 0);
            grid.Add(Popups.Reward(IconKind.Coin, Fmt.Num(def.GoldMin) + "–" + Fmt.Num(def.GoldMax)));
            grid.Add(Popups.Reward(IconKind.Cards, "×" + def.Cards));
            if (def.GemsMax > 0) grid.Add(Popups.Reward(IconKind.Gem, def.GemsMin + "–" + def.GemsMax));
            Body.Add(grid);
            Body.Add(Ui.Text(Loc.T("chest.duration", Fmt.Duration(Rules.ChestDurationMs(def.Id))), UiTheme.FontS, UiTheme.TextDim).Mar(0, 0, 24, 0));
            _buttons = new VisualElement().Row(Justify.Center);
            Body.Add(_buttons);
            Build(Fmt.NowMs());
            Tween.Pulse(icon, 0.03f, 3f);
        }

        void Build(long now)
        {
            _buttons.Clear();
            var p = App.Profile;
            var s = p.chests[_slot];
            var state = Rules.ChestState(s, now);
            if (state == Rules.ChestStateKind.Locked && !MetaQuery.AnyUnlocking(p, now))
                _buttons.Add(Ui.BlueButton(Loc.T("slot.unlock"), () => App.Act(MetaActions.StartUnlock, new ActionArgs { slot = _slot }, _ => Close()), UiTheme.FontM).Mar(0, 20, 0, 0));
            if (state == Rules.ChestStateKind.Locked || state == Rules.ChestStateKind.Unlocking)
            {
                _payBtn = Ui.GreenButton(Loc.T("chest.open_for", Cost(now)), Pay, UiTheme.FontM, IconKind.Gem);
                _buttons.Add(_payBtn);
            }
            else Close();
        }

        int Cost(long now)
        {
            var s = App.Profile.chests[_slot];
            long left = s.unlockAt < 0 ? Rules.ChestDurationMs(s.type) : s.unlockAt - now;
            return Rules.GemsToOpen(left);
        }

        void Pay()
        {
            App.Act(MetaActions.OpenChest, new ActionArgs { slot = _slot, pay = true }, res =>
            {
                Close();
                App.ShowPopup(new ChestReveal(App, res.chest, res.loot));
            });
        }

        public override void Tick(long now)
        {
            var s = App.Profile.chests[_slot];
            if (Rules.ChestState(s, now) == Rules.ChestStateKind.Ready) { Close(); return; }
            if (_payBtn != null) Ui.SetButtonText(_payBtn, Loc.T("chest.open_for", Cost(now)));
        }
    }

    /// <summary>
    /// Ouverture de coffre façon jeu mobile : le coffre tremble, un tap l'ouvre, puis chaque
    /// récompense apparaît une par une (tap pour la suivante), enfin un récapitulatif.
    /// </summary>
    public sealed class ChestReveal : Popup
    {
        readonly string _chest;
        readonly List<(IconKind icon, Color tint, string title, string qty, CardDef card)> _items = new List<(IconKind, Color, string, string, CardDef)>();
        int _step = -1;
        readonly VisualElement _stage;
        readonly Label _hint;

        public ChestReveal(MetaUI app, string chest, Loot loot) : base(app, null, null, false)
        {
            _chest = string.IsNullOrEmpty(chest) ? "wood" : chest;
            Card.style.backgroundColor = Color.clear;
            Card.Border(0, Color.clear);
            Root.style.backgroundColor = new Color(0.08f, 0.05f, 0.2f, 0.9f);

            if (loot != null)
            {
                if (loot.gold > 0) _items.Add((IconKind.Coin, Color.white, Loc.T("common.gold"), "+" + Fmt.Num(loot.gold), null));
                if (loot.gems > 0) _items.Add((IconKind.Gem, Color.white, Loc.T("common.gems"), "+" + Fmt.Num(loot.gems), null));
                foreach (var kv in loot.cards)
                {
                    var def = Rules.CardById(kv.Key);
                    if (def != null) _items.Add((UiTheme.CardIcon(def.Id), Color.white, Names.Card(def), "×" + Fmt.Num(kv.Value), def));
                }
            }

            _stage = new VisualElement().Col(Justify.Center, Align.Center).MinH(900);
            _hint = Ui.Text(Loc.T("reveal.tap_open"), UiTheme.FontM, UiTheme.TextDim).Mar(30, 0, 0, 0);
            Body.With(_stage, _hint);
            Root.Tap(Next, false);
            ShowChest();
        }

        void ShowChest()
        {
            _stage.Clear();
            var name = Names.Chest(_chest);
            var icon = new Icon(IconKind.Chest, 460, UiTheme.ChestColor(_chest));
            _stage.With(Ui.Text(name, UiTheme.FontXl).Mar(0, 0, 30, 0), icon);
            Tween.Pop(icon, 0.05f, 0.45f);
            icon.schedule.Execute(() => Tween.Shake(icon, 18f, 0.5f)).Every(1400).StartingIn(600).Until(() => _step >= 0 || icon.panel == null);
        }

        void Next()
        {
            _step++;
            if (_step < _items.Count) ShowItem(_items[_step]);
            else if (_step == _items.Count) ShowSummary();
            else Close();
        }

        void ShowItem((IconKind icon, Color tint, string title, string qty, CardDef card) it)
        {
            _stage.Clear();
            Accessibility.Haptic();
            var frame = CardFrame(it.icon, it.card, 380);
            var qty = Ui.Text(it.qty, UiTheme.FontTitle, UiTheme.Gold);
            _stage.With(Ui.Text(it.title, UiTheme.FontXl).Mar(0, 0, 24, 0), frame, qty.Mar(20, 0, 0, 0));
            if (it.card != null)
            {
                _stage.Add(Ui.Text(UiTheme.RarityName(it.card.Rarity), UiTheme.FontM, UiTheme.RarityColor(it.card.Rarity)));
                var st = App.Profile.Card(it.card.Id);
                var cost = st != null ? Rules.UpgradeCostFor(it.card, st.level) : null;
                if (cost != null)
                {
                    var bar = new Bar(48, UiTheme.GreenTop, UiTheme.GreenBottom, UiTheme.FontS).W(520).Mar(20, 0, 0, 0);
                    bar.Set(st.count / (float)cost.cards, st.count + " / " + cost.cards);
                    _stage.Add(bar);
                    if (MetaQuery.CanUpgrade(App.Profile, it.card))
                        _stage.Add(Ui.Text(Loc.T("reveal.can_upgrade"), UiTheme.FontM, UiTheme.Green).Mar(16, 0, 0, 0));
                }
            }
            Tween.Pop(frame, 0f, 0.4f);
            Tween.Pop(qty, 0.15f, 0.35f);
            _hint.text = (_items.Count - _step - 1) > 0 ? Loc.P("reveal.more", _items.Count - _step - 1) : Loc.T("reveal.tap_continue");
        }

        void ShowSummary()
        {
            _stage.Clear();
            _stage.Add(Ui.Text(Loc.T("reveal.summary"), UiTheme.FontXl).Mar(0, 0, 30, 0));
            var grid = new VisualElement().Row(Justify.Center).Wrap();
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                var cell = new VisualElement().Col(Justify.Center, Align.Center).Mar(12);
                cell.With(CardFrame(it.icon, it.card, 200), Ui.Text(it.qty, UiTheme.FontL, UiTheme.Gold).Mar(8, 0, 0, 0));
                grid.Add(cell);
                Tween.Pop(cell, i * 0.06f);
            }
            _stage.Add(grid);
            _stage.Add(Ui.GoldButton(Loc.T("common.great"), Close).Mar(40, 0, 0, 0));
            _hint.text = "";
        }

        /// <summary>Cadre de carte (rareté) ou médaillon (or / gemmes).</summary>
        public static VisualElement CardFrame(IconKind icon, CardDef card, float size)
        {
            var border = card != null ? UiTheme.RarityColor(card.Rarity) : UiTheme.Gold;
            var f = new VisualElement().Size(size * 0.8f, size).Center().Radius(size * 0.12f).BgGrad(UiTheme.CardTop, UiTheme.CardBottom).Border(size * 0.035f, border);
            f.Add(new Icon(icon, size * 0.6f));
            return f;
        }
    }

    /// <summary>Fiche d'une carte de sort : niveau, effet en partie, progression, amélioration.</summary>
    public sealed class CardDetailPopup : Popup
    {
        readonly CardDef _card;

        public CardDetailPopup(MetaUI app, CardDef card) : base(app, Names.Card(card), UiTheme.RarityColor(card.Rarity))
        {
            _card = card;
            Build(false);
        }

        void Build(bool celebrate)
        {
            Body.Clear();
            var p = App.Profile;
            var st = p.Card(_card.Id);
            int level = st?.level ?? 1;
            var cost = Rules.UpgradeCostFor(_card, level);

            var top = new VisualElement().Row(Justify.Center, Align.Center).Mar(0, 0, 26, 0);
            var frame = ChestReveal.CardFrame(UiTheme.CardIcon(_card.Id), _card, 300);
            var info = new VisualElement().Col(Justify.Center, Align.FlexStart).Mar(0, 0, 0, 36);
            var lvl = Ui.Text(Loc.T("common.level", level), UiTheme.FontXl, null, true, TextAnchor.MiddleLeft);
            info.With(lvl,
                Ui.Text(UiTheme.RarityName(_card.Rarity), UiTheme.FontM, UiTheme.RarityColor(_card.Rarity), true, TextAnchor.MiddleLeft),
                Ui.Text(Loc.T("card.bonus", Loc.Pct(Mathf.RoundToInt((Rules.SpellMultiplier(level) - 1f) * 100f))), UiTheme.FontS, UiTheme.TextDim, true, TextAnchor.MiddleLeft).Mar(10, 0, 0, 0));
            top.With(frame, info);
            Body.Add(top);
            Body.Add(Ui.Text(Names.CardDesc(_card), UiTheme.FontM).Mar(0, 0, 24, 0));

            // effet : valeur actuelle → suivante
            string Val(int lv) => Loc.Dec(_card.Base * Rules.SpellMultiplier(lv), _card.Base < 20 ? 1 : 0) + (_card.Unit.Length > 0 ? " " + _card.Unit : "");
            var stat = new VisualElement().Row(Justify.Center).Bg(UiTheme.PanelDark).Radius(28).Pad(18, 30).Mar(0, 0, 26, 0);
            stat.Add(Ui.Text(Loc.T("card.stat_line", Names.CardStat(_card), Val(level)), UiTheme.FontM));
            if (cost != null) stat.Add(Ui.Text("  ›  " + Val(level + 1), UiTheme.FontM, UiTheme.Green));
            Body.Add(stat);

            if (cost == null)
            {
                Body.Add(Ui.Text(Loc.T("card.max_level"), UiTheme.FontL, UiTheme.Gold));
            }
            else
            {
                int have = st?.count ?? 0;
                var bar = new Bar(56, UiTheme.GreenTop, UiTheme.GreenBottom, UiTheme.FontM).WPct(90).Mar(0, 0, 30, 0);
                bar.Set(have / (float)cost.cards, Loc.P("card.progress", cost.cards, have));
                if (have < cost.cards) bar.SetColors(UiTheme.BlueTop, UiTheme.BlueBottom);
                Body.Add(bar);

                bool can = MetaQuery.CanUpgrade(p, _card);
                var btn = Ui.GoldButton(Loc.T("card.upgrade", cost.gold), Upgrade, UiTheme.FontL);
                btn.Add(new Icon(IconKind.Coin, 64).Mar(0, 0, 0, 12));
                if (!can) btn.style.opacity = 0.55f;
                Body.Add(btn);
                Body.Add(Ui.Text(Loc.T("card.account_xp", cost.xp), UiTheme.FontS, UiTheme.TextDim).Mar(16, 0, 0, 0));
            }
            if (celebrate)
            {
                Accessibility.Haptic();
                Tween.Pop(frame, 0f, 0.45f);
                Tween.Pop(lvl, 0.1f, 0.4f);
            }
        }

        void Upgrade()
        {
            var p = App.Profile;
            var st = p.Card(_card.Id);
            var cost = Rules.UpgradeCostFor(_card, st?.level ?? 1);
            if (cost == null) return;
            if ((st?.count ?? 0) < cost.cards) { App.Toast(Loc.P("card.missing", cost.cards - (st?.count ?? 0)), true); return; }
            if (p.gold < cost.gold) { App.Toast(Loc.Error("Pas assez d’or"), true); return; }
            App.Act(MetaActions.UpgradeCard, new ActionArgs { cardId = _card.Id }, _ => Build(true));
        }
    }
}
