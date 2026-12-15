// ============================================================
// GOMIES — En ligne · menus éditeur.
//  Gomies > En ligne > Mode simulé   : crée/règle Resources/GomiesOnline.asset
//    en mode Simulated (serveur + rival dans le jeu, aucun réseau).
//  Gomies > En ligne > Serveur local : mode Server sur http://localhost:5080
//    (lancer d'abord `dotnet run --project server`).
//  Gomies > En ligne > Hors ligne    : mode Offline (comportement d'avant).
//  Gomies > En ligne > Oublier la session : efface le compte mémorisé (PlayerPrefs).
// ============================================================
using UnityEditor;
using UnityEngine;

namespace Gomies.Online.Editor
{
    public static class OnlineMenu
    {
        const string Folder = "Assets/Gomies/Online/Resources";
        const string AssetPath = Folder + "/" + OnlineConfig.ResourcePath + ".asset";

        [MenuItem("Gomies/En ligne/Mode simulé")]
        public static void Simulated() => SetMode(OnlineMode.Simulated, null);

        [MenuItem("Gomies/En ligne/Serveur local")]
        public static void LocalServer() => SetMode(OnlineMode.Server, "http://localhost:5080");

        [MenuItem("Gomies/En ligne/Hors ligne")]
        public static void Offline() => SetMode(OnlineMode.Offline, null);

        [MenuItem("Gomies/En ligne/Oublier la session")]
        public static void ForgetSession()
        {
            new PlayerPrefsSessionStore(OnlineBootstrap.SessionKey).Clear();
            new PlayerPrefsSessionStore(OnlineBootstrap.SessionKey + ".sim").Clear();
            Debug.Log("[Gomies] Session en ligne oubliée : prochain lancement = nouveau compte invité.");
        }

        static void SetMode(OnlineMode mode, string url)
        {
            var cfg = AssetDatabase.LoadAssetAtPath<OnlineConfig>(AssetPath);
            if (cfg == null)
            {
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Gomies/Online", "Resources");
                cfg = ScriptableObject.CreateInstance<OnlineConfig>();
                AssetDatabase.CreateAsset(cfg, AssetPath);
            }
            cfg.mode = mode;
            if (url != null) cfg.apiUrl = url;
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();
            Selection.activeObject = cfg;
            Debug.Log("[Gomies] En ligne : mode " + mode + (url != null ? " (" + url + ")" : ""));
        }
    }
}
