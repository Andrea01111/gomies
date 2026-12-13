using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gomies.Rendering
{
    /// <summary>
    /// Catalogue des modèles 3D (équivalent de la classe Assets d'assets.js).
    /// Les .glb de Assets/Gomies/Art/Models sont importés par glTFast ; le menu
    /// Gomies > Setup remplit cette liste automatiquement (clé = nom du fichier sans extension).
    ///
    /// Get(name) renvoie un clone prêt à l'emploi : matériaux du glTF remplacés par les
    /// shaders Gomies (contrat de noms, voir GomieMaterials.Convert). La conversion n'est
    /// faite qu'une fois par modèle (gabarit caché), les clones partagent les matériaux.
    ///
    /// Le ModelLibrary référence aussi les shaders pour qu'ils soient inclus dans les builds.
    /// </summary>
    [CreateAssetMenu(menuName = "Gomies/Model Library", fileName = "ModelLibrary")]
    public sealed class ModelLibrary : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string name;
            public GameObject prefab;
        }

        [Header("Shaders (référencés pour les builds)")]
        public Shader jellyShader;
        public Shader toonShader;
        public Shader glowShader;
        public Shader unlitShader;

        [Header("Modèles")]
        public List<Entry> models = new List<Entry>();

        public static ModelLibrary Active { get; private set; }

        [NonSerialized] Dictionary<string, GameObject> _byName;
        [NonSerialized] Dictionary<string, GameObject> _templates;
        [NonSerialized] Transform _templateRoot;

        /// <summary>À appeler une fois au démarrage (ModelLibraryLoader le fait).</summary>
        public void Activate()
        {
            Active = this;
            GomieMaterials.Init(this);
            _byName = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (var e in models)
                if (e.prefab != null && !string.IsNullOrEmpty(e.name)) _byName[e.name] = e.prefab;
            _templates = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        }

        public bool Has(string name) => _byName != null && _byName.ContainsKey(name);

        public IEnumerable<string> Names
        {
            get { foreach (var e in models) yield return e.name; }
        }

        /// <summary>Clone converti du modèle. Lève une exception si le modèle est inconnu.</summary>
        public GameObject Get(string name, Transform parent = null)
        {
            if (_byName == null) Activate();
            var tpl = Template(name);
            var go = Instantiate(tpl, parent, false);
            go.name = name;
            go.SetActive(true);
            return go;
        }

        GameObject Template(string name)
        {
            if (_templates.TryGetValue(name, out var tpl) && tpl != null) return tpl;
            if (!_byName.TryGetValue(name, out var src))
                throw new KeyNotFoundException($"[Gomies] Modèle inconnu dans ModelLibrary : {name}");

            if (_templateRoot == null)
            {
                var root = new GameObject("[ModelTemplates]");
                root.SetActive(false);
                root.hideFlags = HideFlags.HideInHierarchy;
                if (Application.isPlaying) DontDestroyOnLoad(root);
                _templateRoot = root.transform;
            }
            tpl = Instantiate(src, _templateRoot, false);
            tpl.name = name;
            GomieMaterials.Convert(tpl);
            _templates[name] = tpl;
            return tpl;
        }
    }
}
