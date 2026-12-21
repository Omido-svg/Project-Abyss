#ifndef PA_ENVIRONMENT_PASSES_INCLUDED
#define PA_ENVIRONMENT_PASSES_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

// Reuse existing Project Abyss Core, Lighting, and Outline HLSL modules directly
#include "../04_HLSL_Modules/01_Shared_Core/PA_Common.hlsl"
#include "../04_HLSL_Modules/01_Shared_Core/PA_RegionWeights.hlsl"
#include "../04_HLSL_Modules/01_Shared_Core/PA_MaskDecoder.hlsl"
#include "../04_HLSL_Modules/01_Shared_Core/PA_Normal.hlsl"
#include "../04_HLSL_Modules/01_Shared_Core/PA_DebugView.hlsl"
#include "../04_HLSL_Modules/02_Shared_Lighting/PA_LightInput.hlsl"
#include "../04_HLSL_Modules/02_Shared_Lighting/PA_ToonDiffuse.hlsl"
#include "../04_HLSL_Modules/02_Shared_Lighting/PA_ToonSpecular.hlsl"
#include "../04_HLSL_Modules/03_Shared_Outline/PA_Outline.hlsl"
#include "../04_HLSL_Modules/05_Environment_Only/PA_EnvironmentSurface.hlsl"

float _PA_GlobalDebugMode;

// =========================================================================
// Environment Material Textures (Shared across all passes)
// =========================================================================
TEXTURE2D(_BaseMap);            SAMPLER(sampler_BaseMap);
TEXTURE2D(_BumpMap);            SAMPLER(sampler_BumpMap);
TEXTURE2D(_RoughnessMap);       SAMPLER(sampler_RoughnessMap);
TEXTURE2D(_OcclusionMap);       SAMPLER(sampler_OcclusionMap);
TEXTURE2D(_EmissionMap);        SAMPLER(sampler_EmissionMap);
TEXTURE2D(_DetailAlbedoMap);    SAMPLER(sampler_DetailAlbedoMap);
TEXTURE2D(_RegionMask);         SAMPLER(sampler_RegionMask);
TEXTURE2D(_PA_DiffuseRamp);     SAMPLER(sampler_PA_DiffuseRamp);
TEXTURE2D(_PA_SpecularRamp);    SAMPLER(sampler_PA_SpecularRamp);

// =========================================================================
// SRP Batcher Unified Environment Material CBUFFER
// =========================================================================
CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    float4 _BumpMap_ST;
    float4 _RoughnessMap_ST;
    float4 _EmissionMap_ST;
    float4 _DetailAlbedoMap_ST;

    float4 _BaseColor;
    float  _Cull;
    float  _AlphaClip;
    float  _Cutoff;
    float  _PA_SkipShadowCaster;

    // Multi-UV Routing (0=UV0, 1=UV1, 2=UV2)
    float  _BaseUVSet;
    float  _BumpUVSet;
    float  _RoughnessUVSet;
    float  _EmissionUVSet;

    // Normal & Surface PBR-Toon Inputs
    float  _UseNormalMap;
    float  _BumpScale;
    float  _Metallic;
    float  _Smoothness;
    float  _UseRoughnessMap;
    float  _RoughnessRemapMin;
    float  _RoughnessRemapMax;
    float  _UseOcclusionMap;
    float  _OcclusionStrength;

    // Emission & Unlit Backdrop Support
    float  _UseEmissionMap;
    float4 _EmissionColor;
    float  _EmissionStrength;
    float  _PA_UnlitBlend;

    // Optional Detail Albedo
    float  _UseDetailMap;
    float  _DetailStrength;

    // Role & Optional Region Mask
    float  _PA_MaterialRole;
    float  _PA_HasRegionMask;
    float  _PA_DebugMode;

    // #01 Diffuse Ramp & Indirect
    float  _PA_UseDiffuseRampTex;
    float  _PA_ShadowThreshold;
    float  _PA_ShadowSoftness;
    float4 _PA_LitTint;
    float4 _PA_DefaultShadowTint;
    float  _PA_IndirectStrength;
    float  _PA_IndirectMinFloor;
    float  _PA_ReceiveUrpShadows;

    // #02 & #14 Specular Ramp & Region Specular
    float  _PA_UseSpecularRampTex;
    float  _PA_SpecSoftness;
    float  _PA_EnableRegionShadowTint;
    float  _PA_EnableRegionSpecular;
    float4 _PA_RegionSpecStrength;
    float4 _PA_RegionSpecExponent;
    float4 _PA_RegionSpecThreshold;
    float4 _PA_DefaultSpecColor;

    // Environment Stylized Controls (Vertex Color, World Noise, Height Haze, Rim, Env Reflection)
    float  _PA_VertexColorMode;      // 0=Off, 1=MultiplyBase, 2=MultiplyEmission, 3=UnlitVertexColor
    float  _PA_VertexColorStrength;

    float  _PA_EnableWorldNoise;
    float4 _PA_NoiseScale;
    float  _PA_NoiseStrength;
    float4 _PA_NoiseColorA;
    float4 _PA_NoiseColorB;

    float  _PA_EnableHeightHaze;
    float  _PA_HeightHazeMinY;
    float  _PA_HeightHazeMaxY;
    float  _PA_HeightHazeStrength;
    float4 _PA_HeightHazeColor;

    float  _PA_RimStrength;
    float  _PA_RimPower;
    float4 _PA_RimColor;
    float  _PA_EnvReflectStrength;

    // Optional Lightweight Vegetation Wind & Creek Water Flow
    float  _PA_EnableWind;
    float  _PA_WindSpeed;
    float  _PA_WindAmplitude;
    float  _PA_WindFrequency;

    float  _PA_EnableWaterFlow;
    float4 _PA_WaterFlowSpeed;
    float4 _PA_WaterFresnelColor;

    // Optional Prop Outline (#05~#07)
    float  _PA_EnableOutline;
    float  _PA_OutlineWidth;
    float  _PA_EnableColoredOutline;
    float  _PA_OutlineDarkness;
    float  _PA_OutlineSaturation;
    float  _PA_OutlineMinBrightness;
    float4 _PA_OutlineFallbackColor;
    float  _PA_EnableOutlineCompensation;
    float  _PA_OutlineRefDistance;
    float  _PA_OutlineRefFovTan;
    float4 _PA_OutlineCompensationRange;
    float  _PA_OutlineZOffset;
CBUFFER_END

// =========================================================================
// PASS 1: UNIVERSAL FORWARD (Environment Toon Surface Shading)
// =========================================================================
struct PA_EnvForwardAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 tangentOS  : TANGENT;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    float4 color      : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_EnvForwardVaryings
{
    float4 positionCS  : SV_POSITION;
    float3 positionWS  : TEXCOORD0;
    float3 normalWS    : TEXCOORD1;
    float4 tangentWS   : TEXCOORD2;
    float2 uv0         : TEXCOORD3;
    float2 uv1         : TEXCOORD4;
    float2 uv2         : TEXCOORD5;
    float4 color       : TEXCOORD6;
    float4 shadowCoord : TEXCOORD7;
    float  fogFactor   : TEXCOORD8;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_EnvForwardVaryings PA_EnvForwardVert(PA_EnvForwardAttributes input)
{
    PA_EnvForwardVaryings output = (PA_EnvForwardVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);

    float3 pivotWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
    float3 posOS = PA_ApplyEnvWindOffsetOS(
        input.positionOS.xyz,
        pivotWS,
        _PA_EnableWind,
        _PA_WindSpeed,
        _PA_WindAmplitude,
        _PA_WindFrequency);

    VertexPositionInputs posInputs = GetVertexPositionInputs(posOS);
    VertexNormalInputs   nrmInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

    output.positionCS  = posInputs.positionCS;
    output.positionWS  = posInputs.positionWS;
    output.normalWS    = nrmInputs.normalWS;
    output.tangentWS   = float4(nrmInputs.tangentWS, input.tangentOS.w);
    output.uv0         = input.uv0;
    output.uv1         = input.uv1;
    output.uv2         = input.uv2;
    output.color       = input.color;
    output.shadowCoord = GetShadowCoord(posInputs);
    output.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
    return output;
}

half4 PA_EnvForwardFrag(PA_EnvForwardVaryings input, half facing : VFACE) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);

    // 1. Multi-UV selection
    float2 baseUV  = TRANSFORM_TEX(PA_SelectEnvUV(input.uv0, input.uv1, input.uv2, _BaseUVSet), _BaseMap);
    float2 bumpUV  = TRANSFORM_TEX(PA_SelectEnvUV(input.uv0, input.uv1, input.uv2, _BumpUVSet), _BumpMap);
    float2 roughUV = TRANSFORM_TEX(PA_SelectEnvUV(input.uv0, input.uv1, input.uv2, _RoughnessUVSet), _RoughnessMap);
    float2 emisUV  = TRANSFORM_TEX(PA_SelectEnvUV(input.uv0, input.uv1, input.uv2, _EmissionUVSet), _EmissionMap);

    // 2. BaseColor, AlphaClip, Optional Detail, World Noise & Vertex Color
    float4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV) * _BaseColor;
    if (_AlphaClip > 0.5)
    {
        clip(baseSample.a - _Cutoff);
    }
    float3 albedo = baseSample.rgb;

    if (_UseDetailMap > 0.5 && _DetailStrength > 1e-4)
    {
        float2 detUV = TRANSFORM_TEX(input.uv0, _DetailAlbedoMap);
        float3 detSample = SAMPLE_TEXTURE2D(_DetailAlbedoMap, sampler_DetailAlbedoMap, detUV).rgb;
        albedo *= lerp(float3(1.0, 1.0, 1.0), detSample * 2.0, saturate(_DetailStrength));
    }

    albedo *= PA_EvaluateEnvWorldNoise(
        input.positionWS,
        _PA_NoiseScale.xyz,
        _PA_NoiseStrength,
        _PA_NoiseColorA.rgb,
        _PA_NoiseColorB.rgb,
        _PA_EnableWorldNoise);

    int vcolMode = (int)round(_PA_VertexColorMode);
    if (vcolMode == 1)
    {
        albedo *= lerp(float3(1.0, 1.0, 1.0), input.color.rgb, saturate(_PA_VertexColorStrength));
    }

    // 3. Roughness -> Smoothness & AO
    float smoothness = saturate(_Smoothness);
    if (_UseRoughnessMap > 0.5)
    {
        float rawRough = SAMPLE_TEXTURE2D(_RoughnessMap, sampler_RoughnessMap, roughUV).r;
        float remappedRough = saturate(lerp(_RoughnessRemapMin, _RoughnessRemapMax, rawRough));
        smoothness = saturate(1.0 - remappedRough);
    }

    float occlusion = 1.0;
    if (_UseOcclusionMap > 0.5)
    {
        float aoSample = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, baseUV).r;
        occlusion = lerp(1.0, aoSample, saturate(_OcclusionStrength));
    }

    // 4. Normal Resolution (flip for backfaces when double-sided)
    float3 nWS_raw = PA_SafeNormalize(input.normalWS * (facing < 0.0 ? -1.0 : 1.0), float3(0.0, 1.0, 0.0));
    float3 tWS_raw = PA_SafeNormalize(input.tangentWS.xyz, float3(1.0, 0.0, 0.0));
    float3 bWS_raw = PA_SafeNormalize(cross(nWS_raw, tWS_raw) * input.tangentWS.w, float3(0.0, 0.0, 1.0));
    float3 normalTS = float3(0.0, 0.0, 1.0);
    if (_UseNormalMap > 0.5)
    {
        if (_PA_EnableWaterFlow > 0.5)
        {
            normalTS = PA_SampleWaterDualNormalTS(
                TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap),
                bumpUV,
                _BumpScale,
                _PA_WaterFlowSpeed);
        }
        else
        {
            normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, bumpUV), _BumpScale);
        }
    }
    float3 geomNormalWS = PA_ResolveNormalWS(nWS_raw, tWS_raw, bWS_raw, _UseNormalMap, normalTS);
    float3 viewDirWS = PA_SafeNormalize(GetWorldSpaceNormalizeViewDir(input.positionWS), float3(0.0, 0.0, 1.0));

    // 5. Optional Region Mask Decoding (reuses existing PA_DecodeMasks)
    float3 regionSample = float3(0.0, 0.0, 0.0);
    if (_PA_HasRegionMask > 0.5)
    {
        regionSample = SAMPLE_TEXTURE2D(_RegionMask, sampler_RegionMask, baseUV).rgb;
    }
    PA_DecodedMasks masks = PA_DecodeMasks(
        _PA_MaterialRole,
        _PA_HasRegionMask,
        regionSample,
        float4(0, 0, 0, 0),
        float4(0, 0, 0, 0),
        0.0,
        0.0);

    // 6. Primary Light (reuses PA_GetPrimaryLight with Character Override disabled)
    PA_LightData mainLD = PA_GetPrimaryLight(
        input.positionWS,
        input.shadowCoord,
        _PA_ReceiveUrpShadows,
        0.0,
        float3(0.0, 1.0, 0.0),
        float3(1.0, 1.0, 1.0));

    // 7. Toon Diffuse (#01) + Metallic Diffuse Response
    float ndotl = dot(geomNormalWS, mainLD.directionWS);
    float diffRamp = PA_EvaluateDiffuseRamp(
        ndotl,
        _PA_ShadowThreshold,
        _PA_ShadowSoftness,
        _PA_UseDiffuseRampTex,
        TEXTURE2D_ARGS(_PA_DiffuseRamp, sampler_PA_DiffuseRamp));

    float3 shadowTint = PA_EvaluateRegionShadowTint(
        masks.regionWeights,
        _PA_DefaultShadowTint.rgb,
        _PA_DefaultShadowTint.rgb,
        _PA_DefaultShadowTint.rgb,
        _PA_DefaultShadowTint.rgb,
        _PA_EnableRegionShadowTint);

    float metallic = saturate(_Metallic);
    // Keep stylized metallic surfaces readable in toon lighting (avoid pitch-black metals without IBL)
    float3 diffuseAlbedo = albedo * lerp(1.0, 0.42, metallic);

    float lightAtten = mainLD.distanceAtten * mainLD.shadowAtten;
    float3 directDiffuse = PA_EvaluateToonDiffuse(
        diffuseAlbedo,
        mainLD.color,
        lightAtten,
        diffRamp,
        _PA_LitTint.rgb,
        shadowTint,
        0.0,
        float3(1.0, 1.0, 1.0),
        0.0) * occlusion;

    // 8. Toon Specular (#02) modulated by Metallic & Smoothness
    PA_RegionSpecParams specParams = PA_EvaluateRegionSpecular(
        masks.regionWeights,
        _PA_RegionSpecStrength,
        _PA_RegionSpecExponent,
        _PA_RegionSpecThreshold,
        _PA_DefaultSpecColor.rgb,
        _PA_DefaultSpecColor.rgb,
        _PA_DefaultSpecColor.rgb,
        _PA_DefaultSpecColor.rgb,
        _PA_EnableRegionSpecular);

    // Scale exponent and strength cleanly with Smoothness & Metallic
    float smoothFactor = lerp(0.18, 1.45, smoothness * smoothness);
    specParams.strength *= smoothFactor * lerp(1.0, 2.2, metallic);
    specParams.exponent = max(4.0, specParams.exponent * lerp(0.35, 2.5, smoothness));
    specParams.color = lerp(specParams.color, max(specParams.color * 0.35, albedo * 1.35), metallic);

    float3 directSpec = PA_EvaluateToonSpecular(
        geomNormalWS,
        mainLD.directionWS,
        viewDirWS,
        mainLD.color,
        lightAtten,
        diffRamp,
        0.0,
        0.0,
        specParams,
        _PA_SpecSoftness,
        _PA_UseSpecularRampTex,
        TEXTURE2D_ARGS(_PA_SpecularRamp, sampler_PA_SpecularRamp)) * occlusion;

    // 9. Additional Lights (URP Forward / Forward+ for Stage 2 Gas Sconces & Stage 3 Rotunda Spots)
    #if defined(_ADDITIONAL_LIGHTS)
    {
        InputData inputData = (InputData)0;
        inputData.positionWS = input.positionWS;
        inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
        uint pixelLightCount = GetAdditionalLightsCount();
        #if defined(_LIGHT_LAYERS)
            uint meshRenderingLayers = GetMeshRenderingLayer();
        #endif

        LIGHT_LOOP_BEGIN(pixelLightCount)
            Light addLight = GetAdditionalLight(lightIndex, input.positionWS);
            #if defined(_LIGHT_LAYERS)
            if (IsMatchingLightLayer(addLight.layerMask, meshRenderingLayers))
            #endif
            {
                float addNdotL = dot(geomNormalWS, addLight.direction);
                float addRamp = PA_EvaluateDiffuseRamp(
                    addNdotL,
                    _PA_ShadowThreshold,
                    _PA_ShadowSoftness,
                    _PA_UseDiffuseRampTex,
                    TEXTURE2D_ARGS(_PA_DiffuseRamp, sampler_PA_DiffuseRamp));
                float addAtten = addLight.distanceAttenuation * ((_PA_ReceiveUrpShadows > 0.5) ? addLight.shadowAttenuation : 1.0);
                directDiffuse += diffuseAlbedo * addLight.color * (addRamp * addAtten * 0.72) * occlusion;

                if (specParams.strength > 1e-4)
                {
                    float3 addSpec = PA_EvaluateToonSpecular(
                        geomNormalWS,
                        addLight.direction,
                        viewDirWS,
                        addLight.color,
                        addAtten,
                        addRamp,
                        0.0,
                        0.0,
                        specParams,
                        _PA_SpecSoftness,
                        _PA_UseSpecularRampTex,
                        TEXTURE2D_ARGS(_PA_SpecularRamp, sampler_PA_SpecularRamp));
                    directSpec += addSpec * 0.65 * occlusion;
                }
            }
        LIGHT_LOOP_END
    }
    #endif

    // 10. Indirect Lighting (SH + subtle stylized Reflection Probe for metals / wet surfaces / water)
    float3 indirect = PA_EvaluateIndirectLighting(diffuseAlbedo, geomNormalWS, _PA_IndirectStrength, _PA_IndirectMinFloor) * occlusion;

    if (_PA_EnvReflectStrength > 1e-4 || _PA_EnableWaterFlow > 0.5)
    {
        float3 reflDir = reflect(-viewDirWS, geomNormalWS);
        float perceptualRoughness = saturate(1.0 - smoothness);
        #if defined(_FORWARD_PLUS)
            float3 envGloss = GlossyEnvironmentReflection(reflDir, input.positionWS, perceptualRoughness, occlusion, GetNormalizedScreenSpaceUV(input.positionCS));
        #else
            float3 envGloss = GlossyEnvironmentReflection(reflDir, perceptualRoughness, occlusion);
        #endif
        float ndotv = saturate(dot(geomNormalWS, viewDirWS));
        float fresnel = pow(1.0 - ndotv, 4.0);
        float reflWeight = lerp(0.04, 1.0, fresnel) * smoothness * max(_PA_EnvReflectStrength, (_PA_EnableWaterFlow > 0.5 ? 0.65 : 0.0));
        float3 reflTint = lerp(float3(1.0, 1.0, 1.0), albedo * 1.25, metallic);
        if (_PA_EnableWaterFlow > 0.5)
        {
            envGloss = lerp(envGloss, _PA_WaterFresnelColor.rgb, 0.45);
        }
        indirect += envGloss * reflTint * reflWeight;
    }

    // 11. Stylized Fresnel / Rim Highlight
    float3 rimRGB = PA_EvaluateEnvFresnelRim(
        geomNormalWS,
        viewDirWS,
        _PA_RimColor.rgb,
        _PA_RimStrength,
        _PA_RimPower,
        smoothness) * occlusion;

    // 12. Emission (Constant, Map, or VertexColor * Map for Stage 2 Massif)
    float3 emissionRGB = _EmissionColor.rgb * _EmissionStrength;
    if (_UseEmissionMap > 0.5)
    {
        float3 emisSample = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, emisUV).rgb;
        emissionRGB *= emisSample;
    }
    if (vcolMode == 2)
    {
        emissionRGB *= lerp(float3(1.0, 1.0, 1.0), input.color.rgb, saturate(_PA_VertexColorStrength));
    }

    // 13. Combine Lit vs Unlit/VertexColor Backdrop
    float3 litRGB = directDiffuse + directSpec + indirect + rimRGB + emissionRGB;
    float3 unlitRGB = (vcolMode == 3)
        ? (input.color.rgb * _BaseColor.rgb + emissionRGB)
        : (albedo + emissionRGB);
    float3 finalRGB = lerp(litRGB, unlitRGB, saturate(_PA_UnlitBlend));

    // 14. Optional Height-Based Valley Haze
    finalRGB = PA_ApplyEnvHeightHaze(
        finalRGB,
        input.positionWS.y,
        _PA_HeightHazeMinY,
        _PA_HeightHazeMaxY,
        _PA_HeightHazeStrength,
        _PA_HeightHazeColor.rgb,
        _PA_EnableHeightHaze);

    // 15. Surface Debug View Override (reuses PA_TryEvaluateSurfaceDebug)
    float activeDebug = (_PA_GlobalDebugMode > 0.5) ? _PA_GlobalDebugMode : _PA_DebugMode;
    if (activeDebug > 0.5)
    {
        float3 dbgCol;
        if (PA_TryEvaluateSurfaceDebug(
            activeDebug,
            albedo,
            masks.regionRGB,
            masks.regionWeights,
            0.0,
            0.0,
            float3(0, 0, 0),
            0.0,
            1.0,
            float3(0, 1, 0),
            geomNormalWS,
            geomNormalWS,
            diffRamp,
            directSpec,
            0.0,
            0.0,
            dbgCol))
        {
            return half4(dbgCol, 1.0);
        }
    }

    finalRGB = MixFog(finalRGB, input.fogFactor);
    return half4(finalRGB, baseSample.a);
}

// =========================================================================
// PASS 2: PA_Outline (Optional Stylized Prop Outline — reuses PA_Outline.hlsl)
// =========================================================================
struct PA_EnvOutlineAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_EnvOutlineVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uvBase     : TEXCOORD0;
    float  fogFactor  : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_EnvOutlineVaryings PA_EnvOutlineVert(PA_EnvOutlineAttributes input)
{
    PA_EnvOutlineVaryings o = (PA_EnvOutlineVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);

    o.uvBase = TRANSFORM_TEX(PA_SelectEnvUV(input.uv0, input.uv1, input.uv2, _BaseUVSet), _BaseMap);
    if (_PA_EnableOutline < 0.5 || _PA_OutlineWidth <= 1e-6)
    {
        o.positionCS = float4(0.0, 0.0, 0.0, 0.0);
        return o;
    }

    float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
    float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
    float  viewDepth = abs(TransformWorldToView(posWS).z);

    float compScale = PA_ComputeOutlineCompensation(
        viewDepth,
        _PA_OutlineRefDistance,
        _PA_OutlineRefFovTan,
        _PA_OutlineCompensationRange.xy,
        _PA_EnableOutlineCompensation);

    o.positionCS = PA_ExpandOutlinePositionCS(
        posWS,
        nrmWS,
        _PA_OutlineWidth,
        compScale,
        1.0,
        _PA_OutlineZOffset);
    o.fogFactor = ComputeFogFactor(o.positionCS.z);
    return o;
}

half4 PA_EnvOutlineFrag(PA_EnvOutlineVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    float4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uvBase) * _BaseColor;
    if (_AlphaClip > 0.5)
    {
        clip(baseSample.a - _Cutoff);
    }

    float3 outlineRGB = PA_ComputeOutlineColor(
        baseSample.rgb,
        _PA_OutlineFallbackColor.rgb,
        _PA_OutlineDarkness,
        _PA_OutlineSaturation,
        _PA_OutlineMinBrightness,
        _PA_EnableColoredOutline);

    outlineRGB = MixFog(outlineRGB, input.fogFactor);
    return half4(outlineRGB, 1.0);
}

// =========================================================================
// PASS 3: ShadowCaster (Supports AlphaClip, Wind, and SkipShadowCaster for Skylight Glass)
// =========================================================================
float3 _LightDirection;
float3 _LightPosition;

struct PA_EnvShadowAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_EnvShadowVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uvBase     : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_EnvShadowVaryings PA_EnvShadowCasterVert(PA_EnvShadowAttributes input)
{
    PA_EnvShadowVaryings o = (PA_EnvShadowVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);

    if (_PA_SkipShadowCaster > 0.5)
    {
        o.positionCS = float4(0.0, 0.0, 0.0, 0.0);
        return o;
    }

    float3 pivotWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
    float3 posOS = PA_ApplyEnvWindOffsetOS(
        input.positionOS.xyz,
        pivotWS,
        _PA_EnableWind,
        _PA_WindSpeed,
        _PA_WindAmplitude,
        _PA_WindFrequency);

    float3 posWS = TransformObjectToWorld(posOS);
    float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);

    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
        float3 lightDirWS = normalize(_LightPosition - posWS);
    #else
        float3 lightDirWS = _LightDirection;
    #endif

    float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, lightDirWS));
    #if UNITY_REVERSED_Z
        posCS.z = min(posCS.z, UNITY_NEAR_CLIP_VALUE);
    #else
        posCS.z = max(posCS.z, UNITY_NEAR_CLIP_VALUE);
    #endif

    o.positionCS = posCS;
    o.uvBase = TRANSFORM_TEX(PA_SelectEnvUV(input.uv0, input.uv1, input.uv2, _BaseUVSet), _BaseMap);
    return o;
}

half4 PA_EnvShadowCasterFrag(PA_EnvShadowVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    if (_AlphaClip > 0.5)
    {
        float alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uvBase).a * _BaseColor.a;
        clip(alpha - _Cutoff);
    }
    return 0;
}

// =========================================================================
// PASS 4: DepthOnly
// =========================================================================
struct PA_EnvDepthAttributes
{
    float4 positionOS : POSITION;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_EnvDepthVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uvBase     : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_EnvDepthVaryings PA_EnvDepthOnlyVert(PA_EnvDepthAttributes input)
{
    PA_EnvDepthVaryings o = (PA_EnvDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);

    float3 pivotWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
    float3 posOS = PA_ApplyEnvWindOffsetOS(
        input.positionOS.xyz,
        pivotWS,
        _PA_EnableWind,
        _PA_WindSpeed,
        _PA_WindAmplitude,
        _PA_WindFrequency);

    o.positionCS = TransformObjectToHClip(posOS);
    o.uvBase = TRANSFORM_TEX(PA_SelectEnvUV(input.uv0, input.uv1, input.uv2, _BaseUVSet), _BaseMap);
    return o;
}

half PA_EnvDepthOnlyFrag(PA_EnvDepthVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    if (_AlphaClip > 0.5)
    {
        float alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uvBase).a * _BaseColor.a;
        clip(alpha - _Cutoff);
    }
    return input.positionCS.z;
}

// =========================================================================
// PASS 5: DepthNormals (URP SSAO & Screen-space depth/normal consumers)
// =========================================================================
struct PA_EnvDepthNormalsAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_EnvDepthNormalsVaryings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS   : TEXCOORD0;
    float2 uvBase     : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_EnvDepthNormalsVaryings PA_EnvDepthNormalsVert(PA_EnvDepthNormalsAttributes input)
{
    PA_EnvDepthNormalsVaryings o = (PA_EnvDepthNormalsVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);

    float3 pivotWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
    float3 posOS = PA_ApplyEnvWindOffsetOS(
        input.positionOS.xyz,
        pivotWS,
        _PA_EnableWind,
        _PA_WindSpeed,
        _PA_WindAmplitude,
        _PA_WindFrequency);

    o.positionCS = TransformObjectToHClip(posOS);
    o.normalWS   = TransformObjectToWorldNormal(input.normalOS);
    o.uvBase     = TRANSFORM_TEX(PA_SelectEnvUV(input.uv0, input.uv1, input.uv2, _BaseUVSet), _BaseMap);
    return o;
}

half4 PA_EnvDepthNormalsFrag(PA_EnvDepthNormalsVaryings input, half facing : VFACE) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    if (_AlphaClip > 0.5)
    {
        float alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uvBase).a * _BaseColor.a;
        clip(alpha - _Cutoff);
    }
    float3 nWS = PA_SafeNormalize(input.normalWS * (facing < 0.0 ? -1.0 : 1.0), float3(0.0, 1.0, 0.0));
    return half4(NormalizeNormalPerPixel(nWS), 0.0);
}

#endif // PA_ENVIRONMENT_PASSES_INCLUDED
