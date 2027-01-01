#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>Reads the render values Unity is using now. It never looks at the requested profile.</summary>
    public sealed class LiveRenderState : IRenderStateSource
    {
        /// <inheritdoc/>
        public RenderSnapshot Read()
        {
            var values = new List<ProfileValue>
            {
                new ProfileValue("quality.pixelLightCount", QualitySettings.pixelLightCount),
                new ProfileValue("quality.shadows", (int)QualitySettings.shadows),
                new ProfileValue("quality.shadowResolution", (int)QualitySettings.shadowResolution),
                new ProfileValue("quality.shadowCascades", QualitySettings.shadowCascades),
                new ProfileValue("quality.shadowDistance", Exact(QualitySettings.shadowDistance)),
                new ProfileValue("quality.globalTextureMipmapLimit", QualitySettings.globalTextureMipmapLimit),
                new ProfileValue("quality.anisotropicTextures", (int)QualitySettings.anisotropicFiltering),
                new ProfileValue("quality.antiAliasing", QualitySettings.antiAliasing),
                new ProfileValue("quality.softParticles", QualitySettings.softParticles),
                new ProfileValue("quality.realtimeReflectionProbes", QualitySettings.realtimeReflectionProbes),
                new ProfileValue("quality.vSyncCount", QualitySettings.vSyncCount),
                new ProfileValue("quality.lodBias", Exact(QualitySettings.lodBias)),
                new ProfileValue("quality.maximumLODLevel", QualitySettings.maximumLODLevel),
            };

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                values.Add(new ProfileValue("urp.hdr", urp.supportsHDR));
                values.Add(new ProfileValue("urp.render_scale", Exact(urp.renderScale)));
                values.Add(new ProfileValue("urp.m_MSAA", urp.msaaSampleCount));
                values.Add(new ProfileValue("urp.m_ShadowDistance", Exact(urp.shadowDistance)));
                values.Add(new ProfileValue("urp.m_ShadowCascadeCount", urp.shadowCascadeCount));
                values.Add(new ProfileValue("urp.m_MainLightShadowsSupported", urp.supportsMainLightShadows));
                values.Add(new ProfileValue("urp.m_AdditionalLightShadowsSupported", urp.supportsAdditionalLightShadows));
                values.Add(new ProfileValue("urp.m_SoftShadowsSupported", urp.supportsSoftShadows));
                values.Add(new ProfileValue("urp.m_RequireDepthTexture", urp.supportsCameraDepthTexture));
                values.Add(new ProfileValue("urp.m_RequireOpaqueTexture", urp.supportsCameraOpaqueTexture));

                // URP keeps this switch on the camera, not on the asset.
                var camera = Camera.main;
                if (camera != null)
                {
                    values.Add(new ProfileValue("urp.post_processing", camera.GetUniversalAdditionalCameraData().renderPostProcessing));
                }
            }

            return new RenderSnapshot(QualitySettings.names[QualitySettings.GetQualityLevel()], Application.platform.ToString(), values);
        }

        /// <summary>Converts through text, so 0.7f is recorded as 0.7 and equals the 0.7 of a profile file.</summary>
        private static double Exact(float value)
        {
            return double.Parse(value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }
    }
}
