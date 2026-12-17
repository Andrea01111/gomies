using System.Collections.Generic;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Rendering
{
    /// <summary>
    /// Matériaux du jeu. Portage de convertMaterials / toonMat / basicMat (assets.js)
    /// et de bodyMatFor (gomie.js).
    ///
    /// Contrat de noms des GLB (tools/blender/make_*.py) :
    ///   Body                      → Gomies/Jelly (par instance : couleur bonbon + camp, voir GomieSkin)
    ///   Eye*, Glint*, Tooth       → unlit blanc
    ///   Pupil*, MouthIn, Glass*   → unlit encre
    ///   MouthIn2                  → unlit prune
    ///   Cheek*                    → unlit rose
    ///   MouthLip                  → toon rose foncé
    ///   Arm*, Foot*               → toon (teinté par instance avec la couleur bonbon)
    ///   PlatPad                   → toon or (recoloré par le décor)
    ///   BannerFlag, BannerTip     → unlit couleur joueur, double face
    ///   Crystal, CrystalDeco      → toon cyan
    ///   PadGlow, PadChevron       → unlit bleu clair
    ///   autre                     → toon avec la couleur de base du glTF
    /// </summary>
    public static class GomieMaterials
    {
        static Shader _jelly, _toon, _glow, _unlit;
        static Material _jellyShared;
        static readonly Dictionary<int, Material> ToonCache = new Dictionary<int, Material>();
        static readonly Dictionary<(int, bool), Material> UnlitCache = new Dictionary<(int, bool), Material>();
        static readonly Dictionary<int, Material> GlowCache = new Dictionary<int, Material>();

        public static void Init(ModelLibrary lib)
        {
            _jelly = lib != null && lib.jellyShader != null ? lib.jellyShader : Shader.Find(ShaderIds.JellyShader);
            _toon = lib != null && lib.toonShader != null ? lib.toonShader : Shader.Find(ShaderIds.ToonShader);
            _glow = lib != null && lib.glowShader != null ? lib.glowShader : Shader.Find(ShaderIds.GlowShader);
            _unlit = lib != null && lib.unlitShader != null ? lib.unlitShader : Shader.Find("Universal Render Pipeline/Unlit");
        }

        static void EnsureInit()
        {
            if (_toon == null) Init(ModelLibrary.Active);
        }

        static int Key(Color c)
        {
            Color32 k = c;
            return (k.r << 24) | (k.g << 16) | (k.b << 8) | k.a;
        }

        /// <summary>Matériau toon partagé par couleur (toonMat).</summary>
        public static Material Toon(Color color)
        {
            EnsureInit();
            int k = Key(color);
            if (!ToonCache.TryGetValue(k, out var m) || m == null)
            {
                m = new Material(_toon) { name = "Toon_" + ColorUtility.ToHtmlStringRGB(color), enableInstancing = true };
                m.SetColor(ShaderIds.BaseColor, color);
                ToonCache[k] = m;
            }
            return m;
        }

        /// <summary>Matériau unlit partagé par couleur (basicMat).</summary>
        public static Material Unlit(Color color, bool doubleSided = false)
        {
            EnsureInit();
            var k = (Key(color), doubleSided);
            if (!UnlitCache.TryGetValue(k, out var m) || m == null)
            {
                m = new Material(_unlit) { name = "Unlit_" + ColorUtility.ToHtmlStringRGB(color), enableInstancing = true };
                m.SetColor(ShaderIds.BaseColor, color);
                if (doubleSided && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                UnlitCache[k] = m;
            }
            return m;
        }

        /// <summary>Matériau additif partagé par couleur (glowMat).</summary>
        public static Material Glow(Color color, float intensity = 1f)
        {
            EnsureInit();
            int k = Key(color) ^ Mathf.RoundToInt(intensity * 100f) * 7919;
            if (!GlowCache.TryGetValue(k, out var m) || m == null)
            {
                m = new Material(_glow) { name = "Glow_" + ColorUtility.ToHtmlStringRGB(color), enableInstancing = true };
                m.SetColor(ShaderIds.BaseColor, color);
                m.SetFloat(ShaderIds.GlowIntensity, intensity);
                GlowCache[k] = m;
            }
            return m;
        }

        /// <summary>
        /// Matériau Jelly partagé ; les valeurs par Gomie passent par MaterialPropertyBlock.
        /// Instancing GPU activé : le shader range ces valeurs dans un tableau d'instancing,
        /// donc tous les corps (même maillage) partent en un draw call par passe.
        /// </summary>
        public static Material JellyShared
        {
            get
            {
                EnsureInit();
                if (_jellyShared == null) _jellyShared = new Material(_jelly) { name = "Jelly_Shared", enableInstancing = true };
                return _jellyShared;
            }
        }

        /// <summary>Remplace les matériaux glTF d'un modèle selon le contrat de noms.</summary>
        public static void Convert(GameObject root)
        {
            EnsureInit();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                string n = NodeName(r.transform);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = MaterialFor(n, mats[i]);
                r.sharedMaterials = mats;
            }
        }

        // glTFast nomme le GameObject comme le nœud ; un mesh multi-primitives
        // crée des enfants « Nom_0 », « Nom_1 »… : on remonte au nom du nœud.
        static string NodeName(Transform t)
        {
            string n = t.name;
            int us = n.LastIndexOf('_');
            if (us > 0 && us < n.Length - 1 && int.TryParse(n.Substring(us + 1), out _)) n = n.Substring(0, us);
            return n;
        }

        static Material MaterialFor(string n, Material src)
        {
            if (n == "Body") return JellyShared;
            if (n.StartsWith("Eye") || n.StartsWith("Glint") || n == "Tooth") return Unlit(Color.white);
            if (n == "MouthIn2") return Unlit(Palette.Hex(0x4A2A56));
            if (n.StartsWith("Pupil") || n == "MouthIn" || n.StartsWith("Glass")) return Unlit(Palette.Hex(0x2A1C3E));
            if (n.StartsWith("Cheek")) return Unlit(Palette.Hex(0xFF9FB8));
            if (n == "MouthLip") return Toon(Palette.Hex(0xD9418B));
            if (n == "PlatPad") return Toon(Palette.Gold);
            if (n == "BannerFlag" || n == "BannerTip") return Unlit(Palette.You, true);
            if (n == "Crystal" || n == "CrystalDeco") return Toon(Palette.Hex(0x2FD3FF));
            if (n == "PadGlow" || n == "PadChevron") return Unlit(Palette.Hex(0xBFF4FF));
            if (n.StartsWith("Arm") || n.StartsWith("Foot")) return Toon(Palette.You);
            return Toon(SourceColor(src));
        }

        /// <summary>Couleur de base d'un matériau importé (glTFast, URP Lit ou Standard).</summary>
        public static Color SourceColor(Material m)
        {
            if (m == null) return Color.white;
            if (m.HasProperty("baseColorFactor")) return m.GetColor("baseColorFactor"); // shaders glTFast
            if (m.HasProperty(ShaderIds.BaseColor)) return m.GetColor(ShaderIds.BaseColor);
            if (m.HasProperty("_Color")) return m.GetColor("_Color");
            return Color.white;
        }
    }
}
