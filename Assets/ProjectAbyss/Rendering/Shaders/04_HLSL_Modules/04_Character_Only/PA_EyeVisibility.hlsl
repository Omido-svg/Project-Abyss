#ifndef PA_EYE_VISIBILITY_INCLUDED
#define PA_EYE_VISIBILITY_INCLUDED

#include "../01_Shared_Core/PA_Common.hlsl"

// TA #12 — SSG_EyeVisibility
// Strict 4-condition check so eyes ONLY show through the SAME character's actual front bangs,
// NEVER through hands, swords, walls, or another character!
// _PA_CharBufferTex: R=encodedCharID, G=flags (1.0=HairBangs, 0.25=NonBangsChar, 0=BG), BA=OctNormal
// _PA_CharDepthTex : R=LinearEyeDepth of visible front-most character surface
float PA_EvaluateEyeVisibility(
    float  eyeMask,
    float  selfCharID,
    float  eyeLinearDepth,
    float4 charBufferSample,
    float  occluderLinearDepth,
    float  minDepthGap,
    float  maxDepthGap,
    float  overlayOpacity,
    float  enableEyeOverlay)
{
    if (enableEyeOverlay < 0.5 || eyeMask <= 0.05 || selfCharID < 0.5 || overlayOpacity <= 1e-4)
        return 0.0;

    float bufCharID = PA_DecodeCharacterID(charBufferSample.r);
    float bufFlags  = charBufferSample.g;

    // 1. Must be occluded by the EXACT SAME character (blocks walls, background, other characters)
    float sameChar = step(abs(bufCharID - round(selfCharID)), 0.49);

    // 2. Front occluder must explicitly be Hair Bangs (bufFlags > 0.75; blocks hands, weapons, body)
    float isBangsOccluder = step(0.75, bufFlags);

    // 3. Eye must be strictly behind the bangs within [minDepthGap, maxDepthGap] meters
    float depthGap = eyeLinearDepth - occluderLinearDepth;
    float validGap = step(minDepthGap, depthGap) * (1.0 - smoothstep(maxDepthGap * 0.75, maxDepthGap, depthGap));

    return saturate(eyeMask * sameChar * isBangsOccluder * validGap * overlayOpacity);
}

#endif // PA_EYE_VISIBILITY_INCLUDED
