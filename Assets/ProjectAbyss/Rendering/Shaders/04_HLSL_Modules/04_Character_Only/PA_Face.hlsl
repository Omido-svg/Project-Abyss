#ifndef PA_FACE_INCLUDED
#define PA_FACE_INCLUDED

#include "../01_Shared_Core/PA_Common.hlsl"

// TA #10 — SSG_FaceNormalBending
// Blends mesh normal toward HeadForwardWS strictly for diffuse cel lighting on Face role.
// Geometry / specular / outline normals remain untouched.
float3 PA_ApplyFaceNormalBending(
    float3 meshNormalWS,
    float3 headForwardWS,
    float  faceWeight,
    float  bendStrength,
    float  enableFaceNormalBend)
{
    if (enableFaceNormalBend < 0.5 || faceWeight <= 1e-4 || bendStrength <= 1e-4)
        return PA_SafeNormalize(meshNormalWS, float3(0.0, 1.0, 0.0));

    float3 fwd = PA_SafeNormalize(headForwardWS, meshNormalWS);
    float w = saturate(faceWeight * saturate(bendStrength));
    return PA_SafeNormalize(lerp(meshNormalWS, fwd, w), fwd);
}

void PA_ApplyFaceNormalBending_float(
    float3 MeshNormalWS,
    float3 HeadForwardWS,
    float  FaceWeight,
    float  BendStrength,
    float  EnableFaceNormalBend,
    out float3 DiffuseNormalWS)
{
    DiffuseNormalWS = PA_ApplyFaceNormalBending(
        MeshNormalWS, HeadForwardWS, FaceWeight, BendStrength, EnableFaceNormalBend);
}

#endif // PA_FACE_INCLUDED
