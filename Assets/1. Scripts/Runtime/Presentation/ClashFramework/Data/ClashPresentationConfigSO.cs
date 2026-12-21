using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 모든 스킬이 중복 보유하지 않도록 공용 합 접근·후퇴·슬로우 동기화·일방 공격 정책을 관리하는 전역 설정 에셋.
    /// </summary>
    [CreateAssetMenu(
        menuName = "Project Abyss/Presentation/Clash Presentation Config SO",
        fileName = "ClashPresentationConfig")]
    public sealed class ClashPresentationConfigSO : ScriptableObject
    {
        [Header("Staging & Movement")]
        [Min(0.5f)] public float DefaultClashDistance = 2.4f;
        [Min(0.5f)] public float DefaultOneSidedDistance = 2.1f;
        [Min(0.5f)] public float ApproachSpeed = 8.5f;
        [Min(0.5f)] public float RetreatSpeed = 9.0f;
        [Min(0.05f)] public float ApproachMaxDuration = 0.55f;
        [Min(0.05f)] public float RetreatMaxDuration = 0.50f;
        [Min(0.01f)] public float ArriveThreshold = 0.04f;
        [Min(0f)] public float LocomotionBlendIn = 0.08f;
        [Tooltip("전투 이동(접근)에서 첫 번째 굴림 공격으로 넘어갈 때의 기본 블렌딩 시간(초)입니다.")]
        [Min(0f)] public float ApproachToFirstRollBlend = 0.12f;
        [Tooltip("마지막 굴림 공격에서 전투 후퇴로 넘어갈 때의 기본 블렌딩 시간(초)입니다.")]
        [Min(0f)] public float LastRollToRetreatBlend = 0.15f;

        [Header("Slow Frame Synchronization")]
        [Tooltip("양측 캐릭터의 Slow Frame 도달 시간 차이를 줄이기 위해 허용하는 준비 구간 배속 하한/상한입니다.")]
        [Range(0.5f, 1f)] public float SyncMinSpeedScale = 0.72f;
        [Range(1f, 2f)] public float SyncMaxSpeedScale = 1.45f;
        [Tooltip("Slow Frame 도달 후 굴림 UI 표시 동안 유지하는 기본 슬로우 배속입니다.")]
        [Range(0.01f, 0.5f)] public float DefaultSlowMotionSpeed = 0.10f;
        [Tooltip("Hit Frame 직전 절대 넘지 않도록 예약하는 안전 여유 시간(초)입니다.")]
        [Min(0.005f)] public float PreHitSafetyMarginSeconds = 0.025f;
        [Tooltip("양측 Slow 동기화 최대 안전 타임아웃(초). 어떤 리소스 이상이 있어도 전투가 멈추지 않습니다.")]
        [Min(0.2f)] public float SyncTimeoutSeconds = 2.5f;

        [Header("Result Branch & Transitions")]
        [Min(0.01f)] public float TieReactionDuration = 0.42f;
        [Min(0.01f)] public float NonDamageWinFollowThrough = 0.35f;
        [Min(0.01f)] public float PostHitRecoveryWindow = 0.16f;
        [Min(0.01f)] public float ExchangeTransitionBlend = 0.08f;
        [Min(0.05f)] public float MissingClipFallbackDuration = 0.18f;

        [Header("One-Sided Residual Attacks")]
        [Min(0.5f)] public float DefaultOneSidedSpeedMultiplier = 1.35f;
        [Min(0f)] public float OneSidedInterRollBlend = 0.06f;

        [Header("HitStop & Audio")]
        [Min(0f)] public float MaxHitStopDuration = 0.25f;
        [Min(1)] public int AudioSourcePoolSize = 8;
        [Min(1)] public int VfxPoolMaxPerPrefab = 8;

        public static ClashPresentationConfigSO CreateRuntimeDefaults()
        {
            return CreateInstance<ClashPresentationConfigSO>();
        }
    }
}
