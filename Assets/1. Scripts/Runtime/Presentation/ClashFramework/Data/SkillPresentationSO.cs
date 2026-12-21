using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 본 공격(RollSegments) 직전에 공격 타이밍(Slow/Hit) 없이 이어서 재생할 예비동작(Lead-In) 클립 항목입니다.
    /// 한 스킬에 여러 클립을 순차적으로 이어서 재생할 수 있습니다.
    /// </summary>
    [Serializable]
    public sealed class LeadInClipEntry
    {
        public AnimationClip Clip;
        [Min(0)] public int StartFrame = 0;
        [Min(0)] public int EndFrame = 0; // 0 = 클립 끝까지 재생
        [Min(0.1f)] public float PlaybackSpeed = 1f;
        [Min(0f)] public float BlendInSeconds = 0.10f;
        [Min(0f)] public float BlendOutSeconds = 0.12f;
        public PresentationWeaponState WeaponState = PresentationWeaponState.KeepCurrent;
        [Tooltip("예비동작 도중 특정 프레임에 무기/소품 상태를 전환합니다 (-1 = 미사용). 예: 덫 던지기 투척 시점")]
        public int TriggerWeaponEventFrame = -1;
        public PresentationWeaponState TriggerWeaponEventState = PresentationWeaponState.KeepCurrent;

        public float ResolveSampleRate()
        {
            return Clip != null && Clip.frameRate > 0.01f ? Clip.frameRate : 30f;
        }

        public float GetStartTime()
        {
            if (Clip == null) return 0f;
            return Mathf.Clamp(StartFrame / ResolveSampleRate(), 0f, Clip.length);
        }

        public float GetEndTime()
        {
            if (Clip == null) return 0f;
            if (EndFrame <= StartFrame) return Clip.length;
            return Mathf.Clamp(EndFrame / ResolveSampleRate(), GetStartTime(), Clip.length);
        }
    }

    /// <summary>
    /// Project Abyss 스킬 연출 데이터 단일 원본 (Presentation 계층 전용).
    /// 전투 기획 데이터(피해량, 위력, 버프 수치 등)는 절대 복제하지 않고 SkillId로만 연결합니다.
    /// </summary>
    [CreateAssetMenu(
        menuName = "Project Abyss/Presentation/Skill Presentation SO",
        fileName = "NewSkillPresentation")]
    public sealed class SkillPresentationSO : ScriptableObject
    {
        [Header("Skill Binding (Read-Only Link)")]
        [Tooltip("기존 SkillDefinition.SkillId와 일치해야 합니다.")]
        public string SkillId = "";
        public string CharacterKey = "";
        public string DisplayName = "";

        [Header("Lead-In / Multi-Clip Intro (예비동작 — 공격 타이밍 없음)")]
        [Tooltip("본 굴림 공격 직전에 순차적으로 재생할 예비동작 클립 목록입니다. (예: 장부 정리, 눈속임, 주필, 덫 던지기)")]
        public List<LeadInClipEntry> LeadInClips = new();

        [Header("Shared Weapon Follow-Up (무기별 공통 평타/결투 연결)")]
        [Tooltip("설정 시 예비동작 재생 후 현재 장착 무기(백우/적설/낙일)에 해당하는 공통 스킬의 RollSegments를 이어서 재생합니다.")]
        public SkillPresentationSO FollowUpBaekuSkill;
        public SkillPresentationSO FollowUpJeokseolSkill;
        public SkillPresentationSO FollowUpNakilSkill;

        [Header("Default Animation & Weapon")]
        public AnimationClip DefaultClip;
        public PresentationWeaponState InitialWeaponState = PresentationWeaponState.KeepCurrent;
        public PresentationWeaponState FinalWeaponState = PresentationWeaponState.KeepCurrent;

        [Header("Cinemachine 3 Camera Rig (Optional)")]
        [Tooltip("스킬 전용 Cinemachine 3 Camera Rig 프리팹(SkillCutsceneCameraRig). 내부 CinemachineCamera의 위치·각도·Dutch·Dolly·Noise·Animator 등 모든 시네머신 기능을 그대로 사용합니다.")]
        public SkillCutsceneCameraRig CameraRigPrefab;
        [Tooltip("Camera Rig 프리팹을 어떤 전투 좌표계 기준으로 배치할지 결정합니다 (기본: 양측 중앙 + 공격자→피격자 정면 정렬).")]
        public PresentationCameraRigAnchor CameraRigAnchor = PresentationCameraRigAnchor.CombatFrameMidpoint;

        [Header("Spatial / Positioning Profile")]
        [Min(0.4f)] public float DefaultClashDistance = 2.4f;
        [Min(0.4f)] public float DefaultAttackDistance = 2.1f;
        [Tooltip("원거리 스킬(예: 백우 쌍권총) 등 접근 이동을 생략하거나 원거리 거리를 유지할 때 true로 설정합니다.")]
        public bool IsRangedSkill;
        public PresentationPositionAnchor PositionAnchor = PresentationPositionAnchor.ClashMidpoint;
        public PresentationFacingMode DefaultFacingMode = PresentationFacingMode.FaceOpponent;
        public PresentationReturnPolicy ReturnPolicy = PresentationReturnPolicy.ReturnAtClashEnd;
        public AnimationCurve ApproachCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        public AnimationCurve RetreatCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        public bool AlignToGround = true;

        [Header("Root Motion & Charge")]
        [Tooltip("스킬 전체의 기본 루트 모션 정책입니다. UseAnimationRootMotion을 켜면 클립에 베이크된 루트/골반 이동을 캐릭터 월드 위치에 반영합니다.")]
        public PresentationRootMotionPolicy DefaultRootMotionPolicy = PresentationRootMotionPolicy.ExternalMovementOnly;

        [Header("Optional Movement Clip Overrides")]
        public AnimationClip ApproachClipOverride;
        public AnimationClip RetreatClipOverride;

        [Header("Approach / Retreat Transition Blending (-1 = Global Config)")]
        [Tooltip("전투 이동 → 첫 굴림 전환 블렌딩(초). 음수(-1)이면 전역 설정을 사용합니다.")]
        public float ApproachToFirstRollBlend = -1f;
        [Tooltip("마지막 굴림 → 전투 후퇴 전환 블렌딩(초). 음수(-1)이면 전역 설정을 사용합니다.")]
        public float LastRollToRetreatBlend = -1f;

        [Header("Roll Segments (Indexed by Skill RollIndex)")]
        public List<RollSegmentData> RollSegments = new();

        [Header("Skill-Wide Global Events (Start/End)")]
        public List<PresentationEventData> GlobalEvents = new();

        public RollSegmentData ResolveSegment(int rollIndex)
        {
            if (RollSegments == null || RollSegments.Count == 0)
                return null;

            for (int i = 0; i < RollSegments.Count; i++)
            {
                RollSegmentData seg = RollSegments[i];
                if (seg != null && seg.RollIndex == rollIndex)
                    return seg;
            }

            // Fallback: clamp to available segment index so gameplay never blocks on missing roll authoring
            int clamped = Mathf.Clamp(rollIndex, 0, RollSegments.Count - 1);
            return RollSegments[clamped];
        }

        public float ResolveClashDistance(RollSegmentData segment)
        {
            if (segment != null && segment.ClashDistanceOverride > 0.01f)
                return segment.ClashDistanceOverride;
            // 근접 스킬에서 사용자가 에디터의 공격 거리(DefaultAttackDistance)를 좁게 튜닝한 경우
            // 인게임 합 대치에서도 허공을 베지 않도록 해당 근접 타격 거리를 우선 반영합니다.
            if (!IsRangedSkill && DefaultAttackDistance > 0.01f && DefaultAttackDistance < DefaultClashDistance)
                return Mathf.Max(0.4f, DefaultAttackDistance);
            return Mathf.Max(0.4f, DefaultClashDistance);
        }

        public float ResolveAttackDistance(RollSegmentData segment)
        {
            if (segment != null && segment.AttackDistanceOverride > 0.01f)
                return segment.AttackDistanceOverride;
            return Mathf.Max(0.4f, DefaultAttackDistance);
        }

        public PresentationRootMotionPolicy ResolveRootMotionPolicy(RollSegmentData segment)
        {
            if (segment != null)
            {
                if (segment.OverrideRootMotionPolicy)
                    return segment.RootMotionPolicy;
                // 하위 호환: 기존 에셋에서 굴림 단위로 루트 모션을 켜 둔 경우 유지
                if (DefaultRootMotionPolicy == PresentationRootMotionPolicy.ExternalMovementOnly &&
                    segment.RootMotionPolicy != PresentationRootMotionPolicy.ExternalMovementOnly)
                    return segment.RootMotionPolicy;
            }
            return DefaultRootMotionPolicy;
        }

        public float ResolveApproachToFirstRollBlend(ClashPresentationConfigSO cfg, RollSegmentData firstSeg = null)
        {
            if (ApproachToFirstRollBlend >= 0f)
                return ApproachToFirstRollBlend;
            if (cfg != null)
                return Mathf.Max(0f, cfg.ApproachToFirstRollBlend);
            return firstSeg != null ? Mathf.Max(0f, firstSeg.BlendInSeconds) : 0.12f;
        }

        public float ResolveLastRollToRetreatBlend(ClashPresentationConfigSO cfg)
        {
            if (LastRollToRetreatBlend >= 0f)
                return LastRollToRetreatBlend;
            return cfg != null ? Mathf.Max(0f, cfg.LastRollToRetreatBlend) : 0.15f;
        }

        public bool HasLeadInClips
        {
            get
            {
                if (LeadInClips == null || LeadInClips.Count == 0) return false;
                for (int i = 0; i < LeadInClips.Count; i++)
                    if (LeadInClips[i] != null && LeadInClips[i].Clip != null) return true;
                return false;
            }
        }

        public bool HasWeaponFollowUp =>
            FollowUpBaekuSkill != null || FollowUpJeokseolSkill != null || FollowUpNakilSkill != null;

        public SkillPresentationSO ResolveWeaponFollowUp(YujinWeaponType weapon)
        {
            return weapon switch
            {
                YujinWeaponType.Nakil => FollowUpNakilSkill ?? FollowUpBaekuSkill ?? FollowUpJeokseolSkill,
                YujinWeaponType.Jeokseol => FollowUpJeokseolSkill ?? FollowUpBaekuSkill ?? FollowUpNakilSkill,
                _ => FollowUpBaekuSkill ?? FollowUpJeokseolSkill ?? FollowUpNakilSkill
            };
        }

        /// <summary>
        /// 예비동작(LeadInClips) + 선택한 무기 공통 공격(RollSegments·카메라·거리·무기상태)을
        /// 하나의 임시 런타임/미리보기용 SkillPresentationSO로 합성합니다.
        /// </summary>
        public SkillPresentationSO ComposeWithWeaponFollowUp(YujinWeaponType weapon)
        {
            SkillPresentationSO followUp = ResolveWeaponFollowUp(weapon);
            if (followUp == null)
                return this;

            SkillPresentationSO composed = Instantiate(followUp);
            composed.name = $"{name}__With_{followUp.name}";
            composed.SkillId = string.IsNullOrWhiteSpace(SkillId) ? followUp.SkillId : SkillId;
            composed.DisplayName = $"{DisplayName} → {followUp.DisplayName}";

            composed.LeadInClips = new List<LeadInClipEntry>();
            if (LeadInClips != null)
            {
                for (int i = 0; i < LeadInClips.Count; i++)
                {
                    if (LeadInClips[i] != null && LeadInClips[i].Clip != null)
                        composed.LeadInClips.Add(LeadInClips[i]);
                }
            }
            if (followUp.LeadInClips != null)
            {
                for (int i = 0; i < followUp.LeadInClips.Count; i++)
                {
                    if (followUp.LeadInClips[i] != null && followUp.LeadInClips[i].Clip != null)
                        composed.LeadInClips.Add(followUp.LeadInClips[i]);
                }
            }

            return composed;
        }

        public SkillPresentationSO CloneRuntimeCopy()
        {
            SkillPresentationSO copy = Instantiate(this);
            copy.name = name + "_PreviewCopy";
            return copy;
        }

        private void OnValidate()
        {
            DefaultClashDistance = Mathf.Max(0.4f, DefaultClashDistance);
            DefaultAttackDistance = Mathf.Max(0.4f, DefaultAttackDistance);
            LeadInClips ??= new List<LeadInClipEntry>();
            RollSegments ??= new List<RollSegmentData>();
            GlobalEvents ??= new List<PresentationEventData>();
        }
    }
}
