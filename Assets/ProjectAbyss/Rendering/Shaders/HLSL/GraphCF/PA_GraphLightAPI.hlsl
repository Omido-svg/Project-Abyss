#ifndef PA_GRAPH_LIGHT_API_INCLUDED
#define PA_GRAPH_LIGHT_API_INCLUDED

// =========================================================================
// Minimal Custom Function Exception #1 & #2: URP Light & SH API Accessors
// Documented in Documentation/PA_TA_Graph_Exceptions.md.
// Only wraps URP internal APIs (GetMainLight, _LIGHT_LAYERS, Additional Lights
// loop, SampleSH) that have no native Shader Graph nodes in URP 17.0.4.
// All toon ramp/tint/specular math lives in native Sub Graph nodes.
// =========================================================================

#if !defined(SHADERGRAPH_PREVIEW)
    #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
    #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
    #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
    #pragma multi_compile _ _FORWARD_PLUS
    #pragma multi_compile_fragment _ _LIGHT_LAYERS
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#endif

void PA_CF_GetUrpLights_float(
    float3 PositionWS,
    float3 DiffuseNormalWS,
    float  ShadowThreshold,
    float  ShadowSoftness,
    float  ReceiveUrpShadows,
    out float3 MainLightDirWS,
    out float3 MainLightColor,
    out float  DistanceAtten,
    out float  ShadowAtten,
    out float3 AdditionalLightDiffuse)
{
    MainLightDirWS         = normalize(float3(0.35, 0.65, 0.67));
    MainLightColor         = float3(1.0, 0.98, 0.96);
    DistanceAtten          = 1.0;
    ShadowAtten            = 1.0;
    AdditionalLightDiffuse = float3(0.0, 0.0, 0.0);

#if !defined(SHADERGRAPH_PREVIEW)
    float4 shadowCoord = TransformWorldToShadowCoord(PositionWS);
    Light mainLight = GetMainLight(shadowCoord);
    bool foundPrimary = false;

    #if defined(_LIGHT_LAYERS)
        uint meshRenderingLayers = GetMeshRenderingLayer();
        if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
        {
            MainLightDirWS = mainLight.direction;
            MainLightColor = max(0.0, mainLight.color);
            DistanceAtten  = mainLight.distanceAttenuation;
            ShadowAtten    = (ReceiveUrpShadows > 0.5) ? mainLight.shadowAttenuation : 1.0;
            foundPrimary   = true;
        }
        else
        {
            #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint i = 0u; i < count; ++i)
                {
                    Light addLight = GetAdditionalLight(i, PositionWS);
                    if (IsMatchingLightLayer(addLight.layerMask, meshRenderingLayers))
                    {
                        MainLightDirWS = addLight.direction;
                        MainLightColor = max(0.0, addLight.color);
                        DistanceAtten  = addLight.distanceAttenuation;
                        ShadowAtten    = (ReceiveUrpShadows > 0.5) ? addLight.shadowAttenuation : 1.0;
                        foundPrimary   = true;
                        break;
                    }
                }
            #endif
        }
    #endif

    if (!foundPrimary)
    {
        MainLightDirWS = mainLight.direction;
        MainLightColor = max(0.0, mainLight.color);
        DistanceAtten  = mainLight.distanceAttenuation;
        ShadowAtten    = (ReceiveUrpShadows > 0.5) ? mainLight.shadowAttenuation : 1.0;
    }

    // Additional lights loop (Forward / Forward+ URP 17)
    #if defined(_ADDITIONAL_LIGHTS)
    {
        uint pixelLightCount = GetAdditionalLightsCount();
        #if defined(_LIGHT_LAYERS)
            uint meshLayers = GetMeshRenderingLayer();
        #endif
        float halfSoft = max(0.001, ShadowSoftness * 0.5);

        #if defined(USE_FORWARD_PLUS)
        {
            InputData inputData = (InputData)0;
            inputData.positionWS = PositionWS;
            float4 clipPos = TransformWorldToHClip(PositionWS);
            float4 scrPos  = ComputeScreenPos(clipPos);
            inputData.normalizedScreenSpaceUV = scrPos.xy / max(1e-5, scrPos.w);

            LIGHT_LOOP_BEGIN(pixelLightCount)
                Light addLight = GetAdditionalLight(lightIndex, PositionWS);
                #if defined(_LIGHT_LAYERS)
                if (IsMatchingLightLayer(addLight.layerMask, meshLayers))
                #endif
                {
                    float addHL = saturate(dot(DiffuseNormalWS, addLight.direction) * 0.5 + 0.5);
                    float addRamp = smoothstep(ShadowThreshold - halfSoft, ShadowThreshold + halfSoft, addHL);
                    float addAtten = addLight.distanceAttenuation * ((ReceiveUrpShadows > 0.5) ? addLight.shadowAttenuation : 1.0);
                    AdditionalLightDiffuse += addLight.color * (addRamp * addAtten * 0.55);
                }
            LIGHT_LOOP_END
        }
        #else
        {
            for (uint lightIndex = 0u; lightIndex < pixelLightCount; ++lightIndex)
            {
                Light addLight = GetAdditionalLight(lightIndex, PositionWS);
                #if defined(_LIGHT_LAYERS)
                if (IsMatchingLightLayer(addLight.layerMask, meshLayers))
                #endif
                {
                    float addHL = saturate(dot(DiffuseNormalWS, addLight.direction) * 0.5 + 0.5);
                    float addRamp = smoothstep(ShadowThreshold - halfSoft, ShadowThreshold + halfSoft, addHL);
                    float addAtten = addLight.distanceAttenuation * ((ReceiveUrpShadows > 0.5) ? addLight.shadowAttenuation : 1.0);
                    AdditionalLightDiffuse += addLight.color * (addRamp * addAtten * 0.55);
                }
            }
        }
        #endif
    }
    #endif
#endif
}

void PA_CF_SampleSH_float(float3 NormalWS, out float3 SHColor)
{
#if defined(SHADERGRAPH_PREVIEW)
    SHColor = float3(0.25, 0.26, 0.30);
#else
    SHColor = SampleSH(NormalWS);
#endif
}

#endif // PA_GRAPH_LIGHT_API_INCLUDED
