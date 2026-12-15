using System;
using System.Collections;
using Gomies.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gomies.Clips
{
    /// <summary>
    /// Capture de l'écran final (jeu + HUD) à faible coût : en fin d'image, copie du back buffer
    /// dans une RenderTexture, recadrage au centre en 9:16 et réduction (Blit GPU), puis lecture
    /// asynchrone (AsyncGPUReadback, sans bloquer le rendu). Rien n'est capturé en pause (timeScale 0).
    /// </summary>
    public sealed class ScreenClipCapture : IClipCapture
    {
        readonly MonoBehaviour _host;
        readonly CaptureFlip _flip;
        Coroutine _loop;
        RenderTexture _full, _small;
        Action<ClipFrame> _sink;
        int _w, _h, _fps;
        byte[] _buf;
        int _inFlight;
        double _next;

        public ScreenClipCapture(MonoBehaviour host, CaptureFlip flip)
        {
            _host = host;
            _flip = flip;
        }

        public bool IsSupported => SystemInfo.supportsAsyncGPUReadback;

        public bool Begin(int width, int height, int fps, Action<ClipFrame> sink)
        {
            if (!IsSupported) return false;
            End();
            _w = width; _h = height; _fps = Math.Max(1, fps);
            _sink = sink;
            _buf = new byte[width * height * 4];
            _small = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) { name = "GomiesClipSmall", filterMode = FilterMode.Bilinear };
            _small.Create();
            _next = 0;
            _loop = _host.StartCoroutine(Loop());
            return true;
        }

        public void End()
        {
            _sink = null;
            if (_loop != null && _host != null) _host.StopCoroutine(_loop);
            _loop = null;
            Release(ref _full);
            Release(ref _small);
        }

        static void Release(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            UnityEngine.Object.Destroy(rt);
            rt = null;
        }

        IEnumerator Loop()
        {
            var eof = new WaitForEndOfFrame();
            while (_sink != null)
            {
                yield return eof;
                double now = Time.unscaledTimeAsDouble;
                if (now < _next || Time.timeScale <= 0f || _inFlight > 2) continue;
                _next = Math.Max(_next + 1.0 / _fps, now + 0.5 / _fps);
                Grab(now);
            }
        }

        void Grab(double stamp)
        {
            int sw = Screen.width, sh = Screen.height;
            if (sw <= 0 || sh <= 0) return;
            if (_full == null || _full.width != sw || _full.height != sh)
            {
                Release(ref _full);
                _full = new RenderTexture(sw, sh, 0, RenderTextureFormat.ARGB32) { name = "GomiesClipScreen" };
                _full.Create();
            }
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_full);

            // recadrage centré au ratio du clip (portrait) : scale/offset en UV
            float target = (float)_w / _h, screen = (float)sw / sh;
            var scale = Vector2.one;
            if (screen > target) scale.x = target / screen; else scale.y = screen / target;
            var offset = new Vector2((1 - scale.x) * 0.5f, (1 - scale.y) * 0.5f);
            bool flip = _flip == CaptureFlip.Always || (_flip == CaptureFlip.Auto && SystemInfo.graphicsUVStartsAtTop);
            if (flip) { offset.y += scale.y; scale.y = -scale.y; }
            Graphics.Blit(_full, _small, scale, offset);

            _inFlight++;
            AsyncGPUReadback.Request(_small, 0, TextureFormat.RGBA32, req =>
            {
                _inFlight--;
                var sink = _sink;
                if (sink == null || req.hasError) return;
                var data = req.GetData<byte>();
                if (data.Length < _buf.Length) return;
                data.CopyTo(_buf);
                // lecture GPU : lignes de bas en haut ; le cœur quantifie tout de suite, _buf est réutilisable
                sink(new ClipFrame { time = stamp, width = _w, height = _h, rgba = _buf, bottomUp = true });
            });
        }
    }
}
