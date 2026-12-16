using Gomies.Core;
using UnityEngine;

namespace Gomies.Feedback
{
    /// <summary>
    /// Effets visuels de partie, déclenchés par GameEvents / GameFeedback
    /// (mêmes paramètres que les fx.goo.burst du prototype) : gouttes de gelée,
    /// étincelles et onde de fusion, éclaboussures d'atterrissage, confettis
    /// de victoire, pulse post-process. La secousse caméra reste dans CameraRig
    /// (GameEvents.CameraShake), déjà émise par l'arène et la chute.
    /// </summary>
    public sealed class FxManager : MonoBehaviour
    {
        public static FxManager Instance { get; private set; }

        public ParticleFx Goo { get; private set; }
        public ParticleFx Sparkles { get; private set; }
        public ParticleFx Rings { get; private set; }
        public ParticleFx Confetti { get; private set; }
        public PostPulse Pulse { get; private set; }

        Transform _floor;
        Material _goo, _glowAdd, _ringAdd, _confettiMat;
        Mesh _ico, _quad;
        Texture2D _star, _ring;
        bool _ok;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            var lib = FeedbackLibrary.Load();

            Shader gooSh = lib.gooShader != null ? lib.gooShader : Shader.Find("Gomies/Goo");
            Shader glowSh = lib.glowShader != null ? lib.glowShader : Shader.Find(ShaderIds.GlowShader);
            if (gooSh == null || glowSh == null)
            {
                Debug.LogError("[Gomies] FxManager : shaders Gomies/Goo ou Gomies/Glow introuvables (Resources/GomiesFeedback.asset).");
                return;
            }

            _ico = FxAssets.Icosahedron();
            _quad = FxAssets.ConfettiQuad();
            _star = FxAssets.Make(FxAssets.Sprite.Star);
            _ring = FxAssets.Make(FxAssets.Sprite.Ring);

            _goo = new Material(gooSh) { name = "FxGoo" };
            _glowAdd = GlowMaterial(glowSh, "FxSparkle", _star, additive: true, intensity: 1.6f);
            _ringAdd = GlowMaterial(glowSh, "FxRing", _ring, additive: true, intensity: 1.2f);
            _confettiMat = GlowMaterial(glowSh, "FxConfetti", Texture2D.whiteTexture, additive: false, intensity: 1f);

            // plan de rebond des gouttes (y = sol de l'arène)
            _floor = new GameObject("FxFloor").transform;
            _floor.SetParent(transform, false);
            _floor.position = new Vector3(0f, lib.floorY, 0f);

            Goo = ParticleFx.Goo(transform, _goo, _ico, lib.maxGoo, _floor);
            Sparkles = ParticleFx.Sparkles(transform, _glowAdd, lib.maxSparkles);
            Rings = ParticleFx.Rings(transform, _ringAdd, 24);
            Confetti = ParticleFx.Confetti(transform, _confettiMat, _quad, lib.maxConfetti);

            Pulse = gameObject.AddComponent<PostPulse>();
            Pulse.Init(lib.pulseStrength);
            _ok = true;
        }

        static Material GlowMaterial(Shader sh, string name, Texture tex, bool additive, float intensity)
        {
            var m = new Material(sh) { name = name };
            m.SetTexture("_BaseMap", tex);
            m.SetColor(ShaderIds.BaseColor, Color.white);
            m.SetFloat(ShaderIds.GlowIntensity, intensity);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One
                                                     : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            return m;
        }

        void OnEnable()
        {
            GameEvents.GomieLanded += OnLanded;
            GameEvents.GomieMerged += OnMerged;
            GameEvents.GomieDied += OnDied;
            GameEvents.MatchEnded += OnMatchEnded;
            GameEvents.PhaseChanged += OnPhase;
            GameFeedback.Splat += OnSplat;
            GameFeedback.ProjectileHit += OnProjectileHit;
            GameFeedback.SpellCast += OnSpell;
        }

        void OnDisable()
        {
            GameEvents.GomieLanded -= OnLanded;
            GameEvents.GomieMerged -= OnMerged;
            GameEvents.GomieDied -= OnDied;
            GameEvents.MatchEnded -= OnMatchEnded;
            GameEvents.PhaseChanged -= OnPhase;
            GameFeedback.Splat -= OnSplat;
            GameFeedback.ProjectileHit -= OnProjectileHit;
            GameFeedback.SpellCast -= OnSpell;
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            foreach (Object o in new Object[] { _goo, _glowAdd, _ringAdd, _confettiMat, _ico, _quad, _star, _ring })
                if (o != null) Destroy(o);
        }

        static float R(int tier) => Tiers.All[Mathf.Clamp(tier, 0, Tiers.All.Length - 1)].R;

        // ---------- réactions ----------

        // fall.js : burst(at, candy, n 18, power 8, up 7, size 0.14) + anneau au sol
        void OnLanded(Owner o, int tier, Vector3 p)
        {
            if (!_ok) return;
            Color c = Palette.OwnerColor(o);
            Goo.Burst(p, Palette.RandomCandy(), 12, 8f, 7f, 0.14f);
            Goo.Burst(p, c, 6, 6f, 5f, 0.12f);
            Rings.Ring(p, c * 0.9f, 2.2f + R(tier) * 2.5f, 0.4f);
        }

        // arenaSim.js : deux bursts (camp + bonbon) taille ∝ R du nouveau palier
        void OnMerged(Owner o, int tier, Vector3 p)
        {
            if (!_ok) return;
            float r = R(tier);
            Color c = Palette.OwnerColor(o);
            Goo.Burst(p, c, 14, 7f, 6f, r * 0.24f);
            Goo.Burst(p, Palette.RandomCandy(), 10, 6f, 5f, r * 0.2f);
            Sparkles.Sparkle(p + Vector3.up * r * 0.5f, Palette.Gold, 6 + tier * 4, r, 4f + tier, 0.5f + r * 0.25f);
            Rings.Ring(p, Color.Lerp(c, Palette.Gold, 0.5f), 3f + r * 4f, 0.5f);

            if (tier >= 3) Pulse.Pulse(Mathf.InverseLerp(2f, Tiers.FinalTier, tier) * (o == Owner.You ? 1f : 0.6f));
            if (tier >= Tiers.FinalTier)
            {
                Sparkles.Sparkle(p + Vector3.up * r, Palette.Cream, 40, r * 2f, 9f, 1f);
                Confetti.ConfettiBurst(p, 60);
                Pulse.Pulse(1f);
            }
        }

        // arenaSim.js : burst(pos, candy, n 22, power 9, up 8, size r·0.3, life 0.9)
        void OnDied(Owner o, int tier, Vector3 p)
        {
            if (!_ok) return;
            float r = R(tier);
            Goo.Burst(p, Palette.RandomCandy(), 22, 9f, 8f, r * 0.3f, 0.9f);
            Rings.Ring(p, Palette.OwnerColor(o) * 0.7f, 2f + r * 3f, 0.35f);
        }

        void OnSplat(float s, Vector3 p, Color c)
        {
            if (!_ok) return;
            s = Mathf.Clamp(s, 0.2f, 1.5f);
            Goo.Burst(p, c, Mathf.RoundToInt(8 + 10 * s), 4f + 4f * s, 4f + 3f * s, 0.1f + 0.06f * s);
            if (s >= 0.6f) Rings.Ring(p, c * 0.8f, 1.5f + 2f * s, 0.35f);
        }

        // arenaSim.js : burst(pos, color, n 16, power 10, up 5, size 0.13, life 0.6, grav 14)
        void OnProjectileHit(Vector3 p, Color c)
        {
            if (!_ok) return;
            Goo.Burst(p, c, 10, 8f, 4f, 0.1f, 0.5f);
            Sparkles.Sparkle(p, c, 4, 0.3f, 3f, 0.4f);
        }

        void OnSpell(Vector3 p, Color c)
        {
            if (!_ok) return;
            Sparkles.Sparkle(p, c, 18, 1.5f, 5f, 0.7f);
            Rings.Ring(p, c, 6f, 0.6f);
        }

        // main.js : victoire → confettis(100) au-dessus de l'arène
        void OnMatchEnded(MatchResult r)
        {
            if (!_ok || !r.win) return;
            Confetti.ConfettiBurst(Vector3.zero, 100);
            Pulse.Pulse(0.8f);
        }

        void OnPhase(MatchPhase phase)
        {
            // nouvelle partie : on nettoie (main.js : fx.confetti.clear())
            if (_ok && (phase == MatchPhase.Home || phase == MatchPhase.Deck))
            {
                Goo.Clear(); Sparkles.Clear(); Rings.Clear(); Confetti.Clear();
            }
        }
    }
}
