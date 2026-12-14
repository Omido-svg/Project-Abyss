#ifndef PA_DEBUG_VIEW_INCLUDED
#define PA_DEBUG_VIEW_INCLUDED

#include "PA_Common.hlsl"

// Evaluates per-surface debug visualization modes (0..18).
// Returns true if debug mode is active and writes debugColor.
bool PA_TryEvaluateSurfaceDebug(
    float  debugModeFloat,
    float3 baseColor,
    float3 regionRGB,
    float4 regionWeights,
    float  faceWeight,
    float  eyeMask,
    float3 bangsRGB,
    float  bangsInterp,
    float  hairWidth,
    float3 hairFlowWS,
    float3 normalWS,
    float3 faceBentNormalWS,
    float  diffuseRamp,
    float3 specularColor,
    float  envShadowOcc,
    float  characterID,
    out float3 debugColor)
{
    int mode = (int)round(debugModeFloat);
    debugColor = float3(0.0, 0.0, 0.0);
    if (mode <= PA_DEBUG_OFF)
        return false;

    if (mode == PA_DEBUG_BASECOLOR)       { debugColor = baseColor; return true; }
    if (mode == PA_DEBUG_REGION_RGB)      { debugColor = regionRGB; return true; }
    if (mode == PA_DEBUG_REGION_SKIN)     { debugColor = regionWeights.xxx; return true; }
    if (mode == PA_DEBUG_REGION_LEATHER)  { debugColor = regionWeights.yyy; return true; }
    if (mode == PA_DEBUG_REGION_METAL)    { debugColor = regionWeights.zzz; return true; }
    if (mode == PA_DEBUG_REGION_DEFAULT)  { debugColor = regionWeights.www; return true; }
    if (mode == PA_DEBUG_FACE_MASK)       { debugColor = float3(faceWeight, faceWeight, faceWeight); return true; }
    if (mode == PA_DEBUG_EYE_MASK)        { debugColor = float3(eyeMask, eyeMask, eyeMask); return true; }
    if (mode == PA_DEBUG_BANGS_RGB)       { debugColor = bangsRGB; return true; }
    if (mode == PA_DEBUG_BANGS_INTERP)    { debugColor = float3(bangsInterp, bangsInterp, bangsInterp); return true; }
    if (mode == PA_DEBUG_HAIR_WIDTH)      { debugColor = float3(hairWidth, hairWidth, hairWidth); return true; }
    if (mode == PA_DEBUG_HAIR_FLOW)       { debugColor = hairFlowWS * 0.5 + 0.5; return true; }
    if (mode == PA_DEBUG_NORMAL_WS)       { debugColor = normalWS * 0.5 + 0.5; return true; }
    if (mode == PA_DEBUG_FACE_NORMAL_WS)  { debugColor = faceBentNormalWS * 0.5 + 0.5; return true; }
    if (mode == PA_DEBUG_DIFFUSE_RAMP)    { debugColor = float3(diffuseRamp, diffuseRamp, diffuseRamp); return true; }
    if (mode == PA_DEBUG_SPECULAR)        { debugColor = specularColor; return true; }
    if (mode == PA_DEBUG_ENV_SHADOW)      { debugColor = float3(1.0 - envShadowOcc, 1.0 - envShadowOcc, 1.0 - envShadowOcc); return true; }
    if (mode == PA_DEBUG_CHARACTER_ID)
    {
        float h = frac(characterID * 0.38196601);
        debugColor = (characterID > 0.5) ? float3(h, frac(h + 0.33), frac(h + 0.67)) : float3(0.05, 0.05, 0.05);
        return true;
    }
    return false;
}

#endif // PA_DEBUG_VIEW_INCLUDED
