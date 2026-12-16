// ============================================================
// GOMIES — Arène · « juice » : giclées de gelée, anneaux, secousses.
// Un seul ParticleSystem partagé (Emit par lots) + un petit pool
// d'anneaux qui s'élargissent et s'effacent. Les secousses passent par
// GameEvents.CameraShake (écouté par le CameraRig du socle).
// Le son n'est pas branché ici : écouter ArenaSimBehaviour.FxPlayed.
// ============================================================
using System.Collections.Generic;
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Arena
{
    public sealed class ArenaFx : MonoBehaviour
    {
        ParticleSystem _goo;
        readonly List<Ring> _rings = new List<Ring>();

        sealed class Ring
        {
            public MeshRenderer R;
            public float T, Dur, Size;
            public Color C;
        }

        void Awake()
        {
            var go = new GameObject("Goo");
            go.transform.SetParent(transform, false);
            _goo = go.AddComponent<ParticleSystem>();
            _goo.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _goo.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.6f;
            main.startLifetime = 0.7f;
            var em = _goo.emission; em.enabled = false;
            var shape = _goo.shape; shape.enabled = false;
            var sol = _goo.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Mesh;
            pr.mesh = ArenaMaterials.Primitive(PrimitiveType.Sphere);
            pr.sharedMaterial = ArenaMaterials.Particles;   // couleur par particule (vertex color)
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _goo.Play();
        }

        public void Burst(Vector3 pos, Color c, int n, float power, float up, float size, float life = 0.7f)
        {
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < n; i++)
            {
                var dir = Random.insideUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.4f;
                ep.position = pos;
                ep.velocity = dir * power + Vector3.up * up * Random.Range(0.6f, 1.1f);
                ep.startSize = size * 2f * Random.Range(0.7f, 1.3f);
                ep.startLifetime = life * Random.Range(0.75f, 1.15f);
                ep.startColor = c;
                _goo.Emit(ep, 1);
            }
        }

        public void Pulse(Vector3 pos, Color c, float size, float dur)
        {
            Ring ring = null;
            foreach (var r in _rings) if (!r.R.gameObject.activeSelf) { ring = r; break; }
            if (ring == null)
            {
                if (_rings.Count >= 24) ring = _rings[0];
                else
                {
                    var mr = ArenaMaterials.Part(transform, "Pulse", ArenaMaterials.Ring, ArenaMaterials.Glow, Vector3.zero, Vector3.one, shadows: false);
                    ring = new Ring { R = mr };
                    _rings.Add(ring);
                }
            }
            ring.R.gameObject.SetActive(true);
            ring.R.transform.position = new Vector3(pos.x, pos.y + 0.08f, pos.z);
            ring.T = 0f; ring.Dur = Mathf.Max(0.05f, dur); ring.Size = size * 0.5f; ring.C = c;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            foreach (var r in _rings)
            {
                if (!r.R.gameObject.activeSelf) continue;
                r.T += dt;
                float k = r.T / r.Dur;
                if (k >= 1f) { r.R.gameObject.SetActive(false); continue; }
                float ease = 1f - (1f - k) * (1f - k);
                r.R.transform.localScale = Vector3.one * Mathf.Max(0.01f, r.Size * (0.25f + 0.75f * ease));
                var c = r.C; c.a = 1f - k;
                ArenaMaterials.Tint(r.R, c, null, 1.5f * (1f - k));
            }
        }

        // traduction d'un FxEvent du cœur (couleurs / tailles du prototype)
        public void Play(in FxEvent e, Vector3 origin)
        {
            var pos = origin + new Vector3(e.Position.x, e.Position.y, e.Position.z);
            var own = Palette.OwnerColor(e.Owner);
            var candy = e.CandyIndex >= 0 ? ArenaMaterials.Candy(e.CandyIndex) : own;
            switch (e.Kind)
            {
                case FxKind.MergeBurst:
                    Burst(pos, own, 14, 7f, 6f, e.Size * 0.24f);
                    Burst(pos, candy, 10, 6f, 5f, e.Size * 0.2f);
                    Pulse(new Vector3(pos.x, origin.y + 0.1f, pos.z), own, e.Size * 3.4f, 0.55f);
                    GameEvents.RaiseCameraShake(e.Intensity);
                    break;
                case FxKind.BonusRing:
                    Pulse(new Vector3(pos.x, origin.y + 0.1f, pos.z), Palette.Hex(0xFFE066), e.Size, 0.7f);
                    break;
                case FxKind.Hit:
                    Burst(pos + Vector3.up * e.Size * 0.5f, candy, 6, 4f, 3f, 0.1f, 0.5f);
                    break;
                case FxKind.ShieldBlock:
                    Pulse(pos, Palette.Hex(0x9FE8FF), e.Size, 0.4f);
                    break;
                case FxKind.Destroy:
                    Burst(pos, candy, 22, 9f, 8f, e.Size * 0.3f, 0.9f);
                    Pulse(new Vector3(pos.x, origin.y + 0.1f, pos.z), candy, e.Size * 5f, 0.7f);
                    GameEvents.RaiseCameraShake(0.55f);
                    break;
                case FxKind.WallBounce:
                    break;   // squash seulement (son : FxPlayed)
                case FxKind.BarrierBounce:
                    Pulse(pos, Color.white, e.Size, 0.4f);
                    break;
                case FxKind.PadPulse:
                    Pulse(new Vector3(pos.x, origin.y + 0.08f, pos.z), own, e.Size, 0.6f);
                    Burst(pos, own, 5, 3f, 4f, 0.1f, 0.5f);
                    break;
                case FxKind.WaveBlast:
                    Pulse(pos, own, e.Size * 2.4f, 0.8f);
                    Pulse(pos, Color.white, e.Size * 1.6f, 0.55f);
                    Burst(pos, own, 16, 10f, 5f, 0.13f, 0.6f);
                    GameEvents.RaiseCameraShake(0.5f);
                    break;
                case FxKind.MagnetPulse:
                    Pulse(pos, own, e.Size, 0.5f);
                    break;
                case FxKind.ParasitePop:
                    Burst(pos, ArenaMaterials.Candy(-1), 10, 5f, 5f, 0.1f, 0.5f);
                    break;
                case FxKind.JellySplat:
                    Burst(pos, Palette.Hex(0x8CFF3C), 12, 4f, 4f, 0.16f);
                    break;
                case FxKind.EnemyBump:
                    Pulse(new Vector3(pos.x, origin.y + 0.1f, pos.z), Palette.OwnerColor(e.Owner), e.Size * 2.5f, 0.45f);
                    break;
            }
        }
    }
}
