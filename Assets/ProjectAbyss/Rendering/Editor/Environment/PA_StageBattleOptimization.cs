using System;
using System.Collections.Generic;
using System.Linq;
using ProjectAbyss.Rendering;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectAbyss.Rendering.Editor
{
    /// <summary>
    /// Optimizes Stage 1~3 for fixed-arena 3D battle backgrounds:
    /// 1. Converts Stage 1's 8,496 scatter GameObjects (Sedge Grass, Spruce Backdrop, Bog Pines, Moorstones)
    ///    into spatially chunked GPU Instanced PA_InstancedScatterData rendered by PA_InstancedScatterRenderer.
    /// 2. Removes all unnecessary environment Colliders & NavMeshSurfaces across Stage 1~3, replacing them
    ///    with ONE lightweight flat BattleArena_Ground BoxCollider per stage.
    /// 3. Configures optimized PA_PlanarReflection (512x288, excludes Scatter & Water, caches when stationary).
    /// </summary>
    public static class PA_StageBattleOptimization
    {
        private const string EnvRoot = "Assets/ProjectAbyss/Environments";
        private const string StageSceneRoot = "Assets/5. Scenes/Stages";

        public static string ApplyAllBattleBackgroundOptimizations()
        {
            var sb = new System.Text.StringBuilder();

            // 1. Remove colliders from Environment Prefabs so future prefab instantiations stay zero-collider
            int prefabColsRemoved = StripCollidersFromEnvironmentPrefabs();
            sb.AppendLine($"PREFAB_COLLIDERS_STRIPPED: {prefabColsRemoved}");

            // 2. Optimize Stage 1, 2, 3 scenes
            sb.AppendLine(OptimizeStage1());
            sb.AppendLine(OptimizeStage2Or3("Stage_02", new Vector3(0f, 0.023f - 0.5f, 10f), new Vector3(20f, 1.0f, 72f)));
            sb.AppendLine(OptimizeStage2Or3("Stage_03", new Vector3(0f, -0.031f - 0.5f, 0f), new Vector3(26f, 1.0f, 26f)));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return sb.ToString();
        }

        private static int StripCollidersFromEnvironmentPrefabs()
        {
            int removed = 0;
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { EnvRoot });
            foreach (var g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var cols = root.GetComponentsInChildren<Collider>(true);
                    if (cols.Length > 0)
                    {
                        foreach (var c in cols)
                        {
                            UnityEngine.Object.DestroyImmediate(c);
                            removed++;
                        }
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            return removed;
        }

        private static string OptimizeStage1()
        {
            string scenePath = $"{StageSceneRoot}/Stage_01.unity";
            var sc = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // A. Bake Vegetation (Spruce_Backdrop, Sedge_Grass, BogPines) & Rocks (Moorstones) into PA_InstancedScatterData!
            var scatterDataPath = $"{EnvRoot}/Stage_01/SceneData/Stage_01_InstancedScatter.asset";
            var scatterData = AssetDatabase.LoadAssetAtPath<PA_InstancedScatterData>(scatterDataPath);
            if (scatterData == null)
            {
                scatterData = ScriptableObject.CreateInstance<PA_InstancedScatterData>();
                AssetDatabase.CreateAsset(scatterData, scatterDataPath);
            }

            var targetParents = new[]
            {
                GameObject.Find("Environment/Vegetation/Sedge_Grass"),
                GameObject.Find("Environment/Vegetation/Spruce_Backdrop"),
                GameObject.Find("Environment/Vegetation/BogPines"),
                GameObject.Find("Environment/Rocks/Moorstones")
            };

            // Group instances by LOD0 mesh so each unique scatter prefab becomes 1 ScatterGroup
            var collected = new Dictionary<Mesh, (Mesh lod1, Material[] m0, Material[] m1, string name, bool isGrass, bool isSpruce, bool isRock, List<(Matrix4x4 mat, Bounds b)> items)>();
            int convertedGOs = 0;

            foreach (var parent in targetParents)
            {
                if (parent == null) continue;
                var children = new List<Transform>();
                for (int i = 0; i < parent.transform.childCount; i++)
                    children.Add(parent.transform.GetChild(i));

                foreach (var ch in children)
                {
                    Mesh m0 = null, m1 = null;
                    Material[] mats0 = null, mats1 = null;
                    Bounds wb = default;

                    var lg = ch.GetComponent<LODGroup>();
                    if (lg != null)
                    {
                        var lods = lg.GetLODs();
                        if (lods.Length > 0 && lods[0].renderers.Length > 0 && lods[0].renderers[0] is MeshRenderer mr0)
                        {
                            var mf0 = mr0.GetComponent<MeshFilter>();
                            if (mf0 != null) { m0 = mf0.sharedMesh; mats0 = mr0.sharedMaterials; wb = mr0.bounds; }
                        }
                        if (lods.Length > 1 && lods[1].renderers.Length > 0 && lods[1].renderers[0] is MeshRenderer mr1)
                        {
                            var mf1 = mr1.GetComponent<MeshFilter>();
                            if (mf1 != null) { m1 = mf1.sharedMesh; mats1 = mr1.sharedMaterials; }
                        }
                    }
                    else
                    {
                        var mr = ch.GetComponent<MeshRenderer>();
                        var mf = ch.GetComponent<MeshFilter>();
                        if (mr != null && mf != null)
                        {
                            m0 = mf.sharedMesh; mats0 = mr.sharedMaterials; wb = mr.bounds;
                        }
                    }

                    if (m0 == null || mats0 == null) continue;

                    if (!collected.TryGetValue(m0, out var entry))
                    {
                        string mn = m0.name;
                        bool isGrass = mn.Contains("Sedge") || mn.Contains("Burnet");
                        bool isSpruce = mn.Contains("Spruce");
                        bool isRock = mn.Contains("Moorstone");
                        entry = (m1, mats0, mats1, mn, isGrass, isSpruce, isRock, new List<(Matrix4x4, Bounds)>());
                        collected[m0] = entry;
                    }
                    entry.items.Add((ch.localToWorldMatrix, wb));
                    convertedGOs++;
                }
            }

            if (convertedGOs > 0)
            {
                scatterData.groups.Clear();
                foreach (var kv in collected)
                {
                    var m0 = kv.Key;
                    var info = kv.Value;
                    var grp = new PA_InstancedScatterData.ScatterGroup
                    {
                        groupName = info.name,
                        lod0Mesh = m0,
                        lod1Mesh = info.lod1,
                        lod0Materials = info.m0,
                        lod1Materials = info.m1,
                        // Grass, distant spruce, and small creek moorstones don't need shadow casting (huge perf win!)
                        shadowCastingMode = (info.isGrass || info.isSpruce || info.isRock) ? ShadowCastingMode.Off : ShadowCastingMode.On,
                        receiveShadows = !info.isSpruce,
                        lod1SwitchDistance = info.isGrass ? 20f : (info.isRock ? 28f : 38f),
                        maxRenderDistance = info.isSpruce ? 380f : (info.isGrass ? 75f : 180f),
                        totalInstanceCount = info.items.Count
                    };

                    // Ensure GPU Instancing enabled on every scatter material
                    foreach (var mat in grp.lod0Materials) if (mat != null) { mat.enableInstancing = true; EditorUtility.SetDirty(mat); }
                    if (grp.lod1Materials != null)
                        foreach (var mat in grp.lod1Materials) if (mat != null) { mat.enableInstancing = true; EditorUtility.SetDirty(mat); }

                    // Spatial grid chunking (24m x 24m cells, max 1023 instances per chunk for Graphics.RenderMeshInstanced)
                    float cellSize = info.isSpruce ? 45f : 22f;
                    var buckets = new Dictionary<(int, int), List<(Matrix4x4 mat, Bounds b)>>();
                    foreach (var it in info.items)
                    {
                        Vector3 pos = it.mat.GetColumn(3);
                        var key = (Mathf.FloorToInt(pos.x / cellSize), Mathf.FloorToInt(pos.z / cellSize));
                        if (!buckets.TryGetValue(key, out var list))
                        {
                            list = new List<(Matrix4x4, Bounds)>();
                            buckets[key] = list;
                        }
                        list.Add(it);
                    }

                    foreach (var bkv in buckets)
                    {
                        var list = bkv.Value;
                        for (int offset = 0; offset < list.Count; offset += 1023)
                        {
                            int count = Mathf.Min(1023, list.Count - offset);
                            var matsArr = new Matrix4x4[count];
                            Bounds chunkBounds = list[offset].b;
                            for (int i = 0; i < count; i++)
                            {
                                matsArr[i] = list[offset + i].mat;
                                chunkBounds.Encapsulate(list[offset + i].b);
                            }
                            grp.chunks.Add(new PA_InstancedScatterData.ScatterChunk
                            {
                                worldBounds = chunkBounds,
                                matrices = matsArr
                            });
                        }
                    }

                    scatterData.groups.Add(grp);
                }
                EditorUtility.SetDirty(scatterData);

                // Delete the 8,496 redundant individual GameObjects now baked into GPU Instanced Scatter!
                foreach (var parent in targetParents)
                {
                    if (parent != null) UnityEngine.Object.DestroyImmediate(parent);
                }
            }

            // Attach PA_InstancedScatterRenderer under Environment Controllers
            var ctrlRoot = GameObject.Find("Environment Controllers") ?? new GameObject("Environment Controllers");
            var scatterGoT = ctrlRoot.transform.Find("Stage_01_InstancedScatterRenderer");
            GameObject scatterGo = scatterGoT != null ? scatterGoT.gameObject : new GameObject("Stage_01_InstancedScatterRenderer");
            scatterGo.transform.SetParent(ctrlRoot.transform, false);
            var scatterComp = scatterGo.GetComponent<PA_InstancedScatterRenderer>() ?? scatterGo.AddComponent<PA_InstancedScatterRenderer>();
            scatterComp.ScatterData = scatterData;

            // B. Remove all environment Colliders & NavMeshSurface -> place 1 lightweight BattleArena_Ground BoxCollider!
            var colReport = StripSceneCollidersAndPlaceArenaGround(
                new Vector3(0f, -0.536f - 0.5f, 4f),
                new Vector3(46f, 1.0f, 56f));

            // C. Update PA_PlanarReflection serialized defaults (512x288, excludes Scatter Layer 2 & Water Layer 4, caches when stationary)
            var pr = UnityEngine.Object.FindFirstObjectByType<PA_PlanarReflection>();
            if (pr != null)
            {
                var so = new SerializedObject(pr);
                so.FindProperty("textureWidth").intValue = 512;
                so.FindProperty("textureHeight").intValue = 288;
                so.FindProperty("reflectLayers").intValue = ~((1 << 2) | (1 << 4));
                so.FindProperty("maxRenderDistance").floatValue = 320f;
                so.FindProperty("maxCameraDistanceToWater").floatValue = 35f;
                so.FindProperty("cacheWhenStationary").boolValue = true;
                so.FindProperty("updateIntervalFrames").intValue = 2;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(sc);
            bool saved = EditorSceneManager.SaveScene(sc, scenePath);
            int totalChunks = scatterData.groups.Sum(g => g.chunks.Count);
            int totalInst = scatterData.groups.Sum(g => g.totalInstanceCount);
            return $"STAGE_01_OPT: saved={saved} | convertedGOs={convertedGOs} -> groups={scatterData.groups.Count}, chunks={totalChunks}, instances={totalInst} | {colReport}";
        }

        private static string OptimizeStage2Or3(string stageId, Vector3 arenaCenter, Vector3 arenaSize)
        {
            string scenePath = $"{StageSceneRoot}/{stageId}.unity";
            var sc = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            string colReport = StripSceneCollidersAndPlaceArenaGround(arenaCenter, arenaSize);

            EditorSceneManager.MarkSceneDirty(sc);
            bool saved = EditorSceneManager.SaveScene(sc, scenePath);
            return $"{stageId.ToUpper()}_OPT: saved={saved} | {colReport}";
        }

        private static string StripSceneCollidersAndPlaceArenaGround(Vector3 boxCenter, Vector3 boxSize)
        {
            int removedCols = 0;
            bool removedNav = false;

            // Strip colliders under Environment (NEVER touch Stage_ExplorerPlayer's CharacterController!)
            var envRoot = GameObject.Find("Environment");
            if (envRoot != null)
            {
                var oldGround = envRoot.transform.Find("BattleArena_Ground");
                if (oldGround != null) UnityEngine.Object.DestroyImmediate(oldGround.gameObject);

                foreach (var col in envRoot.GetComponentsInChildren<Collider>(true))
                {
                    UnityEngine.Object.DestroyImmediate(col);
                    removedCols++;
                }

                // Place ONE lightweight flat BoxCollider for the fixed battle arena ground
                var groundGo = new GameObject("BattleArena_Ground");
                groundGo.transform.SetParent(envRoot.transform, false);
                var box = groundGo.AddComponent<BoxCollider>();
                box.center = boxCenter;
                box.size = boxSize;
            }

            // Remove NavMeshSurface (fixed turn-based battle arena doesn't need runtime NavMesh!)
            var nav = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
            if (nav != null)
            {
                nav.RemoveData();
                UnityEngine.Object.DestroyImmediate(nav.gameObject);
                removedNav = true;
            }

            return $"removedCols={removedCols}, removedNav={removedNav}, arenaGroundBox=1";
        }
    }
}
