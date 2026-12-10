#ifndef PA_GRAPH_BUFFER_API_INCLUDED
#define PA_GRAPH_BUFFER_API_INCLUDED

// =========================================================================
// Minimal Custom Function Exception #4: RenderGraph Global Character Buffer
// Documented in Documentation/PA_TA_Graph_Exceptions.md.
// Reads global TextureHandles (_PA_CharBufferTex / _PA_CharDepthTex) bound via
// RenderGraph SetGlobalTextureAfterPass by PA_CharacterBufferFeature.
// All edge/rim/eye-visibility/oct-normal math runs in native Sub Graph nodes.
// =========================================================================

#if !defined(SHADERGRAPH_PREVIEW) && !defined(PA_TOON_SHARED_PASSES_INCLUDED)
    TEXTURE2D(_PA_CharBufferTex);
    SAMPLER(sampler_PA_CharBufferTex);
    TEXTURE2D(_PA_CharDepthTex);
    SAMPLER(sampler_PA_CharDepthTex);
#endif

void PA_CF_SampleCharacterBuffer_float(
    float2 ScreenUV,
    out float4 CharBufRGBA,
    out float  CharLinearDepth)
{
#if defined(SHADERGRAPH_PREVIEW)
    CharBufRGBA     = float4(0.0, 0.0, 0.5, 0.5);
    CharLinearDepth = 0.0;
#else
    CharBufRGBA     = SAMPLE_TEXTURE2D(_PA_CharBufferTex, sampler_PA_CharBufferTex, ScreenUV);
    CharLinearDepth = SAMPLE_TEXTURE2D(_PA_CharDepthTex,  sampler_PA_CharDepthTex,  ScreenUV).r;
#endif
}

#endif // PA_GRAPH_BUFFER_API_INCLUDED
