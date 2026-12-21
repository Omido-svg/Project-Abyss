#ifndef PA_TOON_SPECULAR_INCLUDED
#define PA_TOON_SPECULAR_INCLUDED

#include "../01_Shared_Core/PA_Common.hlsl"

struct PA_RegionSpecParams
{
    float  strength;
    float  exponent;
    float  threshold;
    float3 color;
};

// TA #14 — SSG_RegionSpecular
PA_RegionSpecParams PA_EvaluateRegionSpecular(
    float4 regionWeights,
    float4 strengthByRegion,  // x=Skin, y=Leather, z=Metal, w=Default(Cloth)
    float4 exponentByRegion,
    float4 thresholdByRegion,
    float3 skinSpecColor,
    float3 leatherSpecColor,
    float3 metalSpecColor,
    float3 defaultSpecColor,
    float  enableRegionSpec)
{
    PA_RegionSpecParams p;
    if (enableRegionSpec < 0.5)
    {
        p.strength  = strengthByRegion.w;
        p.exponent  = max(1.0, exponentByRegion.w);
        p.threshold = thresholdByRegion.w;
        p.color     = defaultSpecColor;
        return p;
    }

    p.strength  = dot(regionWeights, strengthByRegion);
    p.exponent  = max(1.0, dot(regionWeights, exponentByRegion));
    p.threshold = saturate(dot(regionWeights, thresholdByRegion));
    p.color     = regionWeights.x * skinSpecColor
                + regionWeights.y * leatherSpecColor
                + regionWeights.z * metalSpecColor
                + regionWeights.w * defaultSpecColor;
    return p;
}

// TA #02 — SSG_SpecularRamp
float PA_EvaluateSpecularRamp(
    float ndoth,
    float exponent,
    float threshold,
    float softness,
    float useSpecRampTex,
    TEXTURE2D_PARAM(specRampTex, specRampSampler))
{
    float specBase = pow(saturate(ndoth), max(1.0, exponent));

    if (useSpecRampTex > 0.5)
    {
        // Specular ramp LUT has its step at 0.8 -> shift by (threshold - 0.8)
        float u = saturate(specBase - (threshold - 0.8));
        return SAMPLE_TEXTURE2D(specRampTex, specRampSampler, float2(u, 0.5)).r;
    }

    float halfSoft = max(0.002, softness * 0.5);
    return smoothstep(threshold - halfSoft, threshold + halfSoft, specBase);
}

// SSG_ToonSpecular Composite
float3 PA_EvaluateToonSpecular(
    float3 normalWS,
    float3 lightDirWS,
    float3 viewDirWS,
    float3 lightColor,
    float  lightAtten,
    float  diffuseLitFactor,
    float  envShadowOcclusion,
    float  bangsShadowAmount,
    PA_RegionSpecParams specParams,
    float  specSoftness,
    float  useSpecRampTex,
    TEXTURE2D_PARAM(specRampTex, specRampSampler))
{
    if (specParams.strength <= 1e-4)
        return float3(0.0, 0.0, 0.0);

    float ndotl = dot(normalWS, lightDirWS);
    float backfaceGate = smoothstep(-0.05, 0.15, ndotl);

    float3 halfDir = PA_SafeNormalize(lightDirWS + viewDirWS, normalWS);
    float ndoth = saturate(dot(normalWS, halfDir));

    float ramp = PA_EvaluateSpecularRamp(
        ndoth,
        specParams.exponent,
        specParams.threshold,
        specSoftness,
        useSpecRampTex,
        TEXTURE2D_ARGS(specRampTex, specRampSampler));

    float shadowGate = saturate(lightAtten) * saturate(diffuseLitFactor) * (1.0 - saturate(envShadowOcclusion)) * (1.0 - saturate(bangsShadowAmount));
    return specParams.color * lightColor * (ramp * specParams.strength * backfaceGate * shadowGate);
}

#endif // PA_TOON_SPECULAR_INCLUDED
