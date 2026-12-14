#ifndef PA_OUTLINE_INCLUDED
#define PA_OUTLINE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "../01_Shared_Core/PA_Common.hlsl"

// TA #07 — SSG_OutlineCompensation
// Compensates outline width across camera distance and FOV (supports both Perspective and Orthographic cameras).
// referenceDistance: world meters where baseWidth looks ideal (e.g. 3.0m)
// referenceFovTan  : tan(radians(referenceFov) * 0.5) (e.g. tan(30 deg) = 0.57735 for 60 deg FOV)
float PA_ComputeOutlineCompensation(
    float  viewDepth,
    float  referenceDistance,
    float  referenceFovTan,
    float2 compensationMinMax,
    float  enableCompensation)
{
    if (enableCompensation < 0.5)
        return 1.0;

    float scale = 1.0;
    if (unity_OrthoParams.w > 0.5)
    {
        // Orthographic camera: scale proportional to ortho half-height (unity_OrthoParams.y)
        scale = unity_OrthoParams.y / max(0.25, referenceDistance * referenceFovTan);
    }
    else
    {
        // Perspective camera: extract tan(fovY / 2) from projection matrix P[1][1] = 1 / tan(fovY / 2)
        float projScaleY = max(0.05, abs(UNITY_MATRIX_P[1][1]));
        float currentFovTan = 1.0 / projScaleY;
        float distFactor = max(0.1, viewDepth) / max(0.1, referenceDistance);
        float fovFactor  = currentFovTan / max(0.05, referenceFovTan);
        scale = distFactor * fovFactor;
    }

    return clamp(scale, compensationMinMax.x, compensationMinMax.y);
}

// TA #08 — SSG_HairStrandWidth
// Reads Hair strand width multiplier from Vertex Color G (with optional texture fallback).
// Returns 1.0 on non-Hair roles or when disabled.
float PA_EvaluateHairStrandWidth(
    float materialRole,
    float vertexColorG,
    float hasHairWidth,
    float enableHairStrandWidth,
    float hairWidthMin)
{
    int role = (int)round(materialRole);
    if (role != PA_ROLE_HAIR || enableHairStrandWidth < 0.5 || hasHairWidth < 0.5)
        return 1.0;

    return max(hairWidthMin, saturate(vertexColorG));
}

// TA #05 — SSG_OutlineExpansion
// Expands skinned vertex position along normalized world-space normal by final compensated width,
// with subtle clip-space depth pull-back to prevent z-fighting on thin clothes / bangs.
float4 PA_ExpandOutlinePositionCS(
    float3 positionWS,
    float3 normalWS,
    float  baseWidthMeters,
    float  compensationScale,
    float  strandWidthScale,
    float  zOffset)
{
    float finalWidth = max(0.0, baseWidthMeters) * compensationScale * strandWidthScale;
    float3 nWS = PA_SafeNormalize(normalWS, float3(0.0, 1.0, 0.0));
    float3 expandedWS = positionWS + nWS * finalWidth;

    float4 posCS = TransformWorldToHClip(expandedWS);

    // Optional tiny depth bias away from camera so thin overlapping layers don't self-clip
    if (zOffset > 1e-6)
    {
        #if defined(UNITY_REVERSED_Z)
            posCS.z -= zOffset * posCS.w * 0.0001;
        #else
            posCS.z += zOffset * posCS.w * 0.0001;
        #endif
    }
    return posCS;
}

// TA #06 — SSG_OutlineColor
// Computes colored anime outline from BaseColor * darkness with saturation boost & dark-floor lift.
float3 PA_ComputeOutlineColor(
    float3 baseColorLinear,
    float3 solidFallbackColor,
    float  darkness,
    float  saturationBoost,
    float  minBrightness,
    float  enableColoredOutline)
{
    if (enableColoredOutline < 0.5)
        return solidFallbackColor;

    float3 boosted = PA_AdjustSaturation(baseColorLinear, saturationBoost);
    float3 darkened = boosted * saturate(darkness);

    // Lift pitch-black materials slightly so outline remains legible against dark environments
    float luma = PA_Luminance(darkened);
    if (luma < minBrightness)
    {
        float3 liftTint = lerp(solidFallbackColor, max(darkened, float3(0.02, 0.02, 0.03)), 0.5);
        darkened = max(darkened, liftTint * (minBrightness / max(0.001, PA_Luminance(liftTint))));
    }
    return darkened;
}

#endif // PA_OUTLINE_INCLUDED
