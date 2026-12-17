namespace Gomies.Performance
{
    /// <summary>
    /// Résolution dynamique : baisse l'échelle de rendu quand les images arrivent en retard
    /// (GPU saturé, chauffe de l'appareil), la remonte quand il y a de la marge.
    ///
    /// Mesure : temps de travail CPU/GPU (FrameTimingManager) quand l'appareil le fournit,
    /// sinon durée de l'image. Une durée d'image plafonnée par le FPS visé ne montre pas
    /// la marge : la remontée se fait alors par « essai » après un long calme, et un essai
    /// raté double l'attente du suivant (jusqu'à <see cref="MaxProbeHold"/>).
    ///
    /// C# pur, sans allocation par image.
    /// </summary>
    public sealed class FrameGovernor
    {
        // ---- réglages
        public float DownRatio = 1.10f;   // trop lent : moyenne > cible × 1,10
        public float UpRatio = 0.72f;     // marge : travail < cible × 0,72 (mesure CPU/GPU)
        public float CalmRatio = 1.03f;   // calme : durée d'image ≤ cible × 1,03 (sans mesure CPU/GPU)
        public float DownStep = 0.10f;
        public float UpStep = 0.05f;
        public float DownHold = 1.5f;     // secondes de lenteur continue avant de baisser
        public float UpHold = 5f;         // secondes de marge continue avant de remonter
        public float ProbeHold = 10f;     // calme avant un essai (sans mesure CPU/GPU)
        public float MaxProbeHold = 80f;
        public float Cooldown = 2f;       // pause après chaque changement
        public float TierDropHold = 8f;   // lenteur continue au minimum avant de proposer un palier plus bas
        public float EmaAlpha = 0.1f;

        public float Scale { get; private set; }
        public float MinScale { get; private set; }
        public float MaxScale { get; private set; }
        public float TargetMs { get; private set; }
        public float SmoothedMs => _ema;
        /// <summary>Vrai une fois si l'appareil reste trop lent au minimum : passer au palier inférieur.</summary>
        public bool WantsLowerTier { get; private set; }

        float _ema = -1f, _slowT, _fastT, _cool, _minSlowT, _probeHold, _sinceUp;
        bool _probing;

        public FrameGovernor(float startScale, float minScale, float maxScale, int targetFps)
        {
            Reset(startScale, minScale, maxScale, targetFps);
        }

        public void Reset(float startScale, float minScale, float maxScale, int targetFps)
        {
            MinScale = minScale;
            MaxScale = maxScale < minScale ? minScale : maxScale;
            Scale = Clamp(startScale);
            TargetMs = 1000f / (targetFps > 0 ? targetFps : 60);
            _ema = -1f;
            _slowT = _fastT = _minSlowT = _sinceUp = 0f;
            _cool = Cooldown;
            _probeHold = ProbeHold;
            _probing = false;
            WantsLowerTier = false;
        }

        public void SetTargetFps(int fps)
        {
            TargetMs = 1000f / (fps > 0 ? fps : 60);
            _ema = -1f;
            _slowT = _fastT = _minSlowT = 0f;
            _cool = Cooldown;
        }

        /// <summary>
        /// Une image. <paramref name="frameMs"/> = durée de l'image ; <paramref name="workMs"/> =
        /// max(CPU, GPU) si connu, sinon négatif. Renvoie vrai si <see cref="Scale"/> a changé.
        /// </summary>
        public bool Step(float dt, float frameMs, float workMs)
        {
            if (dt <= 0f || frameMs <= 0f) return false;
            bool hasWork = workMs > 0f;
            float ms = hasWork ? workMs : frameMs;
            float cap = TargetMs * 3f; // un chargement ponctuel ne fait pas tout basculer
            if (ms > cap) ms = cap;
            _ema = _ema < 0f ? ms : _ema + (ms - _ema) * EmaAlpha;

            if (_cool > 0f) { _cool -= dt; return false; }
            _sinceUp += dt;

            // ---- trop lent : on baisse (travail CPU/GPU si connu, sinon durée d'image)
            if (_ema > TargetMs * DownRatio)
            {
                _slowT += dt;
                _fastT = 0f;
                if (Scale <= MinScale + 1e-4f)
                {
                    _minSlowT += dt;
                    if (_minSlowT >= TierDropHold) WantsLowerTier = true;
                    return false;
                }
                if (_slowT >= DownHold)
                {
                    // un essai de remontée qui échoue vite : attendre plus longtemps la prochaine fois
                    if (_probing && _sinceUp < DownHold + Cooldown + 3f)
                        _probeHold = _probeHold * 2f > MaxProbeHold ? MaxProbeHold : _probeHold * 2f;
                    _probing = false;
                    return Change(Scale - DownStep);
                }
                return false;
            }
            _slowT = 0f;
            _minSlowT = 0f;

            // ---- marge : on remonte
            if (Scale >= MaxScale - 1e-4f) { _fastT = 0f; return false; }
            bool roomy = hasWork ? _ema < TargetMs * UpRatio : _ema <= TargetMs * CalmRatio;
            if (!roomy) { _fastT = 0f; return false; }
            _fastT += dt;
            float hold = hasWork ? UpHold : _probeHold;
            if (_fastT < hold) return false;
            _probing = !hasWork;
            _sinceUp = 0f;
            return Change(Scale + UpStep);
        }

        /// <summary>À appeler après avoir changé de palier sur proposition du régulateur.</summary>
        public void AcknowledgeTierDrop()
        {
            WantsLowerTier = false;
            _minSlowT = 0f;
        }

        bool Change(float s)
        {
            float next = Clamp(QualityProfiles.Quantize(s));
            _slowT = _fastT = 0f;
            _cool = Cooldown;
            if (System.Math.Abs(next - Scale) < 1e-4f) return false;
            Scale = next;
            return true;
        }

        float Clamp(float s) => s < MinScale ? MinScale : s > MaxScale ? MaxScale : s;
    }
}
