using System;
using Gomies.Core;
using Gomies.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// Partage d'un clip de partie et d'une invitation. L'UI ne connaît que les contrats Core
    /// (IClipRecorder, IShareSheet, IReferralService) : aucun lien avec les modules Clips / Referral.
    /// </summary>
    public static class ShareUi
    {
        static bool _busy;

        public static bool ClipAvailable => Services.TryGet<IClipRecorder>(out var r) && r.HasClip;

        /// <summary>Monte le clip des meilleurs moments (vidéo verticale, GIF à défaut) et ouvre le partage.</summary>
        public static async void ShareClip(MetaUI app, VisualElement button)
        {
            if (_busy || !Services.TryGet<IClipRecorder>(out var rec)) return;
            _busy = true;
            Ui.SetEnabled(button, false);
            Ui.SetButtonText(button, "MONTAGE…");
            var progress = new Progress<float>(f => Ui.SetButtonText(button, "MONTAGE " + Mathf.RoundToInt(f * 100) + " %"));
            try
            {
                switch (await rec.ShareBest(progress))
                {
                    case ShareOutcome.Shared: app.Toast("Clip partagé !"); break;
                    case ShareOutcome.Unavailable: app.Toast("Partage indisponible sur cet appareil", true); break;
                    case ShareOutcome.Failed: app.Toast("Impossible de créer le clip", true); break;
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                app.Toast("Impossible de créer le clip", true);
            }
            finally
            {
                _busy = false;
                if (button.panel != null)
                {
                    Ui.SetButtonText(button, "PARTAGER LE CLIP");
                    Ui.SetEnabled(button, true);
                }
            }
        }

        /// <summary>Invitation (texte + lien) via la feuille de partage.</summary>
        public static async void ShareInvite(MetaUI app)
        {
            if (!Services.TryGet<IReferralService>(out var refs) || !Services.TryGet<IShareSheet>(out var sheet) || refs.Snapshot == null)
            {
                app.Toast("Parrainage indisponible", true);
                return;
            }
            var outcome = await sheet.Share(new ShareRequest { title = "Inviter un ami", text = refs.InviteText(), url = refs.Snapshot.inviteLink });
            if (outcome == ShareOutcome.Unavailable || outcome == ShareOutcome.Failed) CopyCode(app);
        }

        public static void CopyCode(MetaUI app)
        {
            if (!Services.TryGet<IReferralService>(out var refs) || refs.Snapshot == null) return;
            GUIUtility.systemCopyBuffer = refs.InviteText();
            app.Toast("Code " + refs.Snapshot.myCode + " copié");
        }
    }

    /// <summary>
    /// Parrainage : mon code (copier / inviter), mes amis et les paliers, réclamation,
    /// et saisie du code d'un parrain (compte de moins de 7 jours).
    /// </summary>
    public sealed class ReferralPopup : Popup
    {
        readonly IReferralService _svc;
        readonly VisualElement _content;
        TextField _field;
        bool _busy;

        public ReferralPopup(MetaUI app) : base(app, "Parrainage", UiTheme.Pink)
        {
            Services.TryGet(out _svc);
            _content = new VisualElement().Col(Justify.FlexStart, Align.Center).WPct(100);
            var scroll = Ui.Scroll();
            scroll.Add(_content);
            Body.Add(scroll);
            if (_svc == null)
            {
                _content.Add(Ui.Text("Parrainage indisponible", UiTheme.FontM));
                return;
            }
            _svc.Changed += OnChanged;
            Closed += () => _svc.Changed -= OnChanged;
            Build(_svc.Snapshot);
            Refresh();
        }

        async void Refresh()
        {
            try { await _svc.Refresh(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void OnChanged(ReferralSnapshot s)
        {
            if (Root.panel != null) Build(s);
        }

        static Label Para(string text, float size = UiTheme.FontS, Color? color = null) =>
            Ui.Text(text, size, color ?? UiTheme.TextDim, false).Mar(0, 0, 18, 0);

        void Build(ReferralSnapshot s)
        {
            string typed = _field?.value;
            _content.Clear();
            if (s == null)
            {
                _content.Add(Ui.Text("Chargement du profil…", UiTheme.FontM));
                return;
            }

            // ---- mon code
            _content.Add(Ui.Text("TON CODE", UiTheme.FontS, UiTheme.TextDim, false));
            var code = Ui.Text(s.myCode, UiTheme.FontTitle * 0.75f, UiTheme.Gold).Mar(6, 0, 16, 0);
            code.Tap(() => ShareUi.CopyCode(App));
            _content.Add(code);
            var row = new VisualElement().Row(Justify.Center).Mar(0, 0, 26, 0);
            row.With(Ui.GreyButton("Copier", () => ShareUi.CopyCode(App), UiTheme.FontM).Mar(0, 20, 0, 0),
                     Ui.GreenButton("Inviter", () => ShareUi.ShareInvite(App), UiTheme.FontM, IconKind.Share));
            _content.Add(row);
            _content.Add(Para($"Ton ami reçoit {Referrals.WelcomeGems} gemmes, {Referrals.WelcomeGold} or et un coffre d'argent. "
                + $"Toi : {Referrals.InviteGems} gemmes et {Referrals.InviteGold} or par ami arrivé au niveau {Referrals.QualifyLevel}, et des coffres aux paliers."));

            // ---- amis et paliers
            _content.Add(Ui.Text($"Amis confirmés : {s.confirmed}" + (s.joined > s.confirmed ? $"  (+{s.joined - s.confirmed} en route)" : ""), UiTheme.FontM).Mar(10, 0, 14, 0));
            var miles = new VisualElement().Row(Justify.Center).Wrap().Mar(0, 0, 20, 0);
            foreach (var m in Referrals.Milestones)
            {
                bool reached = s.confirmed >= m.Friends;
                var box = new VisualElement().Col(Justify.Center, Align.Center).Size(170, 190).Radius(28).Mar(8)
                    .Bg(reached ? new Color(0.35f, 0.89f, 0.55f, 0.28f) : UiTheme.PanelSoft);
                box.With(new Icon(IconKind.Chest, 86, UiTheme.ChestColor(m.Chest)),
                    Ui.Text(m.Friends + (m.Friends > 1 ? " amis" : " ami"), UiTheme.FontS),
                    reached ? new Icon(IconKind.Check, 40) : (VisualElement)Ui.Text(m.Gems > 0 ? "+" + m.Gems : " ", UiTheme.FontXs, UiTheme.TextDim, false));
                miles.Add(box);
            }
            _content.Add(miles);
            if (s.claimable > 0)
                _content.Add(Ui.GoldButton("Réclamer (" + s.claimable + ")", Claim, UiTheme.FontL, IconKind.Gift).Mar(0, 0, 26, 0));

            // ---- code d'un parrain
            if (s.canRedeem)
            {
                _content.Add(Ui.Text("TU AS UN CODE ?", UiTheme.FontS, UiTheme.TextDim, false).Mar(16, 0, 8, 0));
                _field = new TextField { maxLength = 12, value = !string.IsNullOrEmpty(typed) ? typed : s.pendingCode };
                _field.style.fontSize = UiTheme.FontL;
                _field.style.width = Length.Percent(80);
                _field.style.height = 110;
                _field.style.marginBottom = 18;
                _content.Add(_field);
                _content.Add(Ui.BlueButton("Valider", Redeem, UiTheme.FontM));
                _content.Add(Para("À saisir dans les 7 jours après ton inscription.").Mar(14, 0, 0, 0));
            }
            else
            {
                _field = null;
                if (!string.IsNullOrEmpty(s.referredBy)) _content.Add(Para("Parrainé par le code " + s.referredBy).Mar(16, 0, 0, 0));
            }
        }

        static string Gains(ReferralResult r)
        {
            string g = "";
            if (r.gems > 0) g += "+" + Fmt.Num(r.gems) + " gemmes";
            if (r.gold > 0) g += (g.Length > 0 ? ", " : "") + "+" + Fmt.Num(r.gold) + " or";
            if (r.chests.Length > 0) g += (g.Length > 0 ? " et " : "") + (r.chests.Length == 1 ? "1 coffre" : r.chests.Length + " coffres");
            return g;
        }

        async void Redeem()
        {
            if (_busy || _field == null) return;
            _busy = true;
            try
            {
                var r = await _svc.Redeem(_field.value);
                if (r.Ok) App.Toast("Bienvenue ! " + Gains(r));
                else App.Toast(r.error, true);
            }
            catch (Exception e) { Debug.LogException(e); App.Toast("Action impossible", true); }
            finally { _busy = false; }
        }

        async void Claim()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                var r = await _svc.Claim();
                if (r.Ok) App.Toast("Merci parrain ! " + Gains(r));
                else App.Toast(r.error, true);
            }
            catch (Exception e) { Debug.LogException(e); App.Toast("Action impossible", true); }
            finally { _busy = false; }
        }
    }
}
