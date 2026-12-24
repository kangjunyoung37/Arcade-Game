using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

public sealed class WorldVisionFogFeature : ScriptableRendererFeature
{
    [SerializeField] private Shader fogShader;

    [SerializeField] private Color fogColor = Color.black;

    [SerializeField, Range(0f, 1f)]
    private float outsideDarkness = 0.7f;

    [SerializeField, Range(0f, 1f)]
    private float insideDarkness = 0.05f;

    private Material _material;
    private FogPass _pass;

    public override void Create()
    {
        ReleaseResources();

        if (fogShader == null || !fogShader.isSupported)
            return;

        _material = CoreUtils.CreateEngineMaterial(fogShader);
        _pass = new FogPass(_material);
    }

    private bool ShouldRender(in RenderingData data)
    {
        WorldVisionMaskCamera source = WorldVisionMaskCamera.Active;

        return _material != null
            && _pass != null
            && source != null
            && source.MaskTexture != null
            && source.LastRenderedFrame == Time.frameCount
            && data.cameraData.cameraType == CameraType.Game
            && data.cameraData.renderType == CameraRenderType.Base
            && data.cameraData.camera == source.MainCamera;
    }

    public override void AddRenderPasses(
        ScriptableRenderer renderer,
        ref RenderingData renderingData)
    {
        if (!ShouldRender(renderingData))
            return;

        WorldVisionMaskCamera source = WorldVisionMaskCamera.Active;
        _pass.Setup(
            source.MaskTexture,
            source.WorldToMaskUV,
            fogColor,
            outsideDarkness,
            insideDarkness);
        renderer.EnqueuePass(_pass);
    }

    protected override void Dispose(bool disposing)
    {
        ReleaseResources();
    }

    private void ReleaseResources()
    {
        _pass = null;

        CoreUtils.Destroy(_material);
        _material = null;
    }

    private sealed class FogPass : ScriptableRenderPass
    {
        private static readonly int MaskId =
            Shader.PropertyToID("_VisionMask");

        private static readonly int MappingId =
            Shader.PropertyToID("_WorldToMaskUV");

        private static readonly int ColorId =
            Shader.PropertyToID("_FogColor");

        private static readonly int OutsideId =
            Shader.PropertyToID("_OutsideDarkness");

        private static readonly int InsideId =
            Shader.PropertyToID("_InsideDarkness");

        private readonly Material _material;

        public FogPass(Material material)
        {
            _material = material;
            requiresIntermediateTexture = true;

            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;

            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public void Setup(
            RenderTexture mask,
            Vector4 mapping,
            Color color,
            float outside,
            float inside)
        {
            _material.SetTexture(MaskId, mask);
            _material.SetVector(MappingId, mapping);
            _material.SetColor(ColorId, color);
            _material.SetFloat(OutsideId, Mathf.Clamp01(outside));
            _material.SetFloat(InsideId, Mathf.Clamp01(inside));
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer)
                return;

            var source = resources.activeColorTexture;
            var descriptor = renderGraph.GetTextureDesc(source);
            descriptor.clearBuffer = false;
            descriptor.name = "_WorldVisionFogColor";
            var destination = renderGraph.CreateTexture(descriptor);

            var blit = new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, 0);
            using (var builder = renderGraph.AddBlitPass(blit, "World Vision Fog", returnBuilder: true))
            {
                // SampleSceneDepth reads the camera depth texture in the fog shader.
                builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
            }

            resources.cameraColor = destination;
        }
    }
}
