#ifndef PA_DEPTH_NORMAL_EDGE_INCLUDED
#define PA_DEPTH_NORMAL_EDGE_INCLUDED

#include "../01_Shared_Core/PA_Common.hlsl"

// TA #09 — SSG_DepthNormalEdge
// Computes interior crease lines ONLY within the SAME Character ID using Character Buffer
// (Octahedral WS Normal + Linear Eye Depth). Suppresses outer silhouettes (where neighbor ID differs)
// so interior lines never double-darken with TA #05 Inverted Hull Outline!
float PA_EvaluateInnerEdge(
    float2 uv,
    float2 texelSize,
    float  pixelThickness,
    float  depthThreshold,
    float  normalThreshold,
    float  enableInnerEdge,
    TEXTURE2D_PARAM(charBufTex, charBufSampler),
    TEXTURE2D_PARAM(charDepthTex, charDepthSampler))
{
    if (enableInnerEdge < 0.5)
        return 0.0;

    float4 centerBuf = SAMPLE_TEXTURE2D(charBufTex, charBufSampler, uv);
    float  centerID  = PA_DecodeCharacterID(centerBuf.r);
    if (centerID < 0.5)
        return 0.0; // Background pixel -> zero inner edge

    // Suppress interior G-buffer edge lines on Front Face skin (flags == 0.50)
    // so nose bridge and lips never get gray edge halos!
    if (centerBuf.g > 0.40 && centerBuf.g < 0.70)
        return 0.0;

    float3 centerN = PA_DecodeOctNormal(centerBuf.ba);
    float  centerD = SAMPLE_TEXTURE2D(charDepthTex, charDepthSampler, uv).r;

    float2 stepUV = texelSize * max(0.5, pixelThickness);
    float2 offsets[4] = {
        float2( stepUV.x,  0.0),
        float2(-stepUV.x,  0.0),
        float2( 0.0,  stepUV.y),
        float2( 0.0, -stepUV.y)
    };

    float maxDepthDiff  = 0.0;
    float maxNormalDiff = 0.0;
    float silhouetteNeighbor = 0.0;

    UNITY_UNROLL
    for (int i = 0; i < 4; ++i)
    {
        float2 nuv = uv + offsets[i];
        float4 nBuf = SAMPLE_TEXTURE2D(charBufTex, charBufSampler, nuv);
        float  nID  = PA_DecodeCharacterID(nBuf.r);

        if (abs(nID - centerID) > 0.49)
        {
            // Neighbor belongs to background or different character -> outer silhouette!
            silhouetteNeighbor = 1.0;
        }
        else
        {
            float  nD = SAMPLE_TEXTURE2D(charDepthTex, charDepthSampler, nuv).r;
            float3 nN = PA_DecodeOctNormal(nBuf.ba);

            // Relative linear depth diff normalized by view distance for distance stability
            float dDiff = abs(centerD - nD) / max(0.25, centerD * 0.08);
            float nDiff = 1.0 - saturate(dot(centerN, nN));

            maxDepthDiff  = max(maxDepthDiff, dDiff);
            maxNormalDiff = max(maxNormalDiff, nDiff);
        }
    }

    // Suppress outer silhouette pixels so #05 Inverted Hull owns the silhouette cleanly
    if (silhouetteNeighbor > 0.5)
        return 0.0;

    float depthEdge  = smoothstep(depthThreshold,  depthThreshold  * 1.8, maxDepthDiff);
    float normalEdge = smoothstep(normalThreshold, normalThreshold * 1.6, maxNormalDiff);

    return saturate(max(depthEdge, normalEdge));
}

#endif // PA_DEPTH_NORMAL_EDGE_INCLUDED
