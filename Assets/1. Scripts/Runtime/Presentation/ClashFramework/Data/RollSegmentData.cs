using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    [Serializable]
    public sealed class RollSegmentData
    {
        [Header("Roll Identity")]
        [Tooltip("실제 스킬 내부 굴림 Index (0-based). 합 교환 번호와 독립적입니다.")]
        public int RollIndex;
        public string RollId = "";
        public string Label = "Roll 1";
        [Tooltip("방어/회피/준비처럼 직접 피해가 없는 굴림이면 true로 설정해 Validator의 Hit Marker 강제 검사를 면제합니다.")]
        public bool IsNonDamageRoll;

        [Header("Animation Clip & Frame Range")]
        [Tooltip("비어 있으면 SkillPresentationSO.DefaultClip을 사용합니다.")]
        public AnimationClip Clip;
        [Min(0)] public int StartFrame;
        [Tooltip("켜면 이 구간의 Roll Slow(SL) 포인트를 제거합니다 (위세·도사림·단독 연출 등 슬로우가 불필요할 때 사용).")]
        public bool DisableSlowMarker;
        [Tooltip("타격 직전 공격 준비 자세 프레임. 양측 캐릭터가 이 프레임에 동기화되어 슬로우 상태에 진입합니다.")]
        [Min(0)] public int SlowFrame = 15;
        [Tooltip("대표 타격 프레임. HitMarkers가 비어 있으면 이 프레임이 기본 Hit Marker로 동작합니다.")]
        [Min(0)] public int HitFrame = 25;
        [Min(1)] public int EndFrame = 45;

        public bool HasSlowMarker
        {
            get => !DisableSlowMarker;
            set => DisableSlowMarker = !value;
        }

        public bool HasHitMarker
        {
            get => !IsNonDamageRoll;
            set => IsNonDamageRoll = !value;
        }

        [Header("Blending & Speed")]
        [Min(0f)] public float BlendInSeconds = 0.08f;
        [Min(0f)] public float BlendOutSeconds = 0.10f;
        [Min(0.05f)] public float BasePlaybackSpeed = 1f;
        [Range(0.01f, 1f)] public float SlowMotionSpeed = 0.12f;
        [Min(0.1f)] public float OneSidedPlaybackSpeed = 1.35f;

        [Header("Spatial / Positioning")]
        [Tooltip("0 이하이면 스킬/전역 기본값을 사용합니다.")]
        [Min(0f)] public float ClashDistanceOverride;
        [Min(0f)] public float AttackDistanceOverride;
        public Vector3 AttackerOffset;
        public Vector3 TargetOffset;
        public PresentationFacingMode FacingMode = PresentationFacingMode.FaceOpponent;
        public PresentationPositionAnchor PositionAnchor = PresentationPositionAnchor.ClashMidpoint;

        [Header("Root Motion / Origin Charge")]
        [Tooltip("켜면 스킬 기본 루트 모션 대신 이 굴림만의 루트 모션 정책을 사용합니다.")]
        public bool OverrideRootMotionPolicy;
        public PresentationRootMotionPolicy RootMotionPolicy = PresentationRootMotionPolicy.ExternalMovementOnly;
        [Tooltip("켜면 별도 전투 이동 모션을 생략하고, 이 굴림의 달리기/돌진 프레임 구간 동안 [아군 원래 자리 → 아군 시작 위치]로 직접 이동해 충돌합니다.")]
        public bool EnableChargeMovement;
        [Tooltip("원래 자리에서 출발할 프레임 (0이면 StartFrame 사용).")]
        [Min(0)] public int ChargeStartFrame;
        [Tooltip("아군 시작 위치에 도착(충돌)할 프레임 (0이면 HitFrame 사용).")]
        [Min(0)] public int ChargeEndFrame;
        [HideInInspector] [Min(0.35f)] public float ChargeImpactDistance = 0.8f;
        [Tooltip("원래 자리(0) → 아군 시작 위치(1) 이동 커브.")]
        public AnimationCurve ChargeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [HideInInspector] public bool KeepChargeEndPositionForNextRoll = true;

        [Header("Weapon & Reaction")]
        public PresentationWeaponState WeaponState = PresentationWeaponState.KeepCurrent;
        public PresentationSocketType DefaultImpactSocket = PresentationSocketType.Chest;
        public PresentationReactionType DefaultReaction = PresentationReactionType.HeavyHit;
        public string CustomReactionKey;

        [Header("Hit Markers & Events")]
        public List<PresentationHitMarkerData> HitMarkers = new();
        public List<PresentationEventData> Events = new();

        public AnimationClip ResolveClip(AnimationClip fallbackClip)
        {
            return Clip != null ? Clip : fallbackClip;
        }

        public float ResolveSampleRate(AnimationClip fallbackClip)
        {
            AnimationClip resolved = ResolveClip(fallbackClip);
            return resolved != null && resolved.frameRate > 0.01f
                ? resolved.frameRate
                : 30f;
        }

        public int ResolveTotalClipFrames(AnimationClip fallbackClip)
        {
            AnimationClip resolved = ResolveClip(fallbackClip);
            if (resolved == null)
                return Mathf.Max(1, EndFrame);
            return Mathf.Max(1, Mathf.RoundToInt(resolved.length * resolved.frameRate));
        }

        public float GetStartTime(AnimationClip fallbackClip)
        {
            float sr = ResolveSampleRate(fallbackClip);
            return Mathf.Max(0, StartFrame) / sr;
        }

        public float GetSlowTime(AnimationClip fallbackClip)
        {
            float sr = ResolveSampleRate(fallbackClip);
            if (DisableSlowMarker)
                return Mathf.Max(0, StartFrame) / sr;
            int clamped = Mathf.Clamp(SlowFrame, StartFrame, Mathf.Max(StartFrame, EndFrame));
            return clamped / sr;
        }

        public float GetHitTime(AnimationClip fallbackClip)
        {
            float sr = ResolveSampleRate(fallbackClip);
            int clamped = Mathf.Clamp(HitFrame, StartFrame, Mathf.Max(StartFrame, EndFrame));
            return clamped / sr;
        }

        public float GetEndTime(AnimationClip fallbackClip)
        {
            float sr = ResolveSampleRate(fallbackClip);
            AnimationClip resolved = ResolveClip(fallbackClip);
            float maxLen = resolved != null ? resolved.length : Mathf.Max(1, EndFrame) / sr;
            float endSec = Mathf.Max(StartFrame + 1, EndFrame) / sr;
            return Mathf.Min(endSec, maxLen);
        }

        public int ResolveChargeStartFrame()
        {
            return ChargeStartFrame > 0 ? Mathf.Clamp(ChargeStartFrame, StartFrame, Mathf.Max(StartFrame, EndFrame)) : StartFrame;
        }

        public int ResolveChargeEndFrame()
        {
            int startF = ResolveChargeStartFrame();
            int rawEnd = ChargeEndFrame > 0 ? ChargeEndFrame : HitFrame;
            return Mathf.Clamp(Mathf.Max(startF + 1, rawEnd), startF, Mathf.Max(startF, EndFrame));
        }

        public float GetChargeStartTime(AnimationClip fallbackClip)
        {
            float sr = ResolveSampleRate(fallbackClip);
            return ResolveChargeStartFrame() / sr;
        }

        public float GetChargeEndTime(AnimationClip fallbackClip)
        {
            float sr = ResolveSampleRate(fallbackClip);
            return ResolveChargeEndFrame() / sr;
        }

        public float EvaluateChargeProgress(float clipTimeSeconds, AnimationClip fallbackClip)
        {
            if (!EnableChargeMovement)
                return 0f;

            float tStart = GetChargeStartTime(fallbackClip);
            float tEnd = GetChargeEndTime(fallbackClip);
            float u = tEnd > tStart + 0.0001f
                ? Mathf.InverseLerp(tStart, tEnd, clipTimeSeconds)
                : (clipTimeSeconds >= tEnd ? 1f : 0f);
            return ChargeCurve != null ? Mathf.Clamp01(ChargeCurve.Evaluate(u)) : u;
        }

        public IReadOnlyList<PresentationHitMarkerData> GetEffectiveHitMarkers(List<PresentationHitMarkerData> scratch)
        {
            if (HitMarkers != null && HitMarkers.Count > 0)
                return HitMarkers;

            scratch.Clear();
            if (!IsNonDamageRoll)
            {
                scratch.Add(new PresentationHitMarkerData
                {
                    MarkerId = $"roll{RollIndex}_hit0",
                    Frame = HitFrame,
                    AppliesCombatDamage = true,
                    ImpactSocket = DefaultImpactSocket,
                    ReactionType = DefaultReaction,
                    CustomReactionKey = CustomReactionKey,
                    HitStopDuration = 0.055f,
                    TriggerCameraShake = true,
                    CameraShakeForce = 0.35f
                });
            }

            return scratch;
        }

        public RollSegmentData Clone()
        {
            var copy = (RollSegmentData)MemberwiseClone();
            if (ChargeCurve != null)
                copy.ChargeCurve = new AnimationCurve(ChargeCurve.keys);
            copy.HitMarkers = new List<PresentationHitMarkerData>();
            if (HitMarkers != null)
            {
                for (int i = 0; i < HitMarkers.Count; i++)
                    if (HitMarkers[i] != null)
                        copy.HitMarkers.Add(HitMarkers[i].Clone());
            }

            copy.Events = new List<PresentationEventData>();
            if (Events != null)
            {
                for (int i = 0; i < Events.Count; i++)
                    if (Events[i] != null)
                        copy.Events.Add(Events[i].Clone());
            }

            return copy;
        }
    }
}
