using Gomies.Core;
using Unity.Profiling;
using UnityEngine;

namespace Gomies.Performance
{
    /// <summary>
    /// Mesures et budgets (builds de développement et éditeur seulement, ajouté par PerformanceDirector).
    ///  - Compteurs : durée d'image (moyenne, p95), draw calls, SetPass, triangles, GC alloué par image, mémoire.
    ///  - Toutes les 5 s pendant une partie : comparaison au budget du palier, avertissement dans la console
    ///    si dépassement (une fois par type de dépassement et par partie, pour ne pas noyer la console).
    ///  - Panneau à l'écran : F3, ou appui à 4 doigts sur mobile.
    /// </summary>
    public sealed class PerfMonitor : MonoBehaviour
    {
        public static bool Visible;
        const float Window = 5f;

        ProfilerRecorder _draws, _setPass, _tris, _gcAlloc, _mem;
        readonly FrameStats _frames = new FrameStats(300);
        long _gcSum, _drawMax, _setPassMax, _trisMax;
        int _n;
        float _t;
        bool _inMatch;
        BudgetFlags _reported;
        PerfSample _last;
        BudgetFlags _lastFlags;
        string _text = "";
        float _textT;
        GUIStyle _style;
        bool _fourFingersDown;

        void OnEnable()
        {
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _mem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            GameEvents.PhaseChanged += OnPhase;
        }

        void OnDisable()
        {
            _draws.Dispose(); _setPass.Dispose(); _tris.Dispose(); _gcAlloc.Dispose(); _mem.Dispose();
            GameEvents.PhaseChanged -= OnPhase;
        }

        void OnPhase(MatchPhase p)
        {
            bool inMatch = p == MatchPhase.Deck || p == MatchPhase.Fall || p == MatchPhase.Arena;
            if (inMatch && !_inMatch) { _reported = BudgetFlags.None; ResetWindow(); }
            _inMatch = inMatch;
        }

        void Update()
        {
            ReadToggle();
            float dt = Time.unscaledDeltaTime;
            _frames.Add(dt * 1000f);
            _n++;
            _gcSum += Last(_gcAlloc);
            _drawMax = Max(_drawMax, Last(_draws));
            _setPassMax = Max(_setPassMax, Last(_setPass));
            _trisMax = Max(_trisMax, Last(_tris));

            _t += dt;
            if (_t >= Window) CloseWindow();

            if (Visible && (_textT -= dt) <= 0f) { _textT = 0.25f; _text = BuildText(); }
        }

        void CloseWindow()
        {
            var info = PerformanceDirector.Instance;
            _last = new PerfSample
            {
                frameMsAvg = _frames.Average,
                frameMsP95 = _frames.Percentile(0.95f),
                drawCalls = _draws.Valid ? _drawMax : -1,
                setPassCalls = _setPass.Valid ? _setPassMax : -1,
                triangles = _tris.Valid ? _trisMax : -1,
                gcAllocBytesPerFrame = _gcAlloc.Valid && _n > 0 ? _gcSum / _n : -1,
                usedMemoryMB = _mem.Valid ? _mem.LastValue / (1024 * 1024) : -1,
            };
            var tier = info != null ? info.Tier : QualityTier.High;
            var budget = PerfBudgets.For(tier, info != null ? info.TargetFrameRate : 60);
            _lastFlags = PerfBudgets.Check(_last, budget);

            // hors partie (menus, chargements) : pas d'avertissement
            var fresh = _lastFlags & ~_reported;
            if (_inMatch && fresh != BudgetFlags.None)
            {
                _reported |= fresh;
                Debug.LogWarning($"[Gomies] Budget {tier} dépassé : {PerfBudgets.Describe(fresh, _last, budget)}");
            }
            ResetWindow();
        }

        void ResetWindow()
        {
            _t = 0f; _n = 0; _gcSum = 0; _drawMax = _setPassMax = _trisMax = 0;
            _frames.Clear();
        }

        static long Last(ProfilerRecorder r) => r.Valid ? r.LastValue : 0;
        static long Max(long a, long b) => a > b ? a : b;

        // ------------------------------------------------------------------ panneau
        void ReadToggle()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.f3Key.wasPressedThisFrame) Visible = !Visible;
            var ts = UnityEngine.InputSystem.Touchscreen.current;
            if (ts == null) return;
            int down = 0;
            foreach (var t in ts.touches) if (t.press.isPressed) down++;
            if (down >= 4 && !_fourFingersDown) Visible = !Visible;
            _fourFingersDown = down >= 4;
        }

        string BuildText()
        {
            var d = PerformanceDirector.Instance;
            string head = d != null
                ? $"Palier {d.Tier}{(d.TierIsAuto ? " (auto)" : " (forcé)")} · {d.TargetFrameRate} FPS{(d.BatterySaver ? " éco" : "")} · rendu ×{d.RenderScale:0.00}"
                : "Palier High (module absent)";
            float avg = _frames.Average;
            return head
                 + $"\nImage {avg:0.0} ms ({(avg > 0f ? 1000f / avg : 0f):0} FPS) · p95 {_frames.Percentile(0.95f):0.0} ms"
                 + $"\nDraw calls {Last(_draws)} · SetPass {Last(_setPass)} · triangles {Last(_tris) / 1000}k"
                 + $"\nGC {Last(_gcAlloc)} o/image · mémoire {(_mem.Valid ? _mem.LastValue / (1024 * 1024) : 0)} Mo"
                 + $"\nBudget (5 s) : {(_lastFlags == BudgetFlags.None ? "OK" : _lastFlags.ToString())}";
        }

        void OnGUI()
        {
            if (!Visible) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.Max(14, Screen.height / 70), wordWrap = false };
                _style.normal.textColor = Color.white;
            }
            float w = Screen.width * 0.94f;
            GUI.Box(new Rect(Screen.width * 0.03f, Screen.height * 0.05f, w, _style.fontSize * 7.5f), _text, _style);
        }
    }
}
