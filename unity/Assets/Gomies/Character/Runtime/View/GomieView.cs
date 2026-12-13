// ============================================================
// GOMIES — GomieView : la créature gummy HABILLÉE par gomie.glb
// (portage de gomie.js). Implémente IGomieView pour Fall et Arena.
//
// Hiérarchie : Root (position, anneaux à l'horizontale) → Spin
// (rotation PHYSIQUE du body) → Lean (inertie, respiration) → Squash
// (échelle gélatineuse × Tiers.R) → modèle GLB (+ accessoire de palier).
// Le collider ne change jamais : le squishy est purement visuel.
// Matériaux : GomieSkin (module Rendering) ; wobble des sommets via
// _Wobble. Couleur bonbon aléatoire, camp lisible à l'anneau + outline.
// ============================================================
using Gomies.Core;
using Gomies.Rendering;
using UnityEngine;

namespace Gomies.Character
{
    [DisallowMultipleComponent]
    public sealed class GomieView : MonoBehaviour, IGomieView
    {
        [SerializeField] GomieTuning tuning;

        Owner _owner;
        int _tier;
        float _r;
        int _candyIndex;
        Color _candy;

        Transform _spin, _lean, _squash, _model;
        GomieSkin _skin;
        JellySpring _jelly;
        GomiePose _pose;

        readonly Transform[] _limbs = new Transform[GomiePose.LimbCount];
        Transform[] _eyes;          // EyeL, EyeR, GlintL, GlintR (clignement)
        Vector3[] _eyeScale;
        Transform[] _pupils, _glints;
        Vector3[] _pupilBase, _glintBase;
        Transform _mouthIn, _lip;
        float _eyeOpen = 1.12f, _blink, _blinkT;

        Transform _ownerRing, _hpRing, _shield;
        Renderer _ownerRingR, _hpRingR;
        MaterialPropertyBlock _mpb;
        bool _shieldOn;
        float _hp = 1f;
        Vector3? _reach;
        bool _struggle;
        float _t;

        /// <summary>Si renseigné, Root suit cette transform en LateUpdate (corps interpolé).</summary>
        public Transform followTarget;

        public Transform Root => transform;
        public Color Candy => _candy;
        public int CandyIndex => _candyIndex;
        public float Radius => _r;
        public Owner Owner => _owner;
        public int Tier => _tier;
        public Transform Model => _model;
        public GomieSkin Skin => _skin;
        public JellySpring Jelly => _jelly;
        /// <summary>true si le modèle GLB a été trouvé (sinon capsule de secours).</summary>
        public bool HasModel { get; private set; }

        GomieTuning Tuning => tuning != null ? tuning : (tuning = GomieTuning.Default);

        // ============================================================
        //  Création
        // ============================================================
        /// <param name="candyIndex">index dans Palette.Candy ; &lt; 0 = aléatoire.</param>
        public static GomieView Create(Owner owner, int tier, int candyIndex = -1, Transform parent = null,
                                       GomieTuning t = null)
        {
            var go = new GameObject($"GomieView ({owner.Key()}, {Tiers.Get(tier).Name})");
            if (parent != null) go.transform.SetParent(parent, false);
            var v = go.AddComponent<GomieView>();
            if (t != null) v.tuning = t;
            v.Build(owner, tier, candyIndex);
            return v;
        }

        void Build(Owner owner, int tier, int candyIndex)
        {
            _owner = owner;
            _tier = Mathf.Clamp(tier, 0, Tiers.Count - 1);
            _r = Tiers.Get(_tier).R;
            _candyIndex = candyIndex >= 0 ? candyIndex % Palette.Candy.Length : Random.Range(0, Palette.Candy.Length);
            _candy = Palette.Candy[_candyIndex];
            _jelly = new JellySpring(Tuning.jelly);
            _pose = new GomiePose(Random.value);
            _t = Random.value * 10f;
            _blinkT = 1f + Random.value * 3f;
            _mpb = new MaterialPropertyBlock();

            _spin = NewChild("Spin", transform);
            _lean = NewChild("Lean", _spin);
            _squash = NewChild("Squash", _lean);

            // ---- modèle GLB (contrat de noms, voir tools/blender) ----
            var lib = ModelLibrary.Active;
            GameObject model = lib != null && lib.Has("gomie") ? lib.Get("gomie", _squash) : null;
            HasModel = model != null;
            if (model == null) model = FallbackModel(_squash);
            _model = model.transform;
            _model.localPosition = Vector3.zero;
            _model.localRotation = Quaternion.identity;
            foreach (var rr in model.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            if (HasModel)
            {
                _skin = new GomieSkin(model, _candy, owner, Random.value * 100f);
                if (_skin.Body != null) _skin.Body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                BindRig();
                // ---- accessoire de palier (GLB) ----
                string acc = Tiers.Accessory[Mathf.Min(_tier, Tiers.Accessory.Length - 1)];
                if (acc != null && lib.Has(acc)) lib.Get(acc, _squash);
            }

            BuildRings();
            ApplySquash();
        }

        static Transform NewChild(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var f = Find(root.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        void BindRig()
        {
            for (int i = 0; i < GomiePose.LimbCount; i++)
            {
                var tr = Find(_model, GomiePose.LimbNames[i]);
                _limbs[i] = tr;
                if (tr == null) continue;
                var b = _pose.Base[i];
                if (GomiePose.IsArm(i)) b.RotZ = GltfSpace.RotationZ(GltfSpace.FromUnity(tr.localRotation));
                else
                {
                    b.Pos = GltfSpace.FromUnity(tr.localPosition);
                    b.Hip = b.Pos.y > -0.8f;   // pivot à la hanche (jambe boudin) ou au pied (ancien modèle)
                }
                _pose.Base[i] = b;
            }
            _eyes = FindAll("EyeL", "EyeR", "GlintL", "GlintR");
            _eyeScale = new Vector3[_eyes.Length];
            for (int i = 0; i < _eyes.Length; i++) if (_eyes[i] != null) _eyeScale[i] = _eyes[i].localScale;
            _pupils = FindAll("PupilL", "PupilR");
            _pupilBase = Positions(_pupils);
            _glints = FindAll("GlintL", "GlintR");
            _glintBase = Positions(_glints);
            _mouthIn = Find(_model, "MouthIn");
            _lip = Find(_model, "MouthLip");
        }

        Transform[] FindAll(params string[] names)
        {
            var r = new Transform[names.Length];
            for (int i = 0; i < names.Length; i++) r[i] = Find(_model, names[i]);
            return r;
        }

        static Vector3[] Positions(Transform[] ts)
        {
            var p = new Vector3[ts.Length];
            for (int i = 0; i < ts.Length; i++) if (ts[i] != null) p[i] = ts[i].localPosition;
            return p;
        }

        static GameObject FallbackModel(Transform parent)
        {
            // capsule de secours (bibliothèque de modèles absente : tests, scène vide)
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = "GomieFallback";
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(0.81f, 1.035f, 0.81f);
            return go;
        }

        void BuildRings()
        {
            // ---- ANNEAU DE CAMP sous le Gomie (toujours visible, horizontal) ----
            var ring = RingMesh.Get(0.075f);
            _ownerRing = RingObject("OwnerRing", ring, Palette.OwnerColor(_owner), out _ownerRingR);
            _ownerRing.localScale = Vector3.one * (_r * 1.12f);
            _ownerRing.localPosition = new Vector3(0f, -_r, 0f);

            // ---- anneau PV (visible si blessé, juste à l'extérieur) ----
            _hpRing = RingObject("HpRing", RingMesh.Get(0.07f), Palette.Hex(0x59E38B), out _hpRingR);
            _hpRing.localScale = Vector3.one * (_r * 1.34f);
            _hpRing.localPosition = new Vector3(0f, -_r - 0.02f, 0f);
            _hpRing.gameObject.SetActive(false);

            // ---- bulle de bouclier ----
            var sh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(sh.GetComponent<Collider>());
            sh.name = "Shield";
            sh.transform.SetParent(transform, false);
            sh.transform.localScale = Vector3.one * (_r * 2.6f);   // SphereGeometry(1.3) × r
            var shr = sh.GetComponent<Renderer>();
            shr.sharedMaterial = GomieMaterials.Glow(Palette.Hex(0x9FE8FF), 0.28f);
            shr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _shield = sh.transform;
            sh.SetActive(false);
        }

        Transform RingObject(string name, Mesh mesh, Color c, out Renderer r)
        {
            var t = NewChild(name, transform);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = GomieMaterials.Glow(c, 0.85f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return t;
        }

        // ============================================================
        //  API squash & stretch + wobble (IGomieView)
        // ============================================================
        public void SquashKick(float k) => _jelly.SquashKick(k);
        public void Stretch(float k) => _jelly.Stretch(k);
        public void Wobble(float k) => _jelly.Wobble(k);
        public void SetReach(Vector3? worldPos) => _reach = worldPos;
        public void SetStruggle(bool on) => _struggle = on;

        public void SetHp(float frac)
        {
            _hp = Mathf.Clamp01(frac);
            bool show = _hp < 0.995f;
            if (_hpRing.gameObject.activeSelf != show) _hpRing.gameObject.SetActive(show);
            if (!show) return;
            var c = Color.Lerp(Palette.Hex(0x59E38B), Palette.Hex(0xFF4E4E), 1f - _hp);
            _hpRingR.GetPropertyBlock(_mpb);
            _mpb.SetColor(ShaderIds.BaseColor, c);
            _hpRingR.SetPropertyBlock(_mpb);
        }

        public void SetShield(bool on)
        {
            _shieldOn = on;
            if (_shield.gameObject.activeSelf != on) _shield.gameObject.SetActive(on);
        }

        public void Dispose()
        {
            if (this != null && gameObject != null) Destroy(gameObject);
        }

        void ApplySquash()
        {
            float sy = _jelly.ScaleY, sxz = _jelly.ScaleXZ;
            _squash.localScale = new Vector3(_r * sxz, _r * sy, _r * sxz);
        }

        Quaternion _bodyRot = Quaternion.identity;
        Transform _parent;
        bool _parentIsBody;

        // Rendu : la vue peut être enfant du Rigidbody (arène) ou suivre un corps
        // (chute). Les anneaux restent à plat et Spin prend la rotation INTERPOLÉE
        // du corps quand il est le parent (sinon la dernière reçue par Tick).
        void LateUpdate()
        {
            if (followTarget != null) transform.position = followTarget.position;
            var parent = transform.parent;
            if (parent != _parent) { _parent = parent; _parentIsBody = parent != null && parent.GetComponent<Rigidbody>() != null; }
            bool parentIsBody = _parentIsBody;
            transform.rotation = Quaternion.identity;
            _spin.rotation = parentIsBody ? parent.rotation : _bodyRot;
        }

        // ============================================================
        //  Tick : ressorts, orientation physique, anim, visage
        // ============================================================
        public void Tick(float dt, in GomieAnimState s)
        {
            _t += dt;
            transform.rotation = Quaternion.identity;   // anneaux toujours horizontaux
            bool fall = s.Mode == GomieAnimMode.Fall;
            float speed01 = Mathf.Clamp01(s.Speed01);

            // ---- ressorts squash & wobble ----
            _jelly.Step(dt);
            ApplySquash();
            _skin?.SetWobble(_jelly.ShaderWobble);

            // ---- orientation : SUIT LE BODY (culbutes libres) ----
            Quaternion q = s.Rotation;
            if (q.x == 0f && q.y == 0f && q.z == 0f && q.w == 0f) q = Quaternion.identity;
            _spin.rotation = q;
            _bodyRot = q;

            // vitesse horizontale dans le repère du corps (glTF)
            Quaternion qi = GltfSpace.Conjugate(q);
            Vector3 lv = GltfSpace.FromUnity(qi * new Vector3(s.Velocity.x, 0f, s.Velocity.z));
            float hSpeed = new Vector2(s.Velocity.x, s.Velocity.z).magnitude;
            float reachYaw = float.NaN;
            if (_reach.HasValue)
            {
                Vector3 d = _reach.Value - transform.position;
                d.y = 0f;
                Vector3 ld = GltfSpace.FromUnity(qi * d);
                reachYaw = Mathf.Atan2(ld.x, ld.z);
            }
            _pose.Step(dt, s, new Vector2(lv.x, lv.z), hSpeed, _r, reachYaw, _struggle);
            ApplyPose();

            if (!HasModel) { TickRings(); return; }

            // ---- yeux : clignements + regard ----
            _blinkT -= dt;
            if (_blinkT <= 0f) { _blink = 0.13f; _blinkT = 1.6f + Random.value * 3.6f; }
            if (_blink > 0f) _blink -= dt;
            _eyeOpen = GomieMotor.Damp(_eyeOpen, _blink > 0f ? 0.1f : 1.12f, 30f, dt);
            for (int i = 0; i < _eyes.Length; i++)
            {
                if (_eyes[i] == null) continue;
                var sc = _eyeScale[i];
                _eyes[i].localScale = new Vector3(sc.x, sc.y * _eyeOpen, sc.z);
            }
            float px = Mathf.Clamp(lv.x * 0.045f, -0.055f, 0.055f);
            float py = Mathf.Clamp(s.Velocity.y * 0.004f, -0.04f, 0.02f);
            Offset(_pupils, _pupilBase, new Vector3(px * 0.7f, py, 0f));
            Offset(_glints, _glintBase, new Vector3(px * 0.5f, py * 0.8f, 0f));

            // ---- bouche : crie en chute (s'ouvre avec la vitesse), sourit au sol ----
            if (_mouthIn != null)
            {
                var m = _mouthIn.localScale;
                if (fall)
                {
                    float open = 0.06f + speed01 * 0.5f;
                    m.y = GomieMotor.Damp(m.y, 0.12f + open, 8f, dt);
                    m.x = GomieMotor.Damp(m.x, 0.135f + speed01 * 0.06f, 8f, dt);
                    if (_lip != null) _lip.localScale = WithY(_lip.localScale, GomieMotor.Damp(_lip.localScale.y, 0.17f + open, 8f, dt));
                }
                else
                {
                    m.y = GomieMotor.Damp(m.y, 0.13f, 6f, dt);
                    m.x = GomieMotor.Damp(m.x, 0.14f, 6f, dt);
                    if (_lip != null) _lip.localScale = WithY(_lip.localScale, GomieMotor.Damp(_lip.localScale.y, 0.185f, 6f, dt));
                }
                _mouthIn.localScale = m;
            }
            TickRings();
        }

        static Vector3 WithY(Vector3 v, float y) { v.y = y; return v; }

        static void Offset(Transform[] ts, Vector3[] bases, Vector3 gltfOffset)
        {
            Vector3 o = GltfSpace.ToUnity(gltfOffset);
            for (int i = 0; i < ts.Length; i++) if (ts[i] != null) ts[i].localPosition = bases[i] + o;
        }

        void ApplyPose()
        {
            for (int i = 0; i < GomiePose.LimbCount; i++)
            {
                var tr = _limbs[i];
                if (tr == null) continue;
                var o = _pose.Limbs[i];
                tr.localRotation = GltfSpace.EulerToUnity(o.Euler.x, o.Euler.y, o.Euler.z);
                if (o.HasPos) tr.localPosition = GltfSpace.ToUnity(o.Pos);
            }
            var le = _pose.LeanEuler;
            _lean.localRotation = GltfSpace.EulerToUnity(le.x, le.y, le.z);
            _lean.localPosition = new Vector3(0f, _pose.LeanPosY, 0f);
            _lean.localScale = _pose.LeanScale;
        }

        void TickRings()
        {
            if (_shieldOn) _shield.localScale = Vector3.one * (_r * 2.6f * (1f + Mathf.Sin(_t * 9f) * 0.05f));
            // anneau de camp : léger battement
            _ownerRingR.GetPropertyBlock(_mpb);
            _mpb.SetFloat(ShaderIds.GlowIntensity, 0.62f + Mathf.Sin(_t * 3.4f) * 0.14f);
            _ownerRingR.SetPropertyBlock(_mpb);
        }
    }

    /// <summary>Fabrique enregistrée dans Services (Fall et Arena ne référencent pas Character).</summary>
    public sealed class GomieViewFactory : IGomieViewFactory
    {
        public IGomieView Create(Owner owner, int tier, int candyIndex, Transform parent = null) =>
            GomieView.Create(owner, tier, candyIndex, parent);
    }
}
