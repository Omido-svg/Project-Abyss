#ifndef PA_GRAPH_FULLSCREEN_API_INCLUDED
#define PA_GRAPH_FULLSCREEN_API_INCLUDED

// =========================================================================
// Minimal Custom Function Exception #5: Fullscreen Blit Source Accessor
// Documented in Documentation/PA_TA_Graph_Exceptions.md.
// Reads URP Blitter's _BlitTexture and _BlitTexture_TexelSize cleanly inside
// SG_PA_ScreenStylization.shadergraph (UniversalFullscreenSubTarget).
// =========================================================================

void PA_CF_SampleBlitSource_float(
    float2 ScreenUV,
    out float4 SceneColor,
    out float2 TexelSize)
{
#if defined(SHADERGRAPH_PREVIEW)
    SceneColor = float4(0.22, 0.24, 0.28, 1.0);
    TexelSize  = float2(1.0 / 1280.0, 1.0 / 720.0);
#else
    SceneColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, ScreenUV);
    TexelSize  = _BlitTexture_TexelSize.xy;
#endif
}

#endif // PA_GRAPH_FULLSCREEN_API_INCLUDED
