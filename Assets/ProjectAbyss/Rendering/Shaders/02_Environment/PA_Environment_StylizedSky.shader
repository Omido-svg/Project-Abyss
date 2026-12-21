Shader "ProjectAbyss/Toon/StylizedSky"
{
    Properties
    {
        [Header(Atmosphere Gradient)]
        _ZenithColor ("Zenith Color", Color) = (0.28, 0.37, 0.39, 1)
        _HorizonColor ("Horizon Color", Color) = (0.56, 0.65, 0.65, 1)
        _GroundColor ("Ground / Below Horizon Color", Color) = (0.18, 0.23, 0.24, 1)
        _HorizonExponent ("Horizon Exponent", Range(0.2, 6.0)) = 1.6

        [Header(Stylized Procedural Clouds)]
        _CloudLightColor ("Cloud Lit Color", Color) = (0.94, 0.96, 0.95, 1)
        _CloudShadowColor ("Cloud Shadow Color", Color) = (0.34, 0.43, 0.45, 1)
        _CloudScale ("Cloud Scale", Range(0.5, 10.0)) = 2.6
        _CloudDetail ("Cloud Detail Weight", Range(0.0, 1.0)) = 0.55
        _CloudCoverage ("Cloud Coverage", Range(0.0, 1.0)) = 0.52
        _CloudSoftness ("Cloud Edge Softness", Range(0.02, 0.5)) = 0.22
        _CloudDensity ("Cloud Opacity", Range(0.0, 1.0)) = 0.85
        _CloudDomeCurve ("Cloud Dome Curvature", Range(0.05, 0.8)) = 0.22
        _CloudSpeed ("Cloud Wind Speed (XY)", Vector) = (0.008, 0.004, 0, 0)

        [Header(Cloudbreak and Sun Glow)]
        _CloudbreakDir ("Cloudbreak Direction (XYZ)", Vector) = (0.18, 0.36, 0.91, 0)
        _CloudbreakColor ("Cloudbreak Glow Color", Color) = (1.15, 1.22, 1.18, 1)
        _CloudbreakRadius ("Cloudbreak Size", Range(0.05, 1.2)) = 0.42
        _CloudbreakIntensity ("Cloudbreak Intensity", Range(0.0, 2.5)) = 0.85
        _HorizonMistHeight ("Horizon Mist Blend Height", Range(0.01, 0.4)) = 0.14
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            Name "PA_StylizedSky"

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SkyVert
            #pragma fragment SkyFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../04_HLSL_Modules/01_Shared_Core/PA_Common.hlsl"
            #include "../04_HLSL_Modules/05_Environment_Only/PA_EnvironmentSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ZenithColor;
                float4 _HorizonColor;
                float4 _GroundColor;
                float  _HorizonExponent;

                float4 _CloudLightColor;
                float4 _CloudShadowColor;
                float  _CloudScale;
                float  _CloudDetail;
                float  _CloudCoverage;
                float  _CloudSoftness;
                float  _CloudDensity;
                float  _CloudDomeCurve;
                float4 _CloudSpeed;

                float4 _CloudbreakDir;
                float4 _CloudbreakColor;
                float  _CloudbreakRadius;
                float  _CloudbreakIntensity;
                float  _HorizonMistHeight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS      : TEXCOORD0;
            };

            float SkyFbm(float3 p, float detailWeight)
            {
                float v = 0.0;
                float amp = 0.52;
                v += PA_EnvValueNoise3D(p) * amp;
                p = p * 2.07 + float3(13.1, 7.4, 5.2);
                amp *= 0.52;
                v += PA_EnvValueNoise3D(p) * amp;
                p = p * 2.09 + float3(4.3, 19.7, 11.8);
                amp *= 0.52 * lerp(0.4, 1.0, detailWeight);
                v += PA_EnvValueNoise3D(p) * amp;
                p = p * 2.11 + float3(21.5, 3.8, 9.1);
                amp *= 0.50 * detailWeight;
                v += PA_EnvValueNoise3D(p) * amp;
                return saturate(v);
            }

            Varyings SkyVert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.dirWS = input.positionOS.xyz;
                return o;
            }

            half4 SkyFrag(Varyings input) : SV_Target
            {
                float3 dir = PA_SafeNormalize(input.dirWS, float3(0.0, 1.0, 0.0));
                float up = dir.y;

                // 1. Base Sky Gradient
                float upperT = pow(saturate(up), max(0.15, _HorizonExponent));
                float3 skyCol = lerp(_HorizonColor.rgb, _ZenithColor.rgb, upperT);
                float lowerT = saturate(-up * 4.0);
                skyCol = lerp(skyCol, _GroundColor.rgb, lowerT);

                // 2. Cloudbreak luminous opening (matches Blender Stage 1 Cloudbreak & Stage 2 overcast brightness)
                float3 breakDir = PA_SafeNormalize(_CloudbreakDir.xyz, float3(0.18, 0.36, 0.91));
                float breakCos = saturate(dot(dir, breakDir));
                float breakAngle = acos(clamp(breakCos, -1.0, 1.0));
                float breakGlow = exp(-pow(breakAngle / max(0.05, _CloudbreakRadius), 1.85));

                // 3. Procedural Dome-Projected FBM Clouds
                if (up > -0.05 && _CloudDensity > 1e-4)
                {
                    float denom = max(0.06, up) + _CloudDomeCurve;
                    float2 cloudUV = (dir.xz / denom) * _CloudScale + _Time.y * _CloudSpeed.xy;

                    float nBase = SkyFbm(float3(cloudUV.x, 0.35, cloudUV.y), _CloudDetail);
                    // Secondary warped billow for painterly anime cloud structure
                    float nBillow = SkyFbm(float3(cloudUV.x * 1.45 + nBase * 0.6, 2.7, cloudUV.y * 1.45 - nBase * 0.4), _CloudDetail);

                    // Increase luminous cloud puffs around the cloudbreak opening
                    float cloudSignal = lerp(nBase, nBillow, 0.42) + breakGlow * 0.22;
                    float threshold = 1.0 - _CloudCoverage;
                    float cloudMask = smoothstep(threshold - _CloudSoftness, threshold + _CloudSoftness, cloudSignal);

                    // Stylized 2-tone cloud lighting biased toward cloudbreak direction
                    float lightTerm = saturate(nBillow * 0.65 + breakGlow * 0.75 + up * 0.25);
                    float litStep = smoothstep(0.32, 0.78, lightTerm);
                    float3 cloudCol = lerp(_CloudShadowColor.rgb, _CloudLightColor.rgb, litStep);

                    // Bright backlit rim inside cloudbreak
                    cloudCol += _CloudbreakColor.rgb * (breakGlow * _CloudbreakIntensity * 0.45 * smoothstep(0.15, 0.85, cloudMask));

                    // Fade clouds smoothly into horizon mist so seam with Unity fog is invisible
                    float horizonFade = smoothstep(-0.02, _HorizonMistHeight, up);
                    skyCol = lerp(skyCol, cloudCol, cloudMask * _CloudDensity * horizonFade);
                }

                // 4. Add direct atmospheric glow in cloudbreak opening
                skyCol += _CloudbreakColor.rgb * (breakGlow * breakGlow * _CloudbreakIntensity * 0.35 * smoothstep(-0.05, 0.12, up));

                // Blend very bottom horizon softly into _HorizonColor to match scene Fog seamlessly
                float fogSeam = 1.0 - smoothstep(0.0, _HorizonMistHeight * 0.8, abs(up));
                skyCol = lerp(skyCol, _HorizonColor.rgb, fogSeam * 0.45);

                return half4(skyCol, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
