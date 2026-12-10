#ifndef PA_MASK_DECODER_INCLUDED
#define PA_MASK_DECODER_INCLUDED

#include "PA_Common.hlsl"
#include "PA_RegionWeights.hlsl"

struct PA_DecodedMasks
{
    float3 regionRGB;
    float4 regionWeights; // x=Skin, y=Leather, z=Metal, w=Default(Cloth)
    float  faceWeight;    // #10 Face Normal Bending weight (0 on non-Face roles)
    float3 bangsShadowRGB;// #11 R=Left(-45), G=Front(0), B=Right(+45)
    float  eyeMask;       // #12 Eyes/Brows/Lashes visibility mask
    float  hairBangsMask; // #12 Hair Bangs occluder flag (1=bangs)
};

// SSG_MaskDecoder: Decodes sampled role textures without ever treating implicit alpha=1 as FaceWeight.
PA_DecodedMasks PA_DecodeMasks(
    float  materialRole,
    float  hasRegionMask,
    float3 regionSampleRGB,
    float4 faceCharSampleRGBA,
    float4 faceEffectSampleRGBA,
    float  hasBangsMask,
    float  hairBangsSample)
{
    PA_DecodedMasks m;
    m.regionRGB      = float3(0.0, 0.0, 0.0);
    m.faceWeight     = 0.0;
    m.bangsShadowRGB = float3(0.0, 0.0, 0.0);
    m.eyeMask        = 0.0;
    m.hairBangsMask  = 0.0;

    int role = (int)round(materialRole);

    if (role == PA_ROLE_FACE)
    {
        m.regionRGB      = (hasRegionMask > 0.5) ? saturate(faceCharSampleRGBA.rgb) : float3(1.0, 0.0, 0.0);
        m.faceWeight     = saturate(faceCharSampleRGBA.a);
        m.bangsShadowRGB = saturate(faceEffectSampleRGBA.rgb);
        m.eyeMask        = saturate(faceEffectSampleRGBA.a);
    }
    else if (role == PA_ROLE_HAIR)
    {
        m.regionRGB     = (hasRegionMask > 0.5) ? saturate(regionSampleRGB) : float3(0.0, 0.0, 0.0);
        m.hairBangsMask = (hasBangsMask > 0.5) ? saturate(hairBangsSample) : 0.0;
    }
    else
    {
        // Body, Weapon, Environment
        m.regionRGB = (hasRegionMask > 0.5) ? saturate(regionSampleRGB) : float3(0.0, 0.0, 0.0);
    }

    m.regionWeights = PA_ComputeRegionWeights(m.regionRGB);
    return m;
}

void PA_DecodeMasks_float(
    float MaterialRole,
    float HasRegionMask,
    float3 RegionSampleRGB,
    float4 FaceCharSampleRGBA,
    float4 FaceEffectSampleRGBA,
    float HasBangsMask,
    float HairBangsSample,
    out float4 RegionWeights,
    out float FaceWeight,
    out float3 BangsShadowRGB,
    out float EyeMask,
    out float HairBangsMask)
{
    PA_DecodedMasks d = PA_DecodeMasks(
        MaterialRole, HasRegionMask, RegionSampleRGB,
        FaceCharSampleRGBA, FaceEffectSampleRGBA, HasBangsMask, HairBangsSample);
    RegionWeights  = d.regionWeights;
    FaceWeight     = d.faceWeight;
    BangsShadowRGB = d.bangsShadowRGB;
    EyeMask        = d.eyeMask;
    HairBangsMask  = d.hairBangsMask;
}

#endif // PA_MASK_DECODER_INCLUDED
