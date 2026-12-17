// ============================================================
// GOMIES — FallFx : le « juice » de la chute (fx.goo.burst et
// fx.rings.pulse du prototype). S'abonne aux événements de FallPhase :
// éclaboussures de gelée à l'apparition, aux chocs, à l'atterrissage,
// anneaux dorés pour la chute parfaite et la fusion, traînée du
// turbo/plongeon, lignes de vitesse autour du joueur en chute rapide
// (coupées par « réduire les animations »). Deux ParticleSystem + un
// petit pool d'anneaux.
// ============================================================
using System.Collections.Generic;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    [RequireComponent(typeof(FallPhase))]
    public class FallFx : MonoBehaviour
    {
        FallPhase _phase;
        ParticleSystem _goo, _wind;
        readonly List<Ring> _rings = new List<Ring>();
        Mesh _ringMesh;
        float _trailT, _windAcc;

        class Ring { public Transform tr; public Material mat; public float t, life, size; public bool on; }

        void Awake()
        {
            _phase = GetComponent<FallPhase>();
            var go = new GameObject("GooFx");
            go.transform.SetParent(transform, false);
            _goo = go.AddComponent<ParticleSystem>();
            _goo.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _goo.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.6f;
            var em = _goo.emission;
            em.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = ProcMesh.Sphere(1);
            r.sharedMaterial = FallMaterials.Particle();
            var col = _goo.colorOverLifetime;
            col.enabled = false;
            var size = _goo.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            _ringMesh = ProcMesh.Torus(1f, 0.07f, 6, 48);
            _wind = CreateWind();
        }

        // lignes de vitesse : fines particules étirées qui défilent vers le haut
        ParticleSystem CreateWind()
        {
            var go = new GameObject("WindFx");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0f;
            var em = ps.emission;
            em.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.07f;
            r.lengthScale = 2f;
            r.sharedMaterial = FallMaterials.Streak();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            return ps;
        }

        void UpdateWind(float dt)
        {
            var you = _phase && _phase.Running ? _phase.You : null;
            if (you == null || you.State != FallState.Falling || !you.Body || Accessibility.ReduceMotion) { _windAcc = 0f; return; }
            var cfg = _phase.config ? _phase.config : FallConfig.Active;
            var v = you.Body.Vel();
            float k = Mathf.InverseLerp(0.45f, 1f, -v.y / Mathf.Max(1f, cfg.fall.maxSpeed));
            if (you.TurboT > 0f || you.DiveT > 0f) k = Mathf.Max(k, 0.7f);
            if (k <= 0f) { _windAcc = 0f; return; }
            _windAcc += dt * Mathf.Lerp(10f, 70f, k);
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            var p = you.Body.position;
            float rise = Mathf.Max(8f, -v.y) * 0.5f;
            while (_windAcc >= 1f)
            {
                _windAcc -= 1f;
                float a = Random.value * Mathf.PI * 2f, rad = Random.Range(1.4f, 4.2f);
                // devant le Gomie (en dessous) : il les traverse en tombant
                ep.position = p + new Vector3(Mathf.Cos(a) * rad, -Random.Range(1f, 7f), Mathf.Sin(a) * rad);
                ep.velocity = new Vector3(v.x * 0.6f, rise, v.z * 0.6f);
                ep.startSize = Random.Range(0.035f, 0.07f);
                ep.startLifetime = Random.Range(0.25f, 0.4f);
                ep.startColor = new Color(0.8f, 0.92f, 1f, 0.3f + 0.45f * k);
                _wind.Emit(ep, 1);
            }
        }

        void OnEnable() { if (_phase) _phase.Event += OnEvent; }
        void OnDisable() { if (_phase) _phase.Event -= OnEvent; }

        void OnEvent(FallEvent e)
        {
            var cfg = _phase.config ? _phase.config : FallConfig.Active;
            var own = Palette.OwnerColor(e.Owner);
            switch (e.Kind)
            {
                case FallEventKind.Spawn:
                    Burst(e.Position, own, 8, 3f, 3.5f, 0.1f, 0.5f);
                    Pulse(new Vector3(e.Position.x, cfg.DeckY + 0.05f, e.Position.z), own, 1.8f, 0.45f);
                    break;
                case FallEventKind.Hit:
                    Burst(e.Position, own, 6, 3f + e.Strength * 2f, 2f, 0.1f, 0.45f);
                    break;
                case FallEventKind.Fuse:
                    Burst(e.Position, cfg.gold, 18, 8f, 7f, 0.14f, 0.8f);
                    Pulse(e.Position, cfg.gold, 4.2f, 0.6f);
                    break;
                case FallEventKind.Landed:
                    Burst(e.Position, FallConfig.Hex(0xFFF0DC), 10, 4.2f, 2.2f, 0.12f, 0.55f);
                    if (e.Perfect)
                    {
                        Pulse(e.Position, cfg.gold, 3.2f, 0.7f);
                        Burst(e.Position, cfg.gold, 12, 5f, 5f, 0.11f, 0.7f);
                    }
                    if (e.Fused)
                    {
                        Pulse(new Vector3(e.Position.x, 0.1f, e.Position.z), cfg.gold, 5.5f, 0.8f);
                        Burst(e.Position, cfg.gold, 16, 7f, 7f, 0.13f, 0.8f);
                    }
                    break;
                case FallEventKind.Grab:
                    Pulse(e.Position, own, 2.4f, 0.4f);
                    break;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            UpdateWind(dt);
            // traînée turbo / plongeon
            _trailT -= dt;
            if (_trailT <= 0f && _phase && _phase.Running)
            {
                _trailT = 0.05f;
                foreach (var d in _phase.Drivers)
                {
                    if (d.State != FallState.Falling || !d.Body || (d.TurboT <= 0f && d.DiveT <= 0f)) continue;
                    var c = d.TurboT > 0f ? FallConfig.Hex(0xFFC93C) : (d.View != null ? d.View.Candy : Palette.You);
                    Burst(d.Body.position + Vector3.up * 0.5f, c, 2, 1.2f, 1f, 0.09f, 0.4f);
                }
            }
            foreach (var r in _rings)
            {
                if (!r.on) continue;
                r.t += dt;
                float k = r.t / r.life;
                if (k >= 1f) { r.on = false; r.tr.gameObject.SetActive(false); continue; }
                float e = 1f - Mathf.Pow(1f - k, 3f);
                r.tr.localScale = Vector3.one * (0.3f + e * r.size);
                FallMaterials.SetAlpha(r.mat, (1f - k) * 0.85f);
            }
        }

        /// <summary>Éclaboussure de gouttes de gelée (fx.goo.burst).</summary>
        public void Burst(Vector3 pos, Color color, int n, float power, float up, float size, float life)
        {
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < n; i++)
            {
                var dir = Random.insideUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.4f;
                ep.position = pos;
                ep.velocity = dir.normalized * power * Random.Range(0.5f, 1f) + Vector3.up * up * Random.Range(0.6f, 1f);
                ep.startSize = size * 2f * Random.Range(0.7f, 1.3f);
                ep.startLifetime = life * Random.Range(0.8f, 1.2f);
                ep.startColor = color;
                _goo.Emit(ep, 1);
            }
        }

        /// <summary>Anneau lumineux qui s'élargit et s'efface (fx.rings.pulse).</summary>
        public void Pulse(Vector3 pos, Color color, float size, float life)
        {
            Ring r = null;
            foreach (var x in _rings) if (!x.on) { r = x; break; }
            if (r == null)
            {
                var go = new GameObject("RingFx");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _ringMesh;
                var mr = go.AddComponent<MeshRenderer>();
                r = new Ring { tr = go.transform, mat = FallMaterials.Glow(0xFFFFFF, 1f, false) };
                mr.sharedMaterial = r.mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _rings.Add(r);
            }
            r.on = true;
            r.t = 0f;
            r.life = life;
            r.size = size;
            r.tr.position = pos;
            r.tr.gameObject.SetActive(true);
            FallMaterials.SetColor(r.mat, new Color(color.r, color.g, color.b, 0.85f));
        }
    }
}
