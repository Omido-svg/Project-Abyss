using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 활성 RollSegment의 시간 커서와 구간 경계(Start/Slow/Hit/End)를 추적합니다.
    /// 높은 배속이나 낮은 FPS로 한 프레임에 여러 마커를 통과해도 누락 없이 순서대로 수집합니다.
    /// </summary>
    public sealed class RollSegmentPlaybackHandle
    {
        public RollSegmentData Segment { get; private set; }
        public AnimationClip Clip { get; private set; }
        public float SampleRate { get; private set; }
        public float StartTime { get; private set; }
        public float SlowTime { get; private set; }
        public float HitTime { get; private set; }
        public float EndTime { get; private set; }

        public float PreviousTime { get; private set; }
        public float CurrentTime { get; private set; }
        public bool HasStarted { get; private set; }
        public bool ReachedSlowFrame => CurrentTime >= SlowTime - 0.0005f;
        public bool ReachedHitFrame => CurrentTime >= HitTime - 0.0005f;
        public bool ReachedEndFrame => CurrentTime >= EndTime - 0.0005f;
        public float TimeToSlowRemaining => Mathf.Max(0f, SlowTime - CurrentTime);

        private readonly List<PresentationHitMarkerData> scratchMarkers = new(4);
        private readonly HashSet<int> firedHitMarkerIndices = new();

        public void Initialize(RollSegmentData segment, AnimationClip fallbackClip)
        {
            Segment = segment;
            Clip = segment?.ResolveClip(fallbackClip) ?? fallbackClip;
            SampleRate = segment != null
                ? segment.ResolveSampleRate(fallbackClip)
                : (Clip != null && Clip.frameRate > 0.01f ? Clip.frameRate : 30f);

            if (segment != null)
            {
                StartTime = segment.GetStartTime(fallbackClip);
                SlowTime = segment.GetSlowTime(fallbackClip);
                HitTime = segment.GetHitTime(fallbackClip);
                EndTime = segment.GetEndTime(fallbackClip);
            }
            else if (Clip != null)
            {
                StartTime = 0f;
                SlowTime = Clip.length * 0.35f;
                HitTime = Clip.length * 0.55f;
                EndTime = Clip.length;
            }
            else
            {
                StartTime = 0f;
                SlowTime = 0.15f;
                HitTime = 0.25f;
                EndTime = 0.45f;
            }

            PreviousTime = StartTime;
            CurrentTime = StartTime;
            HasStarted = false;
            firedHitMarkerIndices.Clear();
        }

        public void BeginCursor()
        {
            PreviousTime = StartTime - 0.0001f;
            CurrentTime = StartTime;
            HasStarted = true;
            firedHitMarkerIndices.Clear();
        }

        public void UpdateTime(float newTime)
        {
            PreviousTime = CurrentTime;
            CurrentTime = newTime;
        }

        /// <summary>
        /// (PreviousTime, CurrentTime] 사이에 통과한 아직 미실행 HitMarker를 모두 시간순으로 수집합니다.
        /// </summary>
        public void CollectCrossedHitMarkers(List<PresentationHitMarkerData> output)
        {
            output.Clear();
            if (Segment == null) return;

            IReadOnlyList<PresentationHitMarkerData> markers = Segment.GetEffectiveHitMarkers(scratchMarkers);
            for (int i = 0; i < markers.Count; i++)
            {
                if (firedHitMarkerIndices.Contains(i))
                    continue;

                PresentationHitMarkerData marker = markers[i];
                if (marker == null) continue;

                float markerTime = marker.GetTimeSeconds(SampleRate);
                if (markerTime <= CurrentTime + 0.0005f && markerTime >= StartTime - 0.0005f)
                {
                    firedHitMarkerIndices.Add(i);
                    output.Add(marker);
                }
            }

            if (output.Count > 1)
            {
                output.Sort((a, b) => a.Frame.CompareTo(b.Frame));
            }
        }

        public bool HasFiredHitMarker(int index) => firedHitMarkerIndices.Contains(index);

        public float ComputePreHitClampTime(float safetyMarginSeconds)
        {
            float earliestHit = HitTime;
            if (Segment != null)
            {
                IReadOnlyList<PresentationHitMarkerData> markers = Segment.GetEffectiveHitMarkers(scratchMarkers);
                for (int i = 0; i < markers.Count; i++)
                {
                    if (markers[i] != null)
                        earliestHit = Mathf.Min(earliestHit, markers[i].GetTimeSeconds(SampleRate));
                }
            }

            return Mathf.Max(SlowTime, earliestHit - Mathf.Max(0.005f, safetyMarginSeconds));
        }
    }
}
