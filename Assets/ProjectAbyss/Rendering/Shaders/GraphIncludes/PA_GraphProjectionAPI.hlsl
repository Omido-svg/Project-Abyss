#ifndef PA_GRAPH_PROJECTION_API_INCLUDED
#define PA_GRAPH_PROJECTION_API_INCLUDED

void PA_GraphProjection_float(float3 PositionWS, out float4 CameraData)
{
#if defined(SHADERGRAPH_PREVIEW)
    CameraData = float4(2.5, 0.0, 1.0, 0.4663);
#else
    CameraData = float4(abs(TransformWorldToView(PositionWS).z), unity_OrthoParams.w,
        unity_OrthoParams.y, rcp(max(0.05, abs(UNITY_MATRIX_P[1][1]))));
#endif
}

// The subgraph receives this sign and applies the clip-space bias itself.
void PA_GraphOutlineClip_float(float3 PositionWS, out float4 PositionCS, out float DepthAwaySign)
{
    PositionCS = TransformWorldToHClip(PositionWS);
#if defined(UNITY_REVERSED_Z)
    DepthAwaySign = -1.0;
#else
    DepthAwaySign = 1.0;
#endif
}

#endif
