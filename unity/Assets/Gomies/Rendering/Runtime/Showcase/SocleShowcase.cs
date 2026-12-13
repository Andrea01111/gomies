using System.Collections.Generic;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Rendering
{
    /// <summary>
    /// Vitrine de validation du socle (scène Showcase.unity) : vérifie l'import des GLB,
    /// les shaders Jelly/Toon/Glow, l'outline par camp, le wobble et la caméra.
    ///  - les 7 paliers alignés (échelle TierDef.R + accessoire du palier) ;
    ///  - un échantillon de décor (tour, podium, corail, cristal…) ;
    ///  - Espace / clic / tap : impact (wobble + secousse) ;
    ///  - C (ou 2e doigt) : bascule caméra Arène (plan fixe) / Chute (derrière le Gomie central, en vue plongeante).
    /// Ce n'est PAS du gameplay : à remplacer par les vues du module Character.
    /// </summary>
    public sealed class SocleShowcase : MonoBehaviour, ICameraTarget
    {
        [SerializeField] float spacing = 3.4f;
        [SerializeField] string[] decor = { "tower", "podium", "coral1", "coral3", "crystal", "barrier", "pad", "tree", "bush", "balloon" };

        readonly List<(Transform t, GomieSkin skin, float r)> _gomies = new List<(Transform, GomieSkin, float)>();
        float _wobble;
        int _modeIndex;
        float _heading;

        // En mode Chute près du sol, CameraRig vise 13 m sous la cible (cadrage « visée ») :
        // on remonte la cible d'autant pour regarder le Gomie central.
        public Vector3 Position => _gomies.Count > 0 ? _gomies[_gomies.Count / 2].t.position + Vector3.up * 13f : Vector3.zero;
        public float Heading => _heading;
        public float Pitch => 0f;
        public CameraMode Mode => CameraMode.Fall;

        void Start()
        {
            var lib = ModelLibrary.Active;
            if (lib == null)
            {
                Debug.LogError("[Gomies] SocleShowcase : ModelLibrary non actif (lancer Gomies > Setup).");
                return;
            }

            // les 7 paliers, alternance des camps, couleurs bonbon
            float x0 = -spacing * (Tiers.Count - 1) * 0.5f;
            for (int tier = 0; tier < Tiers.Count; tier++)
            {
                var def = Tiers.Get(tier);
                var root = new GameObject($"Gomie_{tier}_{def.Name}").transform;
                root.SetParent(transform, false);
                root.localPosition = new Vector3(x0 + tier * spacing, def.R * 0.98f, 0f);

                var model = lib.Get("gomie", root);
                model.transform.localScale = Vector3.one * def.R;
                var owner = tier % 2 == 0 ? Owner.You : Owner.Ai;
                var candy = tier == 0 ? Palette.Jelly : Palette.Candy[tier % Palette.Candy.Length];
                var skin = new GomieSkin(model, candy, owner);

                string acc = Tiers.Accessory[tier];
                if (acc != null && lib.Has(acc)) lib.Get(acc, model.transform);

                // anneau du camp au sol (Gomies/Glow)
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(ring.GetComponent<Collider>());
                ring.name = "OwnerRing";
                ring.transform.SetParent(root, false);
                ring.transform.localPosition = new Vector3(0f, -def.R * 0.98f + 0.02f, 0f);
                ring.transform.localScale = new Vector3(def.R * 1.3f, 0.01f, def.R * 1.3f);
                ring.GetComponent<Renderer>().sharedMaterial = GomieMaterials.Glow(Palette.OwnerColor(owner), 0.6f);

                _gomies.Add((root, skin, def.R));
            }

            // échantillon de décor en arc derrière la rangée
            for (int i = 0; i < decor.Length; i++)
            {
                if (!lib.Has(decor[i])) continue;
                float a = Mathf.Lerp(-0.9f, 0.9f, decor.Length == 1 ? 0.5f : i / (float)(decor.Length - 1));
                var d = lib.Get(decor[i], transform);
                d.transform.localPosition = new Vector3(Mathf.Sin(a) * 18f, 0f, -Mathf.Cos(a) * 18f + 4f);
                d.transform.localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                d.transform.localScale = Vector3.one * 1.6f;
            }

            // sol
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "Floor";
            floor.layer = Layers.ArenaFloor;
            floor.transform.SetParent(transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.05f, -4f);
            floor.transform.localScale = new Vector3(48f, 0.05f, 48f);
            floor.GetComponent<Renderer>().sharedMaterial = GomieMaterials.Toon(Palette.Hex(0xFFE2C4));

            if (CameraRig.Instance != null) CameraRig.Instance.SetTarget(null, snap: true);
        }

#if ENABLE_INPUT_SYSTEM
        static bool ImpactPressed() =>
            (UnityEngine.InputSystem.Keyboard.current?.spaceKey.wasPressedThisFrame ?? false)
            || (UnityEngine.InputSystem.Pointer.current?.press.wasPressedThisFrame ?? false);

        static bool CameraTogglePressed() =>
            (UnityEngine.InputSystem.Keyboard.current?.cKey.wasPressedThisFrame ?? false)
            || (UnityEngine.InputSystem.Touchscreen.current != null
                && UnityEngine.InputSystem.Touchscreen.current.touches.Count > 1
                && UnityEngine.InputSystem.Touchscreen.current.touches[1].press.wasPressedThisFrame);
#else
        static bool ImpactPressed() => Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0);
        static bool CameraTogglePressed() => Input.GetKeyDown(KeyCode.C) || (Input.touchCount > 1 && Input.GetTouch(1).phase == TouchPhase.Began);
#endif

        void Update()
        {
            if (ImpactPressed())
            {
                _wobble = 0.06f;
                GameEvents.RaiseCameraShake(0.6f);
            }
            if (CameraTogglePressed())
            {
                _modeIndex = (_modeIndex + 1) % 2;
                if (CameraRig.Instance != null) CameraRig.Instance.SetTarget(_modeIndex == 1 ? this : null);
            }

            _heading += Time.deltaTime * 0.25f;
            _wobble *= Mathf.Exp(-3f * Time.deltaTime);
            float t = Time.time;
            for (int i = 0; i < _gomies.Count; i++)
            {
                var (tr, skin, r) = _gomies[i];
                skin.SetWobble(_wobble + 0.004f * (1f + Mathf.Sin(t * 2f + i)));
                tr.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 0.7f + i) * 25f, 0f);
            }
        }
    }
}
