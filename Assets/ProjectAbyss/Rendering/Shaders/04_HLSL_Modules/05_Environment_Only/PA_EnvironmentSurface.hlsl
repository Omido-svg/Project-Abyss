#ifndef PA_ENVIRONMENT_SURFACE_INCLUDED
#define PA_ENVIRONMENT_SURFACE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "../01_Shared_Core/PA_Common.hlsl"

// =========================================================================
// Environment-Only Pure-Shader HLSL Helpers (No Character / Screen-Space Dependencies)
// =========================================================================

// Selects UV0, UV1, or UV2 based on material float index (0, 1, 2)
float2 PA_SelectEnvUV(float2 uv0, float2 uv1, float2 uv2, float uvSet)
{
    if (uvSet > 1.5) return uv2;
    if (uvSet > 0.5) return uv1;
    return uv0;
}

// Fast 3D value noise for world-space stone/rock/mountain variation (replaces heavy procedural noise)
float PA_EnvHash31(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float PA_EnvValueNoise3D(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);

    float n000 = PA_EnvHash31(i + float3(0, 0, 0));
    float n100 = PA_EnvHash31(i + float3(1, 0, 0));
    float n010 = PA_EnvHash31(i + float3(0, 1, 0));
    float n110 = PA_EnvHash31(i + float3(1, 1, 0));
    float n001 = PA_EnvHash31(i + float3(0, 0, 1));
    float n101 = PA_EnvHash31(i + float3(1, 0, 1));
    float n011 = PA_EnvHash31(i + float3(0, 1, 1));
    float n111 = PA_EnvHash31(i + float3(1, 1, 1));

    float nx00 = lerp(n000, n100, f.x);
    float nx10 = lerp(n010, n110, f.x);
    float nx01 = lerp(n001, n101, f.x);
    float nx11 = lerp(n011, n111, f.x);

    float nxy0 = lerp(nx00, nx10, f.y);
    float nxy1 = lerp(nx01, nx11, f.y);
    return lerp(nxy0, nxy1, f.z);
}

// 2-octave FBM world-space color modulation to break repeating patterns on rock/stone/mountain
float3 PA_EvaluateEnvWorldNoise(
    float3 positionWS,
    float3 noiseScale,
    float  noiseStrength,
    float3 colorA,
    float3 colorB,
    float  enableNoise)
{
    if (enableNoise < 0.5 || noiseStrength <= 1e-4)
        return float3(1.0, 1.0, 1.0);

    float3 p = positionWS * noiseScale;
    float n = PA_EnvValueNoise3D(p) * 0.65 + PA_EnvValueNoise3D(p * 2.13 + 17.4) * 0.35;
    float t = smoothstep(0.24, 0.76, n);
    float3 tint = lerp(colorA, colorB, t);
    return lerp(float3(1.0, 1.0, 1.0), tint, saturate(noiseStrength));
}

// Height-based valley / lower-elevation haze blend (matches Blender Geometry.Z -> MapRange -> Mix)
float3 PA_ApplyEnvHeightHaze(
    float3 colorRGB,
    float  worldY,
    float  minY,
    float  maxY,
    float  strength,
    float3 hazeColor,
    float  enableHaze)
{
    if (enableHaze < 0.5 || strength <= 1e-4)
        return colorRGB;

    float span = max(0.001, maxY - minY);
    float h = saturate((worldY - minY) / span);
    float hazeFactor = (1.0 - h) * saturate(strength);
    return lerp(colorRGB, hazeColor, hazeFactor);
}

// Stylized view-space Fresnel rim for metals, wet cobbles, and water sheen
float3 PA_EvaluateEnvFresnelRim(
    float3 normalWS,
    float3 viewDirWS,
    float3 rimColor,
    float  rimStrength,
    float  rimPower,
    float  smoothness)
{
    if (rimStrength <= 1e-4)
        return float3(0.0, 0.0, 0.0);

    float ndotv = saturate(dot(normalWS, viewDirWS));
    float fresnel = pow(1.0 - ndotv, max(0.5, rimPower));
    float glossBoost = lerp(0.5, 1.25, saturate(smoothness));
    return rimColor * (fresnel * rimStrength * glossBoost);
}

// Lightweight vertex-level vegetation sway (scaled by object-space height above pivot)
float3 PA_ApplyEnvWindOffsetOS(
    float3 positionOS,
    float3 pivotWS,
    float  enableWind,
    float  windSpeed,
    float  windAmplitude,
    float  windFrequency)
{
    if (enableWind < 0.5 || windAmplitude <= 1e-5)
        return positionOS;

    float heightMask = saturate(positionOS.y * 0.85);
    heightMask *= heightMask;
    float phase = _Time.y * windSpeed + dot(pivotWS.xz, float2(windFrequency, windFrequency * 0.73));
    float swayX = sin(phase) * windAmplitude * heightMask;
    float swayZ = cos(phase * 0.83 + 1.3) * windAmplitude * 0.6 * heightMask;
    return positionOS + float3(swayX, 0.0, swayZ);
}

// Dual-scrolling tangent-space normal blend for lightweight stylized creek/puddle water
float3 PA_SampleWaterDualNormalTS(
    TEXTURE2D_PARAM(bumpTex, bumpSampler),
    float2 uv,
    float  bumpScale,
    float4 flowSpeed)
{
    float2 uvA = uv + _Time.y * flowSpeed.xy;
    float2 uvB = uv * 1.37 + float2(0.27, 0.41) + _Time.y * flowSpeed.zw;
    float3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(bumpTex, bumpSampler, uvA), bumpScale);
    float3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(bumpTex, bumpSampler, uvB), bumpScale * 0.75);
    return PA_SafeNormalize(float3(nA.xy + nB.xy, nA.z * nB.z), float3(0.0, 0.0, 1.0));
}

#endif // PA_ENVIRONMENT_SURFACE_INCLUDED
