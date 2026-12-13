using UnityEngine;

namespace Gomies.Core
{
    /// <summary>
    /// Noms des shaders et propriétés partagés (voir Assets/Gomies/Rendering/Shaders).
    /// Utiliser avec un MaterialPropertyBlock pour les valeurs par instance.
    /// </summary>
    public static class ShaderIds
    {
        public const string JellyShader = "Gomies/Jelly";
        public const string ToonShader = "Gomies/Toon";
        public const string GlowShader = "Gomies/Glow";

        public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int OwnerColor = Shader.PropertyToID("_OwnerColor");
        /// <summary>Amplitude du wobble gélatineux (0 = repos, ~0.05 impact fort).</summary>
        public static readonly int Wobble = Shader.PropertyToID("_Wobble");
        /// <summary>Phase propre à chaque Gomie (désynchronise wobble/paillettes).</summary>
        public static readonly int Seed = Shader.PropertyToID("_Seed");
        public static readonly int OutlineWidth = Shader.PropertyToID("_OutlineWidth");
        public static readonly int Sparkle = Shader.PropertyToID("_Sparkle");
        /// <summary>Teinte additive temporaire (flash de dégâts, fusion). Alpha = force.</summary>
        public static readonly int Flash = Shader.PropertyToID("_Flash");
        public static readonly int GlowIntensity = Shader.PropertyToID("_Intensity");
    }
}
