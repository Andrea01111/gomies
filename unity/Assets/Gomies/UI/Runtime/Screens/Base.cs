using System;
using Gomies.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>Onglet principal (construit une fois, rafraîchi à chaque changement de profil).</summary>
    public abstract class MetaScreen
    {
        protected readonly MetaUI App;
        public VisualElement Root { get; } = new VisualElement();

        protected MetaScreen(MetaUI ui) { App = ui; }

        public abstract void Refresh(PlayerProfile p);
        public virtual void Tick(long now) { }
        public virtual void OnShow() { }
        public virtual void OnHide() { }
        /// <summary>Re-tap sur l'onglet actif (remonter en haut de la liste…).</summary>
        public virtual void OnReselect() { }
        /// <summary>Élément qui affiche l'aperçu 3D du Gomie (null = aucun).</summary>
        public virtual VisualElement PreviewHost => null;
    }

    /// <summary>Page plein écran par-dessus les onglets (bouton retour).</summary>
    public abstract class MetaPage : MetaScreen
    {
        protected readonly VisualElement Body;

        protected MetaPage(MetaUI ui, string title) : base(ui)
        {
            Root.Col().BgGrad(UiTheme.SkyTop, UiTheme.SkyMid, UiTheme.SkyBottom);
            var head = new VisualElement().Row().H(UiTheme.TopBarHeight).Bg(UiTheme.TopBar).Pad(0, UiTheme.Margin).NoShrink();
            var back = new VisualElement().Size(110, 110).Center().Radius(30).Bg(UiTheme.TopBarDeep)
                .With(new Icon(IconKind.Back, 64, Color.white)).Tap(ui.ClosePage);
            head.With(back, Ui.Title(title, UiTheme.FontXl).Mar(0, 0, 0, 30).Grow());
            Body = new VisualElement().Grow().Col();
            Root.With(head, Body);
        }
    }

    /// <summary>Fenêtre modale : fond assombri, carte centrale, fermeture par la croix ou le fond.</summary>
    public class Popup
    {
        protected readonly MetaUI App;
        public VisualElement Root { get; }
        public VisualElement Card { get; }
        public VisualElement Body { get; }
        readonly bool _dismissable;
        public Action Closed;

        public Popup(MetaUI ui, string title, Color? headerColor = null, bool dismissable = true)
        {
            App = ui;
            _dismissable = dismissable;
            Root = new VisualElement().Center().Bg(UiTheme.Dim);
            var backdrop = new VisualElement().Fill();
            if (dismissable) backdrop.Tap(Close, false);
            Root.Add(backdrop);

            Card = new VisualElement().Col().WPct(88).Radius(44).Clip().Bg(Gomies.Core.Palette.Hex(0x4A3F7A)).Border(6, new Color(1, 1, 1, 0.22f));
            Card.style.maxHeight = Length.Percent(88);
            if (!string.IsNullOrEmpty(title))
            {
                var head = new VisualElement().Row(Justify.Center).Pad(26, 30).BgGrad(IconArt.Lighter(headerColor ?? UiTheme.Blue, 0.15f), headerColor ?? UiTheme.Blue);
                head.Add(Ui.Text(title, UiTheme.FontXl));
                if (dismissable)
                {
                    var x = new VisualElement().Abs(null, 18, 22, null).Size(96, 96).Center().Radius(26).Bg(UiTheme.Red).Lip(6, IconArt.Darker(UiTheme.Red))
                        .With(new Icon(IconKind.Close, 52, Color.white)).Tap(Close);
                    head.Add(x);
                }
                Card.Add(head);
            }
            Body = new VisualElement().Col(Justify.FlexStart, Align.Center).Pad(36, 40, 44, 40);
            Card.Add(Body);
            Root.Add(Card);
        }

        public virtual void Open()
        {
            Tween.FadeIn(Root, 0.15f);
            Tween.Pop(Card, 0f, 0.3f);
        }

        public virtual void Tick(long now) { }

        public void Close()
        {
            App.ClosePopup(this);
            Closed?.Invoke();
        }
    }
}
