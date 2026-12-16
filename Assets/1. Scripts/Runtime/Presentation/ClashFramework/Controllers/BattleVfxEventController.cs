using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    public sealed class ActiveVfxHandle
    {
        public GameObject Instance;
        public GameObject SourcePrefab;
        public bool IsFromPool;
        public bool CancelOnClashLose;
        public bool StopOnSegmentEnd;
        public bool OwnerIsFirst;
        public float RemainingAutoLife;
    }

    /// <summary>
    /// 합 연출용 VFX 생성·풀링·Socket 부착·취소·자동 회수 컨트롤러.
    /// 기존 BattleVfxManager가 있으면 우선 활용하고, 직접 지정된 Prefab은 자체 풀로 관리하여 영구 누수를 차단합니다.
    /// </summary>
    public sealed class BattleVfxEventController
    {
        private readonly BattleVfxManager legacyVfxManager;
        private readonly Dictionary<GameObject, Queue<GameObject>> prefabPools = new();
        private readonly List<ActiveVfxHandle> activeHandles = new();
        private readonly int maxPoolPerPrefab;
        private Transform poolRoot;

        public BattleVfxEventController(BattleVfxManager vfxManager = null, int maxPoolPerPrefab = 8)
        {
            this.legacyVfxManager = vfxManager;
            this.maxPoolPerPrefab = Mathf.Max(1, maxPoolPerPrefab);
        }

        public ActiveVfxHandle Spawn(
            BattleVfxDefinition vfxDefinition,
            GameObject prefab,
            Transform anchor,
            Vector3 worldPos,
            Quaternion worldRot,
            bool attachToAnchor,
            float scale,
            float lifetimeSeconds,
            bool ownerIsFirst,
            bool cancelOnClashLose,
            bool stopOnSegmentEnd)
        {
            GameObject resolvedPrefab = prefab;
            if (resolvedPrefab == null && vfxDefinition != null)
                resolvedPrefab = vfxDefinition.EffectPrefab;

            if (resolvedPrefab == null)
                return null;

            GameObject instance = AcquireFromPool(resolvedPrefab);
            if (instance == null)
                return null;

            Transform t = instance.transform;
            if (attachToAnchor && anchor != null)
            {
                t.SetParent(anchor, false);
                t.position = worldPos;
                t.rotation = worldRot;
            }
            else
            {
                t.SetParent(null, false);
                t.SetPositionAndRotation(worldPos, worldRot);
            }

            float safeScale = scale > 0.001f ? scale : 1f;
            t.localScale = Vector3.one * safeScale;
            if (!Application.isPlaying)
                SetHideFlagsRecursive(instance, HideFlags.HideAndDontSave);
            instance.SetActive(true);

            var particles = instance.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particles.Length; i++)
            {
                particles[i].Clear(true);
                if (Application.isPlaying)
                    particles[i].Play(true);
                else
                    particles[i].Simulate(0.016f, true, true, false);
            }

            var handle = new ActiveVfxHandle
            {
                Instance = instance,
                SourcePrefab = resolvedPrefab,
                IsFromPool = true,
                OwnerIsFirst = ownerIsFirst,
                CancelOnClashLose = cancelOnClashLose,
                StopOnSegmentEnd = stopOnSegmentEnd,
                RemainingAutoLife = lifetimeSeconds > 0.01f ? lifetimeSeconds : 2.5f
            };
            activeHandles.Add(handle);
            return handle;
        }

        public void Tick(float vfxDeltaTime)
        {
            if (activeHandles.Count == 0 || vfxDeltaTime <= 0f)
                return;

            for (int i = activeHandles.Count - 1; i >= 0; i--)
            {
                ActiveVfxHandle h = activeHandles[i];
                if (h == null || h.Instance == null)
                {
                    activeHandles.RemoveAt(i);
                    continue;
                }

                h.RemainingAutoLife -= vfxDeltaTime;
                if (!Application.isPlaying && h.Instance != null)
                {
                    var particles = h.Instance.GetComponentsInChildren<ParticleSystem>(true);
                    for (int p = 0; p < particles.Length; p++)
                        particles[p].Simulate(vfxDeltaTime, true, false, false);
                }
                if (h.RemainingAutoLife <= 0f)
                {
                    ReleaseHandle(h);
                    activeHandles.RemoveAt(i);
                }
            }
        }

        public void StopHandle(ActiveVfxHandle handle)
        {
            if (handle == null) return;
            ReleaseHandle(handle);
            activeHandles.Remove(handle);
        }

        public void CancelForActor(bool actorIsFirst, bool onlyCancelableOnLose)
        {
            for (int i = activeHandles.Count - 1; i >= 0; i--)
            {
                ActiveVfxHandle h = activeHandles[i];
                if (h == null) { activeHandles.RemoveAt(i); continue; }
                if (h.OwnerIsFirst != actorIsFirst) continue;
                if (onlyCancelableOnLose && !h.CancelOnClashLose) continue;

                ReleaseHandle(h);
                activeHandles.RemoveAt(i);
            }
        }

        public void StopSegmentScoped(bool actorIsFirst)
        {
            for (int i = activeHandles.Count - 1; i >= 0; i--)
            {
                ActiveVfxHandle h = activeHandles[i];
                if (h == null) { activeHandles.RemoveAt(i); continue; }
                if (h.OwnerIsFirst != actorIsFirst || !h.StopOnSegmentEnd) continue;

                ReleaseHandle(h);
                activeHandles.RemoveAt(i);
            }
        }

        public void ReleaseAll()
        {
            for (int i = activeHandles.Count - 1; i >= 0; i--)
                ReleaseHandle(activeHandles[i]);
            activeHandles.Clear();
        }

        public void DisposePool()
        {
            ReleaseAll();
            foreach (var q in prefabPools.Values)
            {
                while (q.Count > 0)
                {
                    GameObject go = q.Dequeue();
                    if (go != null)
                    {
                        if (Application.isPlaying) Object.Destroy(go);
                        else Object.DestroyImmediate(go);
                    }
                }
            }
            prefabPools.Clear();

            if (poolRoot != null)
            {
                if (Application.isPlaying) Object.Destroy(poolRoot.gameObject);
                else Object.DestroyImmediate(poolRoot.gameObject);
                poolRoot = null;
            }
        }

        private static void SetHideFlagsRecursive(GameObject go, HideFlags flags)
        {
            if (go == null) return;
            go.hideFlags = flags;
            foreach (Transform child in go.transform)
                SetHideFlagsRecursive(child.gameObject, flags);
        }

        private GameObject AcquireFromPool(GameObject prefab)
        {
            if (prefabPools.TryGetValue(prefab, out Queue<GameObject> q))
            {
                while (q.Count > 0)
                {
                    GameObject pooled = q.Dequeue();
                    if (pooled != null) return pooled;
                }
            }

            return Object.Instantiate(prefab);
        }

        private void ReleaseHandle(ActiveVfxHandle handle)
        {
            if (handle == null || handle.Instance == null) return;

            var particles = handle.Instance.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particles.Length; i++)
                particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            handle.Instance.SetActive(false);

            if (handle.IsFromPool && handle.SourcePrefab != null && Application.isPlaying)
            {
                if (poolRoot == null)
                {
                    var go = new GameObject("[ClashVfxPool]");
                    go.hideFlags = HideFlags.HideAndDontSave;
                    poolRoot = go.transform;
                }

                if (!prefabPools.TryGetValue(handle.SourcePrefab, out Queue<GameObject> q))
                {
                    q = new Queue<GameObject>();
                    prefabPools[handle.SourcePrefab] = q;
                }

                if (q.Count < maxPoolPerPrefab)
                {
                    handle.Instance.transform.SetParent(poolRoot, false);
                    q.Enqueue(handle.Instance);
                    return;
                }
            }

            if (Application.isPlaying) Object.Destroy(handle.Instance);
            else Object.DestroyImmediate(handle.Instance);
        }
    }
}
