#ifndef PA_ENVIRONMENT_SHADOW_INCLUDED
#define PA_ENVIRONMENT_SHADOW_INCLUDED

// TA #04 — SSG_EnvironmentShadow
// Interpolates 4-height raycast occlusion states (_PA_ShadowStates: x=foot, y=knee, z=chest, w=head)
// at actual world-Y sample heights (_PA_ShadowSampleHeights) passed by EnvironmentShadowProbe.
// Returns occlusion factor in [0, 1] where 0 = lit, 1 = fully occluded by environment.
float PA_EvaluateEnvironmentShadow(
    float  positionWS_Y,
    float4 shadowStates,
    float4 sampleHeightsWS,
    float  enableEnvShadow,
    float  envShadowStrength)
{
    if (enableEnvShadow < 0.5 || envShadowStrength <= 1e-4)
        return 0.0;

    // Validate monotonic sample heights (fallback if probe hasn't written valid heights yet)
    if (sampleHeightsWS.w <= sampleHeightsWS.x + 1e-4)
        return 0.0;

    float occ = shadowStates.x;
    if (positionWS_Y <= sampleHeightsWS.x)
    {
        occ = shadowStates.x;
    }
    else if (positionWS_Y <= sampleHeightsWS.y)
    {
        float t = saturate((positionWS_Y - sampleHeightsWS.x) / max(1e-4, sampleHeightsWS.y - sampleHeightsWS.x));
        occ = lerp(shadowStates.x, shadowStates.y, smoothstep(0.0, 1.0, t));
    }
    else if (positionWS_Y <= sampleHeightsWS.z)
    {
        float t = saturate((positionWS_Y - sampleHeightsWS.y) / max(1e-4, sampleHeightsWS.z - sampleHeightsWS.y));
        occ = lerp(shadowStates.y, shadowStates.z, smoothstep(0.0, 1.0, t));
    }
    else if (positionWS_Y <= sampleHeightsWS.w)
    {
        float t = saturate((positionWS_Y - sampleHeightsWS.z) / max(1e-4, sampleHeightsWS.w - sampleHeightsWS.z));
        occ = lerp(shadowStates.z, shadowStates.w, smoothstep(0.0, 1.0, t));
    }
    else
    {
        occ = shadowStates.w;
    }

    return saturate(occ * envShadowStrength);
}

void PA_EvaluateEnvironmentShadow_float(
    float PositionWS_Y,
    float4 ShadowStates,
    float4 SampleHeightsWS,
    float EnableEnvShadow,
    float EnvShadowStrength,
    out float Occlusion)
{
    Occlusion = PA_EvaluateEnvironmentShadow(
        PositionWS_Y, ShadowStates, SampleHeightsWS, EnableEnvShadow, EnvShadowStrength);
}

#endif // PA_ENVIRONMENT_SHADOW_INCLUDED
