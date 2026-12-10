#ifndef PA_NORMAL_INCLUDED
#define PA_NORMAL_INCLUDED

#include "PA_Common.hlsl"

// SSG_NormalResolver: Resolves normalized world-space normal from Mesh Normal + optional Normal Map
float3 PA_ResolveNormalWS(
    float3 normalWS,
    float3 tangentWS,
    float3 bitangentWS,
    float  useNormalMap,
    float3 normalTS)
{
    float3 nWS = PA_SafeNormalize(normalWS, float3(0.0, 1.0, 0.0));
    if (useNormalMap > 0.5)
    {
        float3 tWS = PA_SafeNormalize(tangentWS, float3(1.0, 0.0, 0.0));
        float3 bWS = PA_SafeNormalize(bitangentWS, cross(nWS, tWS));
        float3 mapped = tWS * normalTS.x + bWS * normalTS.y + nWS * normalTS.z;
        nWS = PA_SafeNormalize(mapped, nWS);
    }
    return nWS;
}

void PA_ResolveNormalWS_float(
    float3 NormalWS,
    float3 TangentWS,
    float3 BitangentWS,
    float  UseNormalMap,
    float3 NormalTS,
    out float3 OutNormalWS)
{
    OutNormalWS = PA_ResolveNormalWS(NormalWS, TangentWS, BitangentWS, UseNormalMap, NormalTS);
}

#endif // PA_NORMAL_INCLUDED
