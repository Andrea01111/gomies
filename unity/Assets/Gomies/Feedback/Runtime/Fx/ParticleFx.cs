using Gomies.Core;
using UnityEngine;

namespace Gomies.Feedback
{
    /// <summary>
    /// Systèmes de particules Unity configurés par code, émis à la demande
    /// (ParticleSystem.Emit) : portage de GooPool / ConfettiPool du prototype,
    /// plus étincelles et anneaux d'éclaboussure. Un seul système par effet,
    /// donc un draw call par effet quel que soit le nombre d'éclats.
    /// </summary>
    public sealed class ParticleFx
    {
        public readonly ParticleSystem System;
        ParticleSystem.EmitParams _ep;

        ParticleFx(ParticleSystem ps)
        {
            System = ps;
            _ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        }

        static ParticleSystem Create(Transform parent, string name, int max, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.SetActive(false); // configurer avant le premier Play
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;                     // le système tourne, on émet à la main
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = Mathf.Max(8, max);
            main.startSpeed = 0f;
            main.useUnscaledTime = false;          // le ralenti de fin de partie ralentit aussi les effets

            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.sortMode = ParticleSystemSortMode.None;
            go.SetActive(true);
            return ps;
        }

        static float GravityModifier(float accel) =>
            accel / Mathf.Max(0.01f, Mathf.Abs(Physics.gravity.y));

        // ---------- gouttes de gelée (GooPool) ----------
        public static ParticleFx Goo(Transform parent, Material gooMat, Mesh ico, int max, Transform floor)
        {
            var ps = Create(parent, "Goo", max, gooMat);
            var main = ps.main;
            main.gravityModifier = GravityModifier(26f);
            main.startRotation3D = true;

            // taille : size · (0.35 + 0.65 · vie restante)
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.35f));

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-4f, 4f);
            rot.y = new ParticleSystem.MinMaxCurve(-4f, 4f);
            rot.z = new ParticleSystem.MinMaxCurve(-4f, 4f);

            // rebond sur le sol : v.y *= -0.4, v.xz *= 0.8
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.Planes;
            col.SetPlane(0, floor);
            col.bounce = 0.4f;
            col.dampen = 0.2f;
            col.lifetimeLoss = 0f;
            col.radiusScale = 0.5f;
            col.sendCollisionMessages = false;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = ico;
            r.alignment = ParticleSystemRenderSpace.World;
            r.enableGPUInstancing = false; // couleur par sommet (shader Gomies/Goo)

            ps.Play();
            return new ParticleFx(ps);
        }

        /// <summary>
        /// Port de GooPool.burst : n gouttes projetées dans toutes les directions,
        /// vitesse power·(0.5..1.3) + poussée verticale up·(0.4..1.2).
        /// </summary>
        public void Burst(Vector3 pos, Color color, int n = 8, float power = 6f, float up = 4f,
                          float size = 0.14f, float life = 0.7f)
        {
            n = Perf.Count(n); // moins de gouttes sur les paliers bas
            for (int k = 0; k < n; k++)
            {
                float a = Random.value * Mathf.PI * 2f;
                float b = (Random.value - 0.5f) * Mathf.PI;
                var v = new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b))
                        * (power * (0.5f + Random.value * 0.8f));
                v.y += up * (0.4f + Random.value * 0.8f);

                _ep.position = pos;
                _ep.velocity = v;
                _ep.startLifetime = life * (0.7f + Random.value * 0.6f);
                // maillage de rayon 1 : startSize = rayon, comme setScalar(size) du prototype
                _ep.startSize = size * (0.6f + Random.value * 0.9f);
                _ep.startColor = Color.Lerp(color, Color.white, Random.value * 0.15f);
                _ep.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                System.Emit(_ep, 1);
            }
        }

        // ---------- étincelles additives ----------
        public static ParticleFx Sparkles(Transform parent, Material glowMat, int max)
        {
            var ps = Create(parent, "Sparkles", max, glowMat);
            var main = ps.main;
            main.gravityModifier = GravityModifier(-1.5f); // montent doucement

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            var pop = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.12f, 1.15f), new Keyframe(1f, 0f));
            sol.size = new ParticleSystem.MinMaxCurve(1f, pop);

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = 3.5f;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Play();
            return new ParticleFx(ps);
        }

        public void Sparkle(Vector3 pos, Color color, int n, float radius, float speed, float size = 0.6f)
        {
            n = Perf.Count(n);
            for (int k = 0; k < n; k++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.8f + 0.2f;
                _ep.position = pos + dir * (radius * Random.value * 0.5f);
                _ep.velocity = dir * speed * (0.6f + Random.value * 0.8f);
                _ep.startLifetime = 0.45f + Random.value * 0.4f;
                _ep.startSize = size * (0.6f + Random.value * 0.8f);
                _ep.startColor = Color.Lerp(color, Color.white, 0.35f + Random.value * 0.4f);
                _ep.rotation = Random.value * 360f;
                System.Emit(_ep, 1);
            }
        }

        // ---------- anneaux au sol (éclaboussure, onde de fusion) ----------
        public static ParticleFx Rings(Transform parent, Material glowMat, int max)
        {
            var ps = Create(parent, "Rings", max, glowMat);
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.15f, 0f, 3.5f), new Keyframe(1f, 1f, 0.3f, 0f)));

            var cl = ps.colorOverLifetime;
            cl.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
            cl.color = g;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            ps.Play();
            return new ParticleFx(ps);
        }

        public void Ring(Vector3 pos, Color color, float diameter, float life = 0.45f)
        {
            _ep.position = pos + Vector3.up * 0.05f;
            _ep.velocity = Vector3.zero;
            _ep.startLifetime = life;
            _ep.startSize = diameter;
            _ep.startColor = color;
            _ep.rotation = Random.value * 360f;
            System.Emit(_ep, 1);
        }

        // ---------- confettis de victoire (ConfettiPool) ----------
        public static readonly Color[] ConfettiColors =
        {
            new Color32(0x35, 0xE0, 0xFF, 255), new Color32(0xFF, 0x6F, 0xB5, 255), new Color32(0xFF, 0xC9, 0x3C, 255),
            new Color32(0x4F, 0xE0, 0x8A, 255), new Color32(0x9B, 0x5B, 0xFF, 255), new Color32(0xFF, 0x8A, 0x1F, 255),
        };

        public static ParticleFx Confetti(Transform parent, Material mat, Mesh quad, int max)
        {
            var ps = Create(parent, "Confetti", max, mat);
            var main = ps.main;
            main.gravityModifier = GravityModifier(5.5f);
            main.startRotation3D = true;

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = 0.4f;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(0f, 8f);
            rot.y = new ParticleSystem.MinMaxCurve(0f, 8f);
            rot.z = new ParticleSystem.MinMaxCurve(0f, 8f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0f)));

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = quad;
            r.alignment = ParticleSystemRenderSpace.World;
            r.enableGPUInstancing = false;
            ps.Play();
            return new ParticleFx(ps);
        }

        public void ConfettiBurst(Vector3 center, int n = 90)
        {
            n = Perf.Count(n);
            for (int k = 0; k < n; k++)
            {
                _ep.position = center + new Vector3((Random.value - 0.5f) * 6f, 6f + Random.value * 8f, (Random.value - 0.5f) * 6f);
                _ep.velocity = new Vector3((Random.value - 0.5f) * 6f, 2f + Random.value * 5f, (Random.value - 0.5f) * 6f);
                _ep.startLifetime = 3.2f + Random.value * 1.6f;
                _ep.startSize = 0.6f + Random.value * 0.8f;
                _ep.startColor = ConfettiColors[Random.Range(0, ConfettiColors.Length)];
                _ep.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                System.Emit(_ep, 1);
            }
        }

        public void Clear() => System.Clear();
    }
}
