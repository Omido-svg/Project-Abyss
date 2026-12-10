#ifndef PA_REGION_WEIGHTS_INCLUDED
#define PA_REGION_WEIGHTS_INCLUDED

// SSG_RegionWeights: Normalize Region RGB -> float4(Skin, Leather, Metal, Default/Cloth)
// Guarantees sum == 1.0 even under texture quantization or BC compression error.
float4 PA_ComputeRegionWeights(float3 regionRGB)
{
    float3 r = saturate(regionRGB);
    r /= max(1.0, r.x + r.y + r.z);
    float defaultWeight = saturate(1.0 - r.x - r.y - r.z);
    return float4(r.x, r.y, r.z, defaultWeight);
}

void PA_ComputeRegionWeights_float(float3 RegionRGB, out float4 RegionWeights)
{
    RegionWeights = PA_ComputeRegionWeights(RegionRGB);
}

#endif // PA_REGION_WEIGHTS_INCLUDED
