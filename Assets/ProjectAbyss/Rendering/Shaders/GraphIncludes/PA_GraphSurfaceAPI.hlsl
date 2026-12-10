#ifndef PA_GRAPH_SURFACE_API_INCLUDED
#define PA_GRAPH_SURFACE_API_INCLUDED

#if !defined(SHADERGRAPH_PREVIEW)
    #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
    #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
    #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
    #pragma multi_compile _ _FORWARD_PLUS
    #pragma multi_compile_fragment _ _LIGHT_LAYERS

    #include "Assets/ProjectAbyss/Rendering/Shaders/HLSL/Lighting/PA_LightInput.hlsl"
    float _PA_GlobalDebugMode;
#endif

// These automatic URP Unlit surface operations are absent from PA_ForwardFrag.
// The generated fragment entry point is included after this graph include.
#undef _SCREEN_SPACE_OCCLUSION
#undef _DBUFFER

void PA_GraphVertexData_float(float3 PositionWS, out float4 ShadowCoord, out float FogFactor)
{
#if defined(SHADERGRAPH_PREVIEW)
    ShadowCoord = 0.0;
    FogFactor = 0.0;
#else
    VertexPositionInputs vertexInput = (VertexPositionInputs)0;
    vertexInput.positionWS = PositionWS;
    vertexInput.positionCS = TransformWorldToHClip(PositionWS);
    ShadowCoord = GetShadowCoord(vertexInput);
    FogFactor = ComputeFogFactor(vertexInput.positionCS.z);
#endif
}

void PA_GraphFog_float(float FogFactor, out float3 FogColor, out float Density)
{
    FogColor = 0.0;
    Density = 0.0;
#if !defined(SHADERGRAPH_PREVIEW) && (defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2))
    FogColor = unity_FogColor.rgb;
    if (IsFogEnabled())
        Density = 1.0 - ComputeFogIntensity(FogFactor);
#endif
}

void PA_GraphPrimaryLight_float(
    float3 PositionWS, float4 ShadowCoord, float ReceiveShadows,
    out float3 Direction, out float3 Color, out float Attenuation)
{
#if defined(SHADERGRAPH_PREVIEW)
    Direction = normalize(float3(0.32, 0.72, 0.61));
    Color = 1.0;
    Attenuation = 1.0;
#else
    PA_LightData light = PA_GetPrimaryLight(PositionWS, ShadowCoord, ReceiveShadows, 0.0, 0.0, 0.0);
    Direction = light.directionWS;
    Color = light.color;
    Attenuation = light.distanceAtten * light.shadowAtten;
#endif
}

// Shader Graph has no iterator or graph callback for URP's clustered light list.
// Use the same ramp evaluation as PA_ForwardFrag inside the loop.
void PA_GraphAdditionalDiffuse_float(
    float3 PositionWS, float2 GraphPixelPosition, float3 DiffuseNormalWS,
    float Threshold, float Softness, float UseRampLUT, UnityTexture2D RampLUT,
    float ReceiveShadows, out float3 Diffuse)
{
    Diffuse = 0.0;
#if !defined(SHADERGRAPH_PREVIEW) && defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = PositionWS;
    // Undo the graph's bottom-origin convention before calling the URP API.
    #if UNITY_UV_STARTS_AT_TOP
        if (_ProjectionParams.x < 0)
    #else
        if (_ProjectionParams.x > 0)
    #endif
            GraphPixelPosition.y = _ScaledScreenParams.y - GraphPixelPosition.y;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(GraphPixelPosition);
    uint count = GetAdditionalLightsCount();
    #if defined(_LIGHT_LAYERS)
        uint meshLayers = GetMeshRenderingLayer();
    #endif
    LIGHT_LOOP_BEGIN(count)
        Light light = GetAdditionalLight(lightIndex, PositionWS);
        #if defined(_LIGHT_LAYERS)
        if (IsMatchingLightLayer(light.layerMask, meshLayers))
        #endif
        {
            float halfLambert = saturate(dot(DiffuseNormalWS, light.direction) * 0.5 + 0.5);
            float halfSoft = max(0.001, Softness * 0.5);
            float ramp = smoothstep(Threshold - halfSoft, Threshold + halfSoft, halfLambert);
            if (UseRampLUT > 0.5)
            {
                float u = saturate(halfLambert - (Threshold - 0.5));
                // The project's ramp has one mip level. Explicit LOD avoids loop derivatives.
                ramp = SAMPLE_TEXTURE2D_LOD(RampLUT.tex, RampLUT.samplerstate, float2(u, 0.5), 0).r;
            }
            float atten = light.distanceAttenuation * ((ReceiveShadows > 0.5) ? light.shadowAttenuation : 1.0);
            Diffuse += light.color * (ramp * atten * 0.55);
        }
    LIGHT_LOOP_END
#endif
}

void PA_GraphSampleSH_float(float3 NormalWS, out float3 Ambient)
{
#if defined(SHADERGRAPH_PREVIEW)
    Ambient = float3(0.25, 0.26, 0.30);
#else
    Ambient = SampleSH(NormalWS);
#endif
}

void PA_GraphGlobalDebug_float(out float Mode)
{
#if defined(SHADERGRAPH_PREVIEW)
    Mode = 0.0;
#else
    Mode = _PA_GlobalDebugMode;
#endif
}

#endif
