using System;
using Gomies.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// Petites animations d'interface, cadencées par le planificateur de l'élément (temps non mis à l'échelle).
    /// Réglage « Réduire les animations » : plus de rebond, glissement, tremblement ni pulsation (fondus courts seulement).
    /// </summary>
    public static class Tween
    {
        /// <summary>Animations réduites (réglage d'accessibilité).</summary>
        public static bool Reduced => Accessibility.ReduceMotion;

        public static float Linear(float t) => t;
        public static float OutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
        public static float InOut(float t) => t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;

        public static float OutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        /// <summary>
        /// Lance une animation de `duration` secondes : step(ease(t)) à chaque image, puis done.
        /// L'animation s'arrête d'elle-même si l'élément quitte le panneau.
        /// </summary>
        public static IVisualElementScheduledItem Run(VisualElement el, float duration, Action<float> step,
            Func<float, float> ease = null, Action done = null, float delay = 0f)
        {
            ease ??= OutCubic;
            float t0 = Time.unscaledTime + delay;
            bool finished = false;
            step(ease(0f));
            var item = el.schedule.Execute(() =>
            {
                if (finished) return;
                float t = duration <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - t0) / duration);
                if (Time.unscaledTime < t0) return;
                step(ease(t));
                if (t >= 1f)
                {
                    finished = true;
                    done?.Invoke();
                }
            }).Every(16).Until(() => finished || el.panel == null);
            return item;
        }

        /// <summary>Apparition « pop » : échelle 0.6 → 1 avec rebond + fondu.</summary>
        public static void Pop(VisualElement el, float delay = 0f, float duration = 0.35f)
        {
            if (Reduced)
            {
                el.style.scale = new Scale(Vector3.one);
                FadeIn(el, 0.12f, delay);
                return;
            }
            el.style.opacity = 0f;
            Run(el, duration, t =>
            {
                float s = Mathf.LerpUnclamped(0.6f, 1f, t);
                el.style.scale = new Scale(new Vector3(s, s, 1f));
                el.style.opacity = Mathf.Clamp01(t * 2f);
            }, OutBack, delay: delay);
        }

        public static void FadeIn(VisualElement el, float duration = 0.2f, float delay = 0f)
        {
            el.style.opacity = 0f;
            Run(el, duration, t => el.style.opacity = t, Linear, delay: delay);
        }

        public static void FadeOut(VisualElement el, float duration, Action done)
        {
            float from = el.resolvedStyle.opacity;
            Run(el, duration, t => el.style.opacity = Mathf.Lerp(from, 0f, t), Linear, done);
        }

        /// <summary>Glissement horizontal (changement d'onglet) : de `fromX` px vers 0.</summary>
        public static void SlideIn(VisualElement el, float fromX, float duration = 0.22f)
        {
            if (Reduced) { el.style.translate = new Translate(0, 0, 0); return; }
            Run(el, duration, t => el.style.translate = new Translate(Mathf.Lerp(fromX, 0f, t), 0, 0), OutCubic);
        }

        /// <summary>Compteur animé (récompenses, scores).</summary>
        public static void Count(Label label, int from, int to, float duration, Func<int, string> format, float delay = 0f)
        {
            label.text = format(from);
            Run(label, duration, t => label.text = format(Mathf.RoundToInt(Mathf.Lerp(from, to, t))), OutCubic, delay: delay);
        }

        /// <summary>Tremblement (coffre prêt, refus).</summary>
        public static void Shake(VisualElement el, float amplitude = 14f, float duration = 0.35f)
        {
            if (Reduced) return;
            Run(el, duration, t =>
            {
                float a = Mathf.Sin(t * Mathf.PI * 8f) * amplitude * (1f - t);
                el.style.translate = new Translate(a, 0, 0);
            }, Linear, () => el.style.translate = new Translate(0, 0, 0));
        }

        /// <summary>Pulsation continue (élément « à faire » : coffre prêt, quête à réclamer).</summary>
        public static IVisualElementScheduledItem Pulse(VisualElement el, float amount = 0.05f, float speed = 4f)
        {
            float t0 = Time.unscaledTime;
            return el.schedule.Execute(() =>
            {
                if (Reduced) { el.style.scale = new Scale(Vector3.one); return; }
                float s = 1f + Mathf.Sin((Time.unscaledTime - t0) * speed) * amount;
                el.style.scale = new Scale(new Vector3(s, s, 1f));
            }).Every(16).Until(() => el.panel == null);
        }
    }
}
