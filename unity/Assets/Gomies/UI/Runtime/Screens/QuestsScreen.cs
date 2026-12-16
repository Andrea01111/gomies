using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Quêtes du jour : 3 objectifs, récompenses à réclamer, bonus quand les 3 sont faites.</summary>
    public sealed class QuestsScreen : MetaScreen
    {
        readonly ScrollView _scroll;
        readonly VisualElement _list;
        readonly Label _renew;
        readonly Bar _bonusBar;
        readonly Label _bonusText;

        public QuestsScreen(MetaUI app) : base(app)
        {
            _scroll = Ui.Scroll();
            Root.Add(_scroll);
            var head = new VisualElement().Row(Justify.SpaceBetween).Mar(10, 10, 8, 10);
            _renew = Ui.Text("", UiTheme.FontS, UiTheme.TextDim);
            head.With(Ui.Title(Loc.T("quests.title")), _renew);
            _scroll.Add(head);
            _scroll.Add(Ui.Text(Loc.T("quests.intro"),
                UiTheme.FontS, UiTheme.TextDim, true, TextAnchor.MiddleLeft).Mar(0, 0, 26, 10));
            _list = new VisualElement().Col();
            _scroll.Add(_list);

            // bonus du jour
            var bonus = Ui.Panel(UiTheme.PanelDark).Row().Border(6, UiTheme.Gold).Mar(30, 0, 0, 0);
            var col = new VisualElement().Col().Grow().Mar(0, 0, 0, 26);
            _bonusText = Ui.Text("", UiTheme.FontM, null, true, TextAnchor.MiddleLeft);
            _bonusBar = new Bar(44, UiTheme.Gold, UiTheme.GoldBottom, UiTheme.FontXs).Mar(14, 0, 0, 0);
            col.With(_bonusText, _bonusBar);
            bonus.With(new Icon(IconKind.Gift, 140), col);
            _scroll.Add(bonus);
        }

        public override void Refresh(PlayerProfile p)
        {
            _list.Clear();
            var qs = p.quests;
            if (qs == null || qs.list.Count == 0)
            {
                _list.Add(Ui.Text(Loc.T("quests.none"), UiTheme.FontM, UiTheme.TextDim));
                return;
            }
            for (int i = 0; i < qs.list.Count; i++)
            {
                var row = QuestRow(qs.list[i]);
                if (row != null) { _list.Add(row); Tween.Pop(row, i * 0.05f, 0.3f); }
            }
            int claimed = Quests.ClaimedCount(p);
            _bonusText.text = qs.bonusClaimed ? Loc.T("quests.bonus_done") : Loc.T("quests.bonus_goal", qs.list.Count, Quests.BonusGems);
            _bonusBar.Set(claimed / (float)qs.list.Count, claimed + " / " + qs.list.Count);
            Tick(Fmt.NowMs());
        }

        VisualElement QuestRow(QuestProgress q)
        {
            var d = Quests.Def(q.id);
            if (d == null) return null;
            bool done = Quests.IsComplete(q);
            var row = Ui.Panel().Row().Mar(0, 0, 22, 0).Pad(24, 26);
            if (done && !q.claimed) row.Border(6, UiTheme.Green);
            if (q.claimed) row.style.opacity = 0.6f;

            var iconBox = new VisualElement().Size(150, 150).Center().Radius(30).BgGrad(UiTheme.CardTop, UiTheme.CardBottom)
                .With(new Icon(UiTheme.QuestIcon(d.Goal), 100));
            var col = new VisualElement().Col().Grow().Mar(0, 20, 0, 24);
            col.Add(Ui.Text(Names.Quest(d), UiTheme.FontM, null, true, TextAnchor.MiddleLeft));
            var bar = new Bar(40, UiTheme.GreenTop, UiTheme.GreenBottom, UiTheme.FontXs).Mar(12, 0, 12, 0);
            bar.Set(q.progress / (float)d.Target, Fmt.Num(Mathf.Min(q.progress, d.Target)) + " / " + Fmt.Num(d.Target));
            if (!done) bar.SetColors(UiTheme.BlueTop, UiTheme.BlueBottom);
            col.Add(bar);
            var rewards = new VisualElement().Row();
            if (d.Gold > 0) rewards.Add(Reward(IconKind.Coin, d.Gold));
            if (d.Gems > 0) rewards.Add(Reward(IconKind.Gem, d.Gems));
            if (d.Xp > 0) rewards.Add(Reward(IconKind.Star, d.Xp, true));
            col.Add(rewards);
            row.With(iconBox, col);

            if (q.claimed) row.Add(new Icon(IconKind.Check, 100));
            else if (done)
            {
                var claim = Ui.GreenButton(Loc.T("quests.claim"), () => App.Act(MetaActions.ClaimQuest, new ActionArgs { questId = q.id }, res =>
                {
                    var l = res.loot;
                    App.Toast(Loc.T("quests.done") + (l != null && l.gems >= Quests.BonusGems ? " " + Loc.T("quests.bonus_unlocked") : ""));
                    Accessibility.Haptic();
                }), UiTheme.FontS);
                Tween.Pulse(claim, 0.05f, 5f);
                row.Add(claim);
            }
            return row;
        }

        static VisualElement Reward(IconKind icon, int amount, bool xp = false)
        {
            var text = xp ? Loc.T("common.reward_xp", amount) : "+" + Fmt.Num(amount);
            return new VisualElement().Row().Mar(0, 22, 0, 0).With(new Icon(icon, 44), Ui.Text(text, UiTheme.FontS).Mar(0, 0, 0, 6));
        }

        public override void Tick(long now)
        {
            _renew.text = Loc.T("quests.renew", Fmt.Duration(Fmt.MsToUtcMidnight(now)));
        }

        public override void OnReselect() => _scroll.scrollOffset = Vector2.zero;
    }
}
