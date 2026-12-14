using System.IO;
using Gomies.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI.EditorTools
{
    /// <summary>
    /// Menu « Gomies > Setup > 7. Interface » : PanelSettings (portrait 1080 × 1920, mise à l'échelle
    /// par la largeur), thème runtime, et objet [UI] de Main.unity (UIDocument + MetaUI + police).
    /// Idempotent. À relancer si Main.unity a été recréée par l'étape 6.
    /// </summary>
    public static class UiSetup
    {
        const string SettingsDir = "Assets/Gomies/UI/Settings";
        const string ThemePath = SettingsDir + "/GomiesRuntimeTheme.tss";
        const string PanelPath = SettingsDir + "/GomiesPanelSettings.asset";
        const string FontPath = "Assets/Gomies/UI/Art/Fonts/LilitaOne-Regular.ttf";

        [MenuItem("Gomies/Setup/Tout configurer + interface", priority = 1)]
        public static void AllWithUi()
        {
            ProjectSetup.All();
            Setup();
        }

        [MenuItem("Gomies/Setup/7. Interface (UI Toolkit)", priority = 26)]
        public static void Setup()
        {
            var panel = PanelSettingsAsset();
            if (panel == null) return;
            if (!File.Exists(ProjectSetup.MainScene))
            {
                Debug.LogError("[Gomies] Main.unity absente : lancer d'abord Gomies > Setup > 6. Scènes Main et Showcase.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ProjectSetup.MainScene, OpenSceneMode.Single);

            var go = GameObject.Find("[UI]") ?? new GameObject("[UI]");
            var doc = go.GetComponent<UIDocument>() ?? go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.sortingOrder = 10;
            var ui = go.GetComponent<MetaUI>() ?? go.AddComponent<MetaUI>();
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (font == null) Debug.LogWarning("[Gomies] Police introuvable : " + FontPath + " (police par défaut utilisée).");
            var so = new SerializedObject(ui);
            so.FindProperty("font").objectReferenceValue = font;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Gomies] Interface installée dans Main.unity ([UI] : UIDocument + MetaUI). Play pour tester la méta.");
        }

        static PanelSettings PanelSettingsAsset()
        {
            if (!AssetDatabase.IsValidFolder(SettingsDir)) AssetDatabase.CreateFolder("Assets/Gomies/UI", "Settings");

            // thème runtime par défaut (styles des contrôles natifs : champ texte, défilement)
            if (!File.Exists(ThemePath))
            {
                File.WriteAllText(ThemePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(ThemePath);
            }
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            if (theme == null) Debug.LogWarning("[Gomies] Thème UI Toolkit non importé : " + ThemePath);

            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelPath);
            }
            panel.themeStyleSheet = theme;
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1080, 1920);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0f; // portrait : on cale la largeur, la hauteur défile
            panel.sortingOrder = 10;
            panel.clearColor = false;
            EditorUtility.SetDirty(panel);
            AssetDatabase.SaveAssets();
            return panel;
        }
    }
}
