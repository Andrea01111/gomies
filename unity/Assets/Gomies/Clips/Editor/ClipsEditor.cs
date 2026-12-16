using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Gomies.Core;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Media;
using UnityEngine;

namespace Gomies.Clips.Editor
{
    /// <summary>MP4 dans l'éditeur (Windows / macOS) avec UnityEditor.Media.MediaEncoder, pour tester le partage sans téléphone.</summary>
    public sealed class EditorMp4Encoder : IClipEncoder
    {
        public ClipFormat Format => ClipFormat.Mp4;
        public bool IsSupported => Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.OSXEditor;
        public string Extension => ".mp4";
        public string Mime => "video/mp4";

        public async Task<ClipExport> Encode(ClipReel reel, string path, IProgress<float> progress, CancellationToken ct)
        {
            int w = reel.Width, h = reel.Height;
            var attrs = new VideoTrackAttributes
            {
                frameRate = new MediaRational(reel.Fps),
                width = (uint)w,
                height = (uint)h,
                includeAlpha = false,
                bitRateMode = VideoBitrateMode.High,
            };
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var top = new byte[w * h * 4];
            var bottomUp = new byte[w * h * 4];
            try
            {
                using (var enc = new MediaEncoder(path, attrs))
                {
                    for (int i = 0; i < reel.Count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        reel.ReadRgba(i, top);
                        for (int y = 0; y < h; y++) Buffer.BlockCopy(top, y * w * 4, bottomUp, (h - 1 - y) * w * 4, w * 4); // Texture2D : bas en haut
                        tex.SetPixelData(bottomUp, 0);
                        tex.Apply(false);
                        enc.AddFrame(tex);
                        progress?.Report((i + 1) / (float)reel.Count);
                        if (i % 8 == 7) await Task.Yield();
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
            return ClipExports.Done(path, Mime, Format, reel);
        }
    }

    [InitializeOnLoad]
    static class ClipsEditorHooks
    {
        static ClipsEditorHooks() => ClipService.EditorMp4Factory = () => new EditorMp4Encoder();

        [MenuItem("Gomies/Clips/Clip de test (capture simulée)")]
        static async void TestClip()
        {
            double now = 0;
            var cap = new SimulatedClipCapture();
            string dir = Path.Combine(Path.GetTempPath(), "gomies_clips");
            var encoders = new IClipEncoder[] { new EditorMp4Encoder(), new GifClipEncoder() };
            var ctl = new ClipController(new ClipSettings(), cap, new SimulatedShareSheet(), encoders, () => now, dir);
            ctl.BeginMatch();
            for (; now < 30; now += 1 / 30.0)
            {
                cap.Tick(now);
                if (Math.Abs(now - 10) < 0.02) ctl.OnGomieMerged(Owner.You, 4);
                if (Math.Abs(now - 20) < 0.02) ctl.OnGomieDied(Owner.Ai, 2);
                if (Math.Abs(now - 27) < 0.02) ctl.EndMatch(new MatchResult { win = true, reason = "GOMYSSAH" });
            }
            ctl.StopCapture();
            foreach (var fmt in new[] { ClipFormat.Mp4, ClipFormat.Gif })
            {
                var res = await ctl.Export(ClipScope.BestMoments, fmt);
                if (res.Ok) Debug.Log($"[Gomies.Clips] {res.format} {res.width}x{res.height}, {res.seconds:0.0} s, {res.bytes / 1024} Ko : {res.path}\n{ctl.Caption()}");
                else Debug.LogWarning("[Gomies.Clips] " + res.error);
            }
            EditorUtility.RevealInFinder(dir);
        }

        [MenuItem("Gomies/Clips/Ouvrir le dossier des clips")]
        static void OpenFolder()
        {
            string dir = Path.Combine(Application.temporaryCachePath, "gomies_clips");
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }
    }

    /// <summary>
    /// Build Android : déclare le ContentProvider des clips (GomiesClipProvider.java) dans le manifeste
    /// de unityLibrary. Pas de dépendance androidx ; ${applicationId} est résolu à la fusion des manifestes.
    /// </summary>
    sealed class ClipsAndroidManifest : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ProviderClass = "com.gomies.clips.GomiesClipProvider";

        public int callbackOrder => 10;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifest)) { Debug.LogWarning("[Gomies.Clips] Manifeste introuvable : " + manifest); return; }
            var doc = new XmlDocument();
            doc.Load(manifest);
            Patch(doc);
            doc.Save(manifest);
        }

        /// <summary>Ajoute le &lt;provider&gt; s'il manque (idempotent). Public pour les tests.</summary>
        public static bool Patch(XmlDocument doc)
        {
            var app = doc.SelectSingleNode("/manifest/application") as XmlElement;
            if (app == null)
            {
                app = doc.CreateElement("application");
                doc.DocumentElement.AppendChild(app);
            }
            foreach (XmlNode n in app.ChildNodes)
                if (n is XmlElement e && e.Name == "provider" && e.GetAttribute("name", AndroidNs) == ProviderClass) return false;

            var p = doc.CreateElement("provider");
            void Attr(string name, string value)
            {
                var a = doc.CreateAttribute("android", name, AndroidNs);
                a.Value = value;
                p.Attributes.Append(a);
            }
            Attr("name", ProviderClass);
            Attr("authorities", "${applicationId}.gomiesclips");
            Attr("exported", "false");
            Attr("grantUriPermissions", "true");
            app.AppendChild(p);
            return true;
        }
    }
}
