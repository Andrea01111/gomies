using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Clips
{
    static class ShareText
    {
        /// <summary>Texte + lien (s'il n'y est pas déjà) : la plupart des applis ne gardent qu'un champ.</summary>
        public static string Of(ShareRequest r)
        {
            string text = r.text ?? "";
            if (!string.IsNullOrEmpty(r.url) && !text.Contains(r.url)) text = (text + " " + r.url).Trim();
            return text;
        }
    }

    /// <summary>
    /// Android : Intent ACTION_SEND via Intent.createChooser (plugin GomiesShare.java). Le fichier est servi
    /// par un ContentProvider du plugin (content://&lt;package&gt;.gomiesclips/…), déclaré dans le manifeste au build.
    /// Android ne dit pas si l'utilisateur a partagé ou annulé : Opened.
    /// </summary>
    public sealed class AndroidShareSheet : IShareSheet
    {
        const string Plugin = "com.gomies.clips.GomiesShare";

        public bool IsAvailable => Application.platform == RuntimePlatform.Android;

        static AndroidJavaObject Activity()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                return player.GetStatic<AndroidJavaObject>("currentActivity");
        }

        /// <summary>Dossier des clips (cache interne) servi par le ContentProvider, null hors Android.</summary>
        public static string ClipDir()
        {
            if (Application.platform != RuntimePlatform.Android) return null;
            try
            {
                using (var act = Activity())
                using (var cls = new AndroidJavaClass(Plugin))
                    return cls.CallStatic<string>("clipDir", act);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gomies.Clips] Plugin Android absent : " + e.Message);
                return null;
            }
        }

        public Task<ShareOutcome> Share(ShareRequest r)
        {
            if (!IsAvailable) return Task.FromResult(ShareOutcome.Unavailable);
            try
            {
                using (var act = Activity())
                using (var cls = new AndroidJavaClass(Plugin))
                {
                    bool ok = cls.CallStatic<bool>("share", act, r.filePath ?? "", r.mime ?? "", r.title ?? Gomies.Options.Loc.Or("share.default_title", "Partager"), ShareText.Of(r));
                    return Task.FromResult(ok ? ShareOutcome.Opened : ShareOutcome.Failed);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gomies.Clips] Partage Android impossible : " + e.Message);
                return Task.FromResult(ShareOutcome.Failed);
            }
        }
    }

    /// <summary>iOS : UIActivityViewController (plugin GomiesClips.mm), issue renvoyée par UnitySendMessage.</summary>
    public sealed class IosShareSheet : IShareSheet
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void _GomiesShare(string path, string text, string url, string callbackObject);
#else
        static void _GomiesShare(string path, string text, string url, string callbackObject) => throw new PlatformNotSupportedException();
#endif
        readonly string _callbackObject;
        TaskCompletionSource<ShareOutcome> _pending;

        public IosShareSheet(string callbackObject) { _callbackObject = callbackObject; }

        public bool IsAvailable => Application.platform == RuntimePlatform.IPhonePlayer;

        public Task<ShareOutcome> Share(ShareRequest r)
        {
            if (!IsAvailable) return Task.FromResult(ShareOutcome.Unavailable);
            _pending?.TrySetResult(ShareOutcome.Cancelled);
            _pending = new TaskCompletionSource<ShareOutcome>();
            try { _GomiesShare(r.filePath ?? "", r.text ?? "", r.url ?? "", _callbackObject); }
            catch (Exception e)
            {
                Debug.LogWarning("[Gomies.Clips] Partage iOS impossible : " + e.Message);
                _pending.TrySetResult(ShareOutcome.Failed);
            }
            return _pending.Task;
        }

        public void Complete(string result)
        {
            var outcome = result == "shared" ? ShareOutcome.Shared : result == "failed" ? ShareOutcome.Failed : ShareOutcome.Cancelled;
            _pending?.TrySetResult(outcome);
            _pending = null;
        }
    }

    /// <summary>
    /// Éditeur et ordinateur : pas de feuille de partage système. Le texte va dans le presse-papiers
    /// et le dossier du clip s'ouvre (pour glisser le fichier où l'on veut).
    /// </summary>
    public sealed class DesktopShareSheet : IShareSheet
    {
        public bool IsAvailable => true;

        public Task<ShareOutcome> Share(ShareRequest r)
        {
            string text = ShareText.Of(r);
            if (!string.IsNullOrEmpty(text)) GUIUtility.systemCopyBuffer = text;
            if (!string.IsNullOrEmpty(r.filePath))
            {
                string dir = Path.GetDirectoryName(r.filePath);
                Debug.Log("[Gomies.Clips] Clip prêt : " + r.filePath + "\nTexte copié : " + text);
                if (!string.IsNullOrEmpty(dir)) Application.OpenURL(new Uri(dir).AbsoluteUri);
            }
            else Debug.Log("[Gomies.Clips] Texte copié : " + text);
            return Task.FromResult(ShareOutcome.Opened);
        }
    }
}
