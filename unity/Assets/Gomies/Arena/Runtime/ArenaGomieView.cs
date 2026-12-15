// ============================================================
// GOMIES — Arène · vue d'un Gomie dans la cuvette.
// Vrai modèle « gomie.glb » de la ModelLibrary du socle (GomieSkin :
// gelée couleur bonbon, outline du camp, wobble, flash) + accessoire du
// palier ; à défaut (scène sans ModelLibrary), pilule de gelée
// procédurale avec gros yeux hauts. Dans les deux cas : anneau du camp
// au sol, bulle de bouclier, barre de vie des tours, squash & stretch à
// ressort (loi du prototype : a = -95·(y-1) - 7·v).
// Parasite : petite boule grise qui frémit.
// À l'intégration, la vue du module Character pourra la remplacer
// (adaptateur IArenaGomieVisual, voir Arena/README.md).
// ============================================================
using Gomies.Core;
using Gomies.Rendering;
using UnityEngine;

namespace Gomies.Arena
{
    public sealed class ArenaGomieView : MonoBehaviour, IArenaGomieVisual
    {
        static readonly int WobbleId = Shader.PropertyToID("_Wobble");
        static readonly int SeedId = Shader.PropertyToID("_Seed");

        Transform _root, _squash, _shield, _hpRoot, _hpFill, _ring;
        MeshRenderer _bodyR, _shieldR;
        float _sqY = 1f, _sqV, _wob, _t, _collapse;
        float _r, _baseY;
        bool _parasite;
        GomieSkin _skin;
        float _flash;

        public void Setup(Owner owner, int tier, int candyIndex, bool parasite, float visualRadius, float bodyRadius)
        {
            // ré-entrant : un Gomie venu de la chute est re-configuré par l'arène
            if (_root != null) { _root.gameObject.SetActive(false); Destroy(_root.gameObject); }
            _root = new GameObject("View").transform;
            _root.SetParent(transform, false);
            _root.gameObject.layer = gameObject.layer;
            _hpRoot = _hpFill = _shield = null;
            _skin = null;
            _bodyR = null;
            _shieldR = null;
            _sqY = 1f; _sqV = 0f; _wob = 0f; _collapse = 0f;
            _parasite = parasite;
            _r = visualRadius;
            _t = Random.value * 10f;
            var ownerCol = Palette.OwnerColor(owner);

            // pivot de squash aux PIEDS (le corps s'écrase vers le sol)
            _squash = new GameObject("Squash").transform;
            _squash.SetParent(_root, false);
            _baseY = -bodyRadius;
            _squash.localPosition = new Vector3(0f, _baseY, 0f);

            if (parasite)
            {
                float d = bodyRadius * 2f;
                _bodyR = ArenaMaterials.Part(_squash, "Body", ArenaMaterials.Primitive(PrimitiveType.Sphere), ArenaMaterials.Jelly,
                    new Vector3(0f, bodyRadius, 0f), new Vector3(d, d * 1.1f, d), shadows: false);
                ArenaMaterials.Tint(_bodyR, ArenaMaterials.Candy(-1), ownerCol);
            }
            else
            {
                float w = bodyRadius * 2f, hgt = w * 2.5f;
                var lib = ModelLibrary.Active;
                if (lib != null && lib.Has("gomie"))
                {
                    // vrai modèle : origine au centre, hauteur ≈ 2 × R (cf. vitrine du socle)
                    var model = lib.Get("gomie", _squash);
                    model.transform.localScale = Vector3.one * visualRadius;
                    model.transform.localPosition = new Vector3(0f, visualRadius * 0.98f, 0f);
                    _skin = new GomieSkin(model, ArenaMaterials.Candy(candyIndex), owner);
                    string acc = tier < Tiers.Accessory.Length ? Tiers.Accessory[tier] : null;
                    if (acc != null && lib.Has(acc)) lib.Get(acc, model.transform);
                    _bodyR = _skin.Body as MeshRenderer;
                    hgt = visualRadius * 1.96f;
                    w = visualRadius * 0.81f;
                }
                else
                {
                    // pilule-bloc : largeur = 2 × rayon physique, hauteur ≈ 2,5 × largeur (référence perso)
                    _bodyR = ArenaMaterials.Part(_squash, "Body", ArenaMaterials.Primitive(PrimitiveType.Capsule), ArenaMaterials.Jelly,
                        new Vector3(0f, hgt * 0.5f, 0f), new Vector3(w, hgt * 0.5f, w));
                    ArenaMaterials.Tint(_bodyR, ArenaMaterials.Candy(candyIndex), ownerCol);
                    ArenaMaterials.SetFloat(_bodyR, SeedId, Random.value * 10f);
                    // gros yeux hauts
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var eye = ArenaMaterials.Part(_squash, "Eye", ArenaMaterials.Primitive(PrimitiveType.Sphere), ArenaMaterials.ToonColor(Color.white),
                            new Vector3(s * w * 0.2f, hgt * 0.78f, w * 0.42f), Vector3.one * w * 0.3f, shadows: false);
                        ArenaMaterials.Tint(eye, Color.white);
                        var pupil = ArenaMaterials.Part(_squash, "Pupil", ArenaMaterials.Primitive(PrimitiveType.Sphere), ArenaMaterials.ToonColor(Palette.Ink),
                            new Vector3(s * w * 0.2f, hgt * 0.78f, w * 0.55f), Vector3.one * w * 0.14f, shadows: false);
                        ArenaMaterials.Tint(pupil, Palette.Ink);
                    }
                }
                var ink = Palette.Ink;

                // bouclier (fusion bonus)
                _shieldR = ArenaMaterials.Part(_root, "Shield", ArenaMaterials.Primitive(PrimitiveType.Sphere), ArenaMaterials.Glass,
                    new Vector3(0f, hgt * 0.5f + _baseY, 0f), Vector3.one * hgt * 1.15f, shadows: false);
                ArenaMaterials.Tint(_shieldR, new Color(0.62f, 0.91f, 1f, 0.35f));
                _shield = _shieldR.transform;
                _shield.gameObject.SetActive(false);

                // barre de vie (paliers tours seulement)
                if (tier >= 2)
                {
                    _hpRoot = new GameObject("Hp").transform;
                    _hpRoot.SetParent(_root, false);
                    _hpRoot.localPosition = new Vector3(0f, _baseY + hgt * 1.15f, 0f);
                    var bg = ArenaMaterials.Part(_hpRoot, "Bg", ArenaMaterials.Primitive(PrimitiveType.Cube), ArenaMaterials.Toon,
                        Vector3.zero, new Vector3(w * 1.4f, w * 0.12f, 0.02f), shadows: false);
                    ArenaMaterials.Tint(bg, ink);
                    var fill = ArenaMaterials.Part(_hpRoot, "Fill", ArenaMaterials.Primitive(PrimitiveType.Cube), ArenaMaterials.Toon,
                        new Vector3(0f, 0f, -0.02f), new Vector3(w * 1.36f, w * 0.08f, 0.02f), shadows: false);
                    ArenaMaterials.Tint(fill, Palette.Mint);
                    _hpFill = fill.transform;
                    _hpRoot.gameObject.SetActive(false);
                }
            }

            // anneau du camp au sol (lecture de l'appartenance, cuvette partagée)
            var ring = ArenaMaterials.Part(_root, "OwnerRing", ArenaMaterials.Ring, ArenaMaterials.Glow,
                new Vector3(0f, _baseY + 0.04f, 0f), Vector3.one * (parasite ? bodyRadius * 1.6f : bodyRadius * 1.9f), shadows: false);
            ArenaMaterials.Tint(ring, ownerCol, ownerCol, 1.5f);
            _ring = ring.transform;
            _ring.gameObject.name = parasite ? "ParasiteRing" : "OwnerRing";
        }

        public void SquashKick(float k) => _sqV -= k * 14f;
        public void Stretch(float k) => _sqY = Mathf.Min(1.6f, _sqY + k);
        public void Wobble(float k) => _wob = Mathf.Max(_wob, k);

        public void SetHp(float frac)
        {
            _flash = 1f;   // éclair blanc au coup reçu
            if (_hpRoot == null) return;
            frac = Mathf.Clamp01(frac);
            _hpRoot.gameObject.SetActive(frac < 0.999f);
            var s = _hpFill.localScale;
            float full = _hpRoot.GetChild(0).localScale.x * 0.97f;
            _hpFill.localScale = new Vector3(full * frac, s.y, s.z);
            _hpFill.localPosition = new Vector3(-(full - full * frac) * 0.5f, 0f, -0.02f);
        }

        public void SetShield(bool on)
        {
            if (_shield != null) _shield.gameObject.SetActive(on);
        }

        public void Animate(float dt, Vector3 velocity, bool grounded)
        {
            if (_squash == null) return;
            _t += dt;
            // ressort de squash (prototype : ParasiteView.tick / Gomie.tick)
            float a = -95f * (_sqY - 1f) - 7f * _sqV;
            _sqV += a * dt;
            _sqY += _sqV * dt;
            _wob = Mathf.Max(0f, _wob - dt * 1.6f);
            float wobble = Mathf.Sin(_t * 18f) * 0.08f * _wob;
            float sy = Mathf.Clamp(_sqY + wobble + (_parasite ? Mathf.Sin(_t * 9f) * 0.06f : 0f), 0.45f, 1.6f);
            float sxz = 1f / Mathf.Sqrt(sy);
            float c = 1f - _collapse * 0.85f;
            _squash.localScale = new Vector3(sxz * c, sy * c * (1f + _collapse * 0.5f), sxz * c);
            if (_skin != null)
            {
                _skin.SetWobble(_wob);
                _flash = Mathf.Max(0f, _flash - dt * 5f);
                _skin.SetFlash(Color.white, _flash * 0.7f);
            }
            else if (_bodyR != null) ArenaMaterials.SetFloat(_bodyR, WobbleId, _wob);

            // la vue regarde vers où elle va et penche légèrement (lisibilité)
            Vector3 h = new Vector3(velocity.x, 0f, velocity.z);
            if (!_parasite && h.sqrMagnitude > 0.05f)
            {
                var want = Quaternion.LookRotation(h.normalized, Vector3.up);
                // la vue est enfant d'un corps qui roule un peu : on compense en monde
                _squash.rotation = Quaternion.Slerp(_squash.rotation, want * Quaternion.Euler(Mathf.Clamp(h.magnitude * 2f, 0f, 10f), 0f, 0f), Mathf.Clamp01(dt * 8f));
            }
            if (_hpRoot != null && Camera.main != null)
                _hpRoot.rotation = Quaternion.LookRotation(_hpRoot.position - Camera.main.transform.position, Vector3.up);
        }

        public void Release() { }   // enfant du corps : détruit avec lui

        public void Collapse(float k)
        {
            _collapse = k;
            Animate(0f, Vector3.zero, true);
        }
    }
}
