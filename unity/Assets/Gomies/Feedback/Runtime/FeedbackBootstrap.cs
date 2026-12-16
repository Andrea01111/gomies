using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gomies.Feedback
{
    /// <summary>
    /// Crée l'objet persistant [Feedback] (AudioManager + FxManager) au
    /// lancement, sans rien à poser dans les scènes. Désactivable via
    /// FeedbackLibrary.autoCreate (par exemple pour des tests PlayMode isolés).
    /// Dans Showcase (éditeur / build de dev), ajoute les touches de test.
    /// </summary>
    public static class FeedbackBootstrap
    {
        public const string ShowcaseScene = "Showcase";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            var lib = FeedbackLibrary.Load();
            if (!lib.autoCreate) return;
            var root = Ensure();
            if (Debug.isDebugBuild && SceneManager.GetActiveScene().name == ShowcaseScene
                && root.GetComponent<FeedbackDevKeys>() == null)
                root.AddComponent<FeedbackDevKeys>();
        }

        /// <summary>Renvoie l'objet [Feedback], en le créant au besoin.</summary>
        public static GameObject Ensure()
        {
            if (AudioManager.Instance != null) return AudioManager.Instance.gameObject;
            var go = new GameObject("[Feedback]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<AudioManager>();
            go.AddComponent<FxManager>();
            return go;
        }
    }
}
