using UnityEditor;
using UnityEngine;

namespace Gomies.Spells.Editor
{
    static class SpellsMenu
    {
        /// <summary>Ajoute [Spells] (SpellSystem + HUD de validation) à la scène ouverte.</summary>
        [MenuItem("Gomies/Sorts/Ajouter le système de sorts à la scène")]
        static void AddToScene()
        {
#if UNITY_2023_1_OR_NEWER
            var existing = Object.FindAnyObjectByType<SpellSystem>();
#else
            var existing = Object.FindObjectOfType<SpellSystem>();
#endif
            if (existing != null)
            {
                Selection.activeObject = existing.gameObject;
                Debug.Log("[Gomies.Spells] SpellSystem déjà présent dans la scène.");
                return;
            }
            var go = new GameObject("[Spells]");
            go.AddComponent<SpellSystem>();
            go.AddComponent<SpellDebugHud>();
            var ui = GameObject.Find("[UI]");
            if (ui != null) go.transform.SetParent(ui.transform, false);
            Undo.RegisterCreatedObjectUndo(go, "Ajouter le système de sorts");
            Selection.activeObject = go;
        }
    }
}
