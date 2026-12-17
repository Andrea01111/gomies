using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gomies.Core;
using Gomies.Rendering;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Gomies.EditorTools
{
    /// <summary>
    /// Menu « Gomies > Setup » : configure le projet sans manipuler les fichiers
    /// ProjectSettings à la main. Chaque étape est idempotente (relançable).
    /// </summary>
    public static class ProjectSetup
    {
        const string Root = "Assets/Gomies";
        const string SettingsDir = Root + "/Settings";
        const string ModelsDir = Root + "/Art/Models";
        const string ScenesDir = Root + "/Scenes";
        public const string MainScene = ScenesDir + "/Main.unity";
        public const string ShowcaseScene = ScenesDir + "/Showcase.unity";
        const string UrpAssetPath = SettingsDir + "/Gomies_URP_Mobile.asset";
        const string UrpRendererPath = SettingsDir + "/Gomies_URP_Mobile_Renderer.asset";
        const string ConfigPath = SettingsDir + "/GameConfig.asset";
        const string LibraryPath = SettingsDir + "/ModelLibrary.asset";
        const string SkyMatPath = SettingsDir + "/SkyGradient.mat";
        const string VolumePath = SettingsDir + "/GomiesPostProcess.asset";

        [MenuItem("Gomies/Setup/Tout configurer", priority = 0)]
        public static void All()
        {
            SetupRenderPipeline();
            SetupLayersAndPhysics();
            SetupPlayer();
            var config = SetupGameConfig();
            var lib = SetupModelLibrary();
            CreateScenes(config, lib);
            AssetDatabase.SaveAssets();
            Debug.Log("[Gomies] Setup terminé. Ouvrir Assets/Gomies/Scenes/Showcase.unity puis Play pour valider le socle.");
        }

        // ------------------------------------------------------------------ URP
        [MenuItem("Gomies/Setup/1. Pipeline URP mobile", priority = 20)]
        public static void SetupRenderPipeline()
        {
            EnsureFolder(SettingsDir);
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (asset == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, UrpRendererPath);
                asset = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(asset, UrpAssetPath);
            }

            // Réglages mobiles (noms de champs sérialisés : robustes aux setters manquants)
            var so = new SerializedObject(asset);
            SetBool(so, "m_SupportsHDR", true); // nécessaire au tonemapping ACES du prototype
            SetInt(so, "m_MSAA", 4);
            SetFloat(so, "m_RenderScale", 1f);
            SetBool(so, "m_MainLightShadowsSupported", true);
            SetInt(so, "m_MainLightShadowmapResolution", 1024); // comme le prototype
            SetFloat(so, "m_ShadowDistance", 90f);
            SetInt(so, "m_ShadowCascadeCount", 1);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetBool(so, "m_SupportsCameraDepthTexture", false);
            SetBool(so, "m_SupportsCameraOpaqueTexture", false);
            // Performance mobile : cet asset est le palier High ; Gomies.Performance en fait une copie
            // allégée à l'exécution selon l'appareil (Low / Medium), sans jamais modifier ce fichier.
            SetInt(so, "m_SoftShadowQuality", 1);              // Low : 4 échantillons (High seulement)
            SetInt(so, "m_HDRColorBufferPrecision", 0);        // 32 bits (R11G11B10), moitié moins de bande passante que 64
            SetInt(so, "m_AdditionalLightsRenderingMode", 0);  // désactivé : les shaders toon n'utilisent que le soleil
            SetBool(so, "m_AdditionalLightShadowsSupported", false);
            SetBool(so, "m_UseSRPBatcher", true);
            SetBool(so, "m_SupportsDynamicBatching", false);   // remplacé par SRP Batcher + instancing GPU
            SetBool(so, "m_MixedLightingSupported", false);    // pas de lightmaps
            SetBool(so, "m_SupportsLightLayers", false);
            SetBool(so, "m_SupportsTerrainHoles", false);
            SetBool(so, "m_ReflectionProbeBlending", false);
            SetBool(so, "m_ReflectionProbeBoxProjection", false);
            SetBool(so, "m_UseAdaptivePerformance", false);    // paquet absent : la régulation est faite par Gomies.Performance
            SetBool(so, "m_SupportDataDrivenLensFlare", false);
            SetBool(so, "m_SupportScreenSpaceLensFlare", false);
            SetBool(so, "m_EnableLODCrossFade", false);
            SetInt(so, "m_StoreActionsOptimization", 0);       // Auto : ne recharge pas les tampons sur GPU à tuiles
            SetInt(so, "m_ColorGradingLutSize", 32);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(UrpRendererPath);
            if (rendererData != null)
            {
                var rso = new SerializedObject(rendererData);
                SetInt(rso, "m_RenderingMode", 0);             // Forward (pas de Forward+ : une seule lumière)
                SetInt(rso, "m_DepthPrimingMode", 0);          // désactivé (coûteux sur GPU à tuiles)
                SetInt(rso, "m_IntermediateTextureMode", 0);   // Auto : pas de texture intermédiaire si inutile
                rso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rendererData);
            }

            GraphicsSettings.defaultRenderPipeline = asset;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(current, false);
            Debug.Log("[Gomies] URP mobile assigné : " + UrpAssetPath);
        }

        // ------------------------------------------------------------------ couches, physique
        [MenuItem("Gomies/Setup/2. Couches et physique", priority = 21)]
        public static void SetupLayersAndPhysics()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            foreach (var (index, name) in Layers.All)
            {
                var p = layers.GetArrayElementAtIndex(index);
                if (!string.IsNullOrEmpty(p.stringValue) && p.stringValue != name)
                    Debug.LogWarning($"[Gomies] La couche {index} « {p.stringValue} » est remplacée par « {name} ».");
                p.stringValue = name;
            }
            tagManager.ApplyModifiedPropertiesWithoutUndo();

            var defaults = ScriptableObject.CreateInstance<GameConfig>();
            Physics.gravity = new Vector3(0f, defaults.gravity, 0f);
            Time.fixedDeltaTime = defaults.fixedStep;
            Time.maximumDeltaTime = 0.05f;
            Object.DestroyImmediate(defaults);
            Debug.Log("[Gomies] Couches 6-11, gravité -30 et pas fixe 1/120 écrits.");
        }

        // ------------------------------------------------------------------ Player
        [MenuItem("Gomies/Setup/3. Player mobile", priority = 22)]
        public static void SetupPlayer()
        {
            PlayerSettings.companyName = "Gomies";
            PlayerSettings.productName = "Gomies";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.gomies.game");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.gomies.game");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            // Performance mobile
            PlayerSettings.gcIncremental = true;               // GC découpé sur plusieurs images (pas de pic)
            PlayerSettings.enableFrameTimingStats = true;      // temps CPU/GPU pour la résolution dynamique
            PlayerSettings.stripUnusedMeshComponents = true;
            PlayerSettings.mipStripping = true;
            PlayerSettings.Android.optimizedFramePacing = true; // Swappy : images régulières à 30/60 FPS
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Release);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.iOS, Il2CppCompilerConfiguration.Release);
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            // Input : nouveau système + ancien (le temps du portage). 2 = Both.
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (ps.Length > 0)
            {
                var so = new SerializedObject(ps[0]);
                SetInt(so, "activeInputHandler", 2);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Debug.Log("[Gomies] Player : portrait, Linear, IL2CPP ARM64, com.gomies.game, GC incrémental, Vulkan + GLES3, ASTC.");
        }

        // ------------------------------------------------------------------ assets du jeu
        [MenuItem("Gomies/Setup/4. GameConfig", priority = 23)]
        public static GameConfig SetupGameConfig()
        {
            EnsureFolder(SettingsDir);
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            if (c == null)
            {
                c = ScriptableObject.CreateInstance<GameConfig>();
                AssetDatabase.CreateAsset(c, ConfigPath);
            }
            return c;
        }

        [MenuItem("Gomies/Setup/5. ModelLibrary (GLB)", priority = 24)]
        public static ModelLibrary SetupModelLibrary()
        {
            EnsureFolder(SettingsDir);
            var lib = AssetDatabase.LoadAssetAtPath<ModelLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<ModelLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            lib.jellyShader = Shader.Find(ShaderIds.JellyShader);
            lib.toonShader = Shader.Find(ShaderIds.ToonShader);
            lib.glowShader = Shader.Find(ShaderIds.GlowShader);
            lib.unlitShader = Shader.Find("Universal Render Pipeline/Unlit");

            var entries = new List<ModelLibrary.Entry>();
            var missing = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("", new[] { ModelsDir }).OrderBy(g => AssetDatabase.GUIDToAssetPath(g)))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".glb", System.StringComparison.OrdinalIgnoreCase)) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) { missing.Add(Path.GetFileName(path)); continue; }
                entries.Add(new ModelLibrary.Entry { name = Path.GetFileNameWithoutExtension(path), prefab = go });
            }
            lib.models = entries;
            EditorUtility.SetDirty(lib);

            if (missing.Count > 0)
                Debug.LogError("[Gomies] GLB non importés (glTFast installé ?) : " + string.Join(", ", missing));
            if (lib.jellyShader == null || lib.toonShader == null || lib.glowShader == null)
                Debug.LogError("[Gomies] Shaders Gomies introuvables : vérifier la console pour des erreurs de compilation de shaders.");
            Debug.Log($"[Gomies] ModelLibrary : {entries.Count} modèles.");
            return lib;
        }

        // ------------------------------------------------------------------ scènes
        [MenuItem("Gomies/Setup/6. Scènes Main et Showcase", priority = 25)]
        public static void CreateScenesMenu() => CreateScenes(SetupGameConfig(), SetupModelLibrary());

        static void CreateScenes(GameConfig config, ModelLibrary lib)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureFolder(ScenesDir);
            var sky = SkyMaterial(config);

            BuildScene(MainScene, config, lib, sky, showcase: false);
            BuildScene(ShowcaseScene, config, lib, sky, showcase: true);

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == MainScene || s.path == ShowcaseScene);
            scenes.Insert(0, new EditorBuildSettingsScene(MainScene, true));
            scenes.Add(new EditorBuildSettingsScene(ShowcaseScene, false));
            EditorBuildSettings.scenes = scenes.ToArray();

            EditorSceneManager.OpenScene(File.Exists(ShowcaseScene) ? ShowcaseScene : MainScene);
        }

        static void BuildScene(string path, GameConfig config, ModelLibrary lib, Material sky, bool showcase)
        {
            if (File.Exists(path) && !EditorUtility.DisplayDialog("Gomies",
                    $"{Path.GetFileName(path)} existe déjà. La recréer ? (les objets ajoutés à la main seront perdus)", "Recréer", "Garder"))
                return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // [Game] : bootstrap + bibliothèque de modèles (premiers à s'exécuter)
            var game = new GameObject("[Game]");
            var boot = game.AddComponent<GameBootstrap>();
            SetRef(boot, "config", config);
            var loader = game.AddComponent<ModelLibraryLoader>();
            SetRef(loader, "library", lib);

            // Caméra
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = config.fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 950f;
            if (!camGo.TryGetComponent<UniversalAdditionalCameraData>(out var camData)) camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.None; // MSAA 4x via l'asset URP
            camGo.AddComponent<AudioListener>();
            var rig = camGo.AddComponent<CameraRig>();
            SetRef(rig, "config", config);
            camGo.transform.position = config.arenaPosition;
            camGo.transform.LookAt(config.arenaLook);

            // Soleil (DirectionalLight 0xFFF6E6 du prototype, ombres douces)
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = config.sunColor;
            sun.intensity = config.sunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.05f;
            sun.shadowNormalBias = 0.4f;
            sunGo.transform.rotation = Quaternion.LookRotation(-config.sunFrom.normalized);
            if (!sunGo.TryGetComponent<UniversalAdditionalLightData>(out _)) sunGo.AddComponent<UniversalAdditionalLightData>();

            // Post-process global : ACES + exposition (comme le prototype) + léger bloom
            var volGo = new GameObject("Global Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = PostProcessProfile(config);

            // Environnement (aussi réappliqué au runtime par GameBootstrap)
            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            GameBootstrap.ApplyEnvironment(config);

            if (showcase)
            {
                var sc = new GameObject("SocleShowcase");
                sc.AddComponent<SocleShowcase>();
            }
            else
            {
                // points d'ancrage pour les modules de gameplay (vides pour l'instant)
                new GameObject("[Fall]");
                new GameObject("[Arena]");
                new GameObject("[UI]");
            }

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log("[Gomies] Scène créée : " + path);
        }

        static VolumeProfile PostProcessProfile(GameConfig config)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumePath);
            }
            if (!profile.TryGet<Tonemapping>(out var tm)) { tm = profile.Add<Tonemapping>(true); AssetDatabase.AddObjectToAsset(tm, profile); }
            tm.mode.Override(TonemappingMode.ACES);
            if (!profile.TryGet<ColorAdjustments>(out var ca)) { ca = profile.Add<ColorAdjustments>(true); AssetDatabase.AddObjectToAsset(ca, profile); }
            ca.postExposure.Override(Mathf.Log(config.exposure, 2f));
            ca.saturation.Override(8f); // bonbons saturés
            if (!profile.TryGet<Bloom>(out var bloom)) { bloom = profile.Add<Bloom>(true); AssetDatabase.AddObjectToAsset(bloom, profile); }
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.35f);
            bloom.highQualityFiltering.Override(false);
            // vignette légère (gratuite : intégrée à la passe uber d'URP) pour recentrer l'œil sur l'arène
            if (!profile.TryGet<Vignette>(out var vig)) { vig = profile.Add<Vignette>(true); AssetDatabase.AddObjectToAsset(vig, profile); }
            vig.intensity.Override(0.2f);
            vig.smoothness.Override(0.45f);
            vig.color.Override(new Color(0.17f, 0.13f, 0.25f)); // Palette.Ink : ombre violette plutôt que noire
            EditorUtility.SetDirty(profile);
            return profile;
        }

        static Material SkyMaterial(GameConfig config)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SkyMatPath);
            var shader = Shader.Find("Gomies/SkyGradient");
            if (shader == null) { Debug.LogError("[Gomies] Shader Gomies/SkyGradient introuvable."); return null; }
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, SkyMatPath);
            }
            mat.SetColor("_TopColor", config.skyTop);
            mat.SetColor("_MidColor", config.skyMid);
            mat.SetColor("_BottomColor", config.skyBottom);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ utilitaires
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[Gomies] Champ {field} introuvable sur {target.GetType().Name}"); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetBool(SerializedObject so, string name, bool v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.boolValue = v; else Debug.LogWarning("[Gomies] Réglage absent (version URP ?) : " + name);
        }

        static void SetInt(SerializedObject so, string name, int v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.intValue = v; else Debug.LogWarning("[Gomies] Réglage absent (version URP ?) : " + name);
        }

        static void SetFloat(SerializedObject so, string name, float v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.floatValue = v; else Debug.LogWarning("[Gomies] Réglage absent (version URP ?) : " + name);
        }
    }
}
