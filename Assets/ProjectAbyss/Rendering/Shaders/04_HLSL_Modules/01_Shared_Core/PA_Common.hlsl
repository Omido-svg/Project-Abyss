#ifndef PA_COMMON_INCLUDED
#define PA_COMMON_INCLUDED

// Material Role constants
#define PA_ROLE_BODY        0
#define PA_ROLE_FACE        1
#define PA_ROLE_HAIR        2
#define PA_ROLE_WEAPON      3
#define PA_ROLE_ENVIRONMENT 4

// Debug View Mode constants
#define PA_DEBUG_OFF              0
#define PA_DEBUG_BASECOLOR        1
#define PA_DEBUG_REGION_RGB       2
#define PA_DEBUG_REGION_SKIN      3
#define PA_DEBUG_REGION_LEATHER   4
#define PA_DEBUG_REGION_METAL     5
#define PA_DEBUG_REGION_DEFAULT   6
#define PA_DEBUG_FACE_MASK        7
#define PA_DEBUG_EYE_MASK         8
#define PA_DEBUG_BANGS_RGB        9
#define PA_DEBUG_BANGS_INTERP     10
#define PA_DEBUG_HAIR_WIDTH       11
#define PA_DEBUG_HAIR_FLOW        12
#define PA_DEBUG_NORMAL_WS        13
#define PA_DEBUG_FACE_NORMAL_WS   14
#define PA_DEBUG_DIFFUSE_RAMP     15
#define PA_DEBUG_SPECULAR         16
#define PA_DEBUG_ENV_SHADOW       17
#define PA_DEBUG_CHARACTER_ID     18

// Safe vector normalization avoiding NaN on zero-length vectors
float3 PA_SafeNormalize(float3 v, float3 fallbackDir)
{
    float lenSq = dot(v, v);
    if (lenSq > 1e-8)
    {
        return v * rsqrt(lenSq);
    }
    return fallbackDir;
}

void PA_SafeNormalize_float(float3 In, float3 Fallback, out float3 Out)
{
    Out = PA_SafeNormalize(In, Fallback);
}

// Perceptual luminance in Linear space
float PA_Luminance(float3 colorLinear)
{
    return dot(colorLinear, float3(0.2126, 0.7152, 0.0722));
}

// Adjust saturation in Linear space
float3 PA_AdjustSaturation(float3 colorLinear, float saturation)
{
    float luma = PA_Luminance(colorLinear);
    return max(0.0, lerp(float3(luma, luma, luma), colorLinear, saturation));
}

// Octahedral normal encoding [-1,1]^3 -> [0,1]^2 for compact Character Buffer storage
float2 PA_OctWrap(float2 v)
{
    float2 signNotZero = float2(v.x >= 0.0 ? 1.0 : -1.0, v.y >= 0.0 ? 1.0 : -1.0);
    return (1.0 - abs(v.yx)) * signNotZero;
}

float2 PA_EncodeOctNormal(float3 n)
{
    n = PA_SafeNormalize(n, float3(0.0, 0.0, 1.0));
    float denom = abs(n.x) + abs(n.y) + abs(n.z) + 1e-8;
    n /= denom;
    if (n.z < 0.0)
    {
        n.xy = PA_OctWrap(n.xy);
    }
    return n.xy * 0.5 + 0.5;
}

float3 PA_DecodeOctNormal(float2 encoded)
{
    float2 f = encoded * 2.0 - 1.0;
    float3 n = float3(f.x, f.y, 1.0 - abs(f.x) - abs(f.y));
    float t = saturate(-n.z);
    n.x += (n.x >= 0.0) ? -t : t;
    n.y += (n.y >= 0.0) ? -t : t;
    return PA_SafeNormalize(n, float3(0.0, 0.0, 1.0));
}

// Encode / decode 1..255 character ID into UNORM8 R channel (0 = background)
float PA_EncodeCharacterID(float charID)
{
    return saturate(round(charID) / 255.0);
}

float PA_DecodeCharacterID(float encodedR)
{
    return round(saturate(encodedR) * 255.0);
}

#endif // PA_COMMON_INCLUDED
