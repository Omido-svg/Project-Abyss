#ifndef PA_DEPTH_RIM_LIGHT_INCLUDED
#define PA_DEPTH_RIM_LIGHT_INCLUDED

#include "../01_Shared_Core/PA_Common.hlsl"

// TA #16 — SSG_DepthRimLight
// Steps in screen space along the projected key-light direction and compares Character Buffer
// ID, Linear Eye Depth, AND World Normal alignment so crisp anime rim highlights appear ONLY
// on true outer lit silhouettes — never as noisy white speckles between overlapping hair strands!
float PA_EvaluateDepthRimLight(
    float2 uv,
    float2 texelSize,
    float2 lightDirScreenSpace,
    float3 lightDirWS,
    float  pixelOffset,
    float  depthThreshold,
    float  rimWidthScale,
    float  enableDepthRim,
    TEXTURE2D_PARAM(charBufTex, charBufSampler),
    TEXTURE2D_PARAM(charDepthTex, charDepthSampler))
{
    if (enableDepthRim < 0.5)
        return 0.0;

    float4 centerBuf = SAMPLE_TEXTURE2D(charBufTex, charBufSampler, uv);
    float  centerID  = PA_DecodeCharacterID(centerBuf.r);
    if (centerID < 0.5)
        return 0.0; // Strictly character-only; background never receives rim light

    float  centerD = SAMPLE_TEXTURE2D(charDepthTex, charDepthSampler, uv).r;
    float3 centerN = PA_DecodeOctNormal(centerBuf.ba);

    // Gate by surface normal facing somewhat toward the rim light direction
    // (prevents dark back-facing inner hair gaps from lighting up white!)
    float ndotlGate = smoothstep(-0.15, 0.35, dot(centerN, PA_SafeNormalize(lightDirWS, float3(0.0, 1.0, 0.0))));
    if (ndotlGate <= 1e-4)
        return 0.0;

    // Gentle distance scale clamped tightly so closeup hair strands don't over-step into gaps
    float distScale = clamp(2.0 / max(0.8, centerD), 0.55, 1.15);
    float2 dirSS = lightDirScreenSpace;
    float dirLenSq = dot(dirSS, dirSS);
    if (dirLenSq < 1e-4)
        dirSS = float2(1.0, 0.35);
    dirSS = normalize(dirSS);

    float2 sampleUV = uv + dirSS * texelSize * (pixelOffset * rimWidthScale * distScale);
    if (sampleUV.x < 0.0 || sampleUV.x > 1.0 || sampleUV.y < 0.0 || sampleUV.y > 1.0)
        return 0.0;

    float4 nBuf = SAMPLE_TEXTURE2D(charBufTex, charBufSampler, sampleUV);
    float  nID  = PA_DecodeCharacterID(nBuf.r);
    float  nD   = SAMPLE_TEXTURE2D(charDepthTex, charDepthSampler, sampleUV).r;

    // Rim triggers ONLY on true outer silhouette (neighbor is background nID==0)
    // OR large genuine depth drop (> depthThreshold, filtering out small 2-8cm hair-strand overlaps!)
    float bgDrop = step(nID, 0.49);
    float depthDrop = (nD > 1e-4) ? smoothstep(depthThreshold, depthThreshold * 2.0, nD - centerD) : bgDrop;

    // Block rim if a DIFFERENT closer character is in front of the neighbor sample
    float closerOtherChar = (abs(nID - centerID) > 0.49 && nID > 0.5 && nD < centerD - 0.02) ? 1.0 : 0.0;

    return saturate(max(bgDrop, depthDrop) * ndotlGate * (1.0 - closerOtherChar));
}

#endif // PA_DEPTH_RIM_LIGHT_INCLUDED
