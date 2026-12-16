using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// AudioSource 풀 기반 합 연출 사운드 제어기.
    /// 슬로우 모션 Pitch 연동, 동시 재생 수 제한, 취소/종료 시 안전한 정리를 지원합니다.
    /// AudioClip이 누락되어도 예외 없이 안전하게 스킵합니다.
    /// </summary>
    public sealed class BattleAudioController
    {
        private sealed class ActiveAudioEntry
        {
            public AudioSource Source;
            public float BasePitch;
            public bool ScaleWithSlowMo;
            public bool OwnerIsFirst;
            public bool CancelOnClashLose;
        }

        private readonly List<AudioSource> pool = new();
        private readonly List<ActiveAudioEntry> active = new();
        private readonly int poolSize;
        private GameObject hostObject;

        public BattleAudioController(int poolSize = 8)
        {
            this.poolSize = Mathf.Clamp(poolSize, 2, 24);
        }

        public AudioSource Play(
            AudioClip clip,
            Vector3 worldPosition,
            float volume = 1f,
            float pitch = 1f,
            bool scaleWithSlowMo = true,
            bool loop = false,
            bool ownerIsFirst = true,
            bool cancelOnClashLose = false,
            float currentSlowScale = 1f)
        {
            if (clip == null || !Application.isPlaying)
                return null;

            AudioSource src = AcquireSource();
            if (src == null) return null;

            src.transform.position = worldPosition;
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.loop = loop;
            float basePitch = Mathf.Clamp(pitch, 0.25f, 2f);
            src.pitch = scaleWithSlowMo ? Mathf.Clamp(basePitch * currentSlowScale, 0.2f, 2f) : basePitch;
            src.Play();

            active.Add(new ActiveAudioEntry
            {
                Source = src,
                BasePitch = basePitch,
                ScaleWithSlowMo = scaleWithSlowMo,
                OwnerIsFirst = ownerIsFirst,
                CancelOnClashLose = cancelOnClashLose
            });

            return src;
        }

        public void UpdateSlowMoPitch(float slowScale)
        {
            float safeScale = Mathf.Clamp(slowScale, 0.25f, 2f);
            for (int i = active.Count - 1; i >= 0; i--)
            {
                ActiveAudioEntry e = active[i];
                if (e.Source == null || !e.Source.isPlaying)
                {
                    active.RemoveAt(i);
                    continue;
                }

                if (e.ScaleWithSlowMo)
                    e.Source.pitch = Mathf.Clamp(e.BasePitch * safeScale, 0.2f, 2f);
            }
        }

        public void CancelForActor(bool actorIsFirst, bool onlyCancelableOnLose)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                ActiveAudioEntry e = active[i];
                if (e.Source == null) { active.RemoveAt(i); continue; }
                if (e.OwnerIsFirst != actorIsFirst) continue;
                if (onlyCancelableOnLose && !e.CancelOnClashLose) continue;

                e.Source.Stop();
                e.Source.clip = null;
                active.RemoveAt(i);
            }
        }

        public void StopAll()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null)
                {
                    pool[i].Stop();
                    pool[i].clip = null;
                }
            }
            active.Clear();
        }

        public void Dispose()
        {
            StopAll();
            pool.Clear();
            if (hostObject != null)
            {
                if (Application.isPlaying) Object.Destroy(hostObject);
                else Object.DestroyImmediate(hostObject);
                hostObject = null;
            }
        }

        private AudioSource AcquireSource()
        {
            if (hostObject == null)
            {
                hostObject = new GameObject("[ClashAudioPool]");
                hostObject.hideFlags = HideFlags.HideAndDontSave;
            }

            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null && !pool[i].isPlaying)
                    return pool[i];
            }

            if (pool.Count < poolSize)
            {
                var child = new GameObject($"SFX_{pool.Count}");
                child.transform.SetParent(hostObject.transform, false);
                var src = child.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0.25f;
                pool.Add(src);
                return src;
            }

            return pool[0];
        }
    }
}
