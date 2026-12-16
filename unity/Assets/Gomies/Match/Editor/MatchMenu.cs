// ============================================================
// GOMIES — Match · menus éditeur.
//  Gomies > Match > Installer dans la scène : MatchDirector + MatchUi sur
//    l'ancre [UI] de la scène ouverte (Main.unity), créée si absente.
//  Gomies > Match > Installer la partie complète : chute ([Fall]), arène
//    ([Arena]), sorts et match ([UI]) dans la scène ouverte : la vraie
//    partie, sans simulation. Les types des autres modules sont trouvés
//    par leur nom : ce menu ne référence pas leurs assemblies.
//  Gomies > Match > Banc d'essai : scène Assets/Gomies/Scenes/MatchSandbox.unity
//    (caméra, soleil, directeur + interface). Sans chute ni arène, la partie
//    est simulée (SimulatedMatchParticipant) : toute la boucle menu → fin
//    et la méta se testent seules.
// ============================================================
using Gomies.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Gomies.Match.Editor
{
    public static class MatchMenu
    {
        const string SandboxPath = "Assets/Gomies/Scenes/MatchSandbox.unity";

        [MenuItem("Gomies/Match/Installer dans la scène")]
        public static void Install()
        {
            var anchor = GameObject.Find("[UI]") ?? new GameObject("[UI]");
            if (!anchor.TryGetComponent<MatchDirector>(out _)) Undo.AddComponent<MatchDirector>(anchor);
            if (!anchor.TryGetComponent<MatchUi>(out _)) Undo.AddComponent<MatchUi>(anchor);
            Selection.activeGameObject = anchor;
            EditorSceneManager.MarkSceneDirty(anchor.scene);
            Debug.Log("[Gomies] Boucle de match installée sur " + anchor.name);
        }

        [MenuItem("Gomies/Match/Installer la partie complète")]
        public static void InstallFullMatch()
        {
            int missing = 0;
            var fall = GameObject.Find("[Fall]") ?? new GameObject("[Fall]");
            missing += Add(fall, "Gomies.Fall.FallPhase, Gomies.Fall");
            missing += Add(fall, "Gomies.Fall.FallFx, Gomies.Fall");
            var arena = GameObject.Find("[Arena]") ?? new GameObject("[Arena]");
            missing += Add(arena, "Gomies.Arena.ArenaSimBehaviour, Gomies.Arena");
            missing += Add(arena, "Gomies.Arena.ArenaInput, Gomies.Arena");
            Install();
            var ui = GameObject.Find("[UI]");
            var spells = GameObject.Find("[Spells]") ?? new GameObject("[Spells]");
            if (spells.transform.parent == null && ui != null) spells.transform.SetParent(ui.transform, false);
            missing += Add(spells, "Gomies.Spells.SpellSystem, Gomies.Spells");
            // boutons de sorts provisoires, en attendant le HUD définitif
            missing += Add(spells, "Gomies.Spells.SpellDebugHud, Gomies.Spells");
            EditorSceneManager.MarkSceneDirty(fall.scene);
            if (missing > 0) Debug.LogWarning($"[Gomies] Partie installée, {missing} composant(s) introuvable(s) (module absent ?)");
            else Debug.Log("[Gomies] Partie complète installée : [Fall], [Arena], [UI] (match), [Spells]");
        }

        static int Add(GameObject go, string typeName)
        {
            var t = System.Type.GetType(typeName);
            if (t == null) { Debug.LogWarning("[Gomies] Type introuvable : " + typeName); return 1; }
            if (go.GetComponent(t) == null) Undo.AddComponent(go, t);
            return 0;
        }

        [MenuItem("Gomies/Match/Banc d'essai")]
        public static void Sandbox()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("Main Camera") { tag = "MainCamera" };
            var c = cam.AddComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = Palette.Hex(0x63BDF2);
            cam.transform.position = new Vector3(0f, 28f, -36f);
            cam.transform.LookAt(new Vector3(0f, 3f, 5f));

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var ui = new GameObject("[UI]");
            ui.AddComponent<MatchDirector>();
            ui.AddComponent<MatchUi>();

            System.IO.Directory.CreateDirectory("Assets/Gomies/Scenes");
            EditorSceneManager.SaveScene(scene, SandboxPath);
            Debug.Log("[Gomies] Banc d'essai du match : " + SandboxPath + " (Play : menu → mode → partie simulée → fin)");
        }
    }
}
