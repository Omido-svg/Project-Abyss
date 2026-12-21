using UnityEditor;
using UnityEngine;

namespace ProjectAbyss.Rendering.Editor
{
    /// <summary>
    /// Role-aware Material Inspector for ProjectAbyss Toon Shaders (High / Lite / Environment).
    /// Displays only sections relevant to the assigned PA_MaterialRole and warns on missing mask inputs.
    /// </summary>
    public sealed class PA_ToonShaderGUI : ShaderGUI
    {
        private bool foldSurface  = true;
        private bool foldDiffuse  = true;
        private bool foldSpecular = false;
        private bool foldRegion   = false;
        private bool foldFace     = true;
        private bool foldHair     = true;
        private bool foldOutline  = true;
        private bool foldEnvStyle = true;
        private bool foldRuntime  = false;
        private bool foldDebug    = false;

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] props)
        {
            var mat = materialEditor.target as Material;
            var roleProp = FindProperty("_PA_MaterialRole", props, false);
            int role = roleProp != null ? Mathf.RoundToInt(roleProp.floatValue) : 0;

            EditorGUILayout.LabelField("Project Abyss — Toon Material Inspector", EditorStyles.boldLabel);
            if (roleProp != null)
            {
                materialEditor.ShaderProperty(roleProp, "Material Role");
                role = Mathf.RoundToInt(roleProp.floatValue);
            }

            DrawValidationWarnings(mat, role);

            // 1. Surface Inputs
            foldSurface = EditorGUILayout.BeginFoldoutHeaderGroup(foldSurface, "1. Surface Inputs & Masks");
            if (foldSurface)
            {
                DrawIfFound(materialEditor, props, "_BaseMap", "Base Map (UV0)");
                DrawIfFound(materialEditor, props, "_BaseColor", "Base Color");
                DrawIfFound(materialEditor, props, "_Cull", "Cull Mode");
                DrawIfFound(materialEditor, props, "_AlphaClip", "Alpha Clip");
                DrawIfFound(materialEditor, props, "_Cutoff", "Alpha Cutoff");
                DrawIfFound(materialEditor, props, "_PA_SkipShadowCaster", "Skip Shadow Caster (Skylight Glass)");
                DrawIfFound(materialEditor, props, "_UseNormalMap", "Use Normal Map");
                DrawIfFound(materialEditor, props, "_BumpMap", "Normal Map");
                DrawIfFound(materialEditor, props, "_BumpScale", "Normal Scale");
                if (role == (int)PA_MaterialRole.Environment)
                {
                    DrawIfFound(materialEditor, props, "_Metallic", "Metallic");
                    DrawIfFound(materialEditor, props, "_Smoothness", "Smoothness");
                    DrawIfFound(materialEditor, props, "_UseRoughnessMap", "Use Roughness Map");
                    DrawIfFound(materialEditor, props, "_RoughnessMap", "Roughness Map (Linear)");
                    DrawIfFound(materialEditor, props, "_RoughnessRemapMin", "Roughness Remap Min");
                    DrawIfFound(materialEditor, props, "_RoughnessRemapMax", "Roughness Remap Max");
                    DrawIfFound(materialEditor, props, "_UseOcclusionMap", "Use Occlusion Map");
                    DrawIfFound(materialEditor, props, "_OcclusionMap", "Occlusion Map");
                    DrawIfFound(materialEditor, props, "_OcclusionStrength", "Occlusion Strength");
                    DrawIfFound(materialEditor, props, "_UseEmissionMap", "Use Emission Map");
                    DrawIfFound(materialEditor, props, "_EmissionMap", "Emission Map");
                    DrawIfFound(materialEditor, props, "_EmissionColor", "Emission Color");
                    DrawIfFound(materialEditor, props, "_EmissionStrength", "Emission Strength");
                    DrawIfFound(materialEditor, props, "_PA_UnlitBlend", "Unlit Backdrop Blend");
                    DrawIfFound(materialEditor, props, "_BaseUVSet", "Base UV Set");
                    DrawIfFound(materialEditor, props, "_BumpUVSet", "Normal UV Set");
                    DrawIfFound(materialEditor, props, "_RoughnessUVSet", "Roughness UV Set");
                    DrawIfFound(materialEditor, props, "_EmissionUVSet", "Emission UV Set");
                    DrawIfFound(materialEditor, props, "_UseDetailMap", "Use Detail Albedo");
                    DrawIfFound(materialEditor, props, "_DetailAlbedoMap", "Detail Albedo Map");
                    DrawIfFound(materialEditor, props, "_DetailStrength", "Detail Strength");
                }
                else
                {
                    DrawIfFound(materialEditor, props, "_EmissionColor", "Emission");
                }

                EditorGUILayout.Space(4);
                if (role == (int)PA_MaterialRole.Face)
                {
                    DrawIfFound(materialEditor, props, "_PA_HasRegionMask", "Use Face Character Mask RGB");
                    DrawIfFound(materialEditor, props, "_FaceCharacterMask", "Face Character Mask RGBA (RGB=Region, A=FaceMask)");
                    DrawIfFound(materialEditor, props, "_FaceEffectMask", "Face Effect Mask RGBA (RGB=Bangs, A=EyeMask)");
                }
                else
                {
                    DrawIfFound(materialEditor, props, "_PA_HasRegionMask", "Has Region Mask");
                    DrawIfFound(materialEditor, props, "_RegionMask", "Region Mask RGB (R=Skin G=Leather B=Metal)");
                }

                if (role == (int)PA_MaterialRole.Hair)
                {
                    DrawIfFound(materialEditor, props, "_PA_HasBangsMask", "Has Hair Bangs Mask (#12)");
                    DrawIfFound(materialEditor, props, "_PA_HairBangsMask", "Hair Bangs Mask (UV0)");
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();

            // 2. Diffuse Lighting (#01)
            foldDiffuse = EditorGUILayout.BeginFoldoutHeaderGroup(foldDiffuse, "2. Diffuse Lighting (TA #01)");
            if (foldDiffuse)
            {
                DrawIfFound(materialEditor, props, "_PA_UseDiffuseRampTex", "Use Diffuse Ramp LUT");
                DrawIfFound(materialEditor, props, "_PA_DiffuseRamp", "Diffuse Ramp LUT");
                DrawIfFound(materialEditor, props, "_PA_ShadowThreshold", "Shadow Threshold");
                DrawIfFound(materialEditor, props, "_PA_ShadowSoftness", "Shadow Softness");
                DrawIfFound(materialEditor, props, "_PA_LitTint", "Lit Tint");
                DrawIfFound(materialEditor, props, "_PA_IndirectStrength", "Indirect Strength");
                DrawIfFound(materialEditor, props, "_PA_IndirectMinFloor", "Indirect Min Floor");
                DrawIfFound(materialEditor, props, "_PA_ReceiveUrpShadows", "Receive URP Shadows");
            }
            EditorGUILayout.EndFoldoutHeaderGroup();

            // 3. Specular Lighting (#02)
            foldSpecular = EditorGUILayout.BeginFoldoutHeaderGroup(foldSpecular, "3. Specular Ramp (TA #02)");
            if (foldSpecular)
            {
                DrawIfFound(materialEditor, props, "_PA_UseSpecularRampTex", "Use Specular Ramp LUT");
                DrawIfFound(materialEditor, props, "_PA_SpecularRamp", "Specular Ramp LUT");
                DrawIfFound(materialEditor, props, "_PA_SpecSoftness", "Specular Softness");
            }
            EditorGUILayout.EndFoldoutHeaderGroup();

            // 4. Region Materials (#13, #14)
            foldRegion = EditorGUILayout.BeginFoldoutHeaderGroup(foldRegion, "4. Region Shadow Tint & Specular (TA #13, #14)");
            if (foldRegion)
            {
                DrawIfFound(materialEditor, props, "_PA_EnableRegionShadowTint", "Enable Region Shadow Tint (#13)");
                DrawIfFound(materialEditor, props, "_PA_SkinShadowTint", "Skin Shadow Tint (R)");
                DrawIfFound(materialEditor, props, "_PA_LeatherShadowTint", "Leather Shadow Tint (G)");
                DrawIfFound(materialEditor, props, "_PA_MetalShadowTint", "Metal Shadow Tint (B)");
                DrawIfFound(materialEditor, props, "_PA_DefaultShadowTint", "Default / Cloth Shadow Tint");
                EditorGUILayout.Space(4);
                DrawIfFound(materialEditor, props, "_PA_EnableRegionSpecular", "Enable Region Specular (#14)");
                DrawIfFound(materialEditor, props, "_PA_RegionSpecStrength", "Spec Strength (Skin,Leather,Metal,Cloth)");
                DrawIfFound(materialEditor, props, "_PA_RegionSpecExponent", "Spec Exponent (Skin,Leather,Metal,Cloth)");
                DrawIfFound(materialEditor, props, "_PA_RegionSpecThreshold", "Spec Threshold (Skin,Leather,Metal,Cloth)");
                DrawIfFound(materialEditor, props, "_PA_SkinSpecColor", "Skin Spec Color");
                DrawIfFound(materialEditor, props, "_PA_LeatherSpecColor", "Leather Spec Color");
                DrawIfFound(materialEditor, props, "_PA_MetalSpecColor", "Metal Spec Color");
                DrawIfFound(materialEditor, props, "_PA_DefaultSpecColor", "Cloth Spec Color");
            }
            EditorGUILayout.EndFoldoutHeaderGroup();

            // 5. Face Settings (#10, #11, #12)
            if (role == (int)PA_MaterialRole.Face && FindProperty("_PA_EnableFaceNormalBend", props, false) != null)
            {
                foldFace = EditorGUILayout.BeginFoldoutHeaderGroup(foldFace, "5. Face Settings (TA #10, #11, #12)");
                if (foldFace)
                {
                    DrawIfFound(materialEditor, props, "_PA_EnableFaceNormalBend", "Enable Face Normal Bending (#10)");
                    DrawIfFound(materialEditor, props, "_PA_FaceBendStrength", "Face Bend Strength");
                    DrawIfFound(materialEditor, props, "_PA_EnableBangsShadow", "Enable Bangs Shadow (#11)");
                    DrawIfFound(materialEditor, props, "_PA_BangsShadowStrength", "Bangs Shadow Strength");
                    DrawIfFound(materialEditor, props, "_PA_BangsAzimuthSign", "Bangs Azimuth Sign (+1/-1)");
                    DrawIfFound(materialEditor, props, "_PA_BangsShadowTint", "Bangs Shadow Tint");
                    EditorGUILayout.Space(4);
                    DrawIfFound(materialEditor, props, "_PA_EnableEyeOverlay", "Enable Eyes Through Bangs (#12)");
                    DrawIfFound(materialEditor, props, "_PA_EyeOverlayOpacity", "Eye Overlay Opacity");
                    DrawIfFound(materialEditor, props, "_PA_EyeMinDepthGap", "Eye Min Depth Gap (m)");
                    DrawIfFound(materialEditor, props, "_PA_EyeMaxDepthGap", "Eye Max Depth Gap (m)");
                }
                EditorGUILayout.EndFoldoutHeaderGroup();
            }

            // 6. Hair Settings (#15)
            if (role == (int)PA_MaterialRole.Hair && FindProperty("_PA_HairSpecMode", props, false) != null)
            {
                foldHair = EditorGUILayout.BeginFoldoutHeaderGroup(foldHair, "6. Hair Angel Ring / Anisotropic (TA #15)");
                if (foldHair)
                {
                    DrawIfFound(materialEditor, props, "_PA_HairSpecMode", "Hair Highlight Mode");
                    DrawIfFound(materialEditor, props, "_PA_HairAnisoShift", "Aniso Shift Map (UV2)");
                    DrawIfFound(materialEditor, props, "_PA_HairAngelRing", "Angel Ring Map (UV2)");
                    DrawIfFound(materialEditor, props, "_PA_HairSpecStrength", "Hair Spec Strength");
                    DrawIfFound(materialEditor, props, "_PA_HairSpecExponent", "Hair Spec Exponent");
                    DrawIfFound(materialEditor, props, "_PA_HairSpecThreshold", "Hair Spec Threshold");
                    DrawIfFound(materialEditor, props, "_PA_HairSpecSoftness", "Hair Spec Softness");
                    DrawIfFound(materialEditor, props, "_PA_HairShiftStrength", "Aniso Shift Strength");
                    DrawIfFound(materialEditor, props, "_PA_HairShiftBias", "Aniso Shift Bias");
                    DrawIfFound(materialEditor, props, "_PA_HairSpecColorPrimary", "Primary Spec Color");
                    DrawIfFound(materialEditor, props, "_PA_HairSpecColorSecondary", "Secondary Spec Color");
                    DrawIfFound(materialEditor, props, "_PA_AngelRingVOffset", "Angel Ring V Offset");
                    DrawIfFound(materialEditor, props, "_PA_AngelRingVScale", "Angel Ring V Scale");
                }
                EditorGUILayout.EndFoldoutHeaderGroup();
            }

            // 7. Outline Settings (#05~#08)
            foldOutline = EditorGUILayout.BeginFoldoutHeaderGroup(foldOutline, "7. Outline Settings (TA #05~#08)");
            if (foldOutline)
            {
                DrawIfFound(materialEditor, props, "_PA_EnableOutline", "Enable Inverted Hull (#05)");
                DrawIfFound(materialEditor, props, "_PA_OutlineWidth", "Base Width (m)");
                DrawIfFound(materialEditor, props, "_PA_EnableColoredOutline", "Colored Outline (#06)");
                DrawIfFound(materialEditor, props, "_PA_OutlineDarkness", "Outline Darkness");
                DrawIfFound(materialEditor, props, "_PA_OutlineSaturation", "Saturation Boost");
                DrawIfFound(materialEditor, props, "_PA_OutlineMinBrightness", "Min Brightness Floor");
                DrawIfFound(materialEditor, props, "_PA_OutlineFallbackColor", "Solid Fallback Color");
                DrawIfFound(materialEditor, props, "_PA_EnableOutlineCompensation", "Distance/FOV Comp (#07)");
                DrawIfFound(materialEditor, props, "_PA_OutlineRefDistance", "Ref Distance (m)");
                DrawIfFound(materialEditor, props, "_PA_OutlineRefFovTan", "Ref Tan(FOV/2)");
                DrawIfFound(materialEditor, props, "_PA_OutlineCompensationRange", "Comp Min/Max (XY)");
                if (role == (int)PA_MaterialRole.Hair)
                {
                    DrawIfFound(materialEditor, props, "_PA_EnableHairStrandWidth", "Hair Strand Width (#08)");
                    DrawIfFound(materialEditor, props, "_PA_HasHairWidth", "Has Hair Width (Vertex Color G)");
                    DrawIfFound(materialEditor, props, "_PA_UseHairWidthTexFallback", "Use StrandWidth Texture Fallback");
                    DrawIfFound(materialEditor, props, "_PA_HairStrandWidthMap", "StrandWidth Fallback Map");
                    DrawIfFound(materialEditor, props, "_PA_HairWidthMin", "Min Width Multiplier");
                }
                DrawIfFound(materialEditor, props, "_PA_OutlineZOffset", "Depth Pullback");
            }
            EditorGUILayout.EndFoldoutHeaderGroup();

            // 7b. Environment Stylized Variation, Rim, Wind & Water
            if (role == (int)PA_MaterialRole.Environment && FindProperty("_PA_EnableWorldNoise", props, false) != null)
            {
                foldEnvStyle = EditorGUILayout.BeginFoldoutHeaderGroup(foldEnvStyle, "7b. Environment Stylized Variation, Rim & Water");
                if (foldEnvStyle)
                {
                    DrawIfFound(materialEditor, props, "_PA_VertexColorMode", "Vertex Color Mode");
                    DrawIfFound(materialEditor, props, "_PA_VertexColorStrength", "Vertex Color Strength");
                    EditorGUILayout.Space(4);
                    DrawIfFound(materialEditor, props, "_PA_EnableWorldNoise", "Enable World Noise Variation");
                    DrawIfFound(materialEditor, props, "_PA_NoiseScale", "World Noise Scale (XYZ)");
                    DrawIfFound(materialEditor, props, "_PA_NoiseStrength", "World Noise Strength");
                    DrawIfFound(materialEditor, props, "_PA_NoiseColorA", "World Noise Dark Tint");
                    DrawIfFound(materialEditor, props, "_PA_NoiseColorB", "World Noise Light Tint");
                    EditorGUILayout.Space(4);
                    DrawIfFound(materialEditor, props, "_PA_EnableHeightHaze", "Enable Height Haze");
                    DrawIfFound(materialEditor, props, "_PA_HeightHazeMinY", "Height Haze Min Y");
                    DrawIfFound(materialEditor, props, "_PA_HeightHazeMaxY", "Height Haze Max Y");
                    DrawIfFound(materialEditor, props, "_PA_HeightHazeStrength", "Height Haze Strength");
                    DrawIfFound(materialEditor, props, "_PA_HeightHazeColor", "Height Haze Color");
                    EditorGUILayout.Space(4);
                    DrawIfFound(materialEditor, props, "_PA_RimStrength", "Fresnel Rim Strength");
                    DrawIfFound(materialEditor, props, "_PA_RimPower", "Fresnel Rim Power");
                    DrawIfFound(materialEditor, props, "_PA_RimColor", "Fresnel Rim Color");
                    DrawIfFound(materialEditor, props, "_PA_EnvReflectStrength", "Env Reflection Strength");
                    EditorGUILayout.Space(4);
                    DrawIfFound(materialEditor, props, "_PA_EnableWind", "Enable Vegetation Wind Sway");
                    DrawIfFound(materialEditor, props, "_PA_WindSpeed", "Wind Speed");
                    DrawIfFound(materialEditor, props, "_PA_WindAmplitude", "Wind Amplitude (m)");
                    DrawIfFound(materialEditor, props, "_PA_WindFrequency", "Wind Spatial Frequency");
                    DrawIfFound(materialEditor, props, "_PA_EnableWaterFlow", "Enable Water Dual-Scroll Normals");
                    DrawIfFound(materialEditor, props, "_PA_WaterFlowSpeed", "Water Flow Speed (XY, ZW)");
                    DrawIfFound(materialEditor, props, "_PA_WaterFresnelColor", "Water Sky Fresnel Color");
                }
                EditorGUILayout.EndFoldoutHeaderGroup();
            }

            // 8. Character Light (#03) & Env Shadow (#04)
            if (role != (int)PA_MaterialRole.Environment)
            {
                foldRuntime = EditorGUILayout.BeginFoldoutHeaderGroup(foldRuntime, "8. Character Light (#03) & Env Shadow (#04)");
                if (foldRuntime)
                {
                    DrawIfFound(materialEditor, props, "_PA_UseCharLightOverride", "Use Character Light Override (#03)");
                    DrawIfFound(materialEditor, props, "_PA_CharLightDirWS", "Character Light Dir WS");
                    DrawIfFound(materialEditor, props, "_PA_CharLightColor", "Character Light Color");
                    DrawIfFound(materialEditor, props, "_PA_EnableEnvShadow", "Enable Env Shadow Probe (#04)");
                    DrawIfFound(materialEditor, props, "_PA_EnvironmentShadowStrength", "Env Shadow Strength");
                }
                EditorGUILayout.EndFoldoutHeaderGroup();
            }

            // 9. Advanced & Debug
            foldDebug = EditorGUILayout.BeginFoldoutHeaderGroup(foldDebug, "9. Advanced & Debug");
            if (foldDebug)
            {
                DrawIfFound(materialEditor, props, "_PA_CharacterID", "Character Render ID");
                var dbgProp = FindProperty("_PA_DebugMode", props, false);
                if (dbgProp != null)
                {
                    EditorGUI.BeginChangeCheck();
                    var curMode = (PA_DebugMode)Mathf.RoundToInt(dbgProp.floatValue);
                    var nextMode = (PA_DebugMode)EditorGUILayout.EnumPopup("Surface Debug View", curMode);
                    if (EditorGUI.EndChangeCheck())
                    {
                        dbgProp.floatValue = (float)nextMode;
                    }
                }
                materialEditor.RenderQueueField();
                materialEditor.EnableInstancingField();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private static void DrawIfFound(MaterialEditor editor, MaterialProperty[] props, string propName, string label)
        {
            var p = FindProperty(propName, props, false);
            if (p != null) editor.ShaderProperty(p, label);
        }

        private static void DrawValidationWarnings(Material mat, int role)
        {
            if (mat == null) return;
            if (role == (int)PA_MaterialRole.Face)
            {
                if (mat.HasProperty("_FaceCharacterMask") && mat.GetTexture("_FaceCharacterMask") == null)
                    EditorGUILayout.HelpBox("Face role is missing _FaceCharacterMask (RGBA).", MessageType.Warning);
                if (mat.HasProperty("_FaceEffectMask") && mat.GetTexture("_FaceEffectMask") == null)
                    EditorGUILayout.HelpBox("Face role is missing _FaceEffectMask (RGBA).", MessageType.Warning);
            }
            else if (role == (int)PA_MaterialRole.Hair)
            {
                if (mat.HasProperty("_PA_HasBangsMask") && mat.GetFloat("_PA_HasBangsMask") > 0.5f && mat.GetTexture("_PA_HairBangsMask") == null)
                    EditorGUILayout.HelpBox("_PA_HasBangsMask is enabled but _PA_HairBangsMask is unassigned.", MessageType.Warning);
            }
        }
    }
}
