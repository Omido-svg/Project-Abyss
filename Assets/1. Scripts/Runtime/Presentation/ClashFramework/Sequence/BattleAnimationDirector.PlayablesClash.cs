using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ProjectAbyss.Presentation.Clash;

/// <summary>
/// BattleAnimationDirector와 신규 Playables 기반 BattleClashPresentationCoordinator의 통합 브리지.
/// - SkillPresentationRegistrySO에 등록된 스킬은 새 Playables 합 연출 시스템으로 실행
/// - 미등록 레거시/테스트 스킬은 기존 Timeline 경로로 100% 무손실 폴백
/// - 기존 전투 로직, BattlePresentationState, BattleHitPresenter, BattleClashRollPresentationUI 계약을 그대로 유지합니다.
/// </summary>
public partial class BattleAnimationDirector
{
    [Header("Playables Clash Presentation Framework")]
    [SerializeField] private bool usePlayablesClashFramework = true;
    [SerializeField] private SkillPresentationRegistrySO skillPresentationRegistry;

    private BattleClashPresentationCoordinator playablesClashCoordinator;
    private BattleVfxEventController sharedPlayablesVfxController;
    private BattleAudioController sharedPlayablesAudioController;

    private sealed class StepwiseClashSessionState
    {
        public ClashResultContext RootContext;
        public PresentationParticipantHandle FirstHandle;
        public PresentationParticipantHandle SecondHandle;
        public Vector3 FirstOriginalPos;
        public Quaternion FirstOriginalRot;
        public Vector3 SecondOriginalPos;
        public Quaternion SecondOriginalRot;
        public BattleCinemachineRigController PersistentRigController;
        public ClashPresentationConfigSO Config;
        public bool HasShownRollUi;
    }

    private StepwiseClashSessionState activeStepwiseSession;
    private Coroutine stepwiseRetreatWatchdog;

    public SkillPresentationRegistrySO SkillPresentationRegistry
    {
        get => skillPresentationRegistry;
        set => skillPresentationRegistry = value;
    }

    public void RequestSkipPlayablesClash()
    {
        playablesClashCoordinator?.RequestSkip();
    }

    private SkillPresentationRegistrySO ResolveSkillPresentationRegistry()
    {
        if (skillPresentationRegistry != null)
            return skillPresentationRegistry;

        skillPresentationRegistry = Resources.Load<SkillPresentationRegistrySO>("SkillPresentationRegistry");
        return skillPresentationRegistry;
    }

    private bool TryResolvePlayablesSkillPresentation(BattleAction action, out SkillPresentationSO presentation)
    {
        presentation = null;
        if (!usePlayablesClashFramework || action == null)
            return false;

        SkillPresentationRegistrySO reg = ResolveSkillPresentationRegistry();
        if (reg != null)
        {
            presentation = reg.FindForAction(action);
            if (presentation != null)
                return true;
        }

        if (action.Skill?.Definition?.PresentationAsset is SkillPresentationSO direct)
        {
            presentation = direct;
            return true;
        }

        return false;
    }

    private bool ShouldUsePlayablesClashForSequence(BattleVisualRequest request)
    {
        if (!usePlayablesClashFramework || request == null || !request.HasClashSequence)
            return false;

        bool firstHas = TryResolvePlayablesSkillPresentation(request.SourceAction, out _);
        bool secondHas = TryResolvePlayablesSkillPresentation(request.OpponentAction, out _);
        return firstHas || secondHas;
    }

    private bool ShouldUsePlayablesForStandalone(BattleVisualRequest request)
    {
        if (!usePlayablesClashFramework || request == null || request.HasClashSequence)
            return false;

        return TryResolvePlayablesSkillPresentation(request.SourceAction, out _);
    }

    private IEnumerator PlayStandaloneWithPlayables(BattleVisualPlaybackState playback)
    {
        BattleVisualRequest request = playback?.Request;
        if (request == null || request.Attacker == null)
            yield break;

        SkillPresentationRegistrySO reg = ResolveSkillPresentationRegistry();
        if (!TryResolvePlayablesSkillPresentation(request.SourceAction, out SkillPresentationSO skillPresentation) ||
            skillPresentation == null)
        {
            yield break;
        }

        BeginVisualRequest(playback, request.VisualDefinition, prepareDamage: true);

        Character target = request.IsSelfTarget ? null : request.Target;
        CharacterViewSet views = GetViews(request.Attacker, target);
        playback.AttackerView = views.AttackerView;
        playback.TargetView = views.TargetView;
        playback.AttackerMover = views.AttackerMover;
        playback.TargetMover = views.TargetMover;
        playback.AttackerFacing = views.AttackerFacing;
        playback.TargetFacing = views.TargetFacing;

        if (request.VisualDefinition != null)
            yield return ShowActionAnnouncement(playback, request.VisualDefinition);

        EnsurePresentationPresenters();
        playablesClashCoordinator ??= new BattleClashPresentationCoordinator();
        sharedPlayablesVfxController ??= new BattleVfxEventController(vfxManager);
        sharedPlayablesAudioController ??= new BattleAudioController();

        var firstHandle = BuildParticipantHandle(
            request.Attacker, views.AttackerView, views.AttackerMover, views.AttackerFacing, skillPresentation, reg);
        var secondHandle = target != null
            ? BuildParticipantHandle(target, views.TargetView, views.TargetMover, views.TargetFacing, null, reg)
            : null;

        var ctx = new BattlePresentationContext
        {
            ActionExecutionId = request.SourceAction != null ? request.SourceAction.ActionId : request.RequestId,
            Config = reg != null && reg.GlobalConfig != null ? reg.GlobalConfig : ClashPresentationConfigSO.CreateRuntimeDefaults(),
            First = firstHandle,
            Second = secondHandle,
            CameraDirector = cameraDirector,
            CoroutineHost = this,
            VfxController = sharedPlayablesVfxController,
            AudioController = sharedPlayablesAudioController,
            IsPreviewMode = false
        };

        bool hasDamage = target != null &&
            (request.FinalHpDamage > 0 || request.PartHpDamage > 0 || request.FallbackDamage > 0 ||
             request.StaggerDamage > 0 || (request.HitDamages != null && request.HitDamages.Count > 0 && request.HitDamages[0] > 0) ||
             request.HasTargetImpacts);

        int segmentCount = Mathf.Max(1, skillPresentation.RollSegments != null ? skillPresentation.RollSegments.Count : 1);
        var snapshots = new List<ClashExchangeSnapshot>(segmentCount);
        for (int i = 0; i < segmentCount; i++)
        {
            bool applyDamageThisSeg = hasDamage && (i == 0 || segmentCount == 1);
            snapshots.Add(new ClashExchangeSnapshot
            {
                ActionExecutionId = ctx.ActionExecutionId,
                ExchangeIndex = i,
                SequenceOrderIndex = i,
                FirstAction = request.SourceAction,
                FirstCharacter = request.Attacker,
                SecondCharacter = target,
                FirstSkillId = request.SourceAction?.Skill?.Definition?.SkillId ?? request.SourceAction?.Skill?.SkillName ?? "",
                FirstSkillName = request.SourceAction?.Skill?.SkillName ?? "",
                FirstRollIndex = i,
                SecondRollIndex = 0,
                Outcome = ClashExchangeOutcome.OneSidedFirst,
                IsOneSided = true,
                WinnerAction = request.SourceAction,
                WinnerCharacter = request.Attacker,
                LoserCharacter = target,
                HasDamage = applyDamageThisSeg,
                DisplayDamage = applyDamageThisSeg ? Mathf.Max(request.FinalHpDamage, request.FallbackDamage) : 0,
                StaggerDamage = applyDamageThisSeg ? request.StaggerDamage : 0,
                IsCritical = request.WasCritical,
                WasKilled = request.WasKilled && i == segmentCount - 1,
                BrokePart = request.BrokePart && i == segmentCount - 1,
                WeakenedPart = request.WeakenedPart,
                TargetPart = request.TargetPart,
                AttackRequest = applyDamageThisSeg ? request : null
            });
        }

        var callbacks = new BattleClashPresentationCoordinator.Callbacks
        {
            OnCombatDamageHitMarker = (snap, hitIdx) =>
            {
                if (snap?.AttackRequest == null) return;
                playback.SetCurrentRequest(snap.AttackRequest);
                SkillVisualDefinition vis = snap.AttackRequest.VisualDefinition;
                playback.ActiveActionView = views.AttackerView;
                playback.ActiveTargetView = views.TargetView;
                hitPresenter.ApplyHitFrame(
                    playback,
                    vis,
                    hitIdx,
                    damageOverride: null,
                    exchangeIndex: -1,
                    isClash: false,
                    isOneSided: true,
                    allowNullVisual: true);
            },
            OnDiagnosticWarning = (msg) =>
            {
                if (logMissingReferences) Debug.LogWarning(msg, this);
            }
        };

        yield return playablesClashCoordinator.RunSequence(ctx, snapshots, callbacks);

        views.AttackerView?.RefreshVisualState();
        views.TargetView?.RefreshVisualState();

        if (request.VisualDefinition != null)
            yield return HideActionAnnouncement(playback, request.VisualDefinition);

        yield return PlayMomentumRefreshAtVisualEnd(playback);
    }

    private IEnumerator PlayClashSequenceWithPlayables(BattleVisualPlaybackState playback)
    {
        BattleVisualRequest request = playback?.RootRequest;
        if (request == null || request.Attacker == null)
            yield break;

        SkillPresentationRegistrySO reg = ResolveSkillPresentationRegistry();
        TryResolvePlayablesSkillPresentation(request.SourceAction, out SkillPresentationSO firstSkill);
        TryResolvePlayablesSkillPresentation(request.OpponentAction, out SkillPresentationSO secondSkill);

        playback.ResetToRootRequest();
        BeginVisualRequest(playback, request.VisualDefinition, prepareDamage: false);

        CharacterViewSet rootViews = GetViews(request.Attacker, request.Target);
        playback.AttackerView = rootViews.AttackerView;
        playback.TargetView = rootViews.TargetView;
        playback.AttackerMover = rootViews.AttackerMover;
        playback.TargetMover = rootViews.TargetMover;
        playback.AttackerFacing = rootViews.AttackerFacing;
        playback.TargetFacing = rootViews.TargetFacing;

        bool isStepwise = request.IsStepwiseExchange && request.StepwiseRootContext != null;
        bool continuingSession = isStepwise &&
            activeStepwiseSession != null &&
            ReferenceEquals(activeStepwiseSession.RootContext, request.StepwiseRootContext);

        // 이전 Stepwise 세션이 다른 스킬/합으로 전환되면서 남아 있었다면 먼저 안전 복귀
        if (!continuingSession && activeStepwiseSession != null)
            yield return FlushStaleStepwiseSessionIfNeeded(request);

        StopStepwiseWatchdog();

        if (!continuingSession)
        {
            if (clashRollPresentationUI != null)
                yield return clashRollPresentationUI.ShowSequence(request);
            else if (request.VisualDefinition != null)
                yield return ShowActionAnnouncement(playback, request.VisualDefinition);
        }

        EnsurePresentationPresenters();
        playablesClashCoordinator ??= new BattleClashPresentationCoordinator();
        sharedPlayablesVfxController ??= new BattleVfxEventController(vfxManager);
        sharedPlayablesAudioController ??= new BattleAudioController();

        var firstHandle = BuildParticipantHandle(request.Attacker, rootViews.AttackerView, rootViews.AttackerMover, rootViews.AttackerFacing, firstSkill, reg);
        var secondHandle = BuildParticipantHandle(request.Target, rootViews.TargetView, rootViews.TargetMover, rootViews.TargetFacing, secondSkill, reg);

        // 첫 교환에서 원래 자리를 영구 기록해 두고, 후속 굴림에서도 동일한 원래 자리·Cinemachine Rig를 공유합니다.
        BattleCinemachineRigController rigController;
        if (continuingSession)
        {
            if (firstHandle != null)
            {
                firstHandle.OriginalWorldPosition = activeStepwiseSession.FirstOriginalPos;
                firstHandle.OriginalWorldRotation = activeStepwiseSession.FirstOriginalRot;
            }
            if (secondHandle != null)
            {
                secondHandle.OriginalWorldPosition = activeStepwiseSession.SecondOriginalPos;
                secondHandle.OriginalWorldRotation = activeStepwiseSession.SecondOriginalRot;
            }
            rigController = activeStepwiseSession.PersistentRigController ?? new BattleCinemachineRigController();
        }
        else
        {
            if (firstHandle?.EffectiveTransform != null)
            {
                firstHandle.OriginalWorldPosition = firstHandle.EffectiveTransform.position;
                firstHandle.OriginalWorldRotation = firstHandle.EffectiveTransform.rotation;
            }
            if (secondHandle?.EffectiveTransform != null)
            {
                secondHandle.OriginalWorldPosition = secondHandle.EffectiveTransform.position;
                secondHandle.OriginalWorldRotation = secondHandle.EffectiveTransform.rotation;
            }
            rigController = new BattleCinemachineRigController();
        }

        bool expectMore = isStepwise && request.StepwiseExpectMoreExchanges;
        var cfg = reg != null && reg.GlobalConfig != null ? reg.GlobalConfig : ClashPresentationConfigSO.CreateRuntimeDefaults();

        var ctx = new BattlePresentationContext
        {
            ActionExecutionId = request.SourceAction != null ? request.SourceAction.ActionId : request.RequestId,
            Config = cfg,
            First = firstHandle,
            Second = secondHandle,
            CameraDirector = cameraDirector,
            CinemachineRigController = rigController,
            CoroutineHost = this,
            VfxController = sharedPlayablesVfxController,
            AudioController = sharedPlayablesAudioController,
            IsPreviewMode = false,
            PreservePresetOriginalPoses = continuingSession,
            SkipApproachMovement = continuingSession,
            SkipRetreatMovement = expectMore,
            KeepSessionAliveOnExit = expectMore,
            SequenceOrderOffset = isStepwise ? Mathf.Max(0, request.StepwiseExchangeOrderIndex) : 0
        };
        rigController.BindContext(ctx);

        var snapshots = new List<ClashExchangeSnapshot>(request.ClashExchanges.Count);
        for (int i = 0; i < request.ClashExchanges.Count; i++)
        {
            var snap = ClashExchangeSnapshot.FromVisualExchange(request, request.ClashExchanges[i], i);
            if (snap != null) snapshots.Add(snap);
        }

        var callbacks = new BattleClashPresentationCoordinator.Callbacks
        {
            PlayPairedRollUi = (ex, idx) =>
                clashRollPresentationUI != null ? clashRollPresentationUI.PlayPairedExchange(ex, idx) : null,
            BeginOneSidedRollUi = (ex) => clashRollPresentationUI?.BeginOneSidedExchange(ex),
            EndOneSidedRollUi = () => clashRollPresentationUI?.EndOneSidedExchange(),
            PlayMomentumStep = (ex) => PlayMomentumExchangeStep(playback, ex),
            OnCombatDamageHitMarker = (snap, hitIdx) =>
            {
                if (snap?.AttackRequest == null) return;
                playback.SetCurrentRequest(snap.AttackRequest);
                SkillVisualDefinition vis = snap.AttackRequest.VisualDefinition ?? request.VisualDefinition;
                CharacterViewSet views = GetViews(snap.AttackRequest.Attacker, snap.AttackRequest.Target);
                playback.ActiveActionView = views.AttackerView;
                playback.ActiveTargetView = views.TargetView;
                if (hitIdx == 0)
                    damagePresenter.Prepare(playback, vis);
                hitPresenter.ApplyHitFrame(
                    playback,
                    vis,
                    hitIdx,
                    damageOverride: null,
                    exchangeIndex: snap.ExchangeIndex,
                    isClash: !snap.IsOneSided,
                    isOneSided: snap.IsOneSided,
                    allowNullVisual: true);
            },
            OnDiagnosticWarning = (msg) =>
            {
                if (logMissingReferences) Debug.LogWarning(msg, this);
            }
        };

        yield return playablesClashCoordinator.RunSequence(ctx, snapshots, callbacks);

        bool endedByKillOrCancel = ctx.IsCancelled ||
            (firstHandle != null && firstHandle.IsDeadInPresentation) ||
            (secondHandle != null && secondHandle.IsDeadInPresentation);

        if (expectMore && !endedByKillOrCancel)
        {
            // 후속 굴림이 즉시 이어질 예정: 원래 자리와 Cinemachine Rig를 보존하고 안전 복귀 워치독만 걸어 둡니다.
            activeStepwiseSession = new StepwiseClashSessionState
            {
                RootContext = request.StepwiseRootContext,
                FirstHandle = firstHandle,
                SecondHandle = secondHandle,
                FirstOriginalPos = firstHandle != null ? firstHandle.OriginalWorldPosition : Vector3.zero,
                FirstOriginalRot = firstHandle != null ? firstHandle.OriginalWorldRotation : Quaternion.identity,
                SecondOriginalPos = secondHandle != null ? secondHandle.OriginalWorldPosition : Vector3.zero,
                SecondOriginalRot = secondHandle != null ? secondHandle.OriginalWorldRotation : Quaternion.identity,
                PersistentRigController = rigController,
                Config = cfg,
                HasShownRollUi = clashRollPresentationUI != null
            };
            ArmStepwiseRetreatWatchdog();
            playback.ResetToRootRequest();
            yield break;
        }

        // 시퀀스 최종 종료: 세션 정리 + UI 숨김 + 모멘텀 마무리
        activeStepwiseSession = null;

        yield return PlayMomentumSequenceFinalStep(playback, request);

        playback.ResetToRootRequest();
        rootViews.AttackerView?.RefreshVisualState();
        rootViews.TargetView?.RefreshVisualState();

        if (clashRollPresentationUI != null)
            yield return clashRollPresentationUI.Hide();
        else if (request.VisualDefinition != null)
            yield return HideActionAnnouncement(playback, request.VisualDefinition);

        yield return PlayMomentumRefreshAtVisualEnd(playback);
    }

    private void StopStepwiseWatchdog()
    {
        if (stepwiseRetreatWatchdog != null)
        {
            StopCoroutine(stepwiseRetreatWatchdog);
            stepwiseRetreatWatchdog = null;
        }
    }

    private void ArmStepwiseRetreatWatchdog()
    {
        StopStepwiseWatchdog();
        if (isActiveAndEnabled)
            stepwiseRetreatWatchdog = StartCoroutine(StepwiseRetreatWatchdogRoutine());
    }

    private IEnumerator StepwiseRetreatWatchdogRoutine()
    {
        // ActionResolver의 다음 PlayCommittedExchange는 보통 다음 프레임(0.01~0.03s)에 도착합니다.
        // Interrupt/예외로 후속 교환이 오지 않은 경우에만 안전하게 전투 후퇴를 실행합니다.
        float waited = 0f;
        while (waited < 0.18f)
        {
            if (isPlaying || activeStepwiseSession == null)
            {
                stepwiseRetreatWatchdog = null;
                yield break;
            }
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        stepwiseRetreatWatchdog = null;
        if (!isPlaying && activeStepwiseSession != null)
            yield return FlushStaleStepwiseSessionIfNeeded(null);
    }

    private IEnumerator FlushStaleStepwiseSessionIfNeeded(BattleVisualRequest incomingRequest)
    {
        if (activeStepwiseSession == null)
            yield break;

        if (incomingRequest != null &&
            incomingRequest.IsStepwiseExchange &&
            incomingRequest.StepwiseRootContext != null &&
            ReferenceEquals(activeStepwiseSession.RootContext, incomingRequest.StepwiseRootContext))
        {
            yield break;
        }

        StopStepwiseWatchdog();
        var stale = activeStepwiseSession;
        activeStepwiseSession = null;

        playablesClashCoordinator ??= new BattleClashPresentationCoordinator();
        var retreatCtx = new BattlePresentationContext
        {
            Config = stale.Config ?? ClashPresentationConfigSO.CreateRuntimeDefaults(),
            First = stale.FirstHandle,
            Second = stale.SecondHandle,
            CameraDirector = cameraDirector,
            CinemachineRigController = stale.PersistentRigController,
            CoroutineHost = this,
            VfxController = sharedPlayablesVfxController,
            AudioController = sharedPlayablesAudioController,
            IsPreviewMode = false,
            PreservePresetOriginalPoses = true
        };

        yield return playablesClashCoordinator.RunStandaloneRetreatAndCleanup(retreatCtx);

        stale.FirstHandle?.View?.RefreshVisualState();
        stale.SecondHandle?.View?.RefreshVisualState();
        if (stale.HasShownRollUi && clashRollPresentationUI != null)
            yield return clashRollPresentationUI.Hide();
    }

    private void ForceClearStepwiseSessionImmediate()
    {
        StopStepwiseWatchdog();
        if (activeStepwiseSession == null)
            return;

        var stale = activeStepwiseSession;
        activeStepwiseSession = null;

        var posCtrl = new BattlePositionController();
        posCtrl.RestoreOriginalPoseImmediate(stale.FirstHandle);
        posCtrl.RestoreOriginalPoseImmediate(stale.SecondHandle);
        stale.FirstHandle?.AnimationPlayer?.ReleaseControlImmediate();
        stale.SecondHandle?.AnimationPlayer?.ReleaseControlImmediate();
        stale.PersistentRigController?.Dispose();
        cameraDirector?.Return();
    }

    private static PresentationParticipantHandle BuildParticipantHandle(
        Character character,
        CharacterView view,
        CharacterActionMover mover,
        CharacterFacingController facing,
        SkillPresentationSO skillPresentation,
        SkillPresentationRegistrySO registry)
    {
        if (character == null)
            return null;

        GameObject root = character.gameObject;
        CharacterAnimationPlayer animPlayer = root.GetComponentInChildren<CharacterAnimationPlayer>(true);
        if (animPlayer == null)
        {
            Animator anim = view != null && view.Animator != null
                ? view.Animator
                : root.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                animPlayer = anim.gameObject.GetComponent<CharacterAnimationPlayer>() ??
                             anim.gameObject.AddComponent<CharacterAnimationPlayer>();
                animPlayer.BindAnimator(anim);
            }
        }

        CharacterPresentationSockets sockets = root.GetComponentInChildren<CharacterPresentationSockets>(true);
        if (sockets == null)
        {
            sockets = root.AddComponent<CharacterPresentationSockets>();
            sockets.AutoDiscoverFromHierarchy();
        }

        Transform visualTransform = mover != null ? mover.transform : root.transform;

        return new PresentationParticipantHandle
        {
            Character = character,
            RootObject = root,
            VisualTransform = visualTransform,
            View = view,
            AnimationPlayer = animPlayer,
            Sockets = sockets,
            Mover = mover,
            Facing = facing,
            ReactionProfile = registry != null ? registry.FindReactionProfile(character) : null,
            SkillPresentation = skillPresentation,
            IsDeadInPresentation = character.IsDead,
            IsPreviewParticipant = false
        };
    }
}
