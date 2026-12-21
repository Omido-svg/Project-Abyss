#ifndef PA_TOON_DIFFUSE_INCLUDED
#define PA_TOON_DIFFUSE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../01_Shared_Core/PA_Common.hlsl"

// TA #01 — SSG_DiffuseRamp
// Evaluates cel-shaded diffuse factor in [0, 1] using either LUT texture or analytical Smoothstep.
float PA_EvaluateDiffuseRamp(
    float ndotl,
    float threshold,
    float softness,
    float useRampTex,
    TEXTURE2D_PARAM(diffuseRampTex, diffuseRampSampler))
{
    float halfLambert = saturate(ndotl * 0.5 + 0.5);

    if (useRampTex > 0.5)
    {
        // Shift halfLambert relative to threshold so threshold slider still tunes the LUT cleanly
        float u = saturate(halfLambert - (threshold - 0.5));
        return SAMPLE_TEXTURE2D(diffuseRampTex, diffuseRampSampler, float2(u, 0.5)).r;
    }

    float halfSoft = max(0.001, softness * 0.5);
    return smoothstep(threshold - halfSoft, threshold + halfSoft, halfLambert);
}

// TA #13 — SSG_RegionShadowTint
// Blends per-region shadow tint colors (Linear) using normalized RegionWeights (Skin, Leather, Metal, Default/Cloth)
float3 PA_EvaluateRegionShadowTint(
    float4 regionWeights,
    float3 skinShadowTint,
    float3 leatherShadowTint,
    float3 metalShadowTint,
    float3 defaultShadowTint,
    float  enableRegionTint)
{
    if (enableRegionTint < 0.5)
        return defaultShadowTint;

    return regionWeights.x * skinShadowTint
         + regionWeights.y * leatherShadowTint
         + regionWeights.z * metalShadowTint
         + regionWeights.w * defaultShadowTint;
}

// SSG_IndirectLighting
float3 PA_EvaluateIndirectLighting(
    float3 albedo,
    float3 normalWS,
    float  indirectStrength,
    float  indirectMinFloor)
{
    float3 sh = max(float3(indirectMinFloor, indirectMinFloor, indirectMinFloor), SampleSH(normalWS));
    return albedo * sh * indirectStrength;
}

// SSG_ToonDiffuse Composite
// Combines diffuse ramp, region shadow tint, bangs shadow, and environment occlusion
// without multiplicative black crush (uses max() shadow combining so overlapping shadows stay clean anime colors).
float3 PA_EvaluateToonDiffuse(
    float3 albedo,
    float3 lightColor,
    float  lightAtten,
    float  diffuseRampFactor,
    float3 litTint,
    float3 regionShadowTint,
    float  bangsShadowAmount,
    float3 bangsShadowTint,
    float  envShadowOcclusion)
{
    // Combine geometric cel ramp, URP shadow attenuation (if active), and 4-height environment occlusion
    float litFactor = diffuseRampFactor * saturate(lightAtten) * (1.0 - saturate(envShadowOcclusion));
    float3 baseShaded = lerp(regionShadowTint, litTint, litFactor);

    // Apply Bangs Shadow (#11) cleanly in lit forehead region without double-crushing already-shadowed areas
    float effectiveBangs = saturate(bangsShadowAmount) * litFactor;
    float3 finalTint = lerp(baseShaded, baseShaded * bangsShadowTint, effectiveBangs);

    return albedo * finalTint * lightColor;
}

#endif // PA_TOON_DIFFUSE_INCLUDED
