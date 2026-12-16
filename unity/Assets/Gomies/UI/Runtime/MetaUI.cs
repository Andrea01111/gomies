using System;
using System.Collections.Generic;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// Interface hors partie (style jeu mobile, portrait) : barre du haut (niveau, or, gemmes),
    /// 5 onglets (Boutique, Collection, Combat, Quêtes, Profil), pages (chemin des ligues),
    /// fenêtres (coffres, cartes, confirmations) et écran de fin de partie.
    ///
    /// Branchements :
    ///  - lit / modifie le profil UNIQUEMENT via MetaStore (Act) ;
    ///  - COMBAT / REJOUER / MENU passent par IMatchLauncher (Services) ; sans flux de match
    ///    enregistré, un duel de démonstration simule le résultat (validation de la méta) ;
    ///  - se cache pendant la partie (PhaseChanged Deck/Fall/Arena), affiche la fin sur MetaStore.MatchReported ;
    ///  - textes par clés (Loc, Gomies.Options) ; se reconstruit quand la langue, la taille du texte
    ///    ou le mode daltonien changent (OptionsStore.ChangedWhat).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MetaUI : MonoBehaviour, IMenuHost
    {
        [Tooltip("Police de l'interface (Lilita One). Assignée par Gomies > Setup > 7. Interface.")]
        [SerializeField] Font font;
        [Tooltip("Sans flux de match enregistré (IMatchLauncher), COMBAT ouvre un duel simulé.")]
        [SerializeField] bool demoMatchWhenNoLauncher = true;

        public static MetaUI Instance { get; private set; }

        public MetaStore Store => MetaStore.Instance;
        public PlayerProfile Profile => Store.Profile;
        public GomiePreview Preview { get; private set; }

        UIDocument _doc;
        VisualElement _root, _safe, _content, _pages, _popups, _toasts, _loading;
        TopBar _topBar;
        NavBar _nav;
        readonly List<MetaScreen> _tabs = new List<MetaScreen>();
        int _tab = -1;
        MetaPage _page;
        EndScreen _end;
        readonly Queue<Popup> _popupQueue = new Queue<Popup>();
        Popup _popup;
        bool _busy, _inMatch, _ready;
        MatchResult _lastResult;
        IVisualElementScheduledItem _ticker;

        public const int TabShop = 0, TabCollection = 1, TabHome = 2, TabQuests = 3, TabProfile = 4;

        // ------------------------------------------------------------------ cycle de vie
        void Awake()
        {
            Instance = this;
            _doc = GetComponent<UIDocument>();
            OptionsStore.Ensure();
            Preview = GomiePreview.Create();
        }

        void OnEnable()
        {
            // abonné AVANT MetaStore.Init : MatchEnded arrive ici avant le rapport de la méta
            GameEvents.MatchEnded += OnMatchEnded;
            GameEvents.PhaseChanged += OnPhaseChanged;
            OptionsStore.Ensure().ChangedWhat += OnOptionsChanged;
            Services.Register<IMenuHost>(this); // le module Match n'affiche plus son accueil ni sa fin
            if (_started && Store.Ready) Connect(); // réactivation après un OnDisable
            Build();
        }

        bool _started;

        void Connect()
        {
            Store.Changed -= OnProfileChanged;
            Store.MatchReported -= OnMatchReported;
            Store.Changed += OnProfileChanged;
            Store.MatchReported += OnMatchReported;
            _ready = true;
        }

        void OnDisable()
        {
            GameEvents.MatchEnded -= OnMatchEnded;
            GameEvents.PhaseChanged -= OnPhaseChanged;
            if (OptionsStore.Instance != null) OptionsStore.Instance.ChangedWhat -= OnOptionsChanged;
            Services.Unregister<IMenuHost>(this);
            if (MetaStore.Instance != null)
            {
                MetaStore.Instance.Changed -= OnProfileChanged;
                MetaStore.Instance.MatchReported -= OnMatchReported;
            }
            _ready = false;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (Preview != null) Destroy(Preview.gameObject);
        }

        async void Start()
        {
            try
            {
                if (_root == null) Build(); // UIDocument pas prêt dans OnEnable
                if (!Store.Ready) await Store.Init();
                _started = true;
                Connect();
                _loading.Show(false);
                OnProfileChanged(Profile);
                SelectTab(TabHome, false);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Toast(Loc.T("common.profile_unavailable", e.Message));
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        // ------------------------------------------------------------------ construction
        void Build()
        {
            if (_doc.rootVisualElement == null) return;
            _ticker?.Pause();
            _root = _doc.rootVisualElement;
            _root.Clear();
            _root.style.flexGrow = 1;
            UiTheme.TextScale = OptionsStore.Instance?.TextScale ?? 1f;
            if (font != null) _root.style.unityFontDefinition = FontDefinition.FromFont(font);
            _root.BgGrad(UiTheme.SkyTop, UiTheme.SkyMid, UiTheme.SkyBottom);

            _safe = new VisualElement().Fill().Col();
            _root.Add(_safe);
            _root.RegisterCallback<GeometryChangedEvent>(_ => ApplySafeArea());

            _topBar = new TopBar(this);
            _content = new VisualElement().Grow().Clip();
            _nav = new NavBar(this);
            _safe.With(_topBar.Root, _content, _nav.Root);

            _tabs.Clear();
            _tabs.Add(new ShopScreen(this));
            _tabs.Add(new CollectionScreen(this));
            _tabs.Add(new HomeScreen(this));
            _tabs.Add(new QuestsScreen(this));
            _tabs.Add(new ProfileScreen(this));
            foreach (var s in _tabs)
            {
                s.Root.Fill().Show(false);
                _content.Add(s.Root);
            }

            _pages = new VisualElement().Fill().NoPick();
            _popups = new VisualElement().Fill().NoPick();
            _toasts = new VisualElement().Abs(0, 220, 0, null).Col(Justify.FlexStart, Align.Center).NoPick();
            _loading = new VisualElement().Fill().Center().Bg(UiTheme.SkyMid).With(Ui.Text(Loc.T("common.loading"), UiTheme.FontL));
            _root.With(_pages, _popups, _toasts, _loading);
            _loading.Show(!_ready);

            _tab = -1;
            if (_ready)
            {
                OnProfileChanged(Profile);
                SelectTab(TabHome, false);
            }

            _ticker = _root.schedule.Execute(Tick).Every(500);
        }

        void ApplySafeArea()
        {
            var panel = _root.panel;
            if (panel == null || Screen.width <= 0 || Screen.height <= 0) return;
            var size = _root.layout.size;
            if (float.IsNaN(size.x) || size.x <= 0) return;
            float kx = size.x / Screen.width, ky = size.y / Screen.height;
            var sa = Screen.safeArea;
            _safe.style.left = sa.xMin * kx;
            _safe.style.right = (Screen.width - sa.xMax) * kx;
            _safe.style.top = (Screen.height - sa.yMax) * ky;
            _safe.style.bottom = sa.yMin * ky;
        }

        /// <summary>Langue, taille du texte ou couleurs changées : tout reconstruire en gardant l'onglet (et les réglages ouverts).</summary>
        void OnOptionsChanged(OptionsChange change)
        {
            if ((change & OptionsChange.Layout) == 0 || _doc == null || _doc.rootVisualElement == null) return;
            if (_inMatch || _end != null) { _rebuildPending = true; return; }
            Rebuild();
        }

        bool _rebuildPending;

        void Rebuild()
        {
            _rebuildPending = false;
            int tab = _tab;
            bool settingsOpen = _page is SettingsPage;
            _page?.OnHide();
            _page = null;
            _popup = null;
            _popupQueue.Clear();
            Build();
            if (!_ready) return;
            if (tab >= 0) SelectTab(tab, false);
            if (settingsOpen) OpenPage(new SettingsPage(this), false);
        }

        // ------------------------------------------------------------------ navigation
        public int CurrentTab => _tab;

        public void SelectTab(int index, bool animate = true)
        {
            if (!_ready) return;
            index = Mathf.Clamp(index, 0, _tabs.Count - 1);
            ClosePage();
            if (index == _tab) { _tabs[index].OnReselect(); return; }
            int prev = _tab;
            if (prev >= 0) { _tabs[prev].Root.Show(false); _tabs[prev].OnHide(); }
            _tab = index;
            var s = _tabs[index];
            s.Root.Show(true);
            s.Refresh(Profile);
            s.OnShow();
            if (animate && prev >= 0) Tween.SlideIn(s.Root, (index > prev ? 1f : -1f) * 260f);
            _nav.SetActive(index);
            UpdatePreviewHost();
        }

        public void OpenPage(MetaPage page) => OpenPage(page, true);

        public void OpenPage(MetaPage page, bool animate)
        {
            ClosePage();
            _page = page;
            _pages.pickingMode = PickingMode.Position;
            _pages.Add(page.Root);
            page.Root.Fill();
            page.Refresh(Profile);
            page.OnShow();
            if (animate) Tween.SlideIn(page.Root, 400f, 0.25f);
            UpdatePreviewHost();
        }

        public void ClosePage()
        {
            if (_page == null) return;
            _page.OnHide();
            _page.Root.RemoveFromHierarchy();
            _page = null;
            _pages.pickingMode = PickingMode.Ignore;
            UpdatePreviewHost();
        }

        /// <summary>Branche l'aperçu 3D sur l'élément de l'écran visible (ou le coupe).</summary>
        public void UpdatePreviewHost()
        {
            if (Preview == null) return;
            VisualElement host = null;
            if (!_inMatch && _end == null && _page == null && _tab >= 0) host = _tabs[_tab].PreviewHost;
            Preview.Attach(host);
        }

        // ------------------------------------------------------------------ profil
        void OnProfileChanged(PlayerProfile p)
        {
            if (p == null || !_ready) return;
            _topBar.Refresh(p);
            _nav.Refresh(p);
            if (_tab >= 0) _tabs[_tab].Refresh(p);
            _page?.Refresh(p);
            Preview?.ApplySkin(p);
        }

        void Tick()
        {
            if (!_ready || Profile == null) return;
            long now = Fmt.NowMs();
            if (_tab >= 0) _tabs[_tab].Tick(now);
            _page?.Tick(now);
            _popup?.Tick(now);
            _nav.Refresh(Profile);
        }

        /// <summary>
        /// Exécute une action de la méta. Anti double-tap, erreurs en toast,
        /// événements (niveau, ligue) affichés en fenêtre.
        /// </summary>
        public async void Act(string action, ActionArgs args, Action<RuleResult> onOk = null)
        {
            if (_busy || !_ready) return;
            _busy = true;
            RuleResult res;
            try { res = await Store.Act(action, args); }
            catch (Exception e)
            {
                Debug.LogException(e);
                Toast(Loc.T("common.action_failed"));
                _busy = false;
                return;
            }
            _busy = false;
            if (!res.Ok)
            {
                Toast(Loc.Error(res.error), true);
                return;
            }
            if (!string.IsNullOrEmpty(res.warning)) Toast(Loc.Error(res.warning), true);
            onOk?.Invoke(res);
            ShowEvents(res);
        }

        public void ShowEvents(RuleResult res)
        {
            foreach (var ev in res.events)
            {
                switch (ev.type)
                {
                    case MetaEventType.LevelUp: ShowPopup(Popups.LevelUp(this, ev)); break;
                    case MetaEventType.League: ShowPopup(Popups.NewLeague(this, ev.league)); break;
                    case MetaEventType.SlotsFull: Toast(Loc.T("home.slots_full"), true); break;
                }
            }
        }

        // ------------------------------------------------------------------ fenêtres
        public void ShowPopup(Popup p)
        {
            if (_popup != null) { _popupQueue.Enqueue(p); return; }
            _popup = p;
            _popups.pickingMode = PickingMode.Position;
            _popups.Add(p.Root);
            p.Root.Fill();
            p.Open();
        }

        public void ClosePopup(Popup p)
        {
            if (p != _popup) return;
            p.Root.RemoveFromHierarchy();
            _popup = null;
            _popups.pickingMode = PickingMode.Ignore;
            if (_popupQueue.Count > 0) ShowPopup(_popupQueue.Dequeue());
        }

        public void Toast(string text, bool warn = false)
        {
            if (_toasts == null || string.IsNullOrEmpty(text)) return;
            var t = Ui.Text(text, UiTheme.FontM).Pad(18, 40).Radius(40).Bg(warn ? new Color(0.75f, 0.2f, 0.35f, 0.95f) : UiTheme.PanelDark).Mar(0, 60, 14, 60);
            _toasts.Add(t);
            Tween.Pop(t);
            t.schedule.Execute(() => Tween.FadeOut(t, 0.3f, t.RemoveFromHierarchy)).StartingIn(2200);
        }

        // ------------------------------------------------------------------ partie
        public void StartMatch() => Launch(l => l.StartMatch(), true);

        /// <summary>Duel amical contre l'IA (fenêtre DUEL IA de l'accueil).</summary>
        public void StartDuel(AiDifficulty difficulty) => Launch(l => l.StartDuel(difficulty), false);

        /// <summary>Entraînement, rien n'est enregistré (fenêtre ENTRAÎNEMENT de l'accueil).</summary>
        public void StartTraining(AiDifficulty opponent, float duration, bool pressure) =>
            Launch(l => l.StartTraining(opponent, duration, pressure), false);

        void Launch(Action<IMatchLauncher> start, bool demoFallback)
        {
            if (!_ready || _inMatch) return;
            CloseEnd();
            if (Services.TryGet<IMatchLauncher>(out var launcher))
            {
                start(launcher);
                // la recherche d'adversaire (module Match) s'affiche à la place du menu ;
                // une recherche annulée renvoie PhaseChanged(Home)
                if (launcher.Busy) SetInMatch(true);
                return;
            }
            if (demoFallback && demoMatchWhenNoLauncher) ShowPopup(Popups.DemoMatch(this));
            else Toast(Loc.T("home.duel_not_wired"), true);
        }

        public void BackToMenu()
        {
            CloseEnd();
            if (Services.TryGet<IMatchLauncher>(out var launcher)) launcher.QuitToMenu();
            SetInMatch(false);
            SelectTab(TabHome, false);
        }

        void OnPhaseChanged(MatchPhase phase)
        {
            if (phase == MatchPhase.Deck || phase == MatchPhase.Fall || phase == MatchPhase.Arena) SetInMatch(true);
            else if (phase == MatchPhase.Home) { CloseEnd(); SetInMatch(false); }
            // End : l'écran de fin s'ouvre sur MatchReported
        }

        bool IMenuHost.Visible => !_inMatch;

        void SetInMatch(bool on)
        {
            _inMatch = on;
            if (_root != null) _root.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            UpdatePreviewHost();
        }

        void OnMatchEnded(MatchResult result) => _lastResult = result;

        void OnMatchReported(RuleResult res)
        {
            // image suivante : tous les abonnés de MatchEnded ont été servis
            _root?.schedule.Execute(() => ShowEnd(res, _lastResult ?? new MatchResult()));
        }

        void ShowEnd(RuleResult res, MatchResult result)
        {
            CloseEnd();
            _inMatch = false;
            _root.style.display = DisplayStyle.Flex;
            ClosePage();
            _end = new EndScreen(this, result, res);
            _pages.pickingMode = PickingMode.Position;
            _pages.Add(_end.Root);
            _end.Root.Fill();
            _end.Play();
            UpdatePreviewHost();
        }

        public void CloseEnd()
        {
            if (_end == null) return;
            var events = _end.Report;
            _end.Root.RemoveFromHierarchy();
            _end = null;
            _pages.pickingMode = _page != null ? PickingMode.Position : PickingMode.Ignore;
            if (events != null) ShowEvents(events);
            UpdatePreviewHost();
            if (_rebuildPending) Rebuild();
        }
    }
}
