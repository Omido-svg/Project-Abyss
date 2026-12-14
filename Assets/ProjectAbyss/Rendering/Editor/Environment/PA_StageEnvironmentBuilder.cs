using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ProjectAbyss.Rendering.Editor
{
    /// <summary>
    /// Builds Project Abyss Stage 1~3 Unity Environment Assets (Texture Import, FBX Import,
    /// PA_Environment HLSL Materials, Shared/Stage Prefabs, and Independent Stage Scenes)
    /// from exported Blender layout JSON descriptors.
    /// </summary>
    public static class PA_StageEnvironmentBuilder
    {
        private const string EnvShaderName = "ProjectAbyss/Toon/Environment";
        private const string DiffuseRampPath = "Assets/ProjectAbyss/Rendering/Textures/Shared/T_Toon_DiffuseRamp.png";
        private const string SpecularRampPath = "Assets/ProjectAbyss/Rendering/Textures/Shared/T_Toon_SpecularRamp.png";
        private const string EnvAssetRoot = "Assets/ProjectAbyss/Environments";
        private const string StageSceneRoot = "Assets/5. Scenes/Stages";

        [Serializable]
        private class LayoutRoot
        {
            public string stage_id;
            public string source_blend;
            public int unique_mesh_count;
            public int instance_count;
            public int material_count;
            public int texture_count;
            public List<MeshEntry> meshes;
            public List<TextureEntry> textures;
            public List<InstanceEntry> instances;
            public List<CameraEntry> cameras;
            public List<LightEntry> lights;
        }

        [Serializable]
        private class MeshEntry
        {
            public string export_name;
            public string mesh_asset_path;
            public bool shared;
            public int tris;
            public List<string> uv_layers;
            public List<string> color_attributes;
            public List<string> default_materials;
        }

        [Serializable]
        private class TextureEntry
        {
            public string asset_path;
            public string filename;
            public bool is_linear;
            public string blender_colorspace;
            public int[] size;
            public bool shared;
        }

        [Serializable]
        private class MaterialEntry
        {
            public string name;
            public bool shared;
            public float[] base_color_linear;
            public string base_map;
            public int base_uv;
            public float[] base_tiling;
            public float[] base_offset;
            public bool base_is_pigment_linear;
            public float metallic;
            public float roughness;
            public string roughness_map;
            public int roughness_uv;
            public string normal_map;
            public int normal_uv;
            public float normal_scale;
            public string occlusion_map;
            public float[] emission_color_linear;
            public float emission_strength;
            public string emission_map;
            public int emission_uv;
            public float unlit_blend;
            public int vertex_color_mode;
            public bool enable_world_noise;
            public float[] noise_scale;
            public float[] noise_color_a;
            public float[] noise_color_b;
            public bool enable_height_haze;
            public float height_haze_min_y;
            public float height_haze_max_y;
            public float height_haze_strength;
            public float[] height_haze_color;
            public bool skip_shadow_caster;
            public bool double_sided;
            public bool alpha_clip;
            public bool enable_wind;
            public bool enable_water_flow;
            public string material_class;
        }

        [Serializable]
        private class InstanceEntry
        {
            public string name;
            public string mesh_export_name;
            public string mesh_asset_path;
            public bool shared_mesh;
            public string collection;
            public string category;
            public string collider_mode;
            public string static_mode;
            public float[] pos_u;
            public float[] forward_u;
            public float[] up_u;
            public float[] scale_u;
            public List<string> materials;
        }

        [Serializable]
        private class CameraEntry
        {
            public string name;
            public bool is_active;
            public float vfov_deg;
            public float clip_start;
            public float clip_end;
            public float[] pos_u;
            public float[] forward_u;
            public float[] up_u;
        }

        [Serializable]
        private class LightEntry
        {
            public string name;
            public string type;
            public float energy;
            public float[] color;
            public float[] pos_u;
            public float[] forward_u;
            public float[] up_u;
            public float spot_deg;
            public float spot_blend;
            public float size;
        }

        // JsonUtility doesn't parse dictionaries, so we extract materials via MiniJson helper
        public static string BuildStageFromJson(string jsonAbsolutePath)
        {
            if (!File.Exists(jsonAbsolutePath))
                return "ERROR: Layout JSON not found: " + jsonAbsolutePath;

            string rawJson = File.ReadAllText(jsonAbsolutePath);
            var layout = JsonUtility.FromJson<LayoutRoot>(rawJson);
            var materials = ParseMaterialsDict(rawJson);

            string stageId = layout.stage_id;
            var shader = Shader.Find(EnvShaderName);
            if (shader == null)
                return "ERROR: Shader not found: " + EnvShaderName;

            var diffuseRamp = AssetDatabase.LoadAssetAtPath<Texture2D>(DiffuseRampPath);
            var specularRamp = AssetDatabase.LoadAssetAtPath<Texture2D>(SpecularRampPath);

            EnsureFolder(StageSceneRoot);
            EnsureFolder($"{EnvAssetRoot}/Shared/Meshes");
            EnsureFolder($"{EnvAssetRoot}/Shared/Textures");
            EnsureFolder($"{EnvAssetRoot}/Shared/Materials");
            EnsureFolder($"{EnvAssetRoot}/Shared/Prefabs");
            EnsureFolder($"{EnvAssetRoot}/{stageId}/Meshes");
            EnsureFolder($"{EnvAssetRoot}/{stageId}/Textures");
            EnsureFolder($"{EnvAssetRoot}/{stageId}/Materials");
            EnsureFolder($"{EnvAssetRoot}/{stageId}/Prefabs");

            // 1. Collect which texture asset paths are used as normal maps
            var normalTexPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in materials)
            {
                if (!string.IsNullOrEmpty(kv.Value.normal_map))
                    normalTexPaths.Add(kv.Value.normal_map);
            }

            // 2. Configure Texture Importers (Color Space, Normal Map, Mipmaps, Compression)
            int texConfigured = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var tex in layout.textures)
                {
                    var ti = AssetImporter.GetAtPath(tex.asset_path) as TextureImporter;
                    if (ti == null) continue;
                    bool isNormal = normalTexPaths.Contains(tex.asset_path)
                                    || tex.filename.IndexOf("Normal", StringComparison.OrdinalIgnoreCase) >= 0;

                    bool dirty = false;
                    if (isNormal)
                    {
                        if (ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                        if (ti.convertToNormalmap) { ti.convertToNormalmap = false; dirty = true; }
                        if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                    }
                    else
                    {
                        if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; dirty = true; }
                        bool wantSrgb = !tex.is_linear;
                        if (ti.sRGBTexture != wantSrgb) { ti.sRGBTexture = wantSrgb; dirty = true; }
                        var wantComp = tex.is_linear ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
                        if (ti.textureCompression != wantComp) { ti.textureCompression = wantComp; dirty = true; }
                    }

                    if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
                    if (ti.anisoLevel != 4) { ti.anisoLevel = 4; dirty = true; }
                    if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
                    if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }

                    if (dirty)
                    {
                        ti.SaveAndReimport();
                        texConfigured++;
                    }
                }

                // 3. Configure FBX ModelImporters (Keep InPrefab material names so submesh slot order is 100% exact!)
                foreach (var me in layout.meshes)
                {
                    var mi = AssetImporter.GetAtPath(me.mesh_asset_path) as ModelImporter;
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
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.Refresh();

            // 4. Create / Update Shared & Stage Materials using PA_Environment shader
            var matMap = new Dictionary<string, Material>();
            foreach (var kv in materials)
            {
                var spec = kv.Value;
                string matFolder = spec.shared ? $"{EnvAssetRoot}/Shared/Materials" : $"{EnvAssetRoot}/{stageId}/Materials";
                string matPath = $"{matFolder}/M_{Sanitize(spec.name)}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else if (mat.shader != shader)
                {
                    mat.shader = shader;
                }

                ApplyMaterialSpec(mat, spec, stageId, diffuseRamp, specularRamp);
                EditorUtility.SetDirty(mat);
                matMap[spec.name] = mat;
            }
            AssetDatabase.SaveAssets();

            // 5. Build Shared & Stage Prefabs (1 Prefab per unique Mesh asset, clean Identity root!)
            // CRITICAL: Match each FBX submesh to its exact PA_Environment material by FBX slot material NAME,
            // because Blender FBX export reorders submeshes by first-used face order rather than mesh.materials index!
            var prefabMap = new Dictionary<string, GameObject>();
            var fbxSlotOrderMap = new Dictionary<string, string[]>();
            var meshDefaultBlenderMats = new Dictionary<string, List<string>>();
            var meshColliderModeHint = new Dictionary<string, string>();
            foreach (var inst in layout.instances)
            {
                if (!meshColliderModeHint.ContainsKey(inst.mesh_export_name))
                    meshColliderModeHint[inst.mesh_export_name] = inst.collider_mode;
            }

            foreach (var me in layout.meshes)
            {
                var meshAsset = LoadMeshFromFbx(me.mesh_asset_path);
                if (meshAsset == null)
                {
                    Debug.LogError($"[PA_StageEnv] Failed to load Mesh from {me.mesh_asset_path}");
                    continue;
                }

                // Read actual FBX submesh material names in exact Unity submesh order
                var fbxGo = AssetDatabase.LoadAssetAtPath<GameObject>(me.mesh_asset_path);
                var fbxMr = fbxGo != null ? fbxGo.GetComponentInChildren<MeshRenderer>() : null;
                int slotCount = Math.Max(1, meshAsset.subMeshCount);
                var fbxSlotNames = new string[slotCount];
                for (int i = 0; i < slotCount; i++)
                {
                    string fbxName = (fbxMr != null && i < fbxMr.sharedMaterials.Length && fbxMr.sharedMaterials[i] != null)
                        ? fbxMr.sharedMaterials[i].name
                        : ((me.default_materials != null && i < me.default_materials.Count) ? me.default_materials[i] : null);
                    fbxSlotNames[i] = fbxName;
                }
                fbxSlotOrderMap[me.export_name] = fbxSlotNames;
                meshDefaultBlenderMats[me.export_name] = me.default_materials;

                string prefabFolder = me.shared ? $"{EnvAssetRoot}/Shared/Prefabs" : $"{EnvAssetRoot}/{stageId}/Prefabs";
                string prefabPath = $"{prefabFolder}/PF_{Sanitize(me.export_name)}.prefab";

                var tempGo = new GameObject(me.export_name);
                var mf = tempGo.AddComponent<MeshFilter>();
                mf.sharedMesh = meshAsset;
                var mr = tempGo.AddComponent<MeshRenderer>();

                var mats = new Material[slotCount];
                for (int i = 0; i < slotCount; i++)
                {
                    string mname = fbxSlotNames[i];
                    if (!string.IsNullOrEmpty(mname) && matMap.TryGetValue(mname, out var m))
                        mats[i] = m;
                    else if (me.default_materials != null && i < me.default_materials.Count && !string.IsNullOrEmpty(me.default_materials[i]) && matMap.TryGetValue(me.default_materials[i], out var fallbackM))
                        mats[i] = fallbackM;
                }
                mr.sharedMaterials = mats;

                // Selective Collider on Prefab (never blind MeshCollider everywhere!)
                string colMode = meshColliderModeHint.TryGetValue(me.export_name, out var cm) ? cm : "none";
                if (colMode == "mesh_walkable")
                {
                    var mc = tempGo.AddComponent<MeshCollider>();
                    mc.sharedMesh = meshAsset;
                }
                else if (colMode == "box_walkable" || colMode == "box_solid")
                {
                    var bc = tempGo.AddComponent<BoxCollider>();
                    bc.center = meshAsset.bounds.center;
                    bc.size = meshAsset.bounds.size;
                }

                var savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempGo, prefabPath);
                UnityEngine.Object.DestroyImmediate(tempGo);
                prefabMap[me.export_name] = savedPrefab;
            }
            AssetDatabase.SaveAssets();

            // 6. Build Independent Stage Scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var envRoot = new GameObject("Environment");
            var catRoots = new Dictionary<string, Transform>();
            string[] categories =
            {
                "Terrain", "Architecture", "Modular Structures", "Props",
                "Rocks", "Vegetation", "Water", "Background", "External Modeling Required"
            };
            foreach (var cat in categories)
            {
                var go = new GameObject(cat);
                go.transform.SetParent(envRoot.transform, false);
                catRoots[cat] = go.transform;
            }

            var lightingRoot = new GameObject("Lighting");
            var volumeRoot = new GameObject("Volume");
            var camerasRoot = new GameObject("Cameras");
            var controllersRoot = new GameObject("Environment Controllers");

            // Subfolder cache for massive scatter groups (keeps Hierarchy clean!)
            var subGroupCache = new Dictionary<string, Transform>();
            Transform GetParentForInstance(InstanceEntry inst)
            {
                if (!catRoots.TryGetValue(inst.category, out var parent))
                    parent = catRoots["Props"];

                if (inst.category == "External Modeling Required")
                {
                    string sub = inst.collection.Contains("/") ? inst.collection.Substring(inst.collection.LastIndexOf('/') + 1) : "External_Pending";
                    return GetOrCreateSub(parent, sub, subGroupCache);
                }
                if (inst.category == "Vegetation")
                {
                    string mn = inst.mesh_export_name;
                    if (mn.StartsWith("KIT_Spruce")) return GetOrCreateSub(parent, "Spruce_Backdrop", subGroupCache);
                    if (mn.StartsWith("KIT_Sedge") || mn.StartsWith("KIT_Burnet")) return GetOrCreateSub(parent, "Sedge_Grass", subGroupCache);
                    if (mn.StartsWith("KIT_BogPine")) return GetOrCreateSub(parent, "BogPines", subGroupCache);
                }
                if (inst.category == "Rocks" && inst.mesh_export_name.StartsWith("KIT_Moorstone"))
                {
                    return GetOrCreateSub(parent, "Moorstones", subGroupCache);
                }
                if (inst.category == "Rocks" && inst.mesh_export_name.StartsWith("S2_CRAG"))
                {
                    return GetOrCreateSub(parent, "S2_CRAG_Rocks", subGroupCache);
                }
                return parent;
            }

            // Instantiate all objects via Prefab references
            int placed = 0;
            StaticEditorFlags staticEnvFlags = StaticEditorFlags.BatchingStatic
                                             | StaticEditorFlags.OccluderStatic
                                             | StaticEditorFlags.OccludeeStatic
                                             | StaticEditorFlags.ContributeGI;

            foreach (var inst in layout.instances)
            {
                if (!prefabMap.TryGetValue(inst.mesh_export_name, out var prefab) || prefab == null)
                    continue;

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.name = inst.name;
                go.transform.SetParent(GetParentForInstance(inst), false);

                Vector3 pos = ToVec3(inst.pos_u);
                Vector3 fwd = ToVec3(inst.forward_u);
                Vector3 up = ToVec3(inst.up_u);
                Vector3 scl = ToVec3(inst.scale_u);

                go.transform.position = pos;
                if (fwd.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-6f)
                    go.transform.rotation = Quaternion.LookRotation(fwd.normalized, up.normalized);
                else
                    go.transform.rotation = Quaternion.identity;
                go.transform.localScale = scl;

                // Apply per-object material overrides ONLY if Blender object overrides mesh default material names
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null && inst.materials != null && inst.materials.Count > 0)
                {
                    if (meshDefaultBlenderMats.TryGetValue(inst.mesh_export_name, out var defBlenderMats)
                        && fbxSlotOrderMap.TryGetValue(inst.mesh_export_name, out var fbxSlots)
                        && defBlenderMats != null)
                    {
                        // Build remap from default Blender material name -> overridden object material name
                        var overrideByDefaultName = new Dictionary<string, string>();
                        int minLen = Math.Min(defBlenderMats.Count, inst.materials.Count);
                        for (int k = 0; k < minLen; k++)
                        {
                            if (!string.IsNullOrEmpty(defBlenderMats[k]) && !string.IsNullOrEmpty(inst.materials[k])
                                && defBlenderMats[k] != inst.materials[k])
                            {
                                overrideByDefaultName[defBlenderMats[k]] = inst.materials[k];
                            }
                        }

                        if (overrideByDefaultName.Count > 0)
                        {
                            var curMats = mr.sharedMaterials;
                            var overrideMats = new Material[curMats.Length];
                            bool differs = false;
                            for (int i = 0; i < curMats.Length; i++)
                            {
                                Material desired = curMats[i];
                                string slotDefName = i < fbxSlots.Length ? fbxSlots[i] : null;
                                if (!string.IsNullOrEmpty(slotDefName)
                                    && overrideByDefaultName.TryGetValue(slotDefName, out var targetMatName)
                                    && matMap.TryGetValue(targetMatName, out var om))
                                {
                                    desired = om;
                                }
                                overrideMats[i] = desired;
                                if (desired != curMats[i]) differs = true;
                            }
                            if (differs) mr.sharedMaterials = overrideMats;
                        }
                    }

                    // Distant backdrop / unlit meshes should not cast shadows across the playable area
                    if (inst.category == "Background")
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                    // Massive low-poly distant spruce backdrop should not cast heavy shadows
                    if (inst.mesh_export_name.StartsWith("KIT_Spruce"))
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                }

                // Static Flags: keep wind_dynamic / water_dynamic non-BatchingStatic so vertex wind & GPU Instancing work
                if (inst.static_mode == "static" && inst.category != "External Modeling Required")
                {
                    // Avoid Unity static batching on massive 3000+ GPU-instanced scatter sets (GPU Instancing is faster!)
                    bool isHighCountInstanced = inst.mesh_export_name.StartsWith("KIT_Spruce")
                                                || inst.mesh_export_name.StartsWith("KIT_Sedge")
                                                || inst.mesh_export_name.StartsWith("KIT_Burnet")
                                                || inst.mesh_export_name.StartsWith("KIT_Moorstone");
                    if (!isHighCountInstanced)
                    {
                        GameObjectUtility.SetStaticEditorFlags(go, staticEnvFlags);
                    }
                }

                placed++;
            }

            // 7. Setup Stage-Specific Lighting, Atmosphere, Volume & Cameras
            SetupStageAtmosphereAndLighting(stageId, layout, lightingRoot.transform, volumeRoot.transform);
            SetupStageCameras(stageId, layout, camerasRoot.transform);

            // 8. Save Scene & Assets
            string scenePath = $"{StageSceneRoot}/{stageId}.unity";
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return $"SUCCESS [{stageId}]: saved={saved} scene={scenePath} | meshes={prefabMap.Count} mats={matMap.Count} textures={layout.textures.Count} (reimported={texConfigured}) placed={placed}";
        }

        private static Transform GetOrCreateSub(Transform parent, string name, Dictionary<string, Transform> cache)
        {
            string key = parent.name + "/" + name;
            if (!cache.TryGetValue(key, out var t))
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                t = go.transform;
                cache[key] = t;
            }
            return t;
        }

        private static void ApplyMaterialSpec(
            Material mat,
            MaterialEntry spec,
            string stageId,
            Texture2D diffuseRamp,
            Texture2D specularRamp)
        {
            mat.enableInstancing = true;
            mat.SetFloat("_PA_MaterialRole", 4f);
            mat.SetFloat("_Cull", (spec.double_sided || spec.name == "S3_OpalineGlass") ? 0f : 2f);
            mat.SetFloat("_AlphaClip", spec.alpha_clip ? 1f : 0f);
            mat.SetFloat("_PA_SkipShadowCaster", spec.skip_shadow_caster ? 1f : 0f);

            // Base Color (convert Blender Linear RGB -> Unity sRGB Color property so GPU receives exact Linear!)
            Color baseCol = LinearArrToUnityColor(spec.base_color_linear);
            mat.SetColor("_BaseColor", baseCol);

            Texture2D baseTex = !string.IsNullOrEmpty(spec.base_map) ? AssetDatabase.LoadAssetAtPath<Texture2D>(spec.base_map) : null;
            mat.SetTexture("_BaseMap", baseTex);
            mat.SetFloat("_BaseUVSet", spec.base_uv);
            if (spec.base_tiling != null && spec.base_tiling.Length >= 2)
                mat.SetTextureScale("_BaseMap", new Vector2(spec.base_tiling[0], spec.base_tiling[1]));
            if (spec.base_offset != null && spec.base_offset.Length >= 2)
                mat.SetTextureOffset("_BaseMap", new Vector2(spec.base_offset[0], spec.base_offset[1]));

            // Normal Map
            Texture2D nrmTex = !string.IsNullOrEmpty(spec.normal_map) ? AssetDatabase.LoadAssetAtPath<Texture2D>(spec.normal_map) : null;
            mat.SetFloat("_UseNormalMap", nrmTex != null ? 1f : 0f);
            mat.SetTexture("_BumpMap", nrmTex);
            mat.SetFloat("_BumpScale", spec.normal_scale > 0.001f ? spec.normal_scale : 1f);
            mat.SetFloat("_BumpUVSet", spec.normal_uv);

            // Metallic & Smoothness / Roughness Map (auto-inverted in shader)
            mat.SetFloat("_Metallic", Mathf.Clamp01(spec.metallic));
            mat.SetFloat("_Smoothness", Mathf.Clamp01(1f - spec.roughness));
            Texture2D rghTex = !string.IsNullOrEmpty(spec.roughness_map) ? AssetDatabase.LoadAssetAtPath<Texture2D>(spec.roughness_map) : null;
            mat.SetFloat("_UseRoughnessMap", rghTex != null ? 1f : 0f);
            mat.SetTexture("_RoughnessMap", rghTex);
            mat.SetFloat("_RoughnessUVSet", spec.roughness_uv);
            mat.SetFloat("_RoughnessRemapMin", 0f);
            mat.SetFloat("_RoughnessRemapMax", 1f);

            // AO Map
            Texture2D aoTex = !string.IsNullOrEmpty(spec.occlusion_map) ? AssetDatabase.LoadAssetAtPath<Texture2D>(spec.occlusion_map) : null;
            mat.SetFloat("_UseOcclusionMap", aoTex != null ? 1f : 0f);
            mat.SetTexture("_OcclusionMap", aoTex);
            mat.SetFloat("_OcclusionStrength", aoTex != null ? 0.85f : 0f);

            // Emission & Unlit Backdrop
            Texture2D emisTex = !string.IsNullOrEmpty(spec.emission_map) ? AssetDatabase.LoadAssetAtPath<Texture2D>(spec.emission_map) : null;
            mat.SetFloat("_UseEmissionMap", emisTex != null ? 1f : 0f);
            mat.SetTexture("_EmissionMap", emisTex);
            mat.SetFloat("_EmissionUVSet", spec.emission_uv);
            float emStrength = spec.emission_strength;
            if (emStrength > 0.0001f)
            {
                // Clamp extreme Cycles emission values gracefully for URP Bloom/ACES
                float clampedStr = Mathf.Min(emStrength, 4.5f);
                if (spec.name == "S2_Massif_Atlas") clampedStr = 0.72f;
                if (spec.name == "S2_LanternAtlas_Flame") clampedStr = 6.0f;
                if (spec.name == "S2_FresnelLens") clampedStr = 6.5f;
                if (spec.name == "S2_SlitGlow") clampedStr = 3.8f;
                if (spec.name == "S1_Lantern") clampedStr = 6.0f;
                if (spec.name == "S3_OpalineGlass") clampedStr = 2.0f;
                if (spec.name == "S3_CarmineOptic") clampedStr = 2.0f;
                Color emCol = (spec.emission_color_linear != null && spec.emission_color_linear.Length >= 3)
                    ? new Color(spec.emission_color_linear[0], spec.emission_color_linear[1], spec.emission_color_linear[2], 1f)
                    : Color.white;
                if (spec.name == "S2_FresnelLens") emCol = new Color(1.0f, 0.88f, 0.66f, 1f);
                mat.SetColor("_EmissionColor", emCol);
                mat.SetFloat("_EmissionStrength", clampedStr);
            }
            else
            {
                mat.SetColor("_EmissionColor", Color.black);
                mat.SetFloat("_EmissionStrength", 0f);
            }
            float unlitVal = Mathf.Clamp01(spec.unlit_blend);
            if (spec.name == "S3_OpalineGlass") unlitVal = 0.72f;
            if (spec.name == "S2_FresnelLens" || spec.name == "S1_Lantern") unlitVal = 0.65f;
            mat.SetFloat("_PA_UnlitBlend", unlitVal);

            // Vertex Color & World Noise & Height Haze
            mat.SetFloat("_PA_VertexColorMode", spec.vertex_color_mode);
            mat.SetFloat("_PA_VertexColorStrength", 1f);

            mat.SetFloat("_PA_EnableWorldNoise", spec.enable_world_noise ? 1f : 0f);
            if (spec.enable_world_noise)
            {
                mat.SetVector("_PA_NoiseScale", new Vector4(spec.noise_scale[0], spec.noise_scale[1], spec.noise_scale[2], 0f));
                mat.SetFloat("_PA_NoiseStrength", 0.85f);
                mat.SetColor("_PA_NoiseColorA", LinearArrToUnityColor(spec.noise_color_a));
                mat.SetColor("_PA_NoiseColorB", LinearArrToUnityColor(spec.noise_color_b));
            }

            mat.SetFloat("_PA_EnableHeightHaze", spec.enable_height_haze ? 1f : 0f);
            if (spec.enable_height_haze)
            {
                mat.SetFloat("_PA_HeightHazeMinY", spec.height_haze_min_y);
                mat.SetFloat("_PA_HeightHazeMaxY", spec.height_haze_max_y);
                mat.SetFloat("_PA_HeightHazeStrength", Mathf.Clamp01(spec.height_haze_strength * 1.4f));
                mat.SetColor("_PA_HeightHazeColor", LinearArrToUnityColor(spec.height_haze_color));
            }

            // Shared Toon Ramps
            mat.SetTexture("_PA_DiffuseRamp", diffuseRamp);
            mat.SetTexture("_PA_SpecularRamp", specularRamp);
            mat.SetFloat("_PA_UseDiffuseRampTex", 1f);
            mat.SetFloat("_PA_ReceiveUrpShadows", 1f);

            // Stage-specific ambient shadow mood tint
            Color stageShadowTint = stageId switch
            {
                "Stage_01" => new Color(0.42f, 0.48f, 0.56f, 1f), // Misty highland blue-slate shadow
                "Stage_02" => new Color(0.28f, 0.36f, 0.34f, 1f), // Rainy verdigris industrial shadow
                "Stage_03" => new Color(0.42f, 0.37f, 0.33f, 1f), // Warm travertine & bronze chamber shadow
                _ => new Color(0.45f, 0.48f, 0.56f, 1f)
            };
            Color stageLitTint = stageId switch
            {
                "Stage_01" => new Color(1.00f, 0.99f, 0.96f, 1f),
                "Stage_02" => new Color(0.96f, 1.00f, 0.96f, 1f),
                "Stage_03" => new Color(1.02f, 0.97f, 0.90f, 1f),
                _ => Color.white
            };

            mat.SetColor("_PA_LitTint", stageLitTint);
            mat.SetColor("_PA_DefaultShadowTint", stageShadowTint);
            mat.SetFloat("_PA_ShadowThreshold", 0.46f);
            mat.SetFloat("_PA_ShadowSoftness", 0.10f);
            mat.SetFloat("_PA_IndirectStrength", stageId == "Stage_02" ? 0.55f : 0.45f);
            mat.SetFloat("_PA_IndirectMinFloor", stageId == "Stage_02" ? 0.16f : 0.14f);
            mat.SetFloat("_PA_EnableOutline", 0f);

            // Phase 5: Per-Material-Class HLSL Tuning
            mat.SetFloat("_PA_RimStrength", 0f);
            mat.SetFloat("_PA_RimPower", 3.5f);
            mat.SetFloat("_PA_EnvReflectStrength", 0f);
            mat.SetFloat("_PA_EnableWind", spec.enable_wind ? 1f : 0f);
            mat.SetFloat("_PA_EnableWaterFlow", spec.enable_water_flow ? 1f : 0f);

            switch (spec.material_class)
            {
                case "stone_concrete":
                    mat.SetFloat("_PA_UseSpecularRampTex", 0f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.09f));
                    mat.SetVector("_PA_RegionSpecExponent", new Vector4(16, 16, 16, 18f));
                    mat.SetVector("_PA_RegionSpecThreshold", new Vector4(0.8f, 0.8f, 0.8f, 0.84f));
                    mat.SetColor("_PA_DefaultSpecColor", new Color(0.82f, 0.85f, 0.88f, 1f));
                    if (!spec.enable_world_noise && (spec.name.Contains("Stone") || spec.name.Contains("Ashlar") || spec.name.Contains("Brick")))
                    {
                        mat.SetFloat("_PA_EnableWorldNoise", 1f);
                        mat.SetVector("_PA_NoiseScale", new Vector4(0.35f, 0.35f, 0.35f, 0f));
                        mat.SetFloat("_PA_NoiseStrength", 0.14f);
                        mat.SetColor("_PA_NoiseColorA", new Color(0.84f, 0.86f, 0.85f, 1f));
                        mat.SetColor("_PA_NoiseColorB", new Color(1.12f, 1.12f, 1.09f, 1f));
                    }
                    break;

                case "metal":
                    mat.SetFloat("_PA_UseSpecularRampTex", 1f);
                    mat.SetFloat("_PA_SpecSoftness", 0.06f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.52f));
                    mat.SetVector("_PA_RegionSpecExponent", new Vector4(16, 16, 16, 36f));
                    mat.SetVector("_PA_RegionSpecThreshold", new Vector4(0.75f, 0.75f, 0.75f, 0.72f));
                    mat.SetColor("_PA_DefaultSpecColor", new Color(1.0f, 0.94f, 0.82f, 1f));
                    mat.SetFloat("_PA_RimStrength", 0.22f);
                    mat.SetFloat("_PA_RimPower", 3.2f);
                    mat.SetColor("_PA_RimColor", stageId == "Stage_03" ? new Color(1.0f, 0.86f, 0.56f, 1f) : new Color(0.78f, 0.86f, 0.92f, 1f));
                    mat.SetFloat("_PA_EnvReflectStrength", 0.38f);
                    break;

                case "metal_rusted":
                    mat.SetFloat("_PA_UseSpecularRampTex", 1f);
                    mat.SetFloat("_PA_SpecSoftness", 0.10f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.22f));
                    mat.SetVector("_PA_RegionSpecExponent", new Vector4(16, 16, 16, 20f));
                    mat.SetVector("_PA_RegionSpecThreshold", new Vector4(0.78f, 0.78f, 0.78f, 0.78f));
                    mat.SetColor("_PA_DefaultSpecColor", new Color(0.92f, 0.76f, 0.64f, 1f));
                    mat.SetFloat("_PA_RimStrength", 0.12f);
                    mat.SetFloat("_PA_EnvReflectStrength", 0.14f);
                    break;

                case "wood":
                    mat.SetFloat("_PA_UseSpecularRampTex", 0f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.06f));
                    mat.SetVector("_PA_RegionSpecExponent", new Vector4(16, 16, 16, 14f));
                    mat.SetVector("_PA_RegionSpecThreshold", new Vector4(0.84f, 0.84f, 0.84f, 0.86f));
                    mat.SetColor("_PA_DefaultShadowTint", stageShadowTint * new Color(0.90f, 0.86f, 0.82f, 1f));
                    break;

                case "rock_mountain":
                    mat.SetFloat("_PA_UseSpecularRampTex", 0f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.08f));
                    mat.SetVector("_PA_RegionSpecExponent", new Vector4(16, 16, 16, 16f));
                    mat.SetVector("_PA_RegionSpecThreshold", new Vector4(0.82f, 0.82f, 0.82f, 0.84f));
                    if (!spec.enable_world_noise)
                    {
                        mat.SetFloat("_PA_EnableWorldNoise", 1f);
                        mat.SetVector("_PA_NoiseScale", new Vector4(0.18f, 0.24f, 0.18f, 0f));
                        mat.SetFloat("_PA_NoiseStrength", 0.20f);
                        mat.SetColor("_PA_NoiseColorA", new Color(0.78f, 0.84f, 0.82f, 1f));
                        mat.SetColor("_PA_NoiseColorB", new Color(1.14f, 1.16f, 1.12f, 1f));
                    }
                    break;

                case "wet_stone":
                    mat.SetFloat("_PA_UseSpecularRampTex", 1f);
                    mat.SetFloat("_PA_SpecSoftness", 0.08f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.42f));
                    mat.SetVector("_PA_RegionSpecExponent", new Vector4(16, 16, 16, 52f));
                    mat.SetVector("_PA_RegionSpecThreshold", new Vector4(0.75f, 0.75f, 0.75f, 0.76f));
                    mat.SetColor("_PA_DefaultSpecColor", new Color(0.74f, 0.84f, 0.78f, 1f));
                    mat.SetFloat("_PA_RimStrength", 0.08f);
                    mat.SetFloat("_PA_RimPower", 3.5f);
                    mat.SetColor("_PA_RimColor", new Color(0.45f, 0.62f, 0.56f, 1f));
                    mat.SetFloat("_PA_EnvReflectStrength", 0.14f);
                    break;

                case "vegetation":
                    mat.SetFloat("_PA_ShadowThreshold", 0.42f);
                    mat.SetFloat("_PA_ShadowSoftness", 0.14f);
                    mat.SetFloat("_PA_IndirectStrength", 0.58f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.03f));
                    if (spec.enable_wind)
                    {
                        mat.SetFloat("_PA_WindSpeed", 1.7f);
                        mat.SetFloat("_PA_WindAmplitude", spec.name.Contains("Needles") ? 0.018f : 0.028f);
                        mat.SetFloat("_PA_WindFrequency", 0.55f);
                    }
                    break;

                case "water":
                    mat.SetFloat("_PA_UseSpecularRampTex", 1f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.65f));
                    mat.SetVector("_PA_RegionSpecExponent", new Vector4(16, 16, 16, 64f));
                    mat.SetVector("_PA_RegionSpecThreshold", new Vector4(0.76f, 0.76f, 0.76f, 0.76f));
                    mat.SetColor("_PA_DefaultSpecColor", new Color(0.86f, 0.93f, 1.0f, 1f));
                    mat.SetFloat("_PA_RimStrength", 0.36f);
                    mat.SetFloat("_PA_RimPower", 2.6f);
                    mat.SetColor("_PA_RimColor", new Color(0.56f, 0.70f, 0.78f, 1f));
                    mat.SetFloat("_PA_EnvReflectStrength", 0.65f);
                    mat.SetVector("_PA_WaterFlowSpeed", new Vector4(0.025f, 0.055f, -0.018f, 0.038f));
                    mat.SetColor("_PA_WaterFresnelColor", new Color(0.48f, 0.60f, 0.66f, 1f));
                    break;

                case "emissive_glass":
                    mat.SetFloat("_PA_ReceiveUrpShadows", 0f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.25f));
                    break;

                case "backdrop_unlit":
                    mat.SetFloat("_PA_ReceiveUrpShadows", 0f);
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0f));
                    break;

                default:
                    mat.SetVector("_PA_RegionSpecStrength", new Vector4(0, 0, 0, 0.08f));
                    mat.SetVector("_PA_RegionSpecExponent", new Vector4(16, 16, 16, 20f));
                    mat.SetVector("_PA_RegionSpecThreshold", new Vector4(0.8f, 0.8f, 0.8f, 0.82f));
                    break;
            }
        }

        private static void SetupStageAtmosphereAndLighting(string stageId, LayoutRoot layout, Transform lightingRoot, Transform volumeRoot)
        {
            // Ambient & Fog matching each Stage's Blender World & Volume atmosphere
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;

            if (stageId == "Stage_01")
            {
                RenderSettings.ambientSkyColor = new Color(0.52f, 0.60f, 0.64f, 1f);
                RenderSettings.ambientEquatorColor = new Color(0.36f, 0.42f, 0.46f, 1f);
                RenderSettings.ambientGroundColor = new Color(0.18f, 0.18f, 0.16f, 1f);
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = new Color(0.52f, 0.60f, 0.61f, 1f);
                RenderSettings.fogDensity = 0.0024f;
            }
            else if (stageId == "Stage_02")
            {
                RenderSettings.ambientSkyColor = new Color(0.36f, 0.46f, 0.41f, 1f);
                RenderSettings.ambientEquatorColor = new Color(0.20f, 0.27f, 0.24f, 1f);
                RenderSettings.ambientGroundColor = new Color(0.10f, 0.13f, 0.11f, 1f);
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = new Color(0.38f, 0.49f, 0.43f, 1f);
                RenderSettings.fogDensity = 0.0105f;
            }
            else // Stage_03
            {
                RenderSettings.ambientSkyColor = new Color(0.78f, 0.75f, 0.68f, 1f);
                RenderSettings.ambientEquatorColor = new Color(0.52f, 0.48f, 0.42f, 1f);
                RenderSettings.ambientGroundColor = new Color(0.32f, 0.27f, 0.22f, 1f);
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = new Color(0.50f, 0.48f, 0.44f, 1f);
                RenderSettings.fogDensity = 0.0065f;
            }

            // Convert Blender Lights cleanly to Unity URP Lights
            bool hasDirectional = false;
            int pointCount = 0;
            int spotCount = 0;

            foreach (var l in layout.lights)
            {
                if (l.type == "SUN")
                {
                    var go = new GameObject(l.name);
                    go.transform.SetParent(lightingRoot, false);
                    var light = go.AddComponent<Light>();
                    light.type = LightType.Directional;
                    light.color = LinearArrToUnityColor(l.color);
                    light.intensity = stageId == "Stage_01" ? 1.85f : 1.05f;
                    light.shadows = LightShadows.Soft;
                    light.shadowStrength = stageId == "Stage_01" ? 0.78f : 0.72f;
                    light.shadowBias = 0.05f;
                    light.shadowNormalBias = 0.4f;
                    go.transform.rotation = Quaternion.LookRotation(ToVec3(l.forward_u).normalized, ToVec3(l.up_u).normalized);
                    RenderSettings.sun = light;
                    hasDirectional = true;
                }
                else if (l.type == "POINT")
                {
                    var go = new GameObject(l.name);
                    go.transform.SetParent(lightingRoot, false);
                    go.transform.position = ToVec3(l.pos_u);
                    var light = go.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = LinearArrToUnityColor(l.color);
                    // Calibrate Cycles Watt -> URP Point intensity
                    light.intensity = Mathf.Clamp(l.energy * 0.24f, 1.2f, 6.5f);
                    light.range = Mathf.Clamp(Mathf.Sqrt(l.energy) * 2.2f, 4.5f, 14f);
                    light.shadows = LightShadows.None;
                    pointCount++;
                }
                else if (l.type == "SPOT")
                {
                    var go = new GameObject(l.name);
                    go.transform.SetParent(lightingRoot, false);
                    go.transform.position = ToVec3(l.pos_u);
                    go.transform.rotation = Quaternion.LookRotation(ToVec3(l.forward_u).normalized, ToVec3(l.up_u).normalized);
                    var light = go.AddComponent<Light>();
                    light.type = LightType.Spot;
                    light.color = LinearArrToUnityColor(l.color);
                    // Stage 3 skylight spots cast radial shadows through bronze ribs while OpalineGlass skips ShadowCaster!
                    bool isPoolSpot = l.name == "Pool_Below_Oculus" || l.name == "Daylight_through_leaded_glass";
                    light.intensity = isPoolSpot ? 28f : Mathf.Clamp(l.energy * 0.014f, 2.5f, 14f);
                    light.range = 28f;
                    light.spotAngle = Mathf.Clamp(l.spot_deg, 25f, 125f);
                    light.innerSpotAngle = light.spotAngle * Mathf.Clamp01(1f - l.spot_blend);
                    light.shadows = isPoolSpot ? LightShadows.Soft : LightShadows.None;
                    light.shadowBias = 0.04f;
                    light.shadowNormalBias = 0.35f;
                    spotCount++;
                }
            }

            // Stage 3 Rotunda uses skylight AREA/SPOT instead of SUN: add a soft top-down Directional Sun for radial skylight shadows!
            if (!hasDirectional && stageId == "Stage_03")
            {
                var sunGo = new GameObject("Skylight_Directional_Key");
                sunGo.transform.SetParent(lightingRoot, false);
                var sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.color = new Color(1.0f, 0.91f, 0.74f, 1f);
                sun.intensity = 1.65f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.75f;
                sun.shadowBias = 0.04f;
                sun.shadowNormalBias = 0.35f;
                // Slightly angled zenith sun shining straight down through the radial bronze skylight ribs onto the travertine floor!
                sunGo.transform.rotation = Quaternion.Euler(78f, 18f, 0f);
                RenderSettings.sun = sun;

                // Warm interior bounce fill around the central optical core
                var coreFillGo = new GameObject("OpticalCore_WarmFill");
                coreFillGo.transform.SetParent(lightingRoot, false);
                coreFillGo.transform.position = new Vector3(0f, 3.2f, -3.5f);
                var cf = coreFillGo.AddComponent<Light>();
                cf.type = LightType.Point;
                cf.color = new Color(1.0f, 0.76f, 0.45f, 1f);
                cf.intensity = 5.5f;
                cf.range = 16f;
                cf.shadows = LightShadows.None;
            }

            // Stage 2 subtle street fill lights to echo Blender's Street Ambient / TunnelReveal area bounces
            if (stageId == "Stage_02")
            {
                var streetFill = new GameObject("Street_MistyFill");
                streetFill.transform.SetParent(lightingRoot, false);
                streetFill.transform.position = new Vector3(0f, 6.5f, 4f);
                var sf = streetFill.AddComponent<Light>();
                sf.type = LightType.Point;
                sf.color = new Color(0.68f, 0.86f, 0.78f, 1f);
                sf.intensity = 6.0f;
                sf.range = 26f;

                var tunnelFill = new GameObject("Tunnel_BackGlow");
                tunnelFill.transform.SetParent(lightingRoot, false);
                tunnelFill.transform.position = new Vector3(0f, 3.2f, 36f);
                var tf = tunnelFill.AddComponent<Light>();
                tf.type = LightType.Point;
                tf.color = new Color(0.62f, 0.92f, 0.78f, 1f);
                tf.intensity = 8.5f;
                tf.range = 24f;
            }

            // Add a Reflection Probe so metallic brass, wet cobbles, and creek water have clean reflections
            var probeGo = new GameObject("Stage_ReflectionProbe");
            probeGo.transform.SetParent(lightingRoot, false);
            probeGo.transform.position = stageId == "Stage_03" ? new Vector3(0f, 4.5f, 0f) : new Vector3(0f, 4f, 6f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(120f, 60f, 120f);
            probe.intensity = stageId == "Stage_03" ? 0.9f : 0.65f;

            // Global Post-Processing Volume (ACES Tonemapping + Subtle Bloom for lanterns & skylight)
            var volGo = new GameObject($"{stageId}_GlobalVolume");
            volGo.transform.SetParent(volumeRoot, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;

            EnsureFolder($"{EnvAssetRoot}/{stageId}/SceneData");
            string profilePath = $"{EnvAssetRoot}/{stageId}/SceneData/{stageId}_VolumeProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }
            profile.components.Clear();

            var tonemap = profile.Add<Tonemapping>(true);
            tonemap.mode.overrideState = true;
            tonemap.mode.value = TonemappingMode.ACES;

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.05f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = stageId == "Stage_03" ? 0.28f : 0.22f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.62f;

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = stageId == "Stage_02" ? 0.05f : (stageId == "Stage_03" ? 0.18f : 0.08f);
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 8f;

            EditorUtility.SetDirty(profile);
            vol.sharedProfile = profile;
        }

        private static void SetupStageCameras(string stageId, LayoutRoot layout, Transform camerasRoot)
        {
            Color skyBg = stageId switch
            {
                "Stage_01" => new Color(0.49f, 0.58f, 0.59f, 1f),
                "Stage_02" => new Color(0.44f, 0.54f, 0.49f, 1f),
                "Stage_03" => new Color(0.72f, 0.75f, 0.78f, 1f),
                _ => new Color(0.5f, 0.55f, 0.6f, 1f)
            };

            foreach (var c in layout.cameras)
            {
                var go = new GameObject(c.name);
                go.transform.SetParent(camerasRoot, false);
                go.transform.position = ToVec3(c.pos_u);
                go.transform.rotation = Quaternion.LookRotation(ToVec3(c.forward_u).normalized, ToVec3(c.up_u).normalized);

                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = Mathf.Clamp(c.vfov_deg, 15f, 110f);
                cam.nearClipPlane = Mathf.Max(0.1f, c.clip_start);
                cam.farClipPlane = Mathf.Max(400f, c.clip_end);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = skyBg;

                var urpData = go.AddComponent<UniversalAdditionalCameraData>();
                urpData.renderPostProcessing = true;
                urpData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

                if (c.is_active)
                {
                    go.tag = "MainCamera";
                    go.AddComponent<AudioListener>();
                    cam.enabled = true;
                }
                else
                {
                    cam.enabled = false;
                }
            }
        }

        private static Mesh LoadMeshFromFbx(string fbxPath)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            foreach (var o in all)
            {
                if (o is Mesh m) return m;
            }
            return null;
        }

        private static Vector3 ToVec3(float[] a)
        {
            if (a == null || a.Length < 3) return Vector3.zero;
            return new Vector3(a[0], a[1], a[2]);
        }

        private static Color LinearArrToUnityColor(float[] a)
        {
            if (a == null || a.Length < 3) return Color.white;
            float r = Mathf.LinearToGammaSpace(Mathf.Max(0f, a[0]));
            float g = Mathf.LinearToGammaSpace(Mathf.Max(0f, a[1]));
            float b = Mathf.LinearToGammaSpace(Mathf.Max(0f, a[2]));
            float alpha = a.Length >= 4 ? a[3] : 1f;
            return new Color(r, g, b, alpha);
        }

        private static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Unnamed";
            var chars = s.Select(c => (char.IsLetterOrDigit(c) || c == '_' || c == '-') ? c : '_').ToArray();
            return new string(chars);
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

        // Extracts the "materials": { "name": { ... } } object cleanly using UnityEngine.JsonUtility per entry
        private static Dictionary<string, MaterialEntry> ParseMaterialsDict(string rawJson)
        {
            var result = new Dictionary<string, MaterialEntry>();
            int idx = rawJson.IndexOf("\"materials\"", StringComparison.Ordinal);
            if (idx < 0) return result;
            int braceStart = rawJson.IndexOf('{', idx);
            if (braceStart < 0) return result;

            int pos = braceStart + 1;
            int len = rawJson.Length;
            while (pos < len)
            {
                // Skip whitespace / commas
                while (pos < len && (char.IsWhiteSpace(rawJson[pos]) || rawJson[pos] == ',')) pos++;
                if (pos >= len || rawJson[pos] == '}') break;
                if (rawJson[pos] != '"') break;

                // Read key
                int keyEnd = FindStringEnd(rawJson, pos);
                string key = rawJson.Substring(pos + 1, keyEnd - pos - 1);
                pos = keyEnd + 1;
                int objStart = rawJson.IndexOf('{', pos);
                if (objStart < 0) break;
                int objEnd = FindMatchingBrace(rawJson, objStart);
                if (objEnd < 0) break;

                string entryJson = rawJson.Substring(objStart, objEnd - objStart + 1);
                var entry = JsonUtility.FromJson<MaterialEntry>(entryJson);
                if (entry != null)
                {
                    if (string.IsNullOrEmpty(entry.name)) entry.name = key;
                    result[key] = entry;
                }
                pos = objEnd + 1;
            }
            return result;
        }

        private static int FindStringEnd(string s, int quoteStart)
        {
            int i = quoteStart + 1;
            while (i < s.Length)
            {
                if (s[i] == '\\') { i += 2; continue; }
                if (s[i] == '"') return i;
                i++;
            }
            return s.Length - 1;
        }

        private static int FindMatchingBrace(string s, int openBrace)
        {
            int depth = 0;
            bool inStr = false;
            for (int i = openBrace; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }
    }
}
