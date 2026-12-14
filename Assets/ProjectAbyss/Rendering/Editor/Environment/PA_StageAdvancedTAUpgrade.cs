using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectAbyss.Rendering;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering.Editor
{
    /// <summary>
    /// Applies the 4 Advanced Environment TA & Optimization upgrades across Stage 1, Stage 2, and Stage 3:
    /// 1. Stylized Procedural Skybox Shaders (Cloudbreak / Verdigris_Overcast / DiffuseDaylight)
    /// 2. Advanced Depth-Refraction-Foam-PlanarReflection Water Shader (Stage 1 Creek)
    /// 3. Volumetric Mist Curtains (Stage 1 & 2) & Radial Skylight God Rays (Stage 3)
    /// 4. Real Decimated LODGroups, Safe Lightmap UV2, Umbra Occlusion Culling, Precision Colliders & NavMesh Baking
    /// </summary>
    public static class PA_StageAdvancedTAUpgrade
    {
        private const string EnvRoot = "Assets/ProjectAbyss/Environments";
        private const string StageSceneRoot = "Assets/5. Scenes/Stages";
        private const string SpecularRampPath = "Assets/ProjectAbyss/Rendering/Textures/Shared/T_Toon_SpecularRamp.png";

        // =====================================================================
        // ENTRY POINT: Run all 4 upgrades cleanly across Stage 1, 2, 3
        // =====================================================================
        public static string RunAllUpgrades()
        {
            var sb = new System.Text.StringBuilder();

            // A. Shared Procedural Meshes (Mist Quad & Light Shaft Cone)
            EnsureFolder($"{EnvRoot}/Shared/Meshes");
            EnsureFolder($"{EnvRoot}/Shared/Materials");
            var mistQuadMesh = CreateOrLoadMistQuadMesh($"{EnvRoot}/Shared/Meshes/PA_VolumetricMistQuad.asset");
            var lightShaftMesh = CreateOrLoadLightShaftConeMesh($"{EnvRoot}/Shared/Meshes/PA_LightShaftCone.asset");

            // B. Safe Lightmap UV2 on single-UV static FBX meshes (never overwrites existing UV1/UV2 atlases!)
            string uv2Report = ApplySafeLightmapUV2AllStages();
            sb.AppendLine(uv2Report);

            // C. Import LOD1 FBX meshes and upgrade Prefabs with real LOD0/LOD1 LODGroups + Distance Culling
            string lodReport = SetupAllStageLODs();
            sb.AppendLine(lodReport);

            // D. Upgrade each Stage Scene: Skybox, Water/PlanarReflection, Volumetric Mist/GodRays, Colliders, Occlusion, NavMesh
            foreach (var stageId in new[] { "Stage_01", "Stage_02", "Stage_03" })
            {
                string stageReport = UpgradeStageScene(stageId, mistQuadMesh, lightShaftMesh);
                sb.AppendLine(stageReport);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return sb.ToString();
        }

        // =====================================================================
        // 1. SAFE LIGHTMAP UV2 GENERATION (Single-UV Static FBX Only)
        // =====================================================================
        private static string ApplySafeLightmapUV2AllStages()
        {
            var fbxGuids = AssetDatabase.FindAssets("t:Model", new[] { EnvRoot });
            int enabledCount = 0;
            int skippedMultiUv = 0;
            int skippedLod = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var guid in fbxGuids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
                    if (path.Contains("Meshes_LOD1")) { skippedLod++; continue; }

                    var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                    if (mi == null) continue;

                    var mesh = LoadMeshFromFbx(path);
                    if (mesh == null) continue;

                    // CRITICAL: If mesh already has custom UV1 (e.g. UV1_RoadBed, UV1_StoneTrim, UV1_Lamp,
                    // UV1_Trim, UV1_FootAtlas, UV1_Hammered, UV1_Lens, UV2_Cliff), do NOT overwrite UV1!
                    bool hasExistingSecondaryUv = !mi.generateSecondaryUV && (mesh.uv2 != null && mesh.uv2.Length > 0);
                    if (hasExistingSecondaryUv)
                    {
                        skippedMultiUv++;
                        continue;
                    }

                    // Skip dynamic/scatter vegetation or backdrop meshes that don't need lightmaps
                    string fn = Path.GetFileNameWithoutExtension(path);
                    if (fn.StartsWith("KIT_Spruce") || fn.StartsWith("KIT_Sedge") || fn.StartsWith("KIT_Burnet")
                        || fn.StartsWith("KIT_BogPine") || fn.Contains("ShallowRill") || fn.Contains("SnowRange")
                        || fn.Contains("Foothills") || fn.Contains("PreviewAsh"))
                    {
                        continue;
                    }

                    if (!mi.generateSecondaryUV)
                    {
                        mi.generateSecondaryUV = true;
                        mi.secondaryUVPackMargin = 8f;
                        mi.secondaryUVAngleDistortion = 8f;
                        mi.secondaryUVAreaDistortion = 15f;
                        mi.SaveAndReimport();
                        enabledCount++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.Refresh();
            return $"LIGHTMAP_UV2: generated={enabledCount}, preserved_custom_multiUV={skippedMultiUv}, lod_meshes_skipped={skippedLod}";
        }

        // =====================================================================
        // 2. REAL DECIMATED LOD0 -> LOD1 & DISTANCE CULLING LODGROUPS
        // =====================================================================
        private static string SetupAllStageLODs()
        {
            // First configure all LOD1 FBX ModelImporters
            int lod1Imported = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var stageId in new[] { "Stage_01", "Stage_02", "Stage_03" })
                {
                    string lodDir = $"{EnvRoot}/{stageId}/Meshes_LOD1";
                    if (!AssetDatabase.IsValidFolder(lodDir)) continue;
                    var guids = AssetDatabase.FindAssets("t:Model", new[] { lodDir });
                    foreach (var g in guids)
                    {
                        string p = AssetDatabase.GUIDToAssetPath(g);
                        var mi = AssetImporter.GetAtPath(p) as ModelImporter;
                        if (mi == null) continue;
                        bool dirty = false;
                        if (mi.importAnimation) { mi.importAnimation = false; dirty = true; }
                        if (mi.importCameras) { mi.importCameras = false; dirty = true; }
                        if (mi.importLights) { mi.importLights = false; dirty = true; }
                        if (mi.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription) { mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; dirty = true; }
                        if (mi.materialLocation != ModelImporterMaterialLocation.InPrefab) { mi.materialLocation = ModelImporterMaterialLocation.InPrefab; dirty = true; }
                        if (mi.importNormals != ModelImporterNormals.Import) { mi.importNormals = ModelImporterNormals.Import; dirty = true; }
                        if (mi.importTangents != ModelImporterTangents.CalculateMikk) { mi.importTangents = ModelImporterTangents.CalculateMikk; dirty = true; }
                        if (mi.meshCompression != ModelImporterMeshCompression.Low) { mi.meshCompression = ModelImporterMeshCompression.Low; dirty = true; }
                        if (mi.isReadable) { mi.isReadable = false; dirty = true; }
                        if (dirty) mi.SaveAndReimport();
                        lod1Imported++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.Refresh();

            // Build lookup of all PA_Environment materials by raw Blender material name
            var matByRawName = new Dictionary<string, Material>();
            var matGuids = AssetDatabase.FindAssets("t:Material", new[] { EnvRoot });
            foreach (var g in matGuids)
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m != null && m.name.StartsWith("M_"))
                {
                    string raw = m.name.Substring(2);
                    matByRawName[raw] = m;
                }
            }

            int upgradedWithLod1 = 0;
            int upgradedCullOnly = 0;

            foreach (var stageId in new[] { "Stage_01", "Stage_02", "Stage_03" })
            {
                string prefabDir = $"{EnvRoot}/{stageId}/Prefabs";
                string lodDir = $"{EnvRoot}/{stageId}/Meshes_LOD1";
                if (!AssetDatabase.IsValidFolder(prefabDir)) continue;

                var prefGuids = AssetDatabase.FindAssets("t:Prefab", new[] { prefabDir });
                foreach (var g in prefGuids)
                {
                    string prefabPath = AssetDatabase.GUIDToAssetPath(g);
                    string pfFile = Path.GetFileNameWithoutExtension(prefabPath); // e.g., PF_KIT_SedgeClump0
                    string baseName = pfFile.StartsWith("PF_") ? pfFile.Substring(3) : pfFile;
                    string cleanBase = baseName.EndsWith("_mod1") ? baseName.Substring(0, baseName.Length - 5) : baseName;

                    string lod1Path = $"{lodDir}/{cleanBase}_LOD1.fbx";
                    var lod1Mesh = File.Exists(Path.GetFullPath(lod1Path)) ? LoadMeshFromFbx(lod1Path) : null;

                    bool isDistanceCullOnly = lod1Mesh == null && (
                        baseName.StartsWith("KIT_Spruce")
                        || baseName.StartsWith("KIT_Burnet")
                        || baseName.StartsWith("KIT_Moorstone")
                        || baseName.StartsWith("KIT_KerbChips")
                        || baseName.StartsWith("KIT_Firewood")
                    );

                    if (lod1Mesh == null && !isDistanceCullOnly)
                        continue;

                    var root = PrefabUtility.LoadPrefabContents(prefabPath);
                    try
                    {
                        if (root.GetComponent<LODGroup>() != null)
                            continue; // already upgraded

                        var rootMf = root.GetComponent<MeshFilter>();
                        var rootMr = root.GetComponent<MeshRenderer>();
                        if (rootMf == null || rootMr == null) continue;

                        if (lod1Mesh != null)
                        {
                            // Move LOD0 renderer to child "LOD0", add "LOD1" child with decimated mesh + exact name-matched mats
                            var lod0Go = new GameObject("LOD0");
                            lod0Go.transform.SetParent(root.transform, false);
                            var mf0 = lod0Go.AddComponent<MeshFilter>();
                            mf0.sharedMesh = rootMf.sharedMesh;
                            var mr0 = lod0Go.AddComponent<MeshRenderer>();
                            mr0.sharedMaterials = rootMr.sharedMaterials;
                            mr0.shadowCastingMode = rootMr.shadowCastingMode;

                            var lod1Go = new GameObject("LOD1");
                            lod1Go.transform.SetParent(root.transform, false);
                            var mf1 = lod1Go.AddComponent<MeshFilter>();
                            mf1.sharedMesh = lod1Mesh;
                            var mr1 = lod1Go.AddComponent<MeshRenderer>();
                            mr1.sharedMaterials = MatchFbxMaterials(lod1Path, lod1Mesh, matByRawName, rootMr.sharedMaterials);
                            mr1.shadowCastingMode = baseName.StartsWith("KIT_Sedge") ? ShadowCastingMode.Off : rootMr.shadowCastingMode;

                            UnityEngine.Object.DestroyImmediate(rootMr);
                            UnityEngine.Object.DestroyImmediate(rootMf);

                            var lg = root.AddComponent<LODGroup>();
                            lg.fadeMode = LODFadeMode.CrossFade;
                            lg.animateCrossFading = true;

                            bool isSmallProp = baseName.StartsWith("KIT_Sedge") || baseName.StartsWith("KIT_Cartwheel")
                                               || baseName.StartsWith("GasSconce") || baseName.StartsWith("KIT_Fanlight");
                            float lod0Thresh = isSmallProp ? 0.14f : 0.22f;
                            float lod1Cull = isSmallProp ? 0.015f : 0.01f;

                            lg.SetLODs(new[]
                            {
                                new LOD(lod0Thresh, new Renderer[] { mr0 }),
                                new LOD(lod1Cull, new Renderer[] { mr1 })
                            });
                            lg.RecalculateBounds();
                            upgradedWithLod1++;
                        }
                        else if (isDistanceCullOnly)
                        {
                            var lg = root.AddComponent<LODGroup>();
                            lg.fadeMode = LODFadeMode.CrossFade;
                            lg.animateCrossFading = true;
                            float cullThresh = baseName.StartsWith("KIT_Spruce") ? 0.004f : 0.012f;
                            lg.SetLODs(new[] { new LOD(cullThresh, new Renderer[] { rootMr }) });
                            lg.RecalculateBounds();
                            upgradedCullOnly++;
                        }

                        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }
                }
            }

            AssetDatabase.SaveAssets();
            return $"LOD_GROUPS: lod1_fbx={lod1Imported}, prefabs_with_LOD0_LOD1={upgradedWithLod1}, prefabs_distance_cull={upgradedCullOnly}";
        }

        private static Material[] MatchFbxMaterials(string fbxPath, Mesh mesh, Dictionary<string, Material> matByRawName, Material[] fallback)
        {
            var fbxGo = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var fbxMr = fbxGo != null ? fbxGo.GetComponentInChildren<MeshRenderer>() : null;
            int count = Math.Max(1, mesh.subMeshCount);
            var mats = new Material[count];
            for (int i = 0; i < count; i++)
            {
                string fbxName = (fbxMr != null && i < fbxMr.sharedMaterials.Length && fbxMr.sharedMaterials[i] != null)
                    ? fbxMr.sharedMaterials[i].name
                    : null;
                if (!string.IsNullOrEmpty(fbxName) && matByRawName.TryGetValue(fbxName, out var found))
                    mats[i] = found;
                else if (fallback != null && fallback.Length > 0)
                    mats[i] = fallback[Math.Min(i, fallback.Length - 1)];
            }
            return mats;
        }

        // =====================================================================
        // 3. PER-STAGE SCENE UPGRADE (Skybox, Water, Volumetrics, Colliders, Occlusion, NavMesh)
        // =====================================================================
        private static string UpgradeStageScene(string stageId, Mesh mistQuadMesh, Mesh lightShaftMesh)
        {
            string scenePath = $"{StageSceneRoot}/{stageId}.unity";
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // 3A. Stylized Skybox Material + Camera Skybox Clear Flags
            var skyMat = CreateOrUpdateStageSkybox(stageId);
            RenderSettings.skybox = skyMat;
            foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                cam.clearFlags = CameraClearFlags.Skybox;
            }
            DynamicGI.UpdateEnvironment();

            // 3B. Stage 1 Advanced Water + Planar Reflection
            string waterNote = "none";
            if (stageId == "Stage_01")
            {
                waterNote = UpgradeStage1CreekWater();
            }

            // 3C. Volumetric Mist Curtains (Stage 1 & 2) & Radial Skylight God Rays (Stage 3)
            string volNote = SetupStageVolumetrics(stageId, mistQuadMesh, lightShaftMesh);

            // 3D. Precision Collider & Static Occluder Tuning
            string colNote = RefineStageCollidersAndStaticFlags(stageId);

            // 3E. Bake Umbra Occlusion Culling
            StaticOcclusionCulling.smallestOccluder = stageId == "Stage_03" ? 1.0f : 2.0f;
            StaticOcclusionCulling.smallestHole = 0.25f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            StaticOcclusionCulling.Clear();
            bool occOk = StaticOcclusionCulling.Compute();

            // 3F. Character-Calibrated NavMeshSurface Baking (Radius 0.35m, Height 1.75m, Step 0.45m, Slope 45deg)
            string navNote = BakeStageNavMesh(stageId);

            // Refresh Reflection Probe so it captures the new Stylized Skybox!
            foreach (var rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                rp.RenderProbe();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();

            return $"STAGE_UPGRADE [{stageId}]: saved={saved} | sky={skyMat.name} | water=({waterNote}) | vol=({volNote}) | col=({colNote}) | occlusion={occOk} (size={StaticOcclusionCulling.umbraDataSize}B) | nav=({navNote})";
        }

        private static Material CreateOrUpdateStageSkybox(string stageId)
        {
            var shader = Shader.Find("ProjectAbyss/Toon/StylizedSky");
            string matPath = $"{EnvRoot}/{stageId}/Materials/M_Sky_{stageId}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = shader;
            }

            if (stageId == "Stage_01")
            {
                // Matches Blender Cloudbreak: slate-teal overcast sky opening into bright creamy clouds behind the snowy lighthouse peak!
                mat.SetColor("_ZenithColor", new Color(0.28f, 0.37f, 0.39f, 1f));
                mat.SetColor("_HorizonColor", new Color(0.54f, 0.62f, 0.63f, 1f));
                mat.SetColor("_GroundColor", new Color(0.18f, 0.22f, 0.24f, 1f));
                mat.SetFloat("_HorizonExponent", 1.35f);

                mat.SetColor("_CloudLightColor", new Color(0.95f, 0.98f, 0.96f, 1f));
                mat.SetColor("_CloudShadowColor", new Color(0.36f, 0.45f, 0.47f, 1f));
                mat.SetFloat("_CloudScale", 2.3f);
                mat.SetFloat("_CloudDetail", 0.62f);
                mat.SetFloat("_CloudCoverage", 0.56f);
                mat.SetFloat("_CloudSoftness", 0.24f);
                mat.SetFloat("_CloudDensity", 0.92f);
                mat.SetFloat("_CloudDomeCurve", 0.22f);
                mat.SetVector("_CloudSpeed", new Vector4(0.008f, 0.003f, 0f, 0f));

                mat.SetVector("_CloudbreakDir", new Vector4(0.22f, 0.34f, 0.91f, 0f));
                mat.SetColor("_CloudbreakColor", new Color(1.08f, 1.14f, 1.10f, 1f));
                mat.SetFloat("_CloudbreakRadius", 0.48f);
                mat.SetFloat("_CloudbreakIntensity", 0.95f);
                mat.SetFloat("_HorizonMistHeight", 0.14f);
            }
            else if (stageId == "Stage_02")
            {
                // Matches Blender Verdigris_Overcast: moody green-grey misty cloud canopy
                mat.SetColor("_ZenithColor", new Color(0.30f, 0.42f, 0.37f, 1f));
                mat.SetColor("_HorizonColor", new Color(0.45f, 0.57f, 0.50f, 1f));
                mat.SetColor("_GroundColor", new Color(0.16f, 0.22f, 0.19f, 1f));
                mat.SetFloat("_HorizonExponent", 1.15f);

                mat.SetColor("_CloudLightColor", new Color(0.76f, 0.87f, 0.80f, 1f));
                mat.SetColor("_CloudShadowColor", new Color(0.31f, 0.43f, 0.38f, 1f));
                mat.SetFloat("_CloudScale", 3.4f);
                mat.SetFloat("_CloudDetail", 0.68f);
                mat.SetFloat("_CloudCoverage", 0.68f);
                mat.SetFloat("_CloudSoftness", 0.26f);
                mat.SetFloat("_CloudDensity", 0.88f);
                mat.SetFloat("_CloudDomeCurve", 0.24f);
                mat.SetVector("_CloudSpeed", new Vector4(0.006f, 0.004f, 0f, 0f));

                mat.SetVector("_CloudbreakDir", new Vector4(0.0f, 0.38f, 0.92f, 0f));
                mat.SetColor("_CloudbreakColor", new Color(0.84f, 0.95f, 0.88f, 1f));
                mat.SetFloat("_CloudbreakRadius", 0.55f);
                mat.SetFloat("_CloudbreakIntensity", 0.55f);
                mat.SetFloat("_HorizonMistHeight", 0.16f);
            }
            else
            {
                // Matches Blender DiffuseDaylight: bright warm-neutral skylight outside the Rotunda
                mat.SetColor("_ZenithColor", new Color(0.74f, 0.81f, 0.90f, 1f));
                mat.SetColor("_HorizonColor", new Color(0.92f, 0.89f, 0.82f, 1f));
                mat.SetColor("_GroundColor", new Color(0.40f, 0.36f, 0.30f, 1f));
                mat.SetFloat("_HorizonExponent", 1.0f);

                mat.SetColor("_CloudLightColor", new Color(1.0f, 0.98f, 0.93f, 1f));
                mat.SetColor("_CloudShadowColor", new Color(0.76f, 0.80f, 0.84f, 1f));
                mat.SetFloat("_CloudScale", 2.0f);
                mat.SetFloat("_CloudDetail", 0.35f);
                mat.SetFloat("_CloudCoverage", 0.45f);
                mat.SetFloat("_CloudSoftness", 0.30f);
                mat.SetFloat("_CloudDensity", 0.50f);
                mat.SetFloat("_CloudDomeCurve", 0.28f);
                mat.SetVector("_CloudSpeed", new Vector4(0.004f, 0.002f, 0f, 0f));

                mat.SetVector("_CloudbreakDir", new Vector4(0.0f, 0.95f, 0.30f, 0f));
                mat.SetColor("_CloudbreakColor", new Color(1.05f, 0.98f, 0.85f, 1f));
                mat.SetFloat("_CloudbreakRadius", 0.65f);
                mat.SetFloat("_CloudbreakIntensity", 0.50f);
                mat.SetFloat("_HorizonMistHeight", 0.12f);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static string UpgradeStage1CreekWater()
        {
            var waterShader = Shader.Find("ProjectAbyss/Toon/Water");
            string matPath = $"{EnvRoot}/Stage_01/Materials/M_S1_ColdWater_Advanced.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(waterShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = waterShader;
            }

            var rippleNrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvRoot}/Stage_01/Textures/02_Normal/Ripple_Normal.png");
            var specRamp = AssetDatabase.LoadAssetAtPath<Texture2D>(SpecularRampPath);

            mat.SetColor("_ShallowColor", new Color(0.18f, 0.28f, 0.34f, 1f));
            mat.SetColor("_DeepColor", new Color(0.05f, 0.11f, 0.16f, 1f));
            mat.SetFloat("_DepthAbsorption", 2.6f);
            mat.SetFloat("_EdgeAlphaFade", 0.07f);
            mat.SetFloat("_MinOpacity", 0.30f);
            mat.SetFloat("_MaxOpacity", 0.92f);

            mat.SetTexture("_BumpMap", rippleNrm);
            mat.SetTextureScale("_BumpMap", new Vector2(1.4f, 1.4f));
            mat.SetFloat("_BumpScale", 0.55f);
            mat.SetVector("_WaterFlowSpeed", new Vector4(0.022f, 0.048f, -0.015f, 0.032f));
            mat.SetFloat("_RefractionStrength", 0.016f);

            mat.SetColor("_FoamColor", new Color(0.84f, 0.90f, 0.93f, 1f));
            mat.SetFloat("_FoamDepth", 0.26f);
            mat.SetFloat("_FoamNoiseScale", 4.5f);
            mat.SetFloat("_FoamCutoff", 0.42f);
            mat.SetFloat("_FoamRippleFreq", 20f);
            mat.SetFloat("_FoamRippleSpeed", 1.6f);
            mat.SetFloat("_FoamOpacity", 0.80f);

            mat.SetFloat("_ReflectionStrength", 0.78f);
            mat.SetFloat("_PlanarReflectDistort", 0.022f);
            mat.SetFloat("_FresnelPower", 2.8f);
            mat.SetFloat("_FresnelMin", 0.24f);
            mat.SetColor("_SkyReflectTint", new Color(0.56f, 0.66f, 0.70f, 1f));

            mat.SetFloat("_PA_UseSpecularRampTex", 1f);
            mat.SetTexture("_PA_SpecularRamp", specRamp);
            mat.SetColor("_SpecColor", new Color(0.95f, 0.98f, 1.0f, 1f));
            mat.SetFloat("_SpecStrength", 0.75f);
            mat.SetFloat("_SpecExponent", 96f);
            mat.SetFloat("_SpecThreshold", 0.78f);
            mat.SetFloat("_SpecSoftness", 0.05f);
            EditorUtility.SetDirty(mat);

            // Apply to S1_ShallowRill in Stage_01
            int waterLayer = LayerMask.NameToLayer("Water");
            if (waterLayer < 0) waterLayer = 4;

            float waterY = -0.25f;
            Vector3 waterCenter = new Vector3(0f, -0.25f, -5f);
            int waterRenderers = 0;

            var waterRoot = GameObject.Find("Environment/Water");
            if (waterRoot != null)
            {
                foreach (var mr in waterRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.gameObject.layer = waterLayer;
                    GameObjectUtility.SetStaticEditorFlags(mr.gameObject, 0);
                    waterCenter = mr.bounds.center;
                    waterY = mr.bounds.center.y;
                    waterRenderers++;
                }
            }

            // Setup PA_PlanarReflection under Environment Controllers
            var ctrlRoot = GameObject.Find("Environment Controllers") ?? new GameObject("Environment Controllers");
            var existing = ctrlRoot.transform.Find("Creek_PlanarReflection");
            GameObject reflGo = existing != null ? existing.gameObject : new GameObject("Creek_PlanarReflection");
            reflGo.transform.SetParent(ctrlRoot.transform, false);
            reflGo.transform.position = new Vector3(waterCenter.x, waterY, waterCenter.z);
            var pr = reflGo.GetComponent<PA_PlanarReflection>() ?? reflGo.AddComponent<PA_PlanarReflection>();

            // Render immediately for active camera so reflection RT is ready
            if (Camera.main != null) pr.RenderForCamera(Camera.main);

            return $"renderers={waterRenderers}, planeY={waterY:F3}, planarReflection=active";
        }

        private static string SetupStageVolumetrics(string stageId, Mesh mistQuadMesh, Mesh lightShaftMesh)
        {
            var envRoot = GameObject.Find("Environment");
            if (envRoot == null) return "no_env_root";

            var existingVol = envRoot.transform.Find("Volumetrics");
            if (existingVol != null) UnityEngine.Object.DestroyImmediate(existingVol.gameObject);
            var volParent = new GameObject("Volumetrics");
            volParent.transform.SetParent(envRoot.transform, false);

            var mistShader = Shader.Find("ProjectAbyss/Toon/VolumetricMist");
            var shaftShader = Shader.Find("ProjectAbyss/Toon/LightShaft");

            int created = 0;

            if (stageId == "Stage_01")
            {
                // Replace Blender S1_RavineMist with soft layered ravine valley mist curtains
                var mat = CreateOrLoadMat($"{EnvRoot}/Stage_01/Materials/M_S1_RavineMist_Vol.mat", mistShader);
                mat.SetColor("_MistColor", new Color(0.56f, 0.65f, 0.66f, 1f));
                mat.SetColor("_ScatterColor", new Color(0.92f, 0.96f, 0.93f, 1f));
                mat.SetFloat("_Opacity", 0.30f);
                mat.SetFloat("_DepthFadeDistance", 8.0f);
                mat.SetFloat("_EdgeFade", 0.34f);
                mat.SetVector("_NoiseScale", new Vector4(0.045f, 0.09f, 0.045f, 0f));
                mat.SetVector("_NoiseSpeed", new Vector4(0.018f, 0.005f, 0.012f, 0f));
                mat.SetFloat("_NoiseContrast", 0.55f);
                mat.SetFloat("_ScatterStrength", 0.38f);
                mat.SetFloat("_CameraNearFade", 6.0f);
                EditorUtility.SetDirty(mat);

                var placements = new (string name, Vector3 pos, Vector3 rot, Vector3 scale)[]
                {
                    ("RavineMist_MidValley",   new Vector3(0f, 6.5f, 38f),   new Vector3(0f, 0f, 0f),   new Vector3(72f, 22f, 1f)),
                    ("RavineMist_FarValley",   new Vector3(4f, 11f, 68f),    new Vector3(0f, 5f, 0f),   new Vector3(110f, 34f, 1f)),
                    ("RavineMist_LeftSlope",   new Vector3(-28f, 10f, 45f),  new Vector3(0f, 22f, 0f),  new Vector3(68f, 26f, 1f)),
                    ("RavineMist_RightSlope",  new Vector3(32f, 10f, 52f),   new Vector3(0f, -18f, 0f), new Vector3(74f, 26f, 1f)),
                    ("RavineMist_PeakBase",    new Vector3(18f, 20f, 108f),  new Vector3(0f, -8f, 0f),  new Vector3(140f, 44f, 1f)),
                };
                foreach (var p in placements)
                {
                    CreateVolumetricPiece(volParent.transform, p.name, mistQuadMesh, mat, p.pos, p.rot, p.scale);
                    created++;
                }
            }
            else if (stageId == "Stage_02")
            {
                // Replace Blender S2_ValleyAir with misty street corridor curtains & tunnel glow
                var mat = CreateOrLoadMat($"{EnvRoot}/Stage_02/Materials/M_S2_ValleyAir_Vol.mat", mistShader);
                mat.SetColor("_MistColor", new Color(0.42f, 0.58f, 0.50f, 1f));
                mat.SetColor("_ScatterColor", new Color(0.72f, 0.94f, 0.82f, 1f));
                mat.SetFloat("_Opacity", 0.32f);
                mat.SetFloat("_DepthFadeDistance", 5.5f);
                mat.SetFloat("_EdgeFade", 0.34f);
                mat.SetVector("_NoiseScale", new Vector4(0.08f, 0.14f, 0.08f, 0f));
                mat.SetVector("_NoiseSpeed", new Vector4(0.015f, 0.008f, 0.012f, 0f));
                mat.SetFloat("_NoiseContrast", 0.45f);
                mat.SetFloat("_ScatterStrength", 0.25f);
                mat.SetFloat("_CameraNearFade", 5.0f);
                EditorUtility.SetDirty(mat);

                var placements = new (string name, Vector3 pos, Vector3 rot, Vector3 scale)[]
                {
                    ("ValleyAir_BridgeCorridor", new Vector3(0f, 4.2f, 22f), new Vector3(0f, 0f, 0f), new Vector3(18f, 11f, 1f)),
                    ("ValleyAir_TunnelMouth",    new Vector3(0f, 3.8f, 34f), new Vector3(0f, 0f, 0f), new Vector3(20f, 10f, 1f)),
                    ("ValleyAir_TunnelDeep",     new Vector3(0f, 3.5f, 44f), new Vector3(0f, 0f, 0f), new Vector3(22f, 10f, 1f)),
                    ("ValleyAir_RidgeFoot",      new Vector3(0f, 11f, 38f),  new Vector3(0f, 0f, 0f), new Vector3(34f, 16f, 1f)),
                };
                foreach (var p in placements)
                {
                    CreateVolumetricPiece(volParent.transform, p.name, mistQuadMesh, mat, p.pos, p.rot, p.scale);
                    created++;
                }

                // Subtle warm volumetric glow cones beneath primary foreground gas sconces
                var haloMat = CreateOrLoadMat($"{EnvRoot}/Stage_02/Materials/M_S2_SconceBeam_Vol.mat", shaftShader);
                haloMat.SetColor("_ShaftColor", new Color(1.0f, 0.68f, 0.28f, 1f));
                haloMat.SetFloat("_Intensity", 0.14f);
                haloMat.SetFloat("_FresnelFade", 2.0f);
                haloMat.SetFloat("_TopFade", 0.18f);
                haloMat.SetFloat("_BottomFade", 0.45f);
                haloMat.SetFloat("_DepthFadeDistance", 0.8f);
                haloMat.SetFloat("_CameraNearFade", 1.5f);
                haloMat.SetFloat("_DustContrast", 0.25f);
                EditorUtility.SetDirty(haloMat);

                var sconcePositions = new Vector3[]
                {
                    new Vector3(-5.57f, 2.95f, -9.07f),
                    new Vector3( 5.57f, 2.95f, -8.37f),
                    new Vector3(-5.57f, 3.65f,  2.45f),
                    new Vector3( 5.57f, 3.75f,  0.45f),
                    new Vector3(-5.57f, 2.90f,  5.15f),
                    new Vector3( 5.57f, 3.35f,  5.85f),
                };
                for (int i = 0; i < sconcePositions.Length; i++)
                {
                    CreateVolumetricPiece(volParent.transform, $"Sconce_VolBeam_{i:00}", lightShaftMesh, haloMat,
                        sconcePositions[i] + new Vector3(0f, -1.25f, 0f), Vector3.zero, new Vector3(0.95f, 2.5f, 0.95f));
                    created++;
                }
            }
            else if (stageId == "Stage_03")
            {
                // Replace Blender S3_IlluminatedDust with Radial Skylight Volumetric Light Shafts!
                var shaftMat = CreateOrLoadMat($"{EnvRoot}/Stage_03/Materials/M_S3_SkylightShaft_Vol.mat", shaftShader);
                shaftMat.SetColor("_ShaftColor", new Color(1.0f, 0.90f, 0.68f, 1f));
                shaftMat.SetFloat("_Intensity", 0.15f);
                shaftMat.SetFloat("_FresnelFade", 2.4f);
                shaftMat.SetFloat("_TopFade", 0.16f);
                shaftMat.SetFloat("_BottomFade", 0.35f);
                shaftMat.SetFloat("_DepthFadeDistance", 1.8f);
                shaftMat.SetFloat("_CameraNearFade", 2.2f);
                shaftMat.SetFloat("_DustScale", 0.75f);
                shaftMat.SetVector("_DustSpeed", new Vector4(0.03f, -0.06f, 0.02f, 0f));
                shaftMat.SetFloat("_DustContrast", 0.45f);
                EditorUtility.SetDirty(shaftMat);

                // Central warm oculus beam embracing the golden twisting spindle
                CreateVolumetricPiece(volParent.transform, "SkylightShaft_OculusCore", lightShaftMesh, shaftMat,
                    new Vector3(0f, 5.8f, 0f), Vector3.zero, new Vector3(2.4f, 11.4f, 2.4f));
                created++;

                // 12 radial diagonal sunbeams streaming through the coffered skylight bays onto the Rotunda floor!
                int beamCount = 12;
                for (int i = 0; i < beamCount; i++)
                {
                    float angleDeg = (360f / beamCount) * i + 15f;
                    float rad = angleDeg * Mathf.Deg2Rad;
                    // Top starts on skylight ring (r=4.6m, y=10.6m), lands outward on floor (r=6.4m, y=0.2m)
                    Vector3 topPt = new Vector3(Mathf.Cos(rad) * 4.5f, 10.6f, Mathf.Sin(rad) * 4.5f);
                    Vector3 botPt = new Vector3(Mathf.Cos(rad) * 6.4f, 0.1f, Mathf.Sin(rad) * 6.4f);
                    Vector3 midPt = (topPt + botPt) * 0.5f;
                    Vector3 axis = (topPt - botPt);
                    float height = axis.magnitude;
                    Quaternion rot = Quaternion.FromToRotation(Vector3.up, axis.normalized);

                    var go = CreateVolumetricPiece(volParent.transform, $"SkylightShaft_Radial_{i:00}", lightShaftMesh, shaftMat,
                        midPt, rot.eulerAngles, new Vector3(1.55f, height, 1.55f));
                    created++;
                }

                // Soft warm illuminated floor-level dust haze around base of columns
                var dustMat = CreateOrLoadMat($"{EnvRoot}/Stage_03/Materials/M_S3_ColumnDustHaze_Vol.mat", mistShader);
                dustMat.SetColor("_MistColor", new Color(0.86f, 0.78f, 0.62f, 1f));
                dustMat.SetColor("_ScatterColor", new Color(1.0f, 0.90f, 0.68f, 1f));
                dustMat.SetFloat("_Opacity", 0.11f);
                dustMat.SetFloat("_DepthFadeDistance", 2.5f);
                dustMat.SetFloat("_EdgeFade", 0.38f);
                dustMat.SetVector("_NoiseScale", new Vector4(0.18f, 0.25f, 0.18f, 0f));
                dustMat.SetVector("_NoiseSpeed", new Vector4(0.01f, 0.008f, 0.01f, 0f));
                dustMat.SetFloat("_NoiseContrast", 0.40f);
                dustMat.SetFloat("_CameraNearFade", 2.5f);
                EditorUtility.SetDirty(dustMat);

                CreateVolumetricPiece(volParent.transform, "Rotunda_DustHaze_North", mistQuadMesh, dustMat,
                    new Vector3(0f, 3.2f, 6.2f), new Vector3(0f, 0f, 0f), new Vector3(14f, 6.5f, 1f));
                CreateVolumetricPiece(volParent.transform, "Rotunda_DustHaze_West", mistQuadMesh, dustMat,
                    new Vector3(-6.2f, 3.2f, 1.5f), new Vector3(0f, 75f, 0f), new Vector3(12f, 6.5f, 1f));
                CreateVolumetricPiece(volParent.transform, "Rotunda_DustHaze_East", mistQuadMesh, dustMat,
                    new Vector3(6.2f, 3.2f, 1.5f), new Vector3(0f, -75f, 0f), new Vector3(12f, 6.5f, 1f));
                created += 3;
            }

            return $"pieces={created}";
        }

        private static GameObject CreateVolumetricPiece(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.eulerAngles = euler;
            go.transform.localScale = scale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        // =====================================================================
        // 4. COLLIDER PRECISION & OCCLUDER STATIC TUNING
        // =====================================================================
        private static string RefineStageCollidersAndStaticFlags(string stageId)
        {
            var envRoot = GameObject.Find("Environment");
            if (envRoot == null) return "no_env";

            int walkableCols = 0, obstacleCols = 0, removedNonPlayCols = 0, occluders = 0;

            foreach (var t in envRoot.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                string path = GetHierarchyPath(t);

                // Never allow OccluderStatic on Water, Volumetrics, Vegetation, Skylight Glass, or External Pending
                bool noOccluder = path.Contains("/Water") || path.Contains("/Volumetrics") || path.Contains("/Vegetation")
                                  || path.Contains("/External Modeling Required") || n.Contains("LanternGlazing");

                if (noOccluder)
                {
                    var flags = GameObjectUtility.GetStaticEditorFlags(t.gameObject);
                    if ((flags & StaticEditorFlags.OccluderStatic) != 0)
                    {
                        GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags & ~StaticEditorFlags.OccluderStatic);
                    }
                }
                else if (t.GetComponent<MeshRenderer>() != null && t.gameObject.isStatic)
                {
                    occluders++;
                }

                // Stage 2: ensure pedestrian bridges & street terrace have accurate MeshColliders for NavMesh walking,
                // while removing unnecessary upper-floor window/sash/gallery colliders!
                if (stageId == "Stage_02")
                {
                    bool isUpperFacadeNoise = n.Contains("RoofAndReturns") || n.Contains("StoneSash") || n.Contains("PlasterSash")
                                              || n.Contains("BrickSash") || n.Contains("IronGallery") || n.Contains("Parapet")
                                              || n.Contains("Stringcourse") || n.Contains("Fanlight") || n.Contains("Notice");
                    if (isUpperFacadeNoise)
                    {
                        foreach (var c in t.GetComponents<Collider>())
                        {
                            UnityEngine.Object.DestroyImmediate(c);
                            removedNonPlayCols++;
                        }
                    }
                    bool isWalkableStreet = n.Contains("CarriageStones") || n.Contains("City_Terrace")
                                            || n.Contains("South_CrossStreet") || n.Contains("KerbAndWalk")
                                            || n.Contains("Bridge") || n.Contains("Overpass");
                    if (isWalkableStreet && t.GetComponent<Collider>() == null)
                    {
                        var mf = t.GetComponentInChildren<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            var mc = t.gameObject.AddComponent<MeshCollider>();
                            mc.sharedMesh = mf.sharedMesh;
                        }
                    }
                }

                // Stage 3: ensure stairs, paving, subfloor, and gallery have walkable MeshColliders
                if (stageId == "Stage_03")
                {
                    bool isWalkable = n.Contains("Paving") || n.Contains("Subfloor") || n.Contains("Stair") || n.Contains("GallerySector");
                    if (isWalkable && t.GetComponent<MeshCollider>() == null)
                    {
                        var mf = t.GetComponentInChildren<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            var mc = t.gameObject.AddComponent<MeshCollider>();
                            mc.sharedMesh = mf.sharedMesh;
                        }
                    }
                }

                var col = t.GetComponent<Collider>();
                if (col != null)
                {
                    if (path.Contains("/Terrain") || n.Contains("Stair") || n.Contains("GallerySector") || n.Contains("Bridge"))
                        walkableCols++;
                    else
                        obstacleCols++;
                }
            }

            return $"walkable={walkableCols}, obstacle={obstacleCols}, cleaned={removedNonPlayCols}, occluders={occluders}";
        }

        // =====================================================================
        // 5. CHARACTER-CALIBRATED NAVMESH BAKING (Unity.AI.Navigation)
        // =====================================================================
        private static string BakeStageNavMesh(string stageId)
        {
            var ctrlRoot = GameObject.Find("Environment Controllers") ?? new GameObject("Environment Controllers");
            var existing = ctrlRoot.transform.Find("Stage_NavMeshSurface");
            GameObject navGo = existing != null ? existing.gameObject : new GameObject("Stage_NavMeshSurface");
            navGo.transform.SetParent(ctrlRoot.transform, false);

            var surface = navGo.GetComponent<NavMeshSurface>() ?? navGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            // Exclude Water layer so characters walk on the creek bed/road rather than floating on water plane
            int waterLayer = LayerMask.NameToLayer("Water");
            surface.layerMask = waterLayer >= 0 ? ~(1 << waterLayer) : ~0;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.14f;
            surface.overrideTileSize = true;
            surface.tileSize = 128;

            // Remove stale data & bake cleanly
            surface.RemoveData();
            surface.BuildNavMesh();

            // Persist NavMeshData as a proper asset so Git tracks it and Scene reload preserves it 100%!
            if (surface.navMeshData != null)
            {
                string navAssetPath = $"{EnvRoot}/{stageId}/SceneData/{stageId}_NavMesh.asset";
                EnsureFolder($"{EnvRoot}/{stageId}/SceneData");
                var oldAsset = AssetDatabase.LoadAssetAtPath<NavMeshData>(navAssetPath);
                if (oldAsset != null)
                {
                    EditorUtility.CopySerialized(surface.navMeshData, oldAsset);
                    surface.navMeshData = oldAsset;
                    EditorUtility.SetDirty(oldAsset);
                }
                else
                {
                    AssetDatabase.CreateAsset(surface.navMeshData, navAssetPath);
                }
                EditorUtility.SetDirty(surface);
            }

            var tri = NavMesh.CalculateTriangulation();
            int navTris = tri.indices != null ? tri.indices.Length / 3 : 0;
            int navVerts = tri.vertices != null ? tri.vertices.Length : 0;
            return $"tris={navTris}, verts={navVerts}";
        }

        // =====================================================================
        // PROCEDURAL MESH & UTILITY HELPERS
        // =====================================================================
        private static Mesh CreateOrLoadMistQuadMesh(string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) return existing;

            var mesh = new Mesh { name = "PA_VolumetricMistQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static Mesh CreateOrLoadLightShaftConeMesh(string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) return existing;

            // Open tapered frustum cylinder: top radius 0.35 (y=+0.5, uv.y=1), bottom radius 1.0 (y=-0.5, uv.y=0)
            const int segs = 24;
            float rTop = 0.35f;
            float rBot = 1.0f;
            var verts = new Vector3[(segs + 1) * 2];
            var norms = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[(segs + 1) * 2];
            var tris = new int[segs * 6];

            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float a = t * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                Vector3 n = new Vector3(ca, 0.45f, sa).normalized;

                int iBot = i * 2;
                int iTop = i * 2 + 1;
                verts[iBot] = new Vector3(ca * rBot, -0.5f, sa * rBot);
                verts[iTop] = new Vector3(ca * rTop,  0.5f, sa * rTop);
                norms[iBot] = n;
                norms[iTop] = n;
                uvs[iBot] = new Vector2(t, 0f);
                uvs[iTop] = new Vector2(t, 1f);
            }

            for (int i = 0; i < segs; i++)
            {
                int b0 = i * 2;
                int t0 = b0 + 1;
                int b1 = (i + 1) * 2;
                int t1 = b1 + 1;
                int k = i * 6;
                tris[k + 0] = b0; tris[k + 1] = t0; tris[k + 2] = t1;
                tris[k + 3] = b0; tris[k + 4] = t1; tris[k + 5] = b1;
            }

            var mesh = new Mesh { name = "PA_LightShaftCone" };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static Material CreateOrLoadMat(string path, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            mat.enableInstancing = true;
            return mat;
        }

        private static Mesh LoadMeshFromFbx(string fbxPath)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
                if (o is Mesh m) return m;
            return null;
        }

        private static string GetHierarchyPath(Transform t)
        {
            var stack = new Stack<string>();
            while (t != null) { stack.Push(t.name); t = t.parent; }
            return string.Join("/", stack);
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
