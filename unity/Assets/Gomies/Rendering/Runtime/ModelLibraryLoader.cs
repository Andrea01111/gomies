using UnityEngine;

namespace Gomies.Rendering
{
    /// <summary>Active le ModelLibrary au démarrage de la scène (placé sur l'objet [Game]).</summary>
    [DefaultExecutionOrder(-900)]
    public sealed class ModelLibraryLoader : MonoBehaviour
    {
        [SerializeField] ModelLibrary library;

        void Awake()
        {
            if (library == null)
            {
                Debug.LogError("[Gomies] ModelLibraryLoader : aucun ModelLibrary assigné (lancer Gomies > Setup).");
                return;
            }
            library.Activate();
        }
    }
}
