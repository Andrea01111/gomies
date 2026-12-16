using System;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// Réglages (depuis le Profil) : langue (automatique = langue de l'appareil) et accessibilité
    /// (taille du texte, mode daltonien, animations, secousses, vibrations).
    /// Tout passe par OptionsStore ; langue, texte et couleurs reconstruisent l'interface (MetaUI).
    /// </summary>
    public sealed class SettingsPage : MetaPage
    {
        readonly ScrollView _scroll;

        static OptionsStore Store => OptionsStore.Ensure();

        public SettingsPage(MetaUI app) : base(app, Loc.T("settings.title"))
        {
            _scroll = Ui.Scroll();
            Body.Add(_scroll);
        }

        public override void Refresh(PlayerProfile p) => Build();

        // langue / texte / couleurs : MetaUI reconstruit tout et rouvre cette page ; le reste : on redessine ici
        public override void OnShow() => Store.ChangedWhat += OnOptions;
        public override void OnHide() => Store.ChangedWhat -= OnOptions;

        void OnOptions(OptionsChange change)
        {
            if ((change & OptionsChange.Layout) == 0 && Root.panel != null) Build();
        }

        void Build()
        {
            _scroll.Clear();
            var o = Store.Current;

            // ---- langue
            _scroll.Add(Section(IconKind.Globe, Loc.T("settings.section_language")));
            var langs = Ui.Panel().Col().Mar(0, 0, 40, 0);
            foreach (var row in LanguageRows(App, null)) langs.Add(row);
            _scroll.Add(langs);

            // ---- accessibilité
            _scroll.Add(Section(IconKind.Eye, Loc.T("settings.section_access")));

            // taille du texte : 4 paliers + aperçu
            var text = Ui.Panel().Col().Mar(0, 0, 24, 0);
            text.Add(Ui.Text(Loc.T("settings.text"), UiTheme.FontM, null, true, TextAnchor.MiddleLeft).Mar(0, 0, 18, 0));
            var seg = new VisualElement().Row(Justify.SpaceBetween, Align.Stretch);
            int cur = OptionsRules.TextScaleIndex(o.textScale);
            for (int i = 0; i < OptionsRules.TextScales.Length; i++)
            {
                int index = i;
                bool on = i == cur;
                var b = new VisualElement().Grow().Col(Justify.Center, Align.Center).Mar(0, 6).Radius(28).Pad(14, 6)
                    .Bg(on ? UiTheme.Blue : UiTheme.PanelSoft).Tap(() => Store.Set(x => x.textScale = OptionsRules.TextScales[index]));
                if (on) b.Border(5, Color.white);
                // l'aperçu de chaque palier est dessiné à sa propre taille (hors facteur courant)
                var aa = Ui.Text("Aa", UiTheme.FontM * OptionsRules.TextScales[i] / UiTheme.TextScale);
                b.With(aa, Ui.Text(Loc.T(OptionsRules.TextScaleKeys[i]), UiTheme.FontXs, on ? UiTheme.Text : UiTheme.TextDim));
                seg.Add(b);
            }
            text.Add(seg);
            text.Add(Ui.Text(Loc.T("settings.text_preview"), UiTheme.FontM, UiTheme.TextDim).Mar(20, 0, 0, 0));
            _scroll.Add(text);

            // mode daltonien : 4 choix + aperçu des couleurs des camps
            var cv = Ui.Panel().Col().Mar(0, 0, 24, 0);
            cv.Add(Ui.Text(Loc.T("settings.cv"), UiTheme.FontM, null, true, TextAnchor.MiddleLeft));
            cv.Add(Ui.Text(Loc.T("settings.cv_desc"), UiTheme.FontS, UiTheme.TextDim, true, TextAnchor.MiddleLeft).Mar(8, 0, 16, 0));
            foreach (ColorVision v in Enum.GetValues(typeof(ColorVision)))
            {
                var mode = v;
                cv.Add(Choice(Loc.T(OptionsRules.ColorVisionKey(v)), o.colorVision == v, () => Store.Set(x => x.colorVision = mode), Swatches(v)));
            }
            _scroll.Add(cv);

            // interrupteurs
            _scroll.Add(Toggle(Loc.T("settings.motion"), Loc.T("settings.motion_desc"), o.reduceMotion, on => Store.Set(x => x.reduceMotion = on)));
            _scroll.Add(Toggle(Loc.T("settings.shake"), Loc.T("settings.shake_desc"), o.reduceShake, on => Store.Set(x => x.reduceShake = on)));
            _scroll.Add(Toggle(Loc.T("settings.haptics"), Loc.T("settings.haptics_desc"), o.haptics, on =>
            {
                Store.Set(x => x.haptics = on);
                if (on) Accessibility.Haptic(); // petit essai
            }));

            _scroll.Add(Ui.GreyButton(Loc.T("settings.reset"), () =>
            {
                Store.ResetToDefaults();
                MetaUI.Instance?.Toast(Loc.T("settings.reset_done"));
            }, UiTheme.FontS).Mar(30, 100, 40, 100));
        }

        static VisualElement Section(IconKind icon, string title) =>
            new VisualElement().Row().Mar(10, 0, 16, 10).With(new Icon(icon, 70).Mar(0, 16, 0, 0), Ui.Title(title));

        /// <summary>Ligne de choix exclusif (pastille ronde cochée), avec un visuel facultatif à droite.</summary>
        static VisualElement Choice(string label, bool on, Action pick, VisualElement extra = null)
        {
            var row = new VisualElement().Row().Radius(26).Pad(16, 20).Mar(6, 0).Bg(on ? UiTheme.PanelDark : Color.clear).Tap(pick);
            if (on) row.Border(4, UiTheme.Gold);
            var dot = new VisualElement().Size(56, 56).Center().Radius(28).Border(6, on ? UiTheme.Gold : UiTheme.TextDim).NoShrink();
            if (on) dot.Add(new VisualElement().Size(26, 26).Radius(13).Bg(UiTheme.Gold));
            row.With(dot, Ui.Text(label, UiTheme.FontM, null, true, TextAnchor.MiddleLeft).Grow().Mar(0, 10, 0, 22));
            if (extra != null) row.Add(extra);
            return row;
        }

        /// <summary>Pastilles « Toi » / « IA » dans les couleurs du mode donné.</summary>
        static VisualElement Swatches(ColorVision v)
        {
            var row = new VisualElement().Row().NoShrink();
            row.Add(Swatch(Palette.Hex(OwnerColors.Main(Owner.You, v)), Loc.T("settings.you")));
            row.Add(Swatch(Palette.Hex(OwnerColors.Main(Owner.Ai, v)), Loc.T("settings.ai")));
            return row;
        }

        static VisualElement Swatch(Color c, string label) =>
            new VisualElement().Col(Justify.Center, Align.Center).Mar(0, 0, 0, 14).With(
                new VisualElement().Size(64, 64).Radius(32).Bg(c).Border(5, Color.white),
                Ui.Text(label, UiTheme.FontXs, UiTheme.TextDim, false));

        /// <summary>Interrupteur : titre + explication, bascule au toucher de toute la ligne.</summary>
        static VisualElement Toggle(string title, string desc, bool on, Action<bool> set)
        {
            var row = Ui.Panel().Row().Mar(0, 0, 24, 0).Tap(() => set(!on));
            var col = new VisualElement().Col().Grow().Mar(0, 24, 0, 0);
            col.With(Ui.Text(title, UiTheme.FontM, null, true, TextAnchor.MiddleLeft),
                Ui.Text(desc, UiTheme.FontS, UiTheme.TextDim, true, TextAnchor.MiddleLeft).Mar(8, 0, 0, 0));
            var track = new VisualElement().Size(150, 84).Radius(42).Bg(on ? UiTheme.Green : UiTheme.Grey).Border(5, Color.white).NoShrink();
            var knob = new VisualElement().Size(62, 62).Radius(31).Bg(Color.white).Abs(on ? 72f : 6f, 6f);
            track.Add(knob);
            row.With(col, track);
            return row;
        }

        /// <summary>Lignes « Automatique (langue de l'appareil) » puis chaque langue, cochée si active.</summary>
        static VisualElement[] LanguageRows(MetaUI app, Action after)
        {
            var o = Store.Current;
            var rows = new VisualElement[Languages.All.Length + 1];
            var device = Languages.Get(Store.DeviceLanguage);
            rows[0] = Choice(Loc.T("settings.lang_auto", device?.NativeName ?? Store.DeviceLanguage), o.language == Languages.Auto,
                () => { after?.Invoke(); Store.Set(x => x.language = Languages.Auto); });
            for (int i = 0; i < Languages.All.Length; i++)
            {
                var l = Languages.All[i];
                rows[i + 1] = Choice(l.NativeName, o.language == l.Code, () => { after?.Invoke(); Store.Set(x => x.language = l.Code); });
            }
            return rows;
        }

        /// <summary>Fenêtre de choix de langue (raccourci du Profil).</summary>
        public static Popup LanguagePopup(MetaUI app)
        {
            var p = new Popup(app, Loc.T("settings.lang_pick"));
            var list = new VisualElement().Col().WPct(100);
            foreach (var row in LanguageRows(app, p.Close)) list.Add(row);
            p.Body.Add(list);
            return p;
        }
    }
}
