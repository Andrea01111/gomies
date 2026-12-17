using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Gomies.Performance
{
    /// <summary>
    /// Applique un palier à une COPIE de l'asset URP du projet (assignée à
    /// QualitySettings.renderPipeline) : l'asset sur disque n'est jamais modifié,
    /// même en Play dans l'éditeur. <see cref="Restore"/> remet l'original.
    /// </summary>
    sealed class UrpQuality
    {
        UniversalRenderPipelineAsset _source, _runtime;
        RenderPipelineAsset _qualityBefore;

        public UniversalRenderPipelineAsset Runtime => _runtime;

        public bool Apply(QualityProfile p, float renderScale)
        {
            if (_runtime == null && !Clone()) return false;
            _runtime.renderScale = renderScale;
            _runtime.upscalingFilter = UpscalingFilterSelection.Linear;
            _runtime.msaaSampleCount = p.msaa;
            _runtime.supportsHDR = p.hdr && _source.supportsHDR;
            _runtime.colorGradingLutSize = p.colorGradingLutSize;
            _runtime.shadowDistance = p.shadows ? p.shadowDistance : 0f;
            _runtime.mainLightShadowmapResolution = p.shadowResolution;
            _runtime.supportsDynamicBatching = false; // SRP Batcher + instancing font mieux
            _runtime.useSRPBatcher = true;
            return true;
        }

        public void SetRenderScale(float s)
        {
            if (_runtime != null) _runtime.renderScale = s;
        }

        bool Clone()
        {
            _qualityBefore = QualitySettings.renderPipeline;
            _source = (_qualityBefore != null ? _qualityBefore : GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            if (_source == null)
            {
                Debug.LogWarning("[Gomies] Performance : pas d'asset URP actif (menu Gomies > Setup > 1). Paliers non appliqués au rendu.");
                return false;
            }
            _runtime = Object.Instantiate(_source);
            _runtime.name = _source.name + " (palier)";
            _runtime.hideFlags = HideFlags.DontSave;
            QualitySettings.renderPipeline = _runtime;
            return true;
        }

        public void Restore()
        {
            if (_runtime == null) return;
            QualitySettings.renderPipeline = _qualityBefore;
            Object.Destroy(_runtime);
            _runtime = null;
        }
    }
}
