#ifndef PA_GRAPH_CAMERA_API_INCLUDED
#define PA_GRAPH_CAMERA_API_INCLUDED

// =========================================================================
// Minimal Custom Function Exception #3: Camera Projection Matrix Parameters
// Documented in Documentation/PA_TA_Graph_Exceptions.md.
// Shader Graph's CameraNode does not expose UNITY_MATRIX_P[1][1] (FovTan)
// or unity_OrthoParams.y/w needed for TA #07 Distance/FOV Outline Compensation.
// All ratio/scaling/branching/clamp math runs in native SSG_OutlineCompensation.
// =========================================================================

void PA_CF_GetCameraProjection_float(
    float3 PositionWS,
    out float ViewDepth,
    out float IsOrtho,
    out float OrthoHalfHeight,
    out float FovTan)
{
#if defined(SHADERGRAPH_PREVIEW)
    ViewDepth       = 2.5;
    IsOrtho         = 0.0;
    OrthoHalfHeight = 1.0;
    FovTan          = 0.4663;
#else
    float3 posVS    = TransformWorldToView(PositionWS);
    ViewDepth       = abs(posVS.z);
    IsOrtho         = unity_OrthoParams.w;
    OrthoHalfHeight = unity_OrthoParams.y;
    float projY     = max(0.05, abs(UNITY_MATRIX_P[1][1]));
    FovTan          = 1.0 / projY;
#endif
}

#endif // PA_GRAPH_CAMERA_API_INCLUDED
