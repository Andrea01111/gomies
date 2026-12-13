// ============================================================
// GOMIES — Arène · matériaux et maillages partagés.
// Utilise les shaders du socle (Gomies/Jelly, Gomies/Toon, Gomies/Glow)
// quand ils existent, sinon URP Lit / Unlit (projet sans le menu Setup).
// Couleurs par instance via MaterialPropertyBlock : très peu de
// matériaux, compatible SRP Batcher / GPU instancing.
// ============================================================
using System.Collections.Generic;
using Gomies.Core;
using Gomies.Rendering;
using UnityEngine;

namespace Gomies.Arena
{
    public static class ArenaMaterials
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        static Material _jelly, _toon, _glow, _glass, _particles;
        static readonly Dictionary<PrimitiveType, Mesh> _prims = new Dictionary<PrimitiveType, Mesh>();
        static Mesh _ring, _disc;
        static MaterialPropertyBlock _mpb;

        static Shader Find(Shader preferred, params string[] names)
        {
            if (preferred != null) return preferred;
            foreach (var n in names)
            {
                var s = Shader.Find(n);
                if (s != null) return s;
            }
            return null;
        }

        // shaders référencés par la ModelLibrary du socle (inclus dans les builds)
        static ModelLibrary Lib => ModelLibrary.Active;

        public static Material Jelly => _jelly ??= Lib != null ? GomieMaterials.JellyShared
            : new Material(Find(null, ShaderIds.JellyShader, "Universal Render Pipeline/Lit", "Standard")) { name = "Arena_Jelly" };
        public static Material Toon => _toon ??= new Material(Find(Lib != null ? Lib.toonShader : null, ShaderIds.ToonShader, "Universal Render Pipeline/Simple Lit", "Standard")) { name = "Arena_Toon", enableInstancing = true };
        public static Material Glow => _glow ??= GlowMaterial("Arena_Glow", additive: true);
        public static Material Glass => _glass ??= GlowMaterial("Arena_Glass", additive: false);
        public static Material Particles => _particles ??= GlowMaterial("Arena_Particles", additive: false);

        static readonly Dictionary<Color, Material> _toonByColor = new Dictionary<Color, Material>();

        // matériau Toon d'une couleur (partagé) : celui du socle si possible
        public static Material ToonColor(Color c)
        {
            if (Lib != null) return GomieMaterials.Toon(c);
            if (!_toonByColor.TryGetValue(c, out var m) || m == null)
            {
                m = new Material(Toon) { name = "Arena_Toon_" + _toonByColor.Count };
                m.SetColor(ShaderIds.BaseColor, c);
                m.SetColor(ColorId, c);
                _toonByColor[c] = m;
            }
            return m;
        }

        // Gomies/Glow : additif (One/One) ou transparent (SrcAlpha/OneMinusSrcAlpha) ;
        // couleur de sommet multipliée → sert aussi aux particules
        static Material GlowMaterial(string name, bool additive)
        {
            var sh = Find(Lib != null ? Lib.glowShader : null, ShaderIds.GlowShader);
            if (sh == null) return MakeTransparent(Find(null, "Universal Render Pipeline/Unlit", "Unlit/Color"), name);
            var m = new Material(sh) { name = name, enableInstancing = true };
            m.SetFloat("_SrcBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat(ShaderIds.GlowIntensity, 1f);
            return m;
        }

        static Material MakeTransparent(Shader s, string name)
        {
            var m = new Material(s) { name = name, enableInstancing = true };
            if (m.HasProperty(SurfaceId))
            {
                // URP Unlit : passe en transparent alpha (projet sans les shaders du socle)
                m.SetFloat(SurfaceId, 1f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            return m;
        }

        public static void Tint(Renderer r, Color c, Color? owner = null, float emission = 0f)
        {
            _mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(ShaderIds.BaseColor, c);
            _mpb.SetColor(ColorId, c);
            if (owner.HasValue) _mpb.SetColor(ShaderIds.OwnerColor, owner.Value);
            if (emission > 0f) _mpb.SetColor(EmissionId, c * emission);
            r.SetPropertyBlock(_mpb);
        }

        public static void SetFloat(Renderer r, int id, float v)
        {
            _mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetFloat(id, v);
            r.SetPropertyBlock(_mpb);
        }

        public static Mesh Primitive(PrimitiveType t)
        {
            if (_prims.TryGetValue(t, out var m) && m != null) return m;
            var go = GameObject.CreatePrimitive(t);
            m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            _prims[t] = m;
            return m;
        }

        // anneau plat (XZ), rayon intérieur ri / extérieur 1
        public static Mesh Ring => _ring ??= BuildRing(0.78f, 48);
        public static Mesh Disc => _disc ??= BuildRing(0f, 48);

        static Mesh BuildRing(float ri, int seg)
        {
            var v = new Vector3[seg * 2];
            var uv = new Vector2[seg * 2];
            var tris = new int[seg * 6];
            for (int i = 0; i < seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                v[i * 2] = new Vector3(c * ri, 0f, s * ri);
                v[i * 2 + 1] = new Vector3(c, 0f, s);
                uv[i * 2] = new Vector2(0.5f + c * ri * 0.5f, 0.5f + s * ri * 0.5f);
                uv[i * 2 + 1] = new Vector2(0.5f + c * 0.5f, 0.5f + s * 0.5f);
                int n = (i + 1) % seg, t = i * 6;
                tris[t] = i * 2; tris[t + 1] = n * 2 + 1; tris[t + 2] = i * 2 + 1;
                tris[t + 3] = i * 2; tris[t + 4] = n * 2; tris[t + 5] = n * 2 + 1;
            }
            var m = new Mesh { name = ri > 0f ? "ArenaRing" : "ArenaDisc", vertices = v, uv = uv, triangles = tris };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // enfant avec MeshFilter + MeshRenderer (sans collider)
        public static MeshRenderer Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Vector3 scale, bool shadows = true)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            return r;
        }

        public static Color Candy(int i) => i < 0 ? Hex(0x6B5E86) : Palette.Candy[i % Palette.Candy.Length];
        public static Color Hex(int rgb) => Palette.Hex(rgb);
    }
}
