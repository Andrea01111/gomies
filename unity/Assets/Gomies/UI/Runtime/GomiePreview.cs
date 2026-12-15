using Gomies.Core;
using Gomies.Meta;
using Gomies.Rendering;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gomies.UI
{
    /// <summary>
    /// Aperçu 3D du Gomie équipé (couleur + accessoire) sur un socle, rendu dans une RenderTexture
    /// affichée par l'élément d'interface de l'écran visible (accueil, collection, profil).
    /// La scène d'aperçu est placée loin du monde (Y = 3000), hors du champ de la caméra principale ;
    /// sa caméra ne rend que lorsqu'un écran l'affiche.
    /// </summary>
    public sealed class GomiePreview : MonoBehaviour
    {
        static readonly Vector3 StageOrigin = new Vector3(0f, 3000f, 0f);
        const int TextureSize = 768;

        Camera _cam;
        RenderTexture _rt;
        Transform _pivot, _model;
        GomieSkin _skin;
        GameObject _accessory;
        string _color, _acc;
        VisualElement _host;
        float _wobble, _jump, _spin, _t;

        public static GomiePreview Create()
        {
            var go = new GameObject("[GomiePreview]");
            return go.AddComponent<GomiePreview>();
        }

        void Awake()
        {
            transform.position = StageOrigin;

            _rt = new RenderTexture(TextureSize, TextureSize, 24, RenderTextureFormat.ARGB32)
            {
                name = "GomiePreviewRT",
                antiAliasing = 4,
                hideFlags = HideFlags.DontSave,
            };
            _rt.Create();

            var camGo = new GameObject("PreviewCamera");
            camGo.transform.SetParent(transform, false);
            camGo.transform.localPosition = new Vector3(0f, 2.1f, 7.2f);
            camGo.transform.LookAt(transform.position + new Vector3(0f, 1.05f, 0f));
            _cam = camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0f, 0f, 0f, 0f); // fond transparent : le dégradé de l'UI reste visible
            _cam.fieldOfView = 30f;
            _cam.nearClipPlane = 0.5f;
            _cam.farClipPlane = 30f;
            _cam.allowHDR = false;   // garde le canal alpha (pas de tampon HDR intermédiaire)
            _cam.allowMSAA = true;
            _cam.targetTexture = _rt;
            _cam.depth = -10;
            _cam.enabled = false;

            // lumière d'appoint (la lumière principale de la scène éclaire aussi l'aperçu)
            var fill = new GameObject("PreviewFill").AddComponent<Light>();
            fill.transform.SetParent(transform, false);
            fill.type = LightType.Point;
            fill.range = 14f;
            fill.intensity = 1.2f;
            fill.color = new Color(1f, 0.95f, 0.9f);
            fill.transform.localPosition = new Vector3(-2.5f, 3.5f, 4f);
        }

        // Start : après tous les Awake, donc après ModelLibraryLoader (ModelLibrary.Active prêt)
        void Start()
        {
            BuildStage();
            var store = MetaStore.Instance;
            if (store.Ready) ApplySkin(store.Profile);
        }

        void BuildStage()
        {
            var lib = ModelLibrary.Active;
            // socle : disque gris à liseré lumineux (comme l'accueil du prototype)
            var pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pedestal.GetComponent<Collider>());
            pedestal.transform.SetParent(transform, false);
            pedestal.transform.localScale = new Vector3(2.6f, 0.18f, 2.6f);
            pedestal.transform.localPosition = new Vector3(0f, -0.18f, 0f);
            var r = pedestal.GetComponent<Renderer>();
            if (lib != null) r.sharedMaterial = GomieMaterials.Toon(Palette.Hex(0xB9C4CF));
            var rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(rim.GetComponent<Collider>());
            rim.transform.SetParent(pedestal.transform, false);
            rim.transform.localScale = new Vector3(1.06f, 0.9f, 1.06f);
            rim.transform.localPosition = new Vector3(0f, -0.08f, 0f);
            if (lib != null) rim.GetComponent<Renderer>().sharedMaterial = GomieMaterials.Glow(Palette.You, 1.4f);

            _pivot = new GameObject("Pivot").transform;
            _pivot.SetParent(transform, false);
            if (lib == null || !lib.Has("gomie"))
            {
                Debug.LogWarning("[Gomies.UI] ModelLibrary inactive : aperçu 3D sans Gomie (lancer Gomies > Setup).");
                return;
            }
            var model = lib.Get("gomie", _pivot);
            _model = model.transform;
            _model.localScale = Vector3.one * Tiers.Get(Tiers.DropTier).R;
            _model.localPosition = new Vector3(0f, Tiers.Get(Tiers.DropTier).R * 0.98f, 0f);
            _skin = new GomieSkin(model, Palette.Jelly, Owner.You);
        }

        /// <summary>Applique la couleur et l'accessoire équipés.</summary>
        public void ApplySkin(PlayerProfile p)
        {
            if (p == null || _skin == null) return;
            if (p.skins.color != _color)
            {
                _color = p.skins.color;
                var def = Rules.SkinById(_color);
                _skin.SetCandy(def != null ? Palette.Hex(def.Hex) : Palette.Jelly);
                Poke();
            }
            if (p.skins.acc != _acc)
            {
                _acc = p.skins.acc;
                if (_accessory != null) Destroy(_accessory);
                _accessory = null;
                var def = Rules.SkinById(_acc);
                var lib = ModelLibrary.Active;
                if (def?.Asset != null && lib != null && lib.Has(def.Asset)) _accessory = lib.Get(def.Asset, _model);
                Poke();
            }
        }

        /// <summary>Affiche l'aperçu dans `host` (null = coupe la caméra).</summary>
        public void Attach(VisualElement host)
        {
            if (_host == host) return;
            if (_host != null) _host.style.backgroundImage = StyleKeyword.None;
            _host = host;
            if (_host != null)
            {
                _host.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_rt));
#if UNITY_2022_2_OR_NEWER
                _host.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
#else
                _host.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
#endif
            }
            _cam.enabled = _host != null;
        }

        /// <summary>Petite réaction au toucher : saut, tremblement de gelée, pirouette.</summary>
        public void Poke()
        {
            _wobble = 1f;
            bool reduced = Accessibility.ReduceMotion; // réglage : pas de saut ni de pirouette
            _jump = reduced ? 0f : 1f;
            _spin = reduced ? 0f : 1f;
        }

        void Update()
        {
            if (!_cam.enabled || _model == null) return;
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            _wobble = Mathf.MoveTowards(_wobble, 0f, dt * 1.6f);
            _jump = Mathf.MoveTowards(_jump, 0f, dt * 2.2f);
            _spin = Mathf.MoveTowards(_spin, 0f, dt * 1.4f);

            // balancement au repos + pirouette au toucher
            float yaw = Mathf.Sin(_t * 0.7f) * (Accessibility.ReduceMotion ? 8f : 28f) + (1f - Mathf.SmoothStep(0f, 1f, 1f - _spin)) * 360f;
            _pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            float hop = Mathf.Sin(_jump * Mathf.PI) * 0.6f;
            float breathe = Mathf.Sin(_t * 2.2f) * 0.03f;
            _pivot.localPosition = new Vector3(0f, hop, 0f);
            _pivot.localScale = new Vector3(1f + breathe, 1f - breathe, 1f + breathe);
            _skin?.SetWobble(0.15f + _wobble * 0.85f);
        }

        void OnDestroy()
        {
            if (_cam != null) _cam.targetTexture = null;
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
        }
    }
}
