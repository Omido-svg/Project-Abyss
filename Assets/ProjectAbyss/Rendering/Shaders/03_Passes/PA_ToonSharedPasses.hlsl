#ifndef PA_TOON_SHARED_PASSES_INCLUDED
#define PA_TOON_SHARED_PASSES_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

#include "../04_HLSL_Modules/01_Shared_Core/PA_Common.hlsl"
#include "../04_HLSL_Modules/01_Shared_Core/PA_RegionWeights.hlsl"
#include "../04_HLSL_Modules/01_Shared_Core/PA_MaskDecoder.hlsl"
#include "../04_HLSL_Modules/01_Shared_Core/PA_Normal.hlsl"
#include "../04_HLSL_Modules/01_Shared_Core/PA_DebugView.hlsl"
#include "../04_HLSL_Modules/02_Shared_Lighting/PA_LightInput.hlsl"
#include "../04_HLSL_Modules/02_Shared_Lighting/PA_EnvironmentShadow.hlsl"
#include "../04_HLSL_Modules/02_Shared_Lighting/PA_ToonDiffuse.hlsl"
#include "../04_HLSL_Modules/02_Shared_Lighting/PA_ToonSpecular.hlsl"
#include "../04_HLSL_Modules/04_Character_Only/PA_Face.hlsl"
#include "../04_HLSL_Modules/04_Character_Only/PA_BangsShadow.hlsl"
#include "../04_HLSL_Modules/04_Character_Only/PA_EyeVisibility.hlsl"
#include "../04_HLSL_Modules/04_Character_Only/PA_Hair.hlsl"
#include "../04_HLSL_Modules/03_Shared_Outline/PA_Outline.hlsl"

// =========================================================================
// Global Resources bound by URP RenderGraph Renderer Features & C# Runtime
// =========================================================================
TEXTURE2D(_PA_CharBufferTex);
SAMPLER(sampler_PA_CharBufferTex);
TEXTURE2D(_PA_CharDepthTex);
SAMPLER(sampler_PA_CharDepthTex);

float _PA_GlobalDebugMode;

// =========================================================================
// Material Textures (All Passes share identical bindings)
// =========================================================================
TEXTURE2D(_BaseMap);             SAMPLER(sampler_BaseMap);
TEXTURE2D(_BumpMap);             SAMPLER(sampler_BumpMap);
TEXTURE2D(_RegionMask);          SAMPLER(sampler_RegionMask);
TEXTURE2D(_FaceCharacterMask);   SAMPLER(sampler_FaceCharacterMask);
TEXTURE2D(_FaceEffectMask);      SAMPLER(sampler_FaceEffectMask);
TEXTURE2D(_PA_DiffuseRamp);      SAMPLER(sampler_PA_DiffuseRamp);
TEXTURE2D(_PA_SpecularRamp);     SAMPLER(sampler_PA_SpecularRamp);
TEXTURE2D(_PA_HairBangsMask);    SAMPLER(sampler_PA_HairBangsMask);
TEXTURE2D(_PA_HairAnisoShift);   SAMPLER(sampler_PA_HairAnisoShift);
TEXTURE2D(_PA_HairAngelRing);    SAMPLER(sampler_PA_HairAngelRing);
TEXTURE2D(_PA_HairStrandWidthMap); SAMPLER(sampler_PA_HairStrandWidthMap);

// =========================================================================
// SRP Batcher Unified Material CBUFFER
// =========================================================================
CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    float4 _BaseColor;
    float  _Cutoff;
    float  _AlphaClip;
    float  _UseNormalMap;
    float  _BumpScale;

    // Role & Data Validity
    float  _PA_MaterialRole;
    float  _PA_HasRegionMask;
    float  _PA_HasHairWidth;
    float  _PA_UseHairWidthTexFallback;
    float  _PA_HasBangsMask;
    float  _PA_DebugMode;

    // #01 Diffuse Ramp & Indirect
    float  _PA_UseDiffuseRampTex;
    float  _PA_ShadowThreshold;
    float  _PA_ShadowSoftness;
    float4 _PA_LitTint;
    float  _PA_IndirectStrength;
    float  _PA_IndirectMinFloor;
    float  _PA_ReceiveUrpShadows;

    // #02 Specular Ramp
    float  _PA_UseSpecularRampTex;
    float  _PA_SpecSoftness;

    // #03 Character-Only Key Light (can be overridden via MPB)
    float  _PA_UseCharLightOverride;
    float4 _PA_CharLightDirWS;
    float4 _PA_CharLightColor;

    // #04 Environment Shadow Reception (updated per-character via MPB)
    float  _PA_EnableEnvShadow;
    float  _PA_EnvironmentShadowStrength;
    float4 _PA_ShadowStates;
    float4 _PA_ShadowSampleHeights;

    // #13 Region Shadow Tints
    float  _PA_EnableRegionShadowTint;
    float4 _PA_SkinShadowTint;
    float4 _PA_LeatherShadowTint;
    float4 _PA_MetalShadowTint;
    float4 _PA_DefaultShadowTint;

    // #14 Region Specular Parameters
    float  _PA_EnableRegionSpecular;
    float4 _PA_RegionSpecStrength;   // x=Skin, y=Leather, z=Metal, w=Default
    float4 _PA_RegionSpecExponent;
    float4 _PA_RegionSpecThreshold;
    float4 _PA_SkinSpecColor;
    float4 _PA_LeatherSpecColor;
    float4 _PA_MetalSpecColor;
    float4 _PA_DefaultSpecColor;

    // #10 Face Normal Bending & #11 Bangs Shadow (Head vectors via MPB)
    float  _PA_EnableFaceNormalBend;
    float  _PA_FaceBendStrength;
    float  _PA_EnableBangsShadow;
    float  _PA_BangsShadowStrength;
    float  _PA_BangsAzimuthSign;
    float4 _PA_BangsShadowTint;
    float4 _PA_HeadForwardWS;
    float4 _PA_HeadRightWS;
    float4 _PA_HeadUpWS;

    // #12 Eyes Through Bangs
    float  _PA_EnableEyeOverlay;
    float  _PA_EyeOverlayOpacity;
    float  _PA_EyeMinDepthGap;
    float  _PA_EyeMaxDepthGap;

    // #15 Hair Angel Ring / Anisotropic Specular
    float  _PA_HairSpecMode;         // 0=Off, 1=Anisotropic(A), 2=UV2 AngelRing(B)
    float  _PA_HairSpecStrength;
    float  _PA_HairSpecExponent;
    float  _PA_HairSpecThreshold;
    float  _PA_HairSpecSoftness;
    float  _PA_HairShiftStrength;
    float  _PA_HairShiftBias;
    float4 _PA_HairSpecColorPrimary;
    float4 _PA_HairSpecColorSecondary;
    float  _PA_AngelRingVOffset;
    float  _PA_AngelRingVScale;

    // #05~#08 Outline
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
    float4 _PA_OutlineCompensationRange; // x=min, y=max
    float  _PA_EnableHairStrandWidth;
    float  _PA_HairWidthMin;
    float  _PA_OutlineZOffset;

    // Character Identity (updated per-character via MPB)
    float  _PA_CharacterID;

    // Emission (optional future combat hit/skill flash hook)
    float4 _EmissionColor;
CBUFFER_END

// =========================================================================
// Helper: Sample Hair Strand Width (Vertex Color G primary, texture fallback)
// =========================================================================
float PA_SampleHairWidth(float vertexColorG, float2 uv0)
{
    if (_PA_UseHairWidthTexFallback > 0.5)
    {
        return SAMPLE_TEXTURE2D_LOD(_PA_HairStrandWidthMap, sampler_PA_HairStrandWidthMap, uv0, 0).g;
    }
    return vertexColorG;
}

// =========================================================================
// PASS 1: UNIVERSAL FORWARD (Main Toon Surface Shading)
// =========================================================================
struct PA_ForwardAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 tangentOS  : TANGENT;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float4 color      : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_ForwardVaryings
{
    float4 positionCS  : SV_POSITION;
    float3 positionWS  : TEXCOORD0;
    float3 normalWS    : TEXCOORD1;
    float4 tangentWS   : TEXCOORD2;
    float2 uv0         : TEXCOORD3;
    float2 uv1         : TEXCOORD4;
    float4 color       : TEXCOORD5;
    float4 shadowCoord : TEXCOORD6;
    float  fogFactor   : TEXCOORD7;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_ForwardVaryings PA_ForwardVert(PA_ForwardAttributes input)
{
    PA_ForwardVaryings output = (PA_ForwardVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);

    VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs   nrmInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

    output.positionCS  = posInputs.positionCS;
    output.positionWS  = posInputs.positionWS;
    output.normalWS    = nrmInputs.normalWS;
    output.tangentWS   = float4(nrmInputs.tangentWS, input.tangentOS.w);
    output.uv0         = TRANSFORM_TEX(input.uv0, _BaseMap);
    output.uv1         = input.uv1;
    output.color       = input.color;
    output.shadowCoord = GetShadowCoord(posInputs);
    output.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
    return output;
}

half4 PA_ForwardFrag(PA_ForwardVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);

    // 1. Surface BaseColor & Alpha Clip
    float4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0) * _BaseColor;
    if (_AlphaClip > 0.5)
    {
        clip(baseSample.a - _Cutoff);
    }
    float3 albedo = baseSample.rgb;

    // 2. Normal Resolution (Mesh Normal + optional Normal Map)
    float3 nWS_raw = PA_SafeNormalize(input.normalWS, float3(0.0, 1.0, 0.0));
    float3 tWS_raw = PA_SafeNormalize(input.tangentWS.xyz, float3(1.0, 0.0, 0.0));
    float3 bWS_raw = PA_SafeNormalize(cross(nWS_raw, tWS_raw) * input.tangentWS.w, float3(0.0, 0.0, 1.0));
    float3 normalTS = float3(0.0, 0.0, 1.0);
    if (_UseNormalMap > 0.5)
    {
        normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv0), _BumpScale);
    }
    float3 geomNormalWS = PA_ResolveNormalWS(nWS_raw, tWS_raw, bWS_raw, _UseNormalMap, normalTS);

    // 3. Role-Aware Mask Decoding (each texture sampled at most once)
    int role = (int)round(_PA_MaterialRole);
    float3 regionSample = float3(0.0, 0.0, 0.0);
    float4 faceCharSample = float4(0.0, 0.0, 0.0, 0.0);
    float4 faceEffectSample = float4(0.0, 0.0, 0.0, 0.0);
    float  hairBangsSample = 0.0;

    #if !defined(PA_SHADER_ENVIRONMENT)
        if (role == PA_ROLE_FACE)
        {
            faceCharSample   = SAMPLE_TEXTURE2D(_FaceCharacterMask, sampler_FaceCharacterMask, input.uv0);
            faceEffectSample = SAMPLE_TEXTURE2D(_FaceEffectMask, sampler_FaceEffectMask, input.uv0);
        }
        else
        {
            if (_PA_HasRegionMask > 0.5)
                regionSample = SAMPLE_TEXTURE2D(_RegionMask, sampler_RegionMask, input.uv0).rgb;
            if (role == PA_ROLE_HAIR && _PA_HasBangsMask > 0.5)
                hairBangsSample = SAMPLE_TEXTURE2D(_PA_HairBangsMask, sampler_PA_HairBangsMask, input.uv0).r;
        }
    #else
        if (_PA_HasRegionMask > 0.5)
            regionSample = SAMPLE_TEXTURE2D(_RegionMask, sampler_RegionMask, input.uv0).rgb;
    #endif

    PA_DecodedMasks masks = PA_DecodeMasks(
        _PA_MaterialRole,
        _PA_HasRegionMask,
        regionSample,
        faceCharSample,
        faceEffectSample,
        _PA_HasBangsMask,
        hairBangsSample);

    // 4. Primary Light Input (#03 Character-Only Light or URP Main/Additional Light)
    PA_LightData mainLD = PA_GetPrimaryLight(
        input.positionWS,
        input.shadowCoord,
        _PA_ReceiveUrpShadows,
        _PA_UseCharLightOverride,
        _PA_CharLightDirWS.xyz,
        _PA_CharLightColor.rgb);

    float3 viewDirWS = PA_SafeNormalize(GetWorldSpaceNormalizeViewDir(input.positionWS), float3(0.0, 0.0, 1.0));
    float3 headFwdWS = PA_SafeNormalize(_PA_HeadForwardWS.xyz, float3(0.0, 0.0, 1.0));
    float3 headRgtWS = PA_SafeNormalize(_PA_HeadRightWS.xyz, float3(1.0, 0.0, 0.0));
    float3 headUpWS  = PA_SafeNormalize(_PA_HeadUpWS.xyz, float3(0.0, 1.0, 0.0));

    // 5. #10 Face Normal Bending (Diffuse Normal ONLY — preserves geomNormalWS for specular/rim)
    float3 diffuseNormalWS = geomNormalWS;
    #if !defined(PA_SHADER_LITE) && !defined(PA_SHADER_ENVIRONMENT)
        if (role == PA_ROLE_FACE)
        {
            diffuseNormalWS = PA_ApplyFaceNormalBending(
                geomNormalWS,
                headFwdWS,
                masks.faceWeight,
                _PA_FaceBendStrength,
                _PA_EnableFaceNormalBend);
        }
    #endif

    // 6. #01 Diffuse Ramp
    float ndotl = dot(diffuseNormalWS, mainLD.directionWS);
    float diffRamp = PA_EvaluateDiffuseRamp(
        ndotl,
        _PA_ShadowThreshold,
        _PA_ShadowSoftness,
        _PA_UseDiffuseRampTex,
        TEXTURE2D_ARGS(_PA_DiffuseRamp, sampler_PA_DiffuseRamp));

    // 7. #04 Environment Shadow Reception (4-Height Raycast Probe)
    float envOcc = 0.0;
    #if !defined(PA_SHADER_ENVIRONMENT)
        envOcc = PA_EvaluateEnvironmentShadow(
            input.positionWS.y,
            _PA_ShadowStates,
            _PA_ShadowSampleHeights,
            _PA_EnableEnvShadow,
            _PA_EnvironmentShadowStrength);
    #endif

    // 8. #11 Bangs Shadow (Face Only)
    float bangsShadow = 0.0;
    #if !defined(PA_SHADER_LITE) && !defined(PA_SHADER_ENVIRONMENT)
        if (role == PA_ROLE_FACE)
        {
            bangsShadow = PA_EvaluateBangsShadow(
                masks.bangsShadowRGB,
                masks.faceWeight,
                mainLD.directionWS,
                headFwdWS,
                headRgtWS,
                _PA_BangsAzimuthSign,
                _PA_BangsShadowStrength,
                _PA_EnableBangsShadow);
        }
    #endif

    // 9. #13 Region Shadow Tint & Direct Diffuse Composite
    float3 shadowTint = PA_EvaluateRegionShadowTint(
        masks.regionWeights,
        _PA_SkinShadowTint.rgb,
        _PA_LeatherShadowTint.rgb,
        _PA_MetalShadowTint.rgb,
        _PA_DefaultShadowTint.rgb,
        _PA_EnableRegionShadowTint);

    float lightAtten = mainLD.distanceAtten * mainLD.shadowAtten;
    float3 directDiffuse = PA_EvaluateToonDiffuse(
        albedo,
        mainLD.color,
        lightAtten,
        diffRamp,
        _PA_LitTint.rgb,
        shadowTint,
        bangsShadow,
        _PA_BangsShadowTint.rgb,
        envOcc);

    // 10. #02 & #14 Region Specular + #15 Hair Angel Ring / Anisotropic Specular
    PA_RegionSpecParams specParams = PA_EvaluateRegionSpecular(
        masks.regionWeights,
        _PA_RegionSpecStrength,
        _PA_RegionSpecExponent,
        _PA_RegionSpecThreshold,
        _PA_SkinSpecColor.rgb,
        _PA_LeatherSpecColor.rgb,
        _PA_MetalSpecColor.rgb,
        _PA_DefaultSpecColor.rgb,
        _PA_EnableRegionSpecular);

    float3 directSpec = PA_EvaluateToonSpecular(
        geomNormalWS,
        mainLD.directionWS,
        viewDirWS,
        mainLD.color,
        lightAtten,
        diffRamp,
        envOcc,
        bangsShadow,
        specParams,
        _PA_SpecSoftness,
        _PA_UseSpecularRampTex,
        TEXTURE2D_ARGS(_PA_SpecularRamp, sampler_PA_SpecularRamp));

    float3 hairFlowWS = float3(0.0, 1.0, 0.0);
    #if !defined(PA_SHADER_LITE) && !defined(PA_SHADER_ENVIRONMENT)
        if (role == PA_ROLE_HAIR)
        {
            hairFlowWS = PA_ComputeHairFlowDirection(geomNormalWS, headUpWS, headFwdWS);
            float3 hairSpec = PA_EvaluateHairHighlight(
                geomNormalWS,
                headUpWS,
                headFwdWS,
                mainLD.directionWS,
                viewDirWS,
                mainLD.color,
                diffRamp,
                envOcc,
                input.uv1,
                masks.regionWeights.z,
                _PA_HairSpecMode,
                _PA_HairSpecStrength,
                _PA_HairSpecExponent,
                _PA_HairSpecThreshold,
                _PA_HairSpecSoftness,
                _PA_HairShiftStrength,
                _PA_HairShiftBias,
                _PA_HairSpecColorPrimary.rgb,
                _PA_HairSpecColorSecondary.rgb,
                _PA_AngelRingVOffset,
                _PA_AngelRingVScale,
                TEXTURE2D_ARGS(_PA_HairAnisoShift, sampler_PA_HairAnisoShift),
                TEXTURE2D_ARGS(_PA_HairAngelRing, sampler_PA_HairAngelRing));
            // On hair strands (non-metal), replace generic specular with dedicated hair specular
            float hairStrandGate = 1.0 - smoothstep(0.35, 0.65, masks.regionWeights.z);
            directSpec = lerp(directSpec, hairSpec, hairStrandGate);
        }
    #endif

    // 11. Additional Lights (Forward / Forward+ URP 17 support)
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
                float addNdotL = dot(diffuseNormalWS, addLight.direction);
                float addRamp = PA_EvaluateDiffuseRamp(
                    addNdotL,
                    _PA_ShadowThreshold,
                    _PA_ShadowSoftness,
                    _PA_UseDiffuseRampTex,
                    TEXTURE2D_ARGS(_PA_DiffuseRamp, sampler_PA_DiffuseRamp));
                float addAtten = addLight.distanceAttenuation * ((_PA_ReceiveUrpShadows > 0.5) ? addLight.shadowAttenuation : 1.0);
                directDiffuse += albedo * addLight.color * (addRamp * addAtten * 0.55);
            }
        LIGHT_LOOP_END
    }
    #endif

    // 12. Indirect Lighting + Optional Emission -> Final Linear HDR Color
    float3 indirect = PA_EvaluateIndirectLighting(albedo, diffuseNormalWS, _PA_IndirectStrength, _PA_IndirectMinFloor);
    float3 finalRGB = directDiffuse + directSpec + indirect + _EmissionColor.rgb;

    // 13. Surface Debug Mode Override (Material-level or Global Debug Selector)
    float activeDebug = (_PA_GlobalDebugMode > 0.5) ? _PA_GlobalDebugMode : _PA_DebugMode;
    if (activeDebug > 0.5)
    {
        float hw = PA_EvaluateHairStrandWidth(
            _PA_MaterialRole,
            PA_SampleHairWidth(input.color.g, input.uv0),
            _PA_HasHairWidth,
            _PA_EnableHairStrandWidth,
            _PA_HairWidthMin);
        float3 dbgCol;
        if (PA_TryEvaluateSurfaceDebug(
            activeDebug,
            albedo,
            masks.regionRGB,
            masks.regionWeights,
            masks.faceWeight,
            masks.eyeMask,
            masks.bangsShadowRGB,
            bangsShadow,
            hw,
            hairFlowWS,
            geomNormalWS,
            diffuseNormalWS,
            diffRamp,
            directSpec,
            envOcc,
            _PA_CharacterID,
            dbgCol))
        {
            return half4(dbgCol, 1.0);
        }
    }

    finalRGB = MixFog(finalRGB, input.fogFactor);
    return half4(finalRGB, baseSample.a);
}

// =========================================================================
// PASS 2: PA_CharacterBuffer (MRT: RT0 = ID/BangsFlag/OctNormal, RT1 = LinearEyeDepth)
// Drawn with ZTest LEqual, ZWrite Off against scene active depth -> ONLY visible pixels!
// =========================================================================
struct PA_CharBufAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_CharBufVaryings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS   : TEXCOORD0;
    float2 uv0        : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_CharBufOutput
{
    half4 idNormal : SV_Target0; // R=encodedID, G=flags (1.0=HairBangs, 0.25=NonBangs), BA=OctNormal
    float depthEye : SV_Target1; // R=LinearEyeDepth (meters)
};

PA_CharBufVaryings PA_CharBufVert(PA_CharBufAttributes input)
{
    PA_CharBufVaryings o = (PA_CharBufVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);
    o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    o.normalWS   = TransformObjectToWorldNormal(input.normalOS);
    o.uv0        = TRANSFORM_TEX(input.uv0, _BaseMap);
    return o;
}

PA_CharBufOutput PA_CharBufFrag(PA_CharBufVaryings input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    if (_AlphaClip > 0.5)
    {
        float alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0).a * _BaseColor.a;
        clip(alpha - _Cutoff);
    }

    int role = (int)round(_PA_MaterialRole);
    float flags = 0.25; // Non-bangs character surface (receives #09 Inner Edge)
    if (role == PA_ROLE_HAIR && _PA_HasBangsMask > 0.5)
    {
        float bangsMask = SAMPLE_TEXTURE2D(_PA_HairBangsMask, sampler_PA_HairBangsMask, input.uv0).r;
        flags = (bangsMask > 0.45) ? 1.0 : 0.25;
    }
    else if (role == PA_ROLE_FACE)
    {
        // Mark front-face region (0.50) so #09 Inner Edge skips nose/lips/cheeks cleanly
        // while keeping #12 Bangs check (> 0.75) completely distinct!
        float faceMask = SAMPLE_TEXTURE2D(_FaceCharacterMask, sampler_FaceCharacterMask, input.uv0).a;
        flags = (faceMask > 0.15) ? 0.50 : 0.25;
    }

    float2 octN = PA_EncodeOctNormal(input.normalWS);
    float eyeDepth = LinearEyeDepth(input.positionCS.z, _ZBufferParams);

    PA_CharBufOutput outData;
    outData.idNormal = half4(PA_EncodeCharacterID(_PA_CharacterID), flags, octN.x, octN.y);
    outData.depthEye = eyeDepth;
    return outData;
}

// =========================================================================
// PASS 3: PA_Outline (#05 Inverted Hull, #06 Colored, #07 Distance/FOV, #08 Hair Width)
// =========================================================================
struct PA_OutlineAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    float4 color      : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_OutlineVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv0        : TEXCOORD0;
    float  fogFactor  : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_OutlineVaryings PA_OutlineVert(PA_OutlineAttributes input)
{
    PA_OutlineVaryings o = (PA_OutlineVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);

    float2 uv0 = TRANSFORM_TEX(input.uv0, _BaseMap);
    o.uv0 = uv0;

    if (_PA_EnableOutline < 0.5 || _PA_OutlineWidth <= 1e-6)
    {
        // Collapse cleanly behind clip plane when disabled
        o.positionCS = float4(0.0, 0.0, 0.0, 0.0);
        return o;
    }

    float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
    float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
    float3 posVS = TransformWorldToView(posWS);
    float  viewDepth = abs(posVS.z);

    float compScale = PA_ComputeOutlineCompensation(
        viewDepth,
        _PA_OutlineRefDistance,
        _PA_OutlineRefFovTan,
        _PA_OutlineCompensationRange.xy,
        _PA_EnableOutlineCompensation);

    float hairWidthSample = PA_SampleHairWidth(input.color.g, uv0);
    float strandScale = PA_EvaluateHairStrandWidth(
        _PA_MaterialRole,
        hairWidthSample,
        _PA_HasHairWidth,
        _PA_EnableHairStrandWidth,
        _PA_HairWidthMin);

    o.positionCS = PA_ExpandOutlinePositionCS(
        posWS,
        nrmWS,
        _PA_OutlineWidth,
        compScale,
        strandScale,
        _PA_OutlineZOffset);
    o.fogFactor = ComputeFogFactor(o.positionCS.z);
    return o;
}

half4 PA_OutlineFrag(PA_OutlineVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    float4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0) * _BaseColor;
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
// PASS 4: PA_EyeOverlay (#12 Eyes Through Bangs — ZTest Greater, ZWrite Off)
// Strictly blends Face eyes ONLY where same-character Hair Bangs occlude them!
// =========================================================================
struct PA_EyeAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_EyeVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    float2 uv0        : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_EyeVaryings PA_EyeOverlayVert(PA_EyeAttributes input)
{
    PA_EyeVaryings o = (PA_EyeVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);

    int role = (int)round(_PA_MaterialRole);
    if (role != PA_ROLE_FACE || _PA_EnableEyeOverlay < 0.5)
    {
        o.positionCS = float4(0.0, 0.0, 0.0, 0.0);
        return o;
    }

    o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
    o.normalWS   = TransformObjectToWorldNormal(input.normalOS);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.uv0        = TRANSFORM_TEX(input.uv0, _BaseMap);
    return o;
}

half4 PA_EyeOverlayFrag(PA_EyeVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);

    float eyeMask = SAMPLE_TEXTURE2D(_FaceEffectMask, sampler_FaceEffectMask, input.uv0).a;
    clip(eyeMask - 0.08);

    // Prevent top-down / steep grazing views from revealing hidden upper eyeball geometry behind eyelids
    float3 nWS = PA_SafeNormalize(input.normalWS, float3(0.0, 0.0, 1.0));
    float3 vWS = PA_SafeNormalize(GetWorldSpaceNormalizeViewDir(input.positionWS), float3(0.0, 0.0, 1.0));
    float viewGate = smoothstep(0.10, 0.42, dot(nWS, vWS));
    clip(viewGate - 0.01);

    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
    float4 charBuf  = SAMPLE_TEXTURE2D(_PA_CharBufferTex, sampler_PA_CharBufferTex, screenUV);
    float  occDepth = SAMPLE_TEXTURE2D(_PA_CharDepthTex,  sampler_PA_CharDepthTex,  screenUV).r;
    float  eyeDepth = LinearEyeDepth(input.positionCS.z, _ZBufferParams);

    float vis = PA_EvaluateEyeVisibility(
        eyeMask,
        _PA_CharacterID,
        eyeDepth,
        charBuf,
        occDepth,
        _PA_EyeMinDepthGap,
        _PA_EyeMaxDepthGap,
        _PA_EyeOverlayOpacity,
        _PA_EnableEyeOverlay);

    float3 eyeBase = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0).rgb * _BaseColor.rgb;

    // Suppress bright white sclera so bangs never look like a punched-out white hole;
    // keep eyebrows, eyelashes, and dark iris softly visible through the hair!
    float eyeLuma = PA_Luminance(eyeBase);
    float scleraAtten = lerp(1.0, 0.14, smoothstep(0.45, 0.78, eyeLuma));

    float finalAlpha = saturate(vis * viewGate * scleraAtten);
    clip(finalAlpha - 0.01);

    PA_LightData ld = PA_GetPrimaryLight(
        input.positionWS,
        float4(0,0,0,0),
        0.0,
        _PA_UseCharLightOverride,
        _PA_CharLightDirWS.xyz,
        _PA_CharLightColor.rgb);
    float3 shadedEye = eyeBase * max(float3(0.40, 0.40, 0.44), ld.color * 0.85);

    return half4(shadedEye, finalAlpha);
}

// =========================================================================
// PASS 5: ShadowCaster (URP 17 Standard Shadow Casting)
// =========================================================================
float3 _LightDirection;
float3 _LightPosition;

struct PA_ShadowAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_ShadowVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv0        : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_ShadowVaryings PA_ShadowCasterVert(PA_ShadowAttributes input)
{
    PA_ShadowVaryings o = (PA_ShadowVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);

    float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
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
    o.uv0 = TRANSFORM_TEX(input.uv0, _BaseMap);
    return o;
}

half4 PA_ShadowCasterFrag(PA_ShadowVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    if (_AlphaClip > 0.5)
    {
        float a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0).a * _BaseColor.a;
        clip(a - _Cutoff);
    }
    return 0;
}

// =========================================================================
// PASS 6: DepthOnly
// =========================================================================
struct PA_DepthAttributes
{
    float4 positionOS : POSITION;
    float2 uv0        : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_DepthVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv0        : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_DepthVaryings PA_DepthOnlyVert(PA_DepthAttributes input)
{
    PA_DepthVaryings o = (PA_DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);
    o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    o.uv0 = TRANSFORM_TEX(input.uv0, _BaseMap);
    return o;
}

half PA_DepthOnlyFrag(PA_DepthVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    if (_AlphaClip > 0.5)
    {
        float a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0).a * _BaseColor.a;
        clip(a - _Cutoff);
    }
    return input.positionCS.z;
}

// =========================================================================
// PASS 7: DepthNormals (URP SSAO & Camera DepthNormals compatibility)
// =========================================================================
struct PA_DepthNormalsAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PA_DepthNormalsVaryings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS   : TEXCOORD0;
    float2 uv0        : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

PA_DepthNormalsVaryings PA_DepthNormalsVert(PA_DepthNormalsAttributes input)
{
    PA_DepthNormalsVaryings o = (PA_DepthNormalsVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);
    o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    o.normalWS   = TransformObjectToWorldNormal(input.normalOS);
    o.uv0        = TRANSFORM_TEX(input.uv0, _BaseMap);
    return o;
}

half4 PA_DepthNormalsFrag(PA_DepthNormalsVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    if (_AlphaClip > 0.5)
    {
        float a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0).a * _BaseColor.a;
        clip(a - _Cutoff);
    }
    float3 nWS = PA_SafeNormalize(input.normalWS, float3(0.0, 1.0, 0.0));
    return half4(nWS, 0.0);
}

#endif // PA_TOON_SHARED_PASSES_INCLUDED
