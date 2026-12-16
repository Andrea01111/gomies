// ============================================================
// GOMIES — Arène · menus éditeur.
//  Gomies > Arène > Installer dans la scène : ajoute ArenaSimBehaviour +
//    ArenaInput sur l'ancre [Arena] de la scène ouverte (créée si absente).
//  Gomies > Arène > Banc d'essai : nouvelle scène Assets/Gomies/Scenes/
//    ArenaSandbox.unity (caméra, soleil, arène, banc d'essai) pour valider
//    l'arène seule, sans les modules Fall / Character.
//  Gomies > Arène > Créer la config : asset ArenaConfig (réglages).
// ============================================================
using Gomies.Core;
using Gomies.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Gomies.Arena.Editor
{
    public static class ArenaMenu
    {
        const string SandboxPath = "Assets/Gomies/Scenes/ArenaSandbox.unity";
        const string ConfigPath = "Assets/Gomies/Arena/ArenaConfig.asset";

        [MenuItem("Gomies/Arène/Installer dans la scène")]
        public static void Install()
        {
            var anchor = GameObject.Find("[Arena]") ?? new GameObject("[Arena]");
            if (!anchor.TryGetComponent<ArenaSimBehaviour>(out _)) Undo.AddComponent<ArenaSimBehaviour>(anchor);
            if (!anchor.TryGetComponent<ArenaInput>(out _)) Undo.AddComponent<ArenaInput>(anchor);
            Selection.activeGameObject = anchor;
            EditorSceneManager.MarkSceneDirty(anchor.scene);
            Debug.Log("[Gomies] Arène installée sur " + anchor.name);
        }

        [MenuItem("Gomies/Arène/Banc d'essai")]
        public static void Sandbox()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // [Game] : bibliothèque de modèles du socle (vrai Gomie GLB + shaders) si le Setup a été fait
            var game = new GameObject("[Game]");
            var libGuid = AssetDatabase.FindAssets("t:ModelLibrary");
            if (libGuid.Length > 0)
            {
                var loader = game.AddComponent<ModelLibraryLoader>();
                var so = new SerializedObject(loader);
                so.FindProperty("library").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<ModelLibrary>(AssetDatabase.GUIDToAssetPath(libGuid[0]));
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else Debug.LogWarning("[Gomies] Pas de ModelLibrary : lancer Gomies > Setup > Tout configurer pour le vrai modèle (sinon pilule de secours).");

            var cam = new GameObject("Main Camera") { tag = "MainCamera" };
            var c = cam.AddComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = Palette.Hex(0x63BDF2);
            c.fieldOfView = 62f;
            cam.transform.position = new Vector3(0f, 28f, -36f);
            cam.transform.LookAt(new Vector3(0f, 3f, 5f));

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var arena = new GameObject("[Arena]");
            arena.AddComponent<ArenaSimBehaviour>();
            arena.AddComponent<ArenaInput>();
            arena.AddComponent<ArenaDebugHarness>();

            System.IO.Directory.CreateDirectory("Assets/Gomies/Scenes");
            EditorSceneManager.SaveScene(scene, SandboxPath);
            Debug.Log("[Gomies] Banc d'essai de l'arène : " + SandboxPath + " (Play, puis bouton « A · Scénario auto »)");
        }

        [MenuItem("Gomies/Arène/Créer la config")]
        public static void CreateConfig()
        {
            var a = AssetDatabase.LoadAssetAtPath<ArenaConfigAsset>(ConfigPath);
            if (a == null)
            {
                a = ScriptableObject.CreateInstance<ArenaConfigAsset>();
                AssetDatabase.CreateAsset(a, ConfigPath);
                AssetDatabase.SaveAssets();
            }
            Selection.activeObject = a;
            EditorGUIUtility.PingObject(a);
        }
    }
}
