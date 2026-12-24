using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

public sealed class VisionBlurRendererFeature : ScriptableRendererFeature
{
    [Header("References")]
    [SerializeField] private Shader blurShader;
    [SerializeField] private RenderTexture targetMask;

    [Header("Blur")]
    [Tooltip("마스크 픽셀 기준 흐림 강도입니다.")]
    [SerializeField, Range(0.5f, 16f)]
    private float sigma = 5f;

    private Material _material;
    private VisionBlurPass _pass;

    public override void Create()
    {
        ReleaseResources();

        if (blurShader == null || !blurShader.isSupported)
            return;

        _material = CoreUtils.CreateEngineMaterial(blurShader);
        _pass = new VisionBlurPass(_material);
    }

    private bool ShouldRender(in RenderingData renderingData)
    {
        Camera camera = renderingData.cameraData.camera;

        return _pass != null
            && _material != null
            && targetMask != null
            && camera != null
            && camera.cameraType == CameraType.Game
            && camera.targetTexture == targetMask;
    }

    public override void AddRenderPasses(
        ScriptableRenderer renderer,
        ref RenderingData renderingData)
    {
        if (!ShouldRender(renderingData))
            return;

        _pass.Setup(sigma);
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

    private sealed class VisionBlurPass : ScriptableRenderPass
    {
        private const int MaxPairs = 24;
        private const float MinimumSigma = 0.5f;
        private const float MaximumSigma = 16f;
        private const float KernelExtent = 3f;

        private const int HorizontalPassIndex = 0;
        private const int VerticalPassIndex = 1;

        private static readonly int PixelSizeId =
            Shader.PropertyToID("_PixelSize");

        private static readonly int CenterWeightId =
            Shader.PropertyToID("_CenterWeight");

        private static readonly int PairCountId =
            Shader.PropertyToID("_PairCount");

        private static readonly int PairsId =
            Shader.PropertyToID("_Pairs");

        private readonly Material _material;

        private readonly Vector4[] _pairs =
            new Vector4[MaxPairs];

        private float _cachedSigma = -1f;

        public VisionBlurPass(Material material)
        {
            _material = material;
            requiresIntermediateTexture = true;

            renderPassEvent =
                RenderPassEvent.AfterRenderingTransparents;
        }

        public void Setup(float sigma)
        {
            float clampedSigma = Mathf.Clamp(
                sigma,
                MinimumSigma,
                MaximumSigma);

            if (Mathf.Approximately(_cachedSigma, clampedSigma))
                return;

            UpdateKernel(clampedSigma);
            _cachedSigma = clampedSigma;
        }

        private void UpdateKernel(float sigma)
        {
            int radius = Mathf.CeilToInt(KernelExtent * sigma);

            int pairCount = Mathf.Clamp(
                (radius + 1) / 2,
                1,
                MaxPairs);

            float inverseTwoSigmaSquared =
                1f / (2f * sigma * sigma);

            float totalWeight = 1f;

            for (int i = 0; i < pairCount; i++)
            {
                int firstOffset = i * 2 + 1;
                int secondOffset = firstOffset + 1;

                float firstWeight = Mathf.Exp(
                    -firstOffset * firstOffset
                    * inverseTwoSigmaSquared);

                float secondWeight = Mathf.Exp(
                    -secondOffset * secondOffset
                    * inverseTwoSigmaSquared);

                float combinedWeight =
                    firstWeight + secondWeight;

                float combinedOffset =
                    (firstOffset * firstWeight
                    + secondOffset * secondWeight)
                    / combinedWeight;

                _pairs[i] = new Vector4(
                    combinedOffset,
                    combinedWeight,
                    0f,
                    0f);

                totalWeight += combinedWeight * 2f;
            }

            float inverseTotalWeight = 1f / totalWeight;

            for (int i = 0; i < pairCount; i++)
            {
                Vector4 pair = _pairs[i];
                pair.y *= inverseTotalWeight;
                _pairs[i] = pair;
            }

            _material.SetFloat(
                CenterWeightId,
                inverseTotalWeight);

            _material.SetInt(PairCountId, pairCount);
            _material.SetVectorArray(PairsId, _pairs);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer)
                return;

            var source = resources.activeColorTexture;
            var descriptor = renderGraph.GetTextureDesc(source);
            descriptor.clearBuffer = false;
            descriptor.name = "_VisionBlurTemporary";
            descriptor.msaaSamples = MSAASamples.None;
            descriptor.bindTextureMS = false;
            descriptor.filterMode = FilterMode.Bilinear;
            descriptor.wrapMode = TextureWrapMode.Clamp;
            var temporary = renderGraph.CreateTexture(descriptor);

            float pixelWidth = 1f / Mathf.Max(1, descriptor.width);
            float pixelHeight = 1f / Mathf.Max(1, descriptor.height);
            _material.SetVector(PixelSizeId,
                new Vector4(pixelWidth, pixelHeight, pixelWidth, pixelHeight));

            renderGraph.AddBlitPass(
                new RenderGraphUtils.BlitMaterialParameters(source, temporary, _material, HorizontalPassIndex),
                "Vision Blur Horizontal");
            renderGraph.AddBlitPass(
                new RenderGraphUtils.BlitMaterialParameters(temporary, source, _material, VerticalPassIndex),
                "Vision Blur Vertical");
        }
    }
}
