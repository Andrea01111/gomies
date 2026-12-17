// Surface MINIMALE de com.unity.render-pipelines.core/universal (Volume, post-process, assets URP)
// utilisée par Gomies, pour compiler hors éditeur (tools/ci/ci.py compile). Corps vides.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.Rendering
{
    public abstract class VolumeParameter { public bool overrideState { get; set; } }
    public class VolumeParameter<T> : VolumeParameter
    {
        public T value { get; set; }
        public void Override(T x) { overrideState = true; value = x; }
    }
    public class FloatParameter : VolumeParameter<float> { }
    public class ClampedFloatParameter : FloatParameter { }
    public class MinFloatParameter : FloatParameter { }
    public class BoolParameter : VolumeParameter<bool> { }
    public class ColorParameter : VolumeParameter<Color> { }
    public class Vector2Parameter : VolumeParameter<Vector2> { }

    public class VolumeComponent : ScriptableObject
    {
        public bool active { get; set; }
    }

    public class VolumeProfile : ScriptableObject
    {
        public List<VolumeComponent> components = new List<VolumeComponent>();
        public T Add<T>(bool overrides = false) where T : VolumeComponent => default;
        public bool TryGet<T>(out T component) where T : VolumeComponent { component = default; return false; }
        public bool Has<T>() where T : VolumeComponent => false;
        public void Remove<T>() where T : VolumeComponent { }
    }

    public class Volume : MonoBehaviour
    {
        public bool isGlobal { get; set; }
        public float priority { get; set; }
        public float weight { get; set; }
        public float blendDistance { get; set; }
        public VolumeProfile sharedProfile { get; set; }
        public VolumeProfile profile { get; set; }
    }
}

namespace UnityEngine.Rendering.Universal
{
    public enum TonemappingMode { None, Neutral, ACES }
    public sealed class TonemappingModeParameter : VolumeParameter<TonemappingMode> { }
    public enum AntialiasingMode { None, FastApproximateAntialiasing, SubpixelMorphologicalAntiAliasing, TemporalAntiAliasing }

    public sealed class Bloom : VolumeComponent
    {
        public MinFloatParameter threshold = new MinFloatParameter();
        public MinFloatParameter intensity = new MinFloatParameter();
        public ClampedFloatParameter scatter = new ClampedFloatParameter();
        public ColorParameter tint = new ColorParameter();
        public BoolParameter highQualityFiltering = new BoolParameter();
    }
    public sealed class ColorAdjustments : VolumeComponent
    {
        public FloatParameter postExposure = new FloatParameter();
        public ClampedFloatParameter contrast = new ClampedFloatParameter();
        public ColorParameter colorFilter = new ColorParameter();
        public ClampedFloatParameter hueShift = new ClampedFloatParameter();
        public ClampedFloatParameter saturation = new ClampedFloatParameter();
    }
    public sealed class ChromaticAberration : VolumeComponent { public ClampedFloatParameter intensity = new ClampedFloatParameter(); }
    public sealed class Tonemapping : VolumeComponent { public TonemappingModeParameter mode = new TonemappingModeParameter(); }
    public sealed class Vignette : VolumeComponent
    {
        public ColorParameter color = new ColorParameter();
        public Vector2Parameter center = new Vector2Parameter();
        public ClampedFloatParameter intensity = new ClampedFloatParameter();
        public ClampedFloatParameter smoothness = new ClampedFloatParameter();
        public BoolParameter rounded = new BoolParameter();
    }

    public abstract class ScriptableRendererData : ScriptableObject { }
    public class UniversalRendererData : ScriptableRendererData { }
    public class UniversalRenderPipelineAsset : RenderPipelineAsset
    {
        public static UniversalRenderPipelineAsset Create(ScriptableRendererData rendererData = null) => null;
        public override RenderPipeline CreatePipeline() => null;
    }
    public class UniversalAdditionalCameraData : MonoBehaviour
    {
        public bool renderPostProcessing { get; set; }
        public AntialiasingMode antialiasing { get; set; }
        public bool renderShadows { get; set; }
    }
    public class UniversalAdditionalLightData : MonoBehaviour { }
}
