using Gomies.Core;
using UnityEngine;

namespace Gomies.Rendering
{
    /// <summary>
    /// Apparence d'UN Gomie (clone de « gomie » issu de ModelLibrary.Get) :
    /// couleur bonbon du corps et des membres, outline du camp, wobble, flash.
    /// La vue du personnage (module Character) en garde une instance et appelle
    /// SetWobble chaque frame.
    /// </summary>
    public sealed class GomieSkin
    {
        public Renderer Body { get; }
        public Color Candy { get; private set; }
        public Owner Owner { get; private set; }

        readonly Renderer[] _limbs;
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();

        public GomieSkin(GameObject model, Color candy, Owner owner, float seed = float.NaN)
        {
            Body = null;
            var limbs = new System.Collections.Generic.List<Renderer>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name;
                if (n == "Body" || n.StartsWith("Body_")) Body = r;
                else if (n.StartsWith("Arm") || n.StartsWith("Foot")) limbs.Add(r);
            }
            _limbs = limbs.ToArray();
            if (Body == null) Debug.LogError("[Gomies] GomieSkin : pas de mesh « Body » dans " + model.name);

            if (Body != null)
            {
                Body.sharedMaterial = GomieMaterials.JellyShared;
                Body.GetPropertyBlock(_mpb);
                _mpb.SetFloat(ShaderIds.Seed, float.IsNaN(seed) ? Random.value * 100f : seed);
                _mpb.SetFloat(ShaderIds.Wobble, 0f);
                _mpb.SetColor(ShaderIds.Flash, new Color(1, 1, 1, 0));
                Body.SetPropertyBlock(_mpb);
            }
            SetCandy(candy);
            SetOwner(owner);
        }

        /// <summary>Couleur bonbon du corps + teinte des bras et pieds (tintLimbs).</summary>
        public void SetCandy(Color candy)
        {
            Candy = candy;
            var limbMat = GomieMaterials.Toon(candy);
            foreach (var r in _limbs) r.sharedMaterial = limbMat;
            Set(ShaderIds.BaseColor, candy);
        }

        /// <summary>Couleur d'outline = couleur du camp.</summary>
        public void SetOwner(Owner owner)
        {
            Owner = owner;
            Set(ShaderIds.OwnerColor, Palette.OwnerColor(owner));
        }

        /// <summary>Amplitude du wobble gélatineux (0 = repos).</summary>
        public void SetWobble(float amount) => Set(ShaderIds.Wobble, amount);

        public void SetOutlineWidth(float width) => Set(ShaderIds.OutlineWidth, width);

        /// <summary>Flash additif (dégâts, fusion). strength 0 = éteint.</summary>
        public void SetFlash(Color color, float strength)
        {
            color.a = strength;
            Set(ShaderIds.Flash, color);
        }

        void Set(int id, float v)
        {
            if (Body == null) return;
            Body.GetPropertyBlock(_mpb);
            _mpb.SetFloat(id, v);
            Body.SetPropertyBlock(_mpb);
        }

        void Set(int id, Color v)
        {
            if (Body == null) return;
            Body.GetPropertyBlock(_mpb);
            _mpb.SetColor(id, v);
            Body.SetPropertyBlock(_mpb);
        }
    }
}
