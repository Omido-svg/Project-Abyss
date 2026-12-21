#ifndef PA_LIGHT_INPUT_INCLUDED
#define PA_LIGHT_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../01_Shared_Core/PA_Common.hlsl"

struct PA_LightData
{
    float3 directionWS;
    float3 color;
    float  distanceAtten;
    float  shadowAtten;
    float  isValid;
};

// SSG_LightInput: Resolves primary light for toon shading with TA #03 Character-only Light support.
// Supports both URP Light Layers (_LIGHT_LAYERS) and explicit C# Character Key Light override.
PA_LightData PA_GetPrimaryLight(
    float3 positionWS,
    float4 shadowCoord,
    float  receiveUrpShadows,
    float  useCharLightOverride,
    float3 charLightDirWS,
    float3 charLightColor)
{
    PA_LightData ld;
    ld.directionWS   = float3(0.32, 0.72, 0.61);
    ld.color         = float3(1.0, 1.0, 1.0);
    ld.distanceAtten = 1.0;
    ld.shadowAtten   = 1.0;
    ld.isValid       = 0.0;

    // Explicit C# Character-Only Key Light override (#03) guarantees clean light isolation
    // even when scene Main Light belongs to Environment Rendering Layer only.
    if (useCharLightOverride > 0.5)
    {
        ld.directionWS   = PA_SafeNormalize(charLightDirWS, float3(0.0, 1.0, 0.0));
        ld.color         = max(0.0, charLightColor);
        ld.distanceAtten = 1.0;
        ld.shadowAtten   = 1.0;
        ld.isValid       = 1.0;
        return ld;
    }

    Light mainLight = GetMainLight(shadowCoord);

    #if defined(_LIGHT_LAYERS)
        uint meshRenderingLayers = GetMeshRenderingLayer();
        if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
        {
            ld.directionWS   = PA_SafeNormalize(mainLight.direction, float3(0.0, 1.0, 0.0));
            ld.color         = max(0.0, mainLight.color);
            ld.distanceAtten = mainLight.distanceAttenuation;
            ld.shadowAtten   = (receiveUrpShadows > 0.5) ? mainLight.shadowAttenuation : 1.0;
            ld.isValid       = 1.0;
        }
        else
        {
            // Main light is on Environment layer -> find first matching directional/additional Character light
            #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                for (uint i = 0u; i < pixelLightCount; ++i)
                {
                    Light addLight = GetAdditionalLight(i, positionWS);
                    if (IsMatchingLightLayer(addLight.layerMask, meshRenderingLayers))
                    {
                        ld.directionWS   = PA_SafeNormalize(addLight.direction, float3(0.0, 1.0, 0.0));
                        ld.color         = max(0.0, addLight.color);
                        ld.distanceAtten = addLight.distanceAttenuation;
                        ld.shadowAtten   = (receiveUrpShadows > 0.5) ? addLight.shadowAttenuation : 1.0;
                        ld.isValid       = 1.0;
                        break;
                    }
                }
            #endif
            // Fallback to main light direction if no character light exists yet so mesh is never pitch black
            if (ld.isValid < 0.5)
            {
                ld.directionWS   = PA_SafeNormalize(mainLight.direction, float3(0.0, 1.0, 0.0));
                ld.color         = max(0.0, mainLight.color);
                ld.distanceAtten = mainLight.distanceAttenuation;
                ld.shadowAtten   = 1.0;
                ld.isValid       = 1.0;
            }
        }
    #else
        ld.directionWS   = PA_SafeNormalize(mainLight.direction, float3(0.0, 1.0, 0.0));
        ld.color         = max(0.0, mainLight.color);
        ld.distanceAtten = mainLight.distanceAttenuation;
        ld.shadowAtten   = (receiveUrpShadows > 0.5) ? mainLight.shadowAttenuation : 1.0;
        ld.isValid       = 1.0;
    #endif

    return ld;
}

#endif // PA_LIGHT_INPUT_INCLUDED
