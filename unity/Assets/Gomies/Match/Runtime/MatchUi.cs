// ============================================================
// GOMIES — Interface de la boucle de match (uGUI construit par code) :
//  · Accueil : profil (trophées, ligue, or, gemmes), Combat classé,
//    Duel contre l'IA (4 difficultés), Entraînement (adversaire, durée,
//    pression) ;
//  · Recherche d'adversaire (matchmaking) puis carte « adversaire trouvé » ;
//  · HUD : scores, chrono, énergie, pause, annonces (3-2-1, GO, fin) ;
//  · Pause : reprendre / abandonner ;
//  · Fin : victoire/défaite, stats, récompenses de la méta, revanche / menu.
// Les écrans suivent l'état de MatchDirector (aucun état en double).
// ============================================================
using System.Text;
using Gomies.Core;
using Gomies.Meta;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gomies.Match
{
    public sealed class MatchUi : MonoBehaviour
    {
        MatchDirector _d;
        RectTransform _root, _home, _search, _hud, _pause, _end;

        // accueil
        Text _profileName, _profileLeague, _profileWallet;
        RectTransform _duelPick, _trainPick;
        Button _trainOpp, _trainTime, _trainPressure;
        readonly TrainingOptions _training = new TrainingOptions();

        // recherche
        Text _searchTitle, _searchSub, _opponentCard;
        Button _searchCancel;
        float _searchT;

        // HUD
        Text _scoreYou, _scoreAi, _timer, _oppName, _announce, _announceSub, _phase;
        Image _energyYou, _energyAi;
        float _announceT;

        // fin
        Text _endTitle, _endReason, _endStats, _endRewards;

        void Start()
        {
            _d = MatchDirector.Instance ?? FindAnyObjectByType<MatchDirector>();
            if (_d == null) { Debug.LogError("[Gomies] MatchUi : aucun MatchDirector dans la scène."); enabled = false; return; }
            Build();
            _d.Announce += ShowAnnounce;
            _d.SearchStarted += OnSearchStarted;
            _d.OpponentFound += OnOpponentFound;
            _d.RewardsReady += OnRewards;
            _d.Error += msg => ShowAnnounce(msg, null, false);
            MetaStore.Instance.Changed += _ => RefreshProfile();
            RefreshProfile();
        }

        void OnDestroy()
        {
            if (_d == null) return;
            _d.Announce -= ShowAnnounce;
            _d.SearchStarted -= OnSearchStarted;
            _d.OpponentFound -= OnOpponentFound;
            _d.RewardsReady -= OnRewards;
        }

        // ============================================================
        //  Construction
        // ============================================================
        void Build()
        {
            var canvas = new GameObject("MatchUi Canvas", typeof(RectTransform)).AddComponent<Canvas>();
            canvas.transform.SetParent(transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);   // portrait 9:16
            scaler.matchWidthOrHeight = 0.5f;
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            _root = (RectTransform)canvas.transform;

            BuildHome();
            BuildSearch();
            BuildHud();
            BuildPause();
            BuildEnd();
        }

        static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }

        RectTransform Screen(string name, Color shade)
        {
            var img = UiKit.Panel(_root, name, shade, null);
            img.sprite = null; img.type = Image.Type.Simple;
            var rt = img.rectTransform.Stretch();
            img.raycastTarget = shade.a > 0.01f;
            rt.gameObject.SetActive(false);
            return rt;
        }

        void BuildHome()
        {
            _home = Screen("Accueil", new Color(0.12f, 0.07f, 0.22f, 0.55f));
            var title = UiKit.Label(_home, "GOMIES", 150, Palette.Gold);
            title.rectTransform.Place(0f, 0.82f, 1f, 0.95f);

            // carte profil
            var card = UiKit.Panel(_home, "Profil", UiKit.Card).rectTransform.Place(0.08f, 0.68f, 0.92f, 0.8f);
            _profileName = UiKit.Label(card, "", 52, UiKit.Ink, TextAnchor.UpperLeft, false);
            _profileName.rectTransform.Place(0.05f, 0.5f, 0.95f, 0.92f);
            _profileLeague = UiKit.Label(card, "", 40, UiKit.Ink, TextAnchor.LowerLeft, false);
            _profileLeague.rectTransform.Place(0.05f, 0.08f, 0.6f, 0.5f);
            _profileWallet = UiKit.Label(card, "", 40, UiKit.Ink, TextAnchor.LowerRight, false);
            _profileWallet.rectTransform.Place(0.5f, 0.08f, 0.95f, 0.5f);

            var col = UiKit.Rect(_home, "Modes").Place(0.1f, 0.1f, 0.9f, 0.64f);
            UiKit.Column(col, 28f).childAlignment = TextAnchor.UpperCenter;

            UiKit.Button(col, "COMBAT CLASSÉ", Palette.Gold, () => _d.PlayRanked(), 60).Height(190f);
            UiKit.Button(col, "DUEL CONTRE L'IA", Palette.You, () => Toggle(_duelPick), 50).Height(140f);
            _duelPick = UiKit.Rect(col, "Difficultés");
            UiKit.Row(_duelPick, 14f);
            _duelPick.Height(110f);
            foreach (var d in new[] { AiDifficulty.Facile, AiDifficulty.Normal, AiDifficulty.Difficile, AiDifficulty.Expert })
            {
                var diff = d;
                UiKit.Button(_duelPick, MatchSetups.DifficultyName(d).ToUpperInvariant(), DifficultyColor(d), () => _d.PlayDuel(diff), 32);
            }
            _duelPick.gameObject.SetActive(false);

            UiKit.Button(col, "ENTRAÎNEMENT", Palette.Mint, () => Toggle(_trainPick), 50).Height(140f);
            _trainPick = UiKit.Rect(col, "Options d'entraînement");
            UiKit.Column(_trainPick, 12f);
            _trainPick.Height(380f);
            _trainOpp = UiKit.Button(_trainPick, "", new Color(1f, 1f, 1f, 0.25f), CycleTrainingOpponent, 34).Height(84f);
            _trainTime = UiKit.Button(_trainPick, "", new Color(1f, 1f, 1f, 0.25f), () => { _training.duration = _training.duration > 0f ? 0f : _d.Config.duration; RefreshTraining(); }, 34).Height(84f);
            _trainPressure = UiKit.Button(_trainPick, "", new Color(1f, 1f, 1f, 0.25f), () => { _training.pressure = !_training.pressure; RefreshTraining(); }, 34).Height(84f);
            UiKit.Button(_trainPick, "LANCER", Palette.Mint, () => _d.PlayTraining(Copy(_training)), 40).Height(100f);
            _trainPick.gameObject.SetActive(false);
            RefreshTraining();
        }

        void BuildSearch()
        {
            _search = Screen("Recherche", UiKit.Shade);
            _searchTitle = UiKit.Label(_search, "RECHERCHE D'UN ADVERSAIRE", 64, Color.white);
            _searchTitle.rectTransform.Place(0.05f, 0.6f, 0.95f, 0.72f);
            _searchSub = UiKit.Label(_search, "", 44, Palette.Sky);
            _searchSub.rectTransform.Place(0.05f, 0.53f, 0.95f, 0.6f);
            var card = UiKit.Panel(_search, "Adversaire", UiKit.Card).rectTransform.Place(0.12f, 0.35f, 0.88f, 0.5f);
            _opponentCard = UiKit.Label(card, "", 46, UiKit.Ink, TextAnchor.MiddleCenter, false);
            _opponentCard.rectTransform.Stretch(24f);
            _opponentCard.transform.parent.gameObject.SetActive(false);
            _searchCancel = UiKit.Button(_search, "ANNULER", Palette.Ai, () => _d.CancelSearch(), 44);
            ((RectTransform)_searchCancel.transform).Place(0.25f, 0.18f, 0.75f, 0.25f);
        }

        void BuildHud()
        {
            _hud = Screen("HUD", new Color(0f, 0f, 0f, 0f));
            var bar = UiKit.Panel(_hud, "Barre", UiKit.Shade).rectTransform.Place(0.03f, 0.9f, 0.97f, 0.985f);
            _scoreYou = UiKit.Label(bar, "0", 80, Palette.You);
            _scoreYou.rectTransform.Place(0f, 0f, 0.3f, 1f);
            _timer = UiKit.Label(bar, "3:00", 64, Color.white);
            _timer.rectTransform.Place(0.3f, 0.3f, 0.7f, 1f);
            _phase = UiKit.Label(bar, "", 28, Palette.Sky);
            _phase.rectTransform.Place(0.3f, 0f, 0.7f, 0.36f);
            _scoreAi = UiKit.Label(bar, "0", 80, Palette.Ai);
            _scoreAi.rectTransform.Place(0.7f, 0f, 1f, 1f);
            _oppName = UiKit.Label(_hud, "", 32, Palette.Ai, TextAnchor.UpperRight);
            _oppName.rectTransform.Place(0.4f, 0.86f, 0.96f, 0.895f);

            _energyYou = EnergyBar(_hud, 0.04f, 0.035f, 0.96f, 0.065f, Palette.You);   // les boutons de sorts viendront des contrôles du joueur
            _energyAi = EnergyBar(_hud, 0.62f, 0.865f, 0.96f, 0.88f, Palette.Ai);

            var pause = UiKit.Button(_hud, "II", new Color(1f, 1f, 1f, 0.3f), () => _d.SetPaused(true), 44);
            ((RectTransform)pause.transform).Place(0.03f, 0.84f, 0.15f, 0.89f);

            _announce = UiKit.Label(_hud, "", 120, Color.white);
            _announce.rectTransform.Place(0.02f, 0.52f, 0.98f, 0.66f);
            _announceSub = UiKit.Label(_hud, "", 44, Palette.Gold);
            _announceSub.rectTransform.Place(0.05f, 0.47f, 0.95f, 0.53f);
        }

        static Image EnergyBar(Transform parent, float x0, float y0, float x1, float y1, Color c)
        {
            var back = UiKit.Panel(parent, "Énergie", UiKit.Shade, UiKit.Pill);
            back.rectTransform.Place(x0, y0, x1, y1);
            var fill = UiKit.Panel(back.transform, "Jauge", c, UiKit.Pill);
            fill.rectTransform.Stretch(6f);
            fill.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            return fill;
        }

        void BuildPause()
        {
            _pause = Screen("Pause", UiKit.Shade);
            UiKit.Label(_pause, "PAUSE", 120, Color.white).rectTransform.Place(0f, 0.62f, 1f, 0.75f);
            var col = UiKit.Rect(_pause, "Boutons").Place(0.2f, 0.3f, 0.8f, 0.58f);
            UiKit.Column(col, 30f);
            UiKit.Button(col, "REPRENDRE", Palette.Mint, () => _d.SetPaused(false), 50).Height(150f);
            var quit = UiKit.Button(col, "QUITTER", Palette.Ai, () => _d.QuitToMenu(), 44).Height(130f);
            _pauseQuit = quit.Caption();
        }
        Text _pauseQuit;

        void BuildEnd()
        {
            _end = Screen("Fin", UiKit.Shade);
            _endTitle = UiKit.Label(_end, "", 140, Palette.Gold);
            _endTitle.rectTransform.Place(0f, 0.8f, 1f, 0.93f);
            _endReason = UiKit.Label(_end, "", 44, Color.white);
            _endReason.rectTransform.Place(0.05f, 0.75f, 0.95f, 0.8f);
            var stats = UiKit.Panel(_end, "Stats", UiKit.Card).rectTransform.Place(0.08f, 0.5f, 0.92f, 0.73f);
            _endStats = UiKit.Label(stats, "", 40, UiKit.Ink, TextAnchor.MiddleLeft, false);
            _endStats.rectTransform.Stretch(36f);
            var rew = UiKit.Panel(_end, "Récompenses", new Color(1f, 0.95f, 0.8f, 0.96f)).rectTransform.Place(0.08f, 0.27f, 0.92f, 0.48f);
            _endRewards = UiKit.Label(rew, "", 40, UiKit.Ink, TextAnchor.MiddleLeft, false);
            _endRewards.rectTransform.Stretch(36f);
            var row = UiKit.Rect(_end, "Boutons").Place(0.08f, 0.1f, 0.92f, 0.2f);
            UiKit.Row(row, 30f);
            UiKit.Button(row, "REJOUER", Palette.Gold, () => _d.Rematch(), 46);
            UiKit.Button(row, "MENU", Palette.You, () => _d.QuitToMenu(), 46);
            UiKit.Button(row, "PARTAGER", Palette.Mint, ShareClip, 46);
        }

        /// <summary>Clip des meilleurs moments (module Clips, via le contrat Core IClipRecorder).</summary>
        async void ShareClip()
        {
            if (!Services.TryGet<IClipRecorder>(out var clips) || !clips.HasClip) return;
            try { await clips.ShareBest(); }
            catch (System.Exception e) { Debug.LogException(e); }
        }

        // ============================================================
        //  Mise à jour
        // ============================================================
        void Update()
        {
            if (_d == null) return;
            var f = _d.Flow;
            bool inMatch = f.State == FlowState.Countdown || f.State == FlowState.Playing || f.State == FlowState.Ending;
            bool searching = _d.Searching || (_opponentCard.transform.parent.gameObject.activeSelf && f.State == FlowState.Countdown && _searchT < 1.4f);
            Show(_search, searching);
            if (f.State == FlowState.Idle && !_d.Searching) _opponentCard.transform.parent.gameObject.SetActive(false);
            // avec l'interface méta (Gomies.UI), l'accueil et la fin sont les siens
            bool menuHost = Services.TryGet<IMenuHost>(out _);
            Show(_home, f.State == FlowState.Idle && !_d.Searching && !menuHost);
            bool hud = inMatch && !searching;
            if (hud && !_hud.gameObject.activeSelf) InvalidateHud(); // nouvelle partie : tout réécrire
            Show(_hud, hud);
            Show(_pause, inMatch && f.Paused);
            bool ended = f.State == FlowState.Ended;
            if (menuHost) ended = false;
            if (ended && !_end.gameObject.activeSelf) FillEnd(_d.LastRewards, _d.LastRewards == null);
            Show(_end, ended);

            float dt = Time.unscaledDeltaTime;
            if (_search.gameObject.activeSelf)
            {
                if (_searchT == 0f) _hudSearchS = int.MinValue;
                _searchT += dt;
                int searchS = Mathf.RoundToInt(_searchT);
                if (_d.Searching && searchS != _hudSearchS)
                {
                    _hudSearchS = searchS;
                    _searchSub.text = $"{searchS} s · ligue {MetaStore.Instance.League().Name}";
                }
            }
            if (inMatch) RefreshHud(f);
            if (_announceT > 0f)
            {
                _announceT -= dt;
                float k = Mathf.Clamp01(_announceT / 0.35f);
                float pop = 1f + 0.25f * Mathf.Exp(-(1.3f - _announceT) * 9f);
                _announce.transform.localScale = Vector3.one * pop;
                _announce.color = new Color(1f, 1f, 1f, k);
                _announceSub.color = new Color(Palette.Gold.r, Palette.Gold.g, Palette.Gold.b, k);
            }
        }

        static void Show(Component c, bool on)
        {
            if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on);
        }

        // Valeurs affichées : on ne réécrit un texte (allocation + reconstruction du canvas)
        // que lorsqu'il change, pas à chaque image.
        int _hudScoreYou = int.MinValue, _hudScoreAi = int.MinValue, _hudSeconds = int.MinValue, _hudSearchS = int.MinValue;
        MatchPhase _hudPhase = (MatchPhase)(-1);
        float _hudFillYou = -1f, _hudFillAi = -1f;

        static readonly string[] Numbers = BuildNumbers(200);
        static string[] BuildNumbers(int n)
        {
            var a = new string[n];
            for (int i = 0; i < n; i++) a[i] = i.ToString();
            return a;
        }

        void InvalidateHud()
        {
            _hudScoreYou = _hudScoreAi = _hudSeconds = int.MinValue;
            _hudPhase = (MatchPhase)(-1);
            _hudFillYou = _hudFillAi = -1f;
        }

        static string Num(int v) => v >= 0 && v < Numbers.Length ? Numbers[v] : v.ToString();

        void RefreshHud(MatchFlow f)
        {
            int sy = f.Score(Owner.You), sa = f.Score(Owner.Ai);
            if (sy != _hudScoreYou) { _hudScoreYou = sy; _scoreYou.text = Num(sy); }
            if (sa != _hudScoreAi) { _hudScoreAi = sa; _scoreAi.text = Num(sa); }

            // -1 = illimité, -2 = prolongation, sinon secondes restantes
            int secs = !f.Setup.Timed ? -1 : f.Overtime ? -2 : Mathf.CeilToInt(f.TimeLeft);
            if (secs != _hudSeconds)
            {
                _hudSeconds = secs;
                if (secs == -1) _timer.text = "∞";
                else if (secs == -2) _timer.text = "PROL.";
                else
                {
                    _timer.text = $"{secs / 60}:{secs % 60:00}";
                    _timer.color = secs <= 10 ? Palette.Ai : Color.white;
                }
            }
            if (f.Phase != _hudPhase)
            {
                _hudPhase = f.Phase;
                _phase.text = f.Phase == MatchPhase.Deck ? "PLATEAU" : f.Phase == MatchPhase.Fall ? "CHUTE" : f.Phase == MatchPhase.Arena ? "ARÈNE" : "";
                // texte fixe pendant la partie : rafraîchi avec la phase suffit
                _oppName.text = f.Setup.opponent != null ? f.Setup.opponent.name : "";
                _pauseQuit.text = f.Setup.Ranked ? "ABANDONNER (DÉFAITE)" : "QUITTER";
            }
            float max = Mathf.Max(1f, _d.MaxEnergy);
            SetFill(_energyYou, _d.Energy(Owner.You) / max, ref _hudFillYou);
            SetFill(_energyAi, _d.Energy(Owner.Ai) / max, ref _hudFillAi);
        }

        static void SetFill(Image fill, float k, ref float last)
        {
            k = Mathf.Clamp01(k);
            if (Mathf.Abs(k - last) < 0.002f) return; // évite de salir la mise en page pour rien
            last = k;
            SetFill(fill, k);
        }

        static void SetFill(Image fill, float k) => fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(k), 1f);

        void ShowAnnounce(string title, string sub, bool big)
        {
            if (_announce == null) return;
            _announce.text = title;
            _announce.fontSize = big ? 120 : 72;
            _announceSub.text = sub ?? "";
            _announceT = 1.3f;
        }

        void Toggle(RectTransform rt)
        {
            bool on = !rt.gameObject.activeSelf;
            _duelPick.gameObject.SetActive(false);
            _trainPick.gameObject.SetActive(false);
            rt.gameObject.SetActive(on);
        }

        void CycleTrainingOpponent()
        {
            _training.difficulty = _training.difficulty == AiDifficulty.Expert ? AiDifficulty.Mannequin : _training.difficulty + 1;
            RefreshTraining();
        }

        void RefreshTraining()
        {
            _trainOpp.Caption().text = "Adversaire : " + MatchSetups.DifficultyName(_training.difficulty);
            _trainTime.Caption().text = "Durée : " + (_training.duration > 0f ? $"{_training.duration / 60f:0} min" : "illimitée");
            _trainPressure.Caption().text = "Pression (parasites) : " + (_training.pressure ? "oui" : "non");
        }

        static TrainingOptions Copy(TrainingOptions o) => new TrainingOptions
            { difficulty = o.difficulty, duration = o.duration, pressure = o.pressure, fallsPerPlayer = o.fallsPerPlayer };

        static Color DifficultyColor(AiDifficulty d) =>
            d == AiDifficulty.Facile ? Palette.Mint : d == AiDifficulty.Normal ? Palette.You : d == AiDifficulty.Difficile ? Palette.Ai : Palette.AiDeep;

        void RefreshProfile()
        {
            var meta = MetaStore.Instance;
            var p = meta.Profile;
            if (p == null || _profileName == null) return;
            var league = meta.League();
            _profileName.text = $"{(string.IsNullOrEmpty(p.name) ? "Joueur" : p.name)} · niv. {p.level}";
            _profileLeague.text = $"<color=#{league.Color.TrimStart('#')}>{league.Name}</color> · {p.trophies} trophées";
            _profileLeague.supportRichText = true;
            _profileWallet.text = $"{p.gold} or · {p.gems} gemmes";
        }

        // ============================================================
        //  Recherche
        // ============================================================
        void OnSearchStarted()
        {
            _searchT = 0f;
            _searchTitle.text = "RECHERCHE D'UN ADVERSAIRE";
            _opponentCard.transform.parent.gameObject.SetActive(false);
            _searchCancel.gameObject.SetActive(true);
        }

        void OnOpponentFound(MatchTicket t)
        {
            _searchT = 0f;
            _searchTitle.text = "ADVERSAIRE TROUVÉ !";
            _searchSub.text = "";
            _searchCancel.gameObject.SetActive(false);
            var o = t.opponent;
            var league = Rules.LeagueFor(o.trophies);
            _opponentCard.supportRichText = true;
            _opponentCard.text = $"<size=58>{o.name}</size>\nniv. {o.level} · <color=#{league.Color.TrimStart('#')}>{league.Name}</color> · {o.trophies} trophées";
            _opponentCard.transform.parent.gameObject.SetActive(true);
        }

        // ============================================================
        //  Fin
        // ============================================================
        void OnRewards(RuleResult res) => FillEnd(res, false);

        void FillEnd(RuleResult res, bool pending)
        {
            var r = _d.LastResult;
            if (r == null) return;
            _endTitle.text = r.win ? "VICTOIRE !" : "DÉFAITE";
            _endTitle.color = r.win ? Palette.Gold : Palette.Ai;
            _endReason.text = ReasonText(r) + $"  ·  toi {r.scoreYou} — {r.scoreAi} {r.opponent}";

            var s = r.stats;
            _endStats.supportRichText = true;
            _endStats.text =
                $"Fusions : <b>{s.fusions}</b>     Chutes parfaites : <b>{s.perfects}</b>\n" +
                $"Lâchers : <b>{s.drops}</b>     Éliminations : <b>{s.kills}</b>\n" +
                $"Meilleur palier : <b>{(s.best >= 0 ? Tiers.Get(s.best).Name : "—")}</b>\n" +
                $"Durée : <b>{Mathf.FloorToInt(r.duration / 60f)}:{Mathf.FloorToInt(r.duration % 60f):00}</b>";

            _endRewards.supportRichText = true;
            _endRewards.text = pending && r.mode != GameMode.Training.Key() ? "Calcul des récompenses…" : RewardsText(r, res);
        }

        static string ReasonText(MatchResult r)
        {
            switch (r.reason)
            {
                case MatchReasons.Gomyssah: return r.win ? "GOMYSSAH atteint" : "GOMYSSAH adverse";
                case MatchReasons.Overtime: return "prolongation";
                case MatchReasons.Forfeit: return "abandon";
                default: return "temps écoulé";
            }
        }

        static string RewardsText(MatchResult r, RuleResult res)
        {
            if (r.mode == GameMode.Training.Key()) return "Entraînement : aucune récompense, rien n'est enregistré.";
            if (res == null) return "Profil indisponible : récompenses non enregistrées.";
            if (!res.Ok) return "Récompenses non enregistrées : " + res.error;
            var w = res.rewards;
            var sb = new StringBuilder();
            if (r.mode == GameMode.Ranked.Key()) sb.Append($"Trophées : <b>{(w.trophies >= 0 ? "+" : "")}{w.trophies}</b>     ");
            else sb.Append("Duel amical : pas de trophées\n");
            sb.Append($"Or : <b>+{w.gold}</b>     XP : <b>+{w.xp}</b>");
            if (w.gems > 0) sb.Append($"     Gemmes : <b>+{w.gems}</b>");
            if (!string.IsNullOrEmpty(w.chest) && Catalog.Chests.TryGetValue(w.chest, out var chest)) sb.Append($"\nCoffre gagné : <b>{chest.Name}</b>");
            foreach (var e in res.events)
            {
                switch (e.type)
                {
                    case MetaEventType.LevelUp: sb.Append($"\nNiveau {e.level} ! +{e.rewardGold} or, +{e.rewardGems} gemmes"); break;
                    case MetaEventType.League: sb.Append($"\nNouvelle ligue : <b>{e.league.Name}</b>"); break;
                    case MetaEventType.Record: sb.Append($"\nRecord : {Tiers.Get(e.tier).Name} !"); break;
                    case MetaEventType.SlotsFull: sb.Append("\nEmplacements de coffre pleins"); break;
                }
            }
            if (!string.IsNullOrEmpty(res.warning)) sb.Append("\n<size=30>" + res.warning + "</size>");
            return sb.ToString();
        }
    }
}
