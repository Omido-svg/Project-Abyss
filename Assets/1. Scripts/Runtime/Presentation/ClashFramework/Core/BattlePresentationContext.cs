using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    public sealed class PresentationParticipantHandle
    {
        public Character Character;
        public GameObject RootObject;
        public Transform VisualTransform;
        public CharacterView View;
        public CharacterAnimationPlayer AnimationPlayer;
        public CharacterPresentationSockets Sockets;
        public CharacterActionMover Mover;
        public CharacterFacingController Facing;
        public CharacterReactionProfileSO ReactionProfile;
        public SkillPresentationSO SkillPresentation;
        public Vector3 OriginalWorldPosition;
        public Quaternion OriginalWorldRotation;
        public bool IsDeadInPresentation;
        public bool IsPreviewParticipant;

        public Transform EffectiveTransform =>
            VisualTransform != null
                ? VisualTransform
                : (RootObject != null ? RootObject.transform : Character?.transform);

        public string DisplayName =>
            Character != null
                ? (Character.Data?.CharacterName ?? Character.name)
                : (RootObject != null ? RootObject.name : "Participant");
    }

    /// <summary>
    /// 하나의 합 연출 실행 세션의 상태, 참가자, 이벤트/타격 중복 방지 식별자 및 하위 컨트롤러 참조를 보관합니다.
    /// </summary>
    public sealed class BattlePresentationContext
    {
        public long ActionExecutionId;
        public int CurrentExchangeIndex;
        public BattlePresentationClock Clock = new();
        public ClashPresentationConfigSO Config;

        public PresentationParticipantHandle First;
        public PresentationParticipantHandle Second;
        public ClashExchangeSnapshot ActiveExchange;

        public bool IsPreviewMode;
        public bool IsCancelled;
        public bool IsCompleted;

        // Stepwise 연속 교환(1회 진입 → N회 연속 타격 → 마지막 1회 후퇴) 제어 플래그
        public bool PreservePresetOriginalPoses;
        public bool SkipApproachMovement;
        public bool SkipRetreatMovement;
        public bool KeepSessionAliveOnExit;
        public int SequenceOrderOffset;

        // 중복 실행 방지 식별자 집합 (동일 굴림 재실행 시 ExchangeIndex가 달라지므로 정상 재생되고,
        // 동일 교환 내 프레임 이동·블렌딩·배속 변경 시에는 중복 실행을 완벽히 차단합니다.)
        private readonly HashSet<string> firedEventKeys = new();
        private readonly HashSet<string> appliedImpactKeys = new();

        public BattleCameraDirector CameraDirector;
        public BattleCinemachineRigController CinemachineRigController;
        public MonoBehaviour CoroutineHost;
        public BattleVfxEventController VfxController;
        public BattleAudioController AudioController;
        public BattleWeaponController WeaponController;
        public BattleReactionController ReactionController;
        public BattlePositionController PositionController;
        public BattleFacialAndShaderController FacialShaderController;

        // Editor Preview 격리 CinemachineBrain / 채널 및 프리셋 폴백 라우팅
        public Unity.Cinemachine.CinemachineBrain OverrideCinemachineBrain;
        public Unity.Cinemachine.OutputChannels OverrideOutputChannel;
        public Vector3 PreviewStageOrigin;
        public System.Action<PresentationCameraPreset, Transform, Transform, float, float> PreviewCameraCommand;
        public System.Action<float> PreviewCameraShake;

        public bool TryMarkEventFired(string key) => firedEventKeys.Add(key);
        public bool HasEventFired(string key) => firedEventKeys.Contains(key);
        public bool TryMarkImpactApplied(string key) => appliedImpactKeys.Add(key);
        public bool HasImpactApplied(string key) => appliedImpactKeys.Contains(key);

        public void ClearPerExchangeState()
        {
            // Keep ActionExecutionId-scoped sets intact (keys include ExchangeIndex + SequenceOrderIndex)
        }

        public PresentationParticipantHandle GetActor(bool isFirst) => isFirst ? First : Second;
        public PresentationParticipantHandle GetOpponent(bool isFirst) => isFirst ? Second : First;

        /// <summary>
        /// 에디터 프리뷰(scale=1.0)와 인게임 캐릭터 프리팹(예: CombatVisual scale=2.0) 사이의
        /// 실제 모델 스케일 배율을 반환합니다. 카메라 위치·공격 거리·비부착 VFX 스케일을 1:1로 동기화하는 데 사용합니다.
        /// </summary>
        public static float ResolveActorVisualScale(PresentationParticipantHandle actor)
        {
            if (actor == null || actor.IsPreviewParticipant)
                return 1f;

            if (actor.AnimationPlayer != null && actor.AnimationPlayer.Animator != null)
            {
                float sy = actor.AnimationPlayer.Animator.transform.lossyScale.y;
                if (sy > 0.05f && sy < 10f)
                    return sy;
            }

            if (actor.EffectiveTransform != null)
            {
                float sy = actor.EffectiveTransform.lossyScale.y;
                if (sy > 0.05f && sy < 10f)
                    return sy;
            }

            return 1f;
        }

        public PresentationParticipantHandle ResolveTarget(PresentationActorSide side, bool sourceIsFirst)
        {
            return side switch
            {
                PresentationActorSide.Attacker => GetActor(sourceIsFirst),
                PresentationActorSide.Target => GetOpponent(sourceIsFirst),
                _ => null
            };
        }
    }
}
