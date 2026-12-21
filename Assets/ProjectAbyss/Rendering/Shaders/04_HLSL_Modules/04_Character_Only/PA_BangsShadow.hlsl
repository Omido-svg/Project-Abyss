#ifndef PA_BANGS_SHADOW_INCLUDED
#define PA_BANGS_SHADOW_INCLUDED

#include "../01_Shared_Core/PA_Common.hlsl"

// TA #11 — SSG_BangsShadow
// Blends 3-direction baked hair occlusion map (R=Left -45 deg, G=Front 0 deg, B=Right +45 deg)
// according to light azimuth in Head local space (HeadForwardWS / HeadRightWS).
// Note: In Blender rest bake for Hifumi:
//   -Y = HeadForward, -X = Character Right (Viewer Left -> R channel), +X = Character Left (Viewer Right -> B channel)
//   Light azimuth sign can be flipped via azimuthSign (+1 or -1) per character profile if needed.
float PA_EvaluateBangsShadow(
    float3 bangsShadowRGB,
    float  faceWeight,
    float3 lightDirWS,
    float3 headForwardWS,
    float3 headRightWS,
    float  azimuthSign,
    float  bangsStrength,
    float  enableBangsShadow)
{
    if (enableBangsShadow < 0.5 || bangsStrength <= 1e-4 || faceWeight <= 1e-4)
        return 0.0;

    float3 fwd   = PA_SafeNormalize(headForwardWS, float3(0.0, 0.0, 1.0));
    float3 right = PA_SafeNormalize(headRightWS, float3(1.0, 0.0, 0.0));
    float3 L     = PA_SafeNormalize(lightDirWS, fwd);

    float lFwd   = dot(L, fwd);
    float lRight = dot(L, right) * azimuthSign;

    // Fade out cleanly when light comes from behind the head (backlight)
    float frontGate = smoothstep(-0.20, 0.15, lFwd);
    if (frontGate <= 1e-4)
        return 0.0;

    // Azimuth angle in radians [-pi, pi], normalized to [-1, +1] across [-45 deg, +45 deg] (pi/4 = 0.7854)
    float azimuth = atan2(lRight, max(0.001, lFwd));
    float normAz  = clamp(azimuth / 0.78539816, -1.0, 1.0);

    float shadowSample;
    if (normAz < 0.0)
    {
        // Blend Front (G) <-> Left (R)
        shadowSample = lerp(bangsShadowRGB.g, bangsShadowRGB.r, saturate(-normAz));
    }
    else
    {
        // Blend Front (G) <-> Right (B)
        shadowSample = lerp(bangsShadowRGB.g, bangsShadowRGB.b, saturate(normAz));
    }

    return saturate(shadowSample * faceWeight * frontGate * bangsStrength);
}

void PA_EvaluateBangsShadow_float(
    float3 BangsShadowRGB,
    float  FaceWeight,
    float3 LightDirWS,
    float3 HeadForwardWS,
    float3 HeadRightWS,
    float  AzimuthSign,
    float  BangsStrength,
    float  EnableBangsShadow,
    out float ShadowAmount)
{
    ShadowAmount = PA_EvaluateBangsShadow(
        BangsShadowRGB, FaceWeight, LightDirWS, HeadForwardWS,
        HeadRightWS, AzimuthSign, BangsStrength, EnableBangsShadow);
}

#endif // PA_BANGS_SHADOW_INCLUDED
