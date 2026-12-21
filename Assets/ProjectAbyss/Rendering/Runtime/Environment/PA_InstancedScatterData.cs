using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Pre-chunked GPU Instancing data for massive static/wind-animated environment scatter
    /// (grass clumps, distant spruce trees, bog pines, moorstones).
    /// Eliminates thousands of GameObjects/LODGroups and submits via Graphics.RenderMeshInstanced
    /// so hardware GPU Instancing stays active even when URP SRP Batcher is enabled.
    /// </summary>
    public sealed class PA_InstancedScatterData : ScriptableObject
    {
        [Serializable]
        public sealed class ScatterChunk
        {
            public Bounds worldBounds;
            public Matrix4x4[] matrices;
        }

        [Serializable]
        public sealed class ScatterGroup
        {
            public string groupName;
            public Mesh lod0Mesh;
            public Mesh lod1Mesh;
            public Material[] lod0Materials;
            public Material[] lod1Materials;
            public ShadowCastingMode shadowCastingMode = ShadowCastingMode.Off;
            public bool receiveShadows = true;
            public float lod1SwitchDistance = 26f;
            public float maxRenderDistance = 220f;
            public List<ScatterChunk> chunks = new List<ScatterChunk>();
            public int totalInstanceCount;
        }

        public List<ScatterGroup> groups = new List<ScatterGroup>();
    }
}
