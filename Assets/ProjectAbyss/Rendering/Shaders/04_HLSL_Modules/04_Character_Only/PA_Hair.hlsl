#ifndef PA_HAIR_INCLUDED
#define PA_HAIR_INCLUDED

#include "../01_Shared_Core/PA_Common.hlsl"

// TA #15 — SSG_HairFlowDirection
// Computes stable root->tip hair flow tangent in World Space independent of SmartUV0 rotations.
// Primary: Projects HeadUpWS onto surface tangent plane with safe fallback at flat crown poles.
float3 PA_ComputeHairFlowDirection(float3 normalWS, float3 headUpWS, float3 headForwardWS)
{
    float3 nWS  = PA_SafeNormalize(normalWS, float3(0.0, 1.0, 0.0));
    float3 upWS = PA_SafeNormalize(headUpWS, float3(0.0, 1.0, 0.0));

    // Project headUp onto surface tangent plane
    float3 flow = upWS - nWS * dot(upWS, nWS);
    float lenSq = dot(flow, flow);
    if (lenSq < 0.02)
    {
        // Crown top pole fallback: project headForward onto surface tangent plane
        float3 fwdWS = PA_SafeNormalize(headForwardWS, float3(0.0, 0.0, 1.0));
        flow = fwdWS - nWS * dot(fwdWS, nWS);
        return PA_SafeNormalize(flow, float3(0.0, 0.0, 1.0));
    }
    return flow * rsqrt(lenSq);
}

// Kajiya-Kay strand specular helper
float PA_StrandSpecular(float3 shiftedTangent, float3 viewDirWS, float3 lightDirWS, float exponent)
{
    float3 H = PA_SafeNormalize(lightDirWS + viewDirWS, float3(0.0, 1.0, 0.0));
    float dotTH = dot(shiftedTangent, H);
    float sinTH = sqrt(max(0.0, 1.0 - dotTH * dotTH));
    float dirAtten = smoothstep(-1.0, 0.0, dotTH);
    return dirAtten * pow(sinTH, max(1.0, exponent));
}

// TA #15 — SSG_HairAnisotropic (Path A, Default) + SSG_HairAngelRing (Path B, Alternate UV2 Projection)
// Automatically masks out metal hair accessories (regionMetal > 0.5) so metal ornaments use metallic specular instead!
float3 PA_EvaluateHairHighlight(
    float3 normalWS,
    float3 headUpWS,
    float3 headForwardWS,
    float3 lightDirWS,
    float3 viewDirWS,
    float3 lightColor,
    float  diffuseLitFactor,
    float  envShadowOcclusion,
    float2 uv2HairFlow,
    float  regionMetalWeight,
    float  hairSpecMode,          // 0 = Off, 1 = Path A Anisotropic, 2 = Path B UV2 AngelRing
    float  specStrength,
    float  specExponent,
    float  specThreshold,
    float  specSoftness,
    float  shiftStrength,
    float  shiftBias,
    float3 primarySpecColor,
    float3 secondarySpecColor,
    float  angelRingVOffset,
    float  angelRingVScale,
    TEXTURE2D_PARAM(anisoShiftTex, anisoShiftSampler),
    TEXTURE2D_PARAM(angelRingTex, angelRingSampler))
{
    if (hairSpecMode < 0.5 || specStrength <= 1e-4)
        return float3(0.0, 0.0, 0.0);

    // Exclude metallic hair ornaments (e.g. Bilyar metal hair clips) from hair highlight
    float hairMask = 1.0 - smoothstep(0.35, 0.65, regionMetalWeight);
    if (hairMask <= 1e-4)
        return float3(0.0, 0.0, 0.0);

    float ndotlGate = smoothstep(-0.10, 0.25, dot(normalWS, lightDirWS));
    float litGate = saturate(lerp(0.25, 1.0, diffuseLitFactor)) * (1.0 - saturate(envShadowOcclusion)) * ndotlGate;

    // Path B: Unity Toon Shader style UV2 Angel Ring Texture Projection
    if (hairSpecMode > 1.5)
    {
        // Shift V slightly with view pitch so halo slides naturally up/down when tilting camera
        float viewPitch = dot(viewDirWS, PA_SafeNormalize(headUpWS, float3(0.0, 1.0, 0.0)));
        float2 arUV = float2(
            uv2HairFlow.x,
            saturate((uv2HairFlow.y - 0.5 + angelRingVOffset - viewPitch * 0.18) * max(0.25, angelRingVScale) + 0.5)
        );
        float ringMask = SAMPLE_TEXTURE2D(angelRingTex, angelRingSampler, arUV).r;
        return primarySpecColor * lightColor * (ringMask * specStrength * hairMask * litGate);
    }

    // Path A (Default): Kajiya-Kay Anisotropic Specular with UV2 AnisoShift texture
    float3 flowDir = PA_ComputeHairFlowDirection(normalWS, headUpWS, headForwardWS);
    float shiftSample = SAMPLE_TEXTURE2D(anisoShiftTex, anisoShiftSampler, float2(uv2HairFlow.x * 2.0, uv2HairFlow.y)).r - 0.5;

    float3 t1 = PA_SafeNormalize(flowDir + normalWS * (shiftBias + shiftSample * shiftStrength), flowDir);
    float3 t2 = PA_SafeNormalize(flowDir + normalWS * (shiftBias - 0.18 + shiftSample * shiftStrength * 1.35), flowDir);

    float s1 = PA_StrandSpecular(t1, viewDirWS, lightDirWS, specExponent);
    float s2 = PA_StrandSpecular(t2, viewDirWS, lightDirWS, max(4.0, specExponent * 0.45));

    float halfSoft = max(0.01, specSoftness * 0.5);
    float cel1 = smoothstep(specThreshold - halfSoft, specThreshold + halfSoft, s1);
    float cel2 = smoothstep(specThreshold * 0.85 - halfSoft, specThreshold * 0.85 + halfSoft, s2) * 0.45;

    float3 totalSpec = primarySpecColor * cel1 + secondarySpecColor * cel2;
    return totalSpec * lightColor * (specStrength * hairMask * litGate);
}

#endif // PA_HAIR_INCLUDED
