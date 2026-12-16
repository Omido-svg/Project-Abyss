using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 캐릭터 BlendShape 표정 및 MaterialPropertyBlock 기반 셰이더 효과 제어기.
    /// Material을 복제(new Material / renderer.material)하지 않고 MaterialPropertyBlock만 사용하여
    /// 기존 Project Abyss HLSL 렌더링과 SRP Batcher 최적화를 100% 보존합니다.
    /// </summary>
    public sealed class BattleFacialAndShaderController
    {
        private readonly struct BlendShapeKey
        {
            public readonly SkinnedMeshRenderer Renderer;
            public readonly int Index;

            public BlendShapeKey(SkinnedMeshRenderer renderer, int index)
            {
                Renderer = renderer;
                Index = index;
            }
        }

        private readonly Dictionary<BlendShapeKey, float> savedBlendShapes = new();
        private readonly HashSet<Renderer> modifiedShaderRenderers = new();
        private readonly MaterialPropertyBlock sharedMpb = new();

        public void ApplyBlendShape(PresentationParticipantHandle handle, string blendShapeName, float weight)
        {
            if (handle?.EffectiveTransform == null || string.IsNullOrWhiteSpace(blendShapeName))
                return;

            var smrs = handle.EffectiveTransform.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                SkinnedMeshRenderer smr = smrs[i];
                if (smr == null || smr.sharedMesh == null) continue;
                int idx = smr.sharedMesh.GetBlendShapeIndex(blendShapeName);
                if (idx < 0) continue;

                var key = new BlendShapeKey(smr, idx);
                if (!savedBlendShapes.ContainsKey(key))
                    savedBlendShapes[key] = smr.GetBlendShapeWeight(idx);

                smr.SetBlendShapeWeight(idx, Mathf.Clamp(weight, 0f, 100f));
            }
        }

        public void ApplyShaderFloat(PresentationParticipantHandle handle, string propertyName, float value)
        {
            if (handle?.EffectiveTransform == null || string.IsNullOrWhiteSpace(propertyName))
                return;

            int propId = Shader.PropertyToID(propertyName);
            var renderers = handle.EffectiveTransform.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(sharedMpb);
                sharedMpb.SetFloat(propId, value);
                r.SetPropertyBlock(sharedMpb);
                modifiedShaderRenderers.Add(r);
            }
        }

        public void ApplyShaderColor(PresentationParticipantHandle handle, string propertyName, Color color)
        {
            if (handle?.EffectiveTransform == null || string.IsNullOrWhiteSpace(propertyName))
                return;

            int propId = Shader.PropertyToID(propertyName);
            var renderers = handle.EffectiveTransform.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(sharedMpb);
                sharedMpb.SetColor(propId, color);
                r.SetPropertyBlock(sharedMpb);
                modifiedShaderRenderers.Add(r);
            }
        }

        public void RestoreAll()
        {
            foreach (var kv in savedBlendShapes)
            {
                if (kv.Key.Renderer != null && kv.Key.Renderer.sharedMesh != null &&
                    kv.Key.Index >= 0 && kv.Key.Index < kv.Key.Renderer.sharedMesh.blendShapeCount)
                {
                    kv.Key.Renderer.SetBlendShapeWeight(kv.Key.Index, kv.Value);
                }
            }
            savedBlendShapes.Clear();

            foreach (Renderer r in modifiedShaderRenderers)
            {
                if (r != null)
                    r.SetPropertyBlock(null);
            }
            modifiedShaderRenderers.Clear();
        }
    }
}
