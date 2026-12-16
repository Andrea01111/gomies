using Gomies.Core;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// DUEL IA : partie amicale contre l'IA, difficulté au choix
    /// (ni trophées ni coffre, or et XP divisés par deux).
    /// </summary>
    public sealed class DuelPopup : Popup
    {
        static readonly AiDifficulty[] Levels = { AiDifficulty.Facile, AiDifficulty.Normal, AiDifficulty.Difficile, AiDifficulty.Expert };

        public DuelPopup(MetaUI app) : base(app, Loc.T("duel.title"), UiTheme.Blue)
        {
            Body.Add(ModeUi.Hint(Loc.T("duel.hint")));
            foreach (var d in Levels)
            {
                var level = d;
                var b = Ui.Button(ModeUi.Name(d), ModeUi.Top(d), IconArt.Darker(ModeUi.Top(d), 0.82f), IconArt.Darker(ModeUi.Top(d), 0.6f),
                    () => { Close(); App.StartDuel(level); }, UiTheme.FontL).WPct(86).Mar(0, 0, 22, 0);
                Body.Add(b);
            }
        }
    }

    /// <summary>ENTRAÎNEMENT : adversaire (mannequin immobile ou IA), durée, pression ; rien n'est enregistré.</summary>
    public sealed class TrainingPopup : Popup
    {
        static readonly AiDifficulty[] Opponents = { AiDifficulty.Mannequin, AiDifficulty.Facile, AiDifficulty.Normal, AiDifficulty.Difficile, AiDifficulty.Expert };
        static readonly float[] Durations = { 0f, 60f, 120f, 180f };

        // derniers réglages, gardés pendant la session
        static int _opp, _dur;
        static bool _pressure = true;

        readonly VisualElement _rows;

        public TrainingPopup(MetaUI app) : base(app, Loc.T("training.title"), UiTheme.Green)
        {
            Body.Add(ModeUi.Hint(Loc.T("training.hint")));
            _rows = new VisualElement().Col().WPct(100);
            Body.Add(_rows);
            Body.Add(Ui.GoldButton(Loc.T("training.start"), Start, UiTheme.FontL, IconKind.Swords).Mar(18, 0, 0, 0));
            Build();
        }

        void Build()
        {
            _rows.Clear();
            _rows.Add(Cycle(Loc.T("training.opponent"), ModeUi.Name(Opponents[_opp]), () => _opp = (_opp + 1) % Opponents.Length));
            float d = Durations[_dur];
            _rows.Add(Cycle(Loc.T("training.duration"), d <= 0f ? Loc.T("training.unlimited") : Loc.T("training.minutes", Mathf.RoundToInt(d / 60f)),
                () => _dur = (_dur + 1) % Durations.Length));
            _rows.Add(Cycle(Loc.T("training.pressure"), Loc.T(_pressure ? "training.on" : "training.off"), () => _pressure = !_pressure));
        }

        // ligne « intitulé · valeur ›» : un toucher passe à la valeur suivante
        VisualElement Cycle(string label, string value, System.Action next)
        {
            var row = Ui.Panel().Row().Mar(0, 0, 18, 0).Tap(() => { next(); Build(); });
            row.With(Ui.Text(label, UiTheme.FontM, null, true, TextAnchor.MiddleLeft).Grow(),
                Ui.Text(value + "  ›", UiTheme.FontM, UiTheme.Gold, true, TextAnchor.MiddleRight));
            return row;
        }

        void Start()
        {
            Close();
            App.StartTraining(Opponents[_opp], Durations[_dur], _pressure);
        }
    }

    static class ModeUi
    {
        public static Label Hint(string text) => Ui.Text(text, UiTheme.FontS, UiTheme.TextDim, false).Mar(0, 0, 28, 0);

        public static string Name(AiDifficulty d) => Loc.T("ai." + d.ToString().ToLowerInvariant());

        // du vert (facile) au rouge (expert)
        public static Color Top(AiDifficulty d)
        {
            switch (d)
            {
                case AiDifficulty.Facile: return UiTheme.GreenTop;
                case AiDifficulty.Difficile: return Palette.Hex(0xFF9A3D);
                case AiDifficulty.Expert: return UiTheme.Red;
                case AiDifficulty.Mannequin: return UiTheme.Grey;
                default: return UiTheme.BlueTop;
            }
        }
    }
}
