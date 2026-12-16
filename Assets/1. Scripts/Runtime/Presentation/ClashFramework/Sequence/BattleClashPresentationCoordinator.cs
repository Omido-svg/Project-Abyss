using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// Project Abyss Playables 기반 합 연출 핵심 오케스트레이터.
    /// 런타임 전투(BattleAnimationDirector)와 에디터 강제 합 미리보기(SkillPresentationPreviewRunner) 모두
    /// 이 동일한 실행기를 공유하여 편집기 결과와 인게임 결과의 차이를 최소화합니다.
    /// </summary>
    public sealed class BattleClashPresentationCoordinator
    {
        public sealed class Callbacks
        {
            public Func<BattleClashVisualExchange, int, IEnumerator> PlayPairedRollUi;
            public Action<BattleClashVisualExchange> BeginOneSidedRollUi;
            public Action EndOneSidedRollUi;
            public Func<BattleClashVisualExchange, IEnumerator> PlayMomentumStep;
            public Action<ClashExchangeSnapshot, int> OnCombatDamageHitMarker;
            public Action<ClashExchangeSnapshot> OnExchangeStarted;
            public Action<ClashExchangeSnapshot> OnExchangeCompleted;
            public Action<string> OnPhaseChanged;
            public Action<string> OnDiagnosticWarning;
        }

        private readonly PresentationEventRegistry eventRegistry;
        private readonly PresentationEventScheduler eventScheduler;
        private readonly List<PresentationHitMarkerData> scratchHitMarkers = new(4);

        public BattlePresentationContext ActiveContext { get; private set; }
        public bool IsRunning => ActiveContext != null && !ActiveContext.IsCompleted;

        public BattleClashPresentationCoordinator(PresentationEventRegistry customRegistry = null)
        {
            eventRegistry = customRegistry ?? new PresentationEventRegistry();
            eventScheduler = new PresentationEventScheduler(eventRegistry);
        }

        public void RequestSkip()
        {
            ActiveContext?.Clock?.RequestSkip();
        }

        public void RequestCancel()
        {
            if (ActiveContext != null)
                ActiveContext.IsCancelled = true;
        }

        /// <summary>
        /// 확정된 교환 스냅샷 목록을 순서대로 Playables 합 연출로 실행합니다.
        /// </summary>
        public IEnumerator RunSequence(
            BattlePresentationContext context,
            IReadOnlyList<ClashExchangeSnapshot> exchanges,
            Callbacks callbacks = null)
        {
            if (context == null || exchanges == null || exchanges.Count == 0)
                yield break;

            ActiveContext = context;
            ClashPresentationConfigSO cfg = context.Config != null
                ? context.Config
                : ClashPresentationConfigSO.CreateRuntimeDefaults();
            context.Config = cfg;

            context.PositionController ??= new BattlePositionController();
            context.ReactionController ??= new BattleReactionController();
            context.WeaponController ??= new BattleWeaponController();
            context.VfxController ??= new BattleVfxEventController(null, cfg.VfxPoolMaxPerPrefab);
            context.CinemachineRigController ??= new BattleCinemachineRigController();
            context.CinemachineRigController.BindContext(context);
            context.AudioController ??= new BattleAudioController(cfg.AudioSourcePoolSize);
            context.FacialShaderController ??= new BattleFacialAndShaderController();

            if (!context.PreservePresetOriginalPoses)
                CaptureOriginalPoses(context);
            context.Clock.Reset();
            context.ReactionController.ResetConsecutiveCounter();

            bool hasAnyPairedExchange = false;
            for (int i = 0; i < exchanges.Count; i++)
            {
                if (exchanges[i] != null && !exchanges[i].IsOneSided)
                {
                    hasAnyPairedExchange = true;
                    break;
                }
            }

            try
            {
                // Play multi-clip Lead-In (예비동작: 장부 정리, 눈속임, 주필, 덫 던지기 등 — 공격 타이밍 없이 순차 재생!)
                if (context.SequenceOrderOffset == 0 && !context.IsCancelled && !context.Clock.IsSkipped)
                {
                    bool hasLead1 = context.First?.SkillPresentation != null && context.First.SkillPresentation.HasLeadInClips;
                    bool hasLead2 = context.Second?.SkillPresentation != null && context.Second.SkillPresentation.HasLeadInClips;
                    if (hasLead1 || hasLead2)
                    {
                        yield return RunLeadInClips(context, cfg, callbacks);
                    }
                }

                // Initial weapon state per participating skill (예비동작 직후 본 공격 무기로 전환)
                ApplyInitialWeapons(context);

                // Approach staging once at sequence start (never redundantly retreating/re-approaching every roll!)
                if (!context.SkipApproachMovement && !context.IsCancelled && !context.Clock.IsSkipped)
                {
                    ClashExchangeSnapshot firstEx = exchanges[0];
                    RollSegmentData seg1 = context.First?.SkillPresentation?.ResolveSegment(firstEx.FirstRollIndex);
                    RollSegmentData seg2 = context.Second?.SkillPresentation?.ResolveSegment(firstEx.SecondRollIndex);

                    yield return RunApproachMovement(
                        context,
                        seg1,
                        seg2,
                        !hasAnyPairedExchange,
                        cfg,
                        callbacks);
                }

                // Execute every committed exchange in exact Battle Logic order
                bool sequenceTerminatedByKill = false;
                for (int i = 0; i < exchanges.Count; i++)
                {
                    if (context.IsCancelled)
                        break;

                    ClashExchangeSnapshot snapshot = exchanges[i];
                    if (snapshot == null)
                        continue;

                    context.CurrentExchangeIndex = snapshot.ExchangeIndex;
                    context.ActiveExchange = snapshot;
                    callbacks?.OnExchangeStarted?.Invoke(snapshot);

                    if (snapshot.WasCancelled)
                    {
                        callbacks?.OnExchangeCompleted?.Invoke(snapshot);
                        continue;
                    }

                    if (context.Clock.IsSkipped)
                    {
                        CommitRemainingDamageOnSkip(context, snapshot, callbacks);
                        callbacks?.OnExchangeCompleted?.Invoke(snapshot);
                        if (snapshot.WasKilled)
                        {
                            MarkLoserDead(context, snapshot);
                            sequenceTerminatedByKill = true;
                            break;
                        }
                        continue;
                    }

                    int effectiveOrderIndex = i + context.SequenceOrderOffset;
                    if (snapshot.IsOneSided)
                    {
                        yield return RunOneSidedExchange(context, snapshot, effectiveOrderIndex, callbacks);
                    }
                    else
                    {
                        yield return RunPairedExchange(context, snapshot, effectiveOrderIndex, callbacks);
                    }

                    callbacks?.OnExchangeCompleted?.Invoke(snapshot);

                    if (snapshot.WasKilled)
                    {
                        MarkLoserDead(context, snapshot);
                        sequenceTerminatedByKill = true;
                        break;
                    }
                }

                // Retreat & return to original position for surviving participants (skip if stepwise session continues!)
                if (context.SkipRetreatMovement && !sequenceTerminatedByKill && !context.IsCancelled)
                {
                    // 후속 굴림이 즉시 이어지므로 현재 전투 위치를 그대로 유지합니다.
                }
                else if (!context.IsCancelled && !context.Clock.IsSkipped && !sequenceTerminatedByKill)
                {
                    yield return RunRetreatMovement(context, cfg, callbacks);
                }
                else
                {
                    RestoreLivePositionsImmediate(context);
                }
            }
            finally
            {
                CleanupAndRestore(context);
                context.IsCompleted = true;
                if (ReferenceEquals(ActiveContext, context))
                    ActiveContext = null;
            }
        }

        /// <summary>
        /// Stepwise 세션이 Interrupt/취소 등으로 조기 종료된 경우 남아 있던 캐릭터를 원래 자리로 안전 복귀시킵니다.
        /// </summary>
        public IEnumerator RunStandaloneRetreatAndCleanup(BattlePresentationContext context, Callbacks callbacks = null)
        {
            if (context == null)
                yield break;

            ActiveContext = context;
            ClashPresentationConfigSO cfg = context.Config ?? ClashPresentationConfigSO.CreateRuntimeDefaults();
            context.Config = cfg;
            context.PositionController ??= new BattlePositionController();
            context.ReactionController ??= new BattleReactionController();
            context.KeepSessionAliveOnExit = false;
            context.Clock.Reset();

            try
            {
                if (!context.IsCancelled && !context.Clock.IsSkipped)
                    yield return RunRetreatMovement(context, cfg, callbacks);
                else
                    RestoreLivePositionsImmediate(context);
            }
            finally
            {
                CleanupAndRestore(context);
                context.IsCompleted = true;
                if (ReferenceEquals(ActiveContext, context))
                    ActiveContext = null;
            }
        }

        private sealed class LeadInPlaybackTrack
        {
            public PresentationParticipantHandle Actor;
            public PresentationParticipantHandle Opponent;
            public List<LeadInClipEntry> Clips;
            public int Index;
            public float ClipEndTime;
            public bool TriggeredWeaponEvent;
            public bool Done;
        }

        private IEnumerator RunLeadInClips(
            BattlePresentationContext ctx,
            ClashPresentationConfigSO cfg,
            Callbacks callbacks)
        {
            var tracks = new List<LeadInPlaybackTrack>(2);
            if (ctx.First?.SkillPresentation != null && ctx.First.SkillPresentation.HasLeadInClips)
            {
                tracks.Add(new LeadInPlaybackTrack
                {
                    Actor = ctx.First,
                    Opponent = ctx.Second,
                    Clips = ctx.First.SkillPresentation.LeadInClips,
                    Index = -1
                });
            }
            if (ctx.Second?.SkillPresentation != null && ctx.Second.SkillPresentation.HasLeadInClips)
            {
                tracks.Add(new LeadInPlaybackTrack
                {
                    Actor = ctx.Second,
                    Opponent = ctx.First,
                    Clips = ctx.Second.SkillPresentation.LeadInClips,
                    Index = -1
                });
            }

            if (tracks.Count == 0)
                yield break;

            callbacks?.OnPhaseChanged?.Invoke("예비동작");

            bool AdvanceToNextClip(LeadInPlaybackTrack tr)
            {
                while (++tr.Index < tr.Clips.Count)
                {
                    LeadInClipEntry entry = tr.Clips[tr.Index];
                    if (entry == null || entry.Clip == null)
                        continue;

                    if (entry.WeaponState != PresentationWeaponState.KeepCurrent)
                        ctx.WeaponController.ApplyWeaponState(tr.Actor, entry.WeaponState, tr.Opponent);

                    float startSec = entry.GetStartTime();
                    float endSec = entry.GetEndTime();
                    float speed = entry.PlaybackSpeed > 0.05f ? entry.PlaybackSpeed : 1f;
                    tr.ClipEndTime = endSec;
                    tr.TriggeredWeaponEvent = false;

                    tr.Actor.AnimationPlayer?.PlayClipSegment(
                        entry.Clip,
                        startSec,
                        endSec,
                        speed,
                        Mathf.Max(0f, entry.BlendInSeconds),
                        loop: false,
                        holdLastPose: true,
                        rootMotionPolicy: PresentationRootMotionPolicy.ExternalMovementOnly,
                        rootMotionTarget: tr.Actor.EffectiveTransform);
                    return true;
                }
                tr.Done = true;
                return false;
            }

            for (int i = 0; i < tracks.Count; i++)
                AdvanceToNextClip(tracks[i]);

            float safetyElapsed = 0f;
            while (!ctx.IsCancelled && !ctx.Clock.IsSkipped && safetyElapsed < 18f)
            {
                ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                safetyElapsed += ctx.Clock.RawDeltaTime;

                bool anyActive = false;
                for (int i = 0; i < tracks.Count; i++)
                {
                    LeadInPlaybackTrack tr = tracks[i];
                    if (tr.Done) continue;

                    LeadInClipEntry entry = tr.Clips[tr.Index];
                    float dt = ReferenceEquals(tr.Actor, ctx.First) ? ctx.Clock.AttackerDeltaTime : ctx.Clock.DefenderDeltaTime;
                    float curTime = tr.Actor.AnimationPlayer != null
                        ? tr.Actor.AnimationPlayer.Advance(dt, tr.ClipEndTime)
                        : tr.ClipEndTime;

                    if (!tr.TriggeredWeaponEvent &&
                        entry.TriggerWeaponEventFrame >= 0 &&
                        entry.TriggerWeaponEventState != PresentationWeaponState.KeepCurrent)
                    {
                        float trigSec = entry.TriggerWeaponEventFrame / entry.ResolveSampleRate();
                        if (curTime >= trigSec)
                        {
                            tr.TriggeredWeaponEvent = true;
                            ctx.WeaponController.ApplyWeaponState(tr.Actor, entry.TriggerWeaponEventState, tr.Opponent);
                        }
                    }

                    if (curTime >= tr.ClipEndTime - 0.005f)
                    {
                        if (AdvanceToNextClip(tr))
                            anyActive = true;
                    }
                    else
                    {
                        anyActive = true;
                    }
                }

                ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.WeaponController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.CinemachineRigController?.Tick(ctx.Clock.CameraDeltaTime);

                if (!anyActive)
                    break;

                yield return null;
            }
        }

        private IEnumerator RunApproachMovement(
            BattlePresentationContext ctx,
            RollSegmentData firstSeg,
            RollSegmentData secondSeg,
            bool isOneSided,
            ClashPresentationConfigSO cfg,
            Callbacks callbacks = null)
        {
            var targets = ctx.PositionController.ComputeStagingTargets(
                ctx.First,
                ctx.Second,
                ctx.First?.SkillPresentation,
                ctx.Second?.SkillPresentation,
                firstSeg,
                secondSeg,
                cfg,
                isOneSided);

            Transform t1 = ctx.First?.EffectiveTransform;
            Transform t2 = ctx.Second?.EffectiveTransform;
            Vector3 start1 = t1 != null ? t1.position : targets.FirstPosition;
            Vector3 start2 = t2 != null ? t2.position : targets.SecondPosition;

            // 첫 굴림이 '클립 내 돌진으로 진입'이거나 '제자리에서만 재생'이면 별도 전투 이동 모션을 생략합니다.
            bool skipApproachForCharge1 = (firstSeg != null && firstSeg.EnableChargeMovement) || (ctx.First?.SkillPresentation != null && ctx.First.SkillPresentation.IsRangedSkill);
            bool skipApproachForCharge2 = (secondSeg != null && secondSeg.EnableChargeMovement) || (ctx.Second?.SkillPresentation != null && ctx.Second.SkillPresentation.IsRangedSkill);

            Vector3 approachGoal1 = skipApproachForCharge1 ? start1 : targets.FirstPosition;
            Vector3 approachGoal2 = skipApproachForCharge2 ? start2 : targets.SecondPosition;

            float d1 = Vector3.Distance(start1, approachGoal1);
            float d2 = Vector3.Distance(start2, approachGoal2);
            float maxDist = Mathf.Max(d1, d2);

            if (maxDist <= cfg.ArriveThreshold)
            {
                ctx.PositionController.ApplyWorldPosition(ctx.First, approachGoal1, targets.FirstRotation);
                ctx.PositionController.ApplyWorldPosition(ctx.Second, approachGoal2, targets.SecondRotation);
                yield break;
            }

            callbacks?.OnPhaseChanged?.Invoke("전투 이동");

            float minApproachDur = Mathf.Min(0.55f, Mathf.Max(0.25f, cfg.ApproachMaxDuration));
            float duration = Mathf.Clamp(maxDist / Mathf.Max(0.5f, cfg.ApproachSpeed), minApproachDur, Mathf.Max(minApproachDur, cfg.ApproachMaxDuration));

            // Play combat move ('전투 이동 모션' — 달리기/돌진) on whichever actor actually needs to move
            bool moveFirst = !skipApproachForCharge1 && d1 > cfg.ArriveThreshold && ctx.First != null;
            bool moveSecond = !skipApproachForCharge2 && d2 > cfg.ArriveThreshold && ctx.Second != null;

            if (moveFirst)
                PlayApproachClip(ctx.First, ctx.First.SkillPresentation?.ApproachClipOverride, cfg.LocomotionBlendIn, ctx);
            if (moveSecond)
                PlayApproachClip(ctx.Second, ctx.Second.SkillPresentation?.ApproachClipOverride, cfg.LocomotionBlendIn, ctx);

            float elapsed = 0f;
            AnimationCurve curve = ctx.First?.SkillPresentation?.ApproachCurve;

            while (elapsed < duration && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                elapsed += ctx.Clock.RawDeltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                float eval = curve != null ? curve.Evaluate(u) : u;

                if (t1 != null)
                    ctx.PositionController.ApplyWorldPosition(ctx.First, Vector3.Lerp(start1, approachGoal1, eval), targets.FirstRotation);
                if (t2 != null)
                    ctx.PositionController.ApplyWorldPosition(ctx.Second, Vector3.Lerp(start2, approachGoal2, eval), targets.SecondRotation);

                ctx.First?.AnimationPlayer?.Advance(ctx.Clock.AttackerDeltaTime);
                ctx.Second?.AnimationPlayer?.Advance(ctx.Clock.DefenderDeltaTime);
                ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.WeaponController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.CinemachineRigController?.Tick(ctx.Clock.CameraDeltaTime);
                yield return null;
            }

            ctx.PositionController.ApplyWorldPosition(ctx.First, approachGoal1, targets.FirstRotation);
            ctx.PositionController.ApplyWorldPosition(ctx.Second, approachGoal2, targets.SecondRotation);
        }

        private IEnumerator RunPairedExchange(
            BattlePresentationContext ctx,
            ClashExchangeSnapshot snapshot,
            int orderIndex,
            Callbacks callbacks)
        {
            ClashPresentationConfigSO cfg = ctx.Config;

            // 1. Resolve exact Roll Segment for each participant independently from Battle Logic RollIndex
            RollSegmentData seg1 = ctx.First?.SkillPresentation?.ResolveSegment(snapshot.FirstRollIndex);
            RollSegmentData seg2 = ctx.Second?.SkillPresentation?.ResolveSegment(snapshot.SecondRollIndex);

            var handle1 = new RollSegmentPlaybackHandle();
            var handle2 = new RollSegmentPlaybackHandle();
            handle1.Initialize(seg1, ctx.First?.SkillPresentation?.DefaultClip);
            handle2.Initialize(seg2, ctx.Second?.SkillPresentation?.DefaultClip);

            if (seg1 != null && seg1.WeaponState != PresentationWeaponState.KeepCurrent)
                ctx.WeaponController.ApplyWeaponState(ctx.First, seg1.WeaponState, ctx.Second);
            if (seg2 != null && seg2.WeaponState != PresentationWeaponState.KeepCurrent)
                ctx.WeaponController.ApplyWeaponState(ctx.Second, seg2.WeaponState, ctx.First);

            // Fine position adjustment if this roll requires a different attack distance
            AdjustExchangeSpacingIfNeeded(ctx, seg1, seg2, isOneSided: false, orderIndex: orderIndex, rollIndex1: snapshot.FirstRollIndex, rollIndex2: snapshot.SecondRollIndex);

            // 클립 내 달리기/돌진 진입: 아군 원래 자리(OriginalWorldPosition) → 아군 시작 위치(Staged Target)로 이동!
            var stagedTargets = ctx.PositionController.ComputeStagingTargets(
                ctx.First, ctx.Second,
                ctx.First?.SkillPresentation, ctx.Second?.SkillPresentation,
                seg1, seg2, cfg, isOneSided: false, useOriginalOrigins: true);

            ActiveChargeState charge1 = BeginOriginToStartCharge(ctx.First, seg1, stagedTargets.FirstPosition, stagedTargets.FirstRotation, ctx.First?.SkillPresentation?.DefaultClip);
            ActiveChargeState charge2 = BeginOriginToStartCharge(ctx.Second, seg2, stagedTargets.SecondPosition, stagedTargets.SecondRotation, ctx.Second?.SkillPresentation?.DefaultClip);

            // 2. Preserve exact original playback speed (NO pre-slow speed distortion!);
            //    synchronization happens strictly at each actor's SlowFrame (first arrival slows/holds for the other).
            float baseSpeed1 = seg1 != null && seg1.BasePlaybackSpeed > 0.01f ? seg1.BasePlaybackSpeed : 1f;
            float baseSpeed2 = seg2 != null && seg2.BasePlaybackSpeed > 0.01f ? seg2.BasePlaybackSpeed : 1f;

            // 3. Start BOTH actors from their own StartFrame at original speed
            float blend1 = orderIndex == 0
                ? (ctx.First?.SkillPresentation != null ? ctx.First.SkillPresentation.ResolveApproachToFirstRollBlend(cfg, seg1) : cfg.ApproachToFirstRollBlend)
                : (seg1 != null ? seg1.BlendInSeconds : cfg.ExchangeTransitionBlend);
            float blend2 = orderIndex == 0
                ? (ctx.Second?.SkillPresentation != null ? ctx.Second.SkillPresentation.ResolveApproachToFirstRollBlend(cfg, seg2) : cfg.ApproachToFirstRollBlend)
                : (seg2 != null ? seg2.BlendInSeconds : cfg.ExchangeTransitionBlend);
            bool started1 = StartActorSegment(ctx.First, handle1, seg1, baseSpeed1, blend1, callbacks);
            bool started2 = StartActorSegment(ctx.Second, handle2, seg2, baseSpeed2, blend2, callbacks);

            // Schedule ONLY always/prep events before Slow Frame (never pre-fire win/hit events!)
            eventScheduler.ScheduleSegmentEvents(ctx, seg1, ctx.First?.SkillPresentation?.DefaultClip, sourceIsFirst: true, allowResultConditionEvents: false);
            eventScheduler.ScheduleSegmentEvents(ctx, seg2, ctx.Second?.SkillPresentation?.DefaultClip, sourceIsFirst: false, allowResultConditionEvents: false);

            float clamp1 = handle1.ComputePreHitClampTime(cfg.PreHitSafetyMarginSeconds);
            float clamp2 = handle2.ComputePreHitClampTime(cfg.PreHitSafetyMarginSeconds);
            float slowSpeed1 = seg1 != null ? seg1.SlowMotionSpeed : cfg.DefaultSlowMotionSpeed;
            float slowSpeed2 = seg2 != null ? seg2.SlowMotionSpeed : cfg.DefaultSlowMotionSpeed;

            // 4. Phase A: Synchronize both actors to their own SlowFrame (neither may cross HitFrame!)
            ctx.Clock.AttackerScale = 1f;
            ctx.Clock.DefenderScale = 1f;
            float syncElapsed = 0f;

            while ((!handle1.ReachedSlowFrame || !handle2.ReachedSlowFrame) &&
                   syncElapsed < cfg.SyncTimeoutSeconds &&
                   !ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                syncElapsed += ctx.Clock.RawDeltaTime;

                if (started1 && ctx.First?.AnimationPlayer != null)
                {
                    if (handle1.ReachedSlowFrame)
                    {
                        ctx.First.AnimationPlayer.SetPlaybackSpeed(slowSpeed1);
                        if (handle1.CurrentTime >= clamp1 - 0.001f)
                            ctx.First.AnimationPlayer.SetHoldPose(true);
                    }
                    float t1 = ctx.First.AnimationPlayer.Advance(ctx.Clock.AttackerDeltaTime, clamp1);
                    handle1.UpdateTime(t1);
                    UpdateChargeState(ctx.First, in charge1, t1);
                    eventScheduler.TickActor(ctx, true, t1, ctx.Clock.AttackerDeltaTime);
                }
                else
                {
                    handle1.UpdateTime(Mathf.Min(handle1.SlowTime, handle1.CurrentTime + ctx.Clock.AttackerDeltaTime));
                    UpdateChargeState(ctx.First, in charge1, handle1.CurrentTime);
                }

                if (started2 && ctx.Second?.AnimationPlayer != null)
                {
                    if (handle2.ReachedSlowFrame)
                    {
                        ctx.Second.AnimationPlayer.SetPlaybackSpeed(slowSpeed2);
                        if (handle2.CurrentTime >= clamp2 - 0.001f)
                            ctx.Second.AnimationPlayer.SetHoldPose(true);
                    }
                    float t2 = ctx.Second.AnimationPlayer.Advance(ctx.Clock.DefenderDeltaTime, clamp2);
                    handle2.UpdateTime(t2);
                    UpdateChargeState(ctx.Second, in charge2, t2);
                    eventScheduler.TickActor(ctx, false, t2, ctx.Clock.DefenderDeltaTime);
                }
                else
                {
                    handle2.UpdateTime(Mathf.Min(handle2.SlowTime, handle2.CurrentTime + ctx.Clock.DefenderDeltaTime));
                    UpdateChargeState(ctx.Second, in charge2, handle2.CurrentTime);
                }

                ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.WeaponController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.CinemachineRigController?.Tick(ctx.Clock.CameraDeltaTime);
                yield return null;
            }

            // 5. Phase B: Both actors are at SlowFrame → run Roll UI at normal UI speed while characters hold slow-motion!
            if (started1 && ctx.First?.AnimationPlayer != null)
                ctx.First.AnimationPlayer.SetPlaybackSpeed(slowSpeed1);
            if (started2 && ctx.Second?.AnimationPlayer != null)
                ctx.Second.AnimationPlayer.SetPlaybackSpeed(slowSpeed2);
            ctx.AudioController?.UpdateSlowMoPitch(Mathf.Min(slowSpeed1, slowSpeed2));

            if (callbacks?.PlayPairedRollUi != null && snapshot.SourceVisualExchange != null && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                IEnumerator uiRoutine = callbacks.PlayPairedRollUi(snapshot.SourceVisualExchange, orderIndex);
                if (uiRoutine != null)
                {
                    if (ctx.CoroutineHost != null)
                    {
                        bool uiDone = false;
                        Coroutine runningUi = ctx.CoroutineHost.StartCoroutine(
                            RunTrackedNestedCoroutine(uiRoutine, () => uiDone = true));

                        while (!uiDone && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
                        {
                            ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                            TickSlowHold(ctx.First, handle1, clamp1, ctx.Clock.AttackerDeltaTime, true, ctx, in charge1);
                            TickSlowHold(ctx.Second, handle2, clamp2, ctx.Clock.DefenderDeltaTime, false, ctx, in charge2);
                            ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                            yield return null;
                        }

                        if (!uiDone && runningUi != null && ctx.CoroutineHost != null)
                        {
                            ctx.CoroutineHost.StopCoroutine(runningUi);
                        }
                    }
                    else
                    {
                        var stack = new Stack<IEnumerator>();
                        stack.Push(uiRoutine);
                        while (stack.Count > 0 && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
                        {
                            IEnumerator top = stack.Peek();
                            if (top.MoveNext())
                            {
                                if (top.Current is IEnumerator nested)
                                {
                                    stack.Push(nested);
                                    continue;
                                }
                            }
                            else
                            {
                                stack.Pop();
                                continue;
                            }

                            ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                            TickSlowHold(ctx.First, handle1, clamp1, ctx.Clock.AttackerDeltaTime, true, ctx, in charge1);
                            TickSlowHold(ctx.Second, handle2, clamp2, ctx.Clock.DefenderDeltaTime, false, ctx, in charge2);
                            ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                            yield return null;
                        }
                    }
                }
            }
            else if (!ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                // Preview / UI-less fallback slow-motion beat
                float hold = 0.28f;
                float t = 0f;
                while (t < hold && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
                {
                    ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                    t += ctx.Clock.UiDeltaTime;
                    TickSlowHold(ctx.First, handle1, clamp1, ctx.Clock.AttackerDeltaTime, true, ctx, in charge1);
                    TickSlowHold(ctx.Second, handle2, clamp2, ctx.Clock.DefenderDeltaTime, false, ctx, in charge2);
                    ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                    yield return null;
                }
            }

            if (callbacks?.PlayMomentumStep != null && snapshot.SourceVisualExchange != null && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                yield return callbacks.PlayMomentumStep(snapshot.SourceVisualExchange);
            }

            // Restore normal audio pitch after slow-motion
            ctx.AudioController?.UpdateSlowMoPitch(1f);

            // 6. Phase C: Branch by committed Battle Logic outcome!
            if (ctx.Clock.IsSkipped)
            {
                eventScheduler.CancelForLoser(ctx, true);
                eventScheduler.CancelForLoser(ctx, false);
                CommitRemainingDamageOnSkip(ctx, snapshot, callbacks);
                yield break;
            }

            if (snapshot.Outcome == ClashExchangeOutcome.Tie)
            {
                // Tie: BOTH cancel hit events & play ClashLose animation, zero damage!
                eventScheduler.CancelForLoser(ctx, true);
                eventScheduler.CancelForLoser(ctx, false);
                eventScheduler.SchedulePostResultEvents(ctx, seg1, ctx.First?.SkillPresentation?.DefaultClip, true);
                eventScheduler.SchedulePostResultEvents(ctx, seg2, ctx.Second?.SkillPresentation?.DefaultClip, false);

                ctx.ReactionController.PlayReaction(ctx.First, PresentationReactionType.ClashLose);
                ctx.ReactionController.PlayReaction(ctx.Second, PresentationReactionType.ClashLose);

                yield return AdvanceBothForDuration(ctx, cfg.TieReactionDuration);
            }
            else if (snapshot.Outcome == ClashExchangeOutcome.FirstWon || snapshot.Outcome == ClashExchangeOutcome.SecondWon)
            {
                bool winnerIsFirst = snapshot.Outcome == ClashExchangeOutcome.FirstWon;
                PresentationParticipantHandle winner = ctx.GetActor(winnerIsFirst);
                PresentationParticipantHandle loser = ctx.GetOpponent(winnerIsFirst);
                RollSegmentData winSeg = winnerIsFirst ? seg1 : seg2;
                RollSegmentPlaybackHandle winHandle = winnerIsFirst ? handle1 : handle2;
                bool winnerClipStarted = winnerIsFirst ? started1 : started2;
                float winnerBaseSpeed = winnerIsFirst ? baseSpeed1 : baseSpeed2;

                // Cancel loser's attack/hit events immediately so loser NEVER fires hit VFX/SFX/damage!
                eventScheduler.CancelForLoser(ctx, !winnerIsFirst);

                // Hold loser in pre-impact stance until winner's Hit Frame (or play non-damage reaction immediately if no damage)
                if (loser?.AnimationPlayer != null)
                {
                    loser.AnimationPlayer.SetHoldPose(true);
                }

                // Register winner's post-result events (OnClashWin, OnDamageDealt, OnCritical, OnKill, etc.)
                eventScheduler.SchedulePostResultEvents(ctx, winSeg, winner?.SkillPresentation?.DefaultClip, winnerIsFirst);

                // Winner resumes SEAMLESSLY from current SlowFrame (NEVER resetting to frame 0!)
                if (winnerClipStarted && winner?.AnimationPlayer != null)
                {
                    winner.AnimationPlayer.SetHoldPose(false);
                    winner.AnimationPlayer.SetPlaybackSpeed(winnerBaseSpeed);
                }

                yield return RunWinnerFollowThrough(
                    ctx,
                    snapshot,
                    winnerIsFirst,
                    winner,
                    loser,
                    winSeg,
                    winHandle,
                    winnerClipStarted,
                    isConsecutiveHit: false,
                    winnerCharge: winnerIsFirst ? charge1 : charge2,
                    callbacks: callbacks);
            }

            eventScheduler.EndSegmentForActor(ctx, true, cancelled: false);
            eventScheduler.EndSegmentForActor(ctx, false, cancelled: false);
        }

        private IEnumerator RunOneSidedExchange(
            BattlePresentationContext ctx,
            ClashExchangeSnapshot snapshot,
            int orderIndex,
            Callbacks callbacks)
        {
            ClashPresentationConfigSO cfg = ctx.Config;
            bool attackerIsFirst = snapshot.Outcome != ClashExchangeOutcome.OneSidedSecond;
            PresentationParticipantHandle attacker = ctx.GetActor(attackerIsFirst);
            PresentationParticipantHandle defender = ctx.GetOpponent(attackerIsFirst);
            int rollIndex = attackerIsFirst ? snapshot.FirstRollIndex : snapshot.SecondRollIndex;

            RollSegmentData seg = attacker?.SkillPresentation?.ResolveSegment(rollIndex);
            var handle = new RollSegmentPlaybackHandle();
            handle.Initialize(seg, attacker?.SkillPresentation?.DefaultClip);

            if (seg != null && seg.WeaponState != PresentationWeaponState.KeepCurrent)
                ctx.WeaponController.ApplyWeaponState(attacker, seg.WeaponState, defender);

            // 굴림별 위치 오프셋 / 거리 덮어쓰기 반영
            AdjustExchangeSpacingIfNeeded(
                ctx,
                attackerIsFirst ? seg : null,
                attackerIsFirst ? null : seg,
                isOneSided: true,
                orderIndex: orderIndex,
                rollIndex1: attackerIsFirst ? rollIndex : -1,
                rollIndex2: attackerIsFirst ? -1 : rollIndex);

            var stagedTargets = ctx.PositionController.ComputeStagingTargets(
                ctx.First, ctx.Second,
                ctx.First?.SkillPresentation, ctx.Second?.SkillPresentation,
                attackerIsFirst ? seg : null,
                attackerIsFirst ? null : seg,
                cfg, isOneSided: true, useOriginalOrigins: true);

            Vector3 targetStartPos = attackerIsFirst ? stagedTargets.FirstPosition : stagedTargets.SecondPosition;
            Quaternion targetStartRot = attackerIsFirst ? stagedTargets.FirstRotation : stagedTargets.SecondRotation;
            ActiveChargeState charge = BeginOriginToStartCharge(attacker, seg, targetStartPos, targetStartRot, attacker?.SkillPresentation?.DefaultClip);

            if (snapshot.SourceVisualExchange != null)
                callbacks?.BeginOneSidedRollUi?.Invoke(snapshot.SourceVisualExchange);

            float speed = seg != null && seg.OneSidedPlaybackSpeed > 0.05f
                ? seg.OneSidedPlaybackSpeed
                : cfg.DefaultOneSidedSpeedMultiplier;

            float blendIn = orderIndex == 0
                ? (attacker?.SkillPresentation != null ? attacker.SkillPresentation.ResolveApproachToFirstRollBlend(cfg, seg) : cfg.ApproachToFirstRollBlend)
                : cfg.OneSidedInterRollBlend;
            bool started = StartActorSegment(attacker, handle, seg, speed, blendIn, callbacks);

            eventScheduler.ScheduleSegmentEvents(ctx, seg, attacker?.SkillPresentation?.DefaultClip, attackerIsFirst, allowResultConditionEvents: true);

            yield return RunWinnerFollowThrough(
                ctx,
                snapshot,
                attackerIsFirst,
                attacker,
                defender,
                seg,
                handle,
                started,
                isConsecutiveHit: orderIndex > 0,
                winnerCharge: charge,
                callbacks: callbacks);

            if (snapshot.SourceVisualExchange != null)
                callbacks?.EndOneSidedRollUi?.Invoke();

            if (callbacks?.PlayMomentumStep != null && snapshot.SourceVisualExchange != null && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
                yield return callbacks.PlayMomentumStep(snapshot.SourceVisualExchange);

            eventScheduler.EndSegmentForActor(ctx, attackerIsFirst, cancelled: false);
        }

        private IEnumerator RunWinnerFollowThrough(
            BattlePresentationContext ctx,
            ClashExchangeSnapshot snapshot,
            bool winnerIsFirst,
            PresentationParticipantHandle winner,
            PresentationParticipantHandle loser,
            RollSegmentData winSeg,
            RollSegmentPlaybackHandle winHandle,
            bool winnerClipStarted,
            bool isConsecutiveHit,
            ActiveChargeState winnerCharge,
            Callbacks callbacks)
        {
            ClashPresentationConfigSO cfg = ctx.Config;
            int combatHitIndex = 0;
            bool anyCombatDamageCommitted = false;
            bool anyLoserReactionPlayed = false;

            // 평타·결투·도사림·위세 구분 없이 '타격(Hit) 없음 (IsNonDamageRoll)' 구간이거나
            // 비피해 연출에서 DefaultReaction이 None인 경우 적 피격 반응·히트스톱을 자동 발동하지 않습니다.
            bool suppressAutoHitReaction =
                !snapshot.HasDamage &&
                winSeg != null &&
                (winSeg.IsNonDamageRoll || winSeg.DefaultReaction == PresentationReactionType.None);

            if (!winnerClipStarted)
            {
                // Safe fallback when AnimationClip is missing: still fire hit reaction & damage so combat never hangs!
                if (loser != null && !suppressAutoHitReaction)
                {
                    FireHitMarker(ctx, snapshot, winnerIsFirst, winner, loser, new PresentationHitMarkerData
                    {
                        MarkerId = $"fallback_hit_{snapshot.ExchangeIndex}",
                        AppliesCombatDamage = snapshot.HasDamage,
                        ImpactSocket = winSeg?.DefaultImpactSocket ?? PresentationSocketType.Chest,
                        ReactionType = winSeg != null && winSeg.DefaultReaction != PresentationReactionType.None
                            ? winSeg.DefaultReaction
                            : PresentationReactionType.HeavyHit,
                        HitStopDuration = 0.045f,
                        TriggerCameraShake = true,
                        CameraShakeForce = 0.3f
                    }, ref combatHitIndex, ref anyCombatDamageCommitted, ref anyLoserReactionPlayed, isConsecutiveHit, callbacks);
                }

                yield return AdvanceBothForDuration(ctx, cfg.MissingClipFallbackDuration);
                yield break;
            }

            float maxSafetyDuration = Mathf.Max(0.35f, (winHandle.EndTime - winHandle.CurrentTime) / Mathf.Max(0.1f, winner?.AnimationPlayer?.PlaybackSpeed ?? 1f) + 1.5f);
            float elapsed = 0f;

            while (!winHandle.ReachedEndFrame &&
                   elapsed < maxSafetyDuration &&
                   !ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                elapsed += ctx.Clock.RawDeltaTime;

                float winDt = winnerIsFirst ? ctx.Clock.AttackerDeltaTime : ctx.Clock.DefenderDeltaTime;
                float loseDt = winnerIsFirst ? ctx.Clock.DefenderDeltaTime : ctx.Clock.AttackerDeltaTime;

                if (winner?.AnimationPlayer != null)
                {
                    float newTime = winner.AnimationPlayer.Advance(winDt);
                    winHandle.UpdateTime(newTime);
                    UpdateChargeState(winner, in winnerCharge, newTime);
                    eventScheduler.TickActor(ctx, winnerIsFirst, newTime, winDt);

                    // Collect ALL crossed Hit Markers (fires automatic target hit reaction at HitFrame for BOTH RED and BLUE!)
                    winHandle.CollectCrossedHitMarkers(scratchHitMarkers);
                    for (int m = 0; m < scratchHitMarkers.Count; m++)
                    {
                        PresentationHitMarkerData marker = scratchHitMarkers[m];
                        FireHitMarker(
                            ctx,
                            snapshot,
                            winnerIsFirst,
                            winner,
                            loser,
                            marker,
                            ref combatHitIndex,
                            ref anyCombatDamageCommitted,
                            ref anyLoserReactionPlayed,
                            isConsecutiveHit || m > 0,
                            callbacks);
                    }

                    // HitMarkers가 비어 있는 일반/BLUE 타격 굴림에서만 HitFrame 도달 시 자동 피격 반응을 1회 실행합니다.
                    // '타격(Hit) 없음' 버프형 구간(suppressAutoHitReaction)에서는 상대 피격 반응을 띄우지 않습니다.
                    bool hasExplicitHitMarkers = winSeg != null && winSeg.HitMarkers != null && winSeg.HitMarkers.Count > 0;
                    if (!suppressAutoHitReaction && !hasExplicitHitMarkers && !anyLoserReactionPlayed && loser != null && winHandle.ReachedHitFrame)
                    {
                        FireHitMarker(ctx, snapshot, winnerIsFirst, winner, loser, new PresentationHitMarkerData
                        {
                            MarkerId = $"auto_hit_{snapshot.ExchangeIndex}",
                            Frame = winSeg != null ? winSeg.HitFrame : 0,
                            AppliesCombatDamage = snapshot.HasDamage,
                            ImpactSocket = winSeg?.DefaultImpactSocket ?? PresentationSocketType.Chest,
                            ReactionType = winSeg != null && winSeg.DefaultReaction != PresentationReactionType.None
                                ? winSeg.DefaultReaction
                                : PresentationReactionType.HeavyHit,
                            HitStopDuration = snapshot.HasDamage ? 0.045f : 0.03f,
                            TriggerCameraShake = true,
                            CameraShakeForce = snapshot.HasDamage ? 0.28f : 0.16f
                        }, ref combatHitIndex, ref anyCombatDamageCommitted, ref anyLoserReactionPlayed, isConsecutiveHit, callbacks);
                    }
                }

                if (loser?.AnimationPlayer != null)
                    loser.AnimationPlayer.Advance(loseDt);

                ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.WeaponController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.CinemachineRigController?.Tick(ctx.Clock.CameraDeltaTime);
                yield return null;
            }

            // Guarantee committed combat damage & target reaction are ALWAYS reflected even if HitFrame >= EndFrame or skipped!
            if ((snapshot.HasDamage && !anyCombatDamageCommitted) || (!suppressAutoHitReaction && !anyLoserReactionPlayed && loser != null))
            {
                FireHitMarker(ctx, snapshot, winnerIsFirst, winner, loser, new PresentationHitMarkerData
                {
                    MarkerId = $"guaranteed_hit_{snapshot.ExchangeIndex}",
                    AppliesCombatDamage = snapshot.HasDamage && !anyCombatDamageCommitted,
                    ImpactSocket = winSeg?.DefaultImpactSocket ?? PresentationSocketType.Chest,
                    ReactionType = winSeg != null && winSeg.DefaultReaction != PresentationReactionType.None
                        ? winSeg.DefaultReaction
                        : PresentationReactionType.HeavyHit,
                    HitStopDuration = 0f,
                    TriggerCameraShake = false
                }, ref combatHitIndex, ref anyCombatDamageCommitted, ref anyLoserReactionPlayed, isConsecutiveHit, callbacks);
            }
        }

        private void FireHitMarker(
            BattlePresentationContext ctx,
            ClashExchangeSnapshot snapshot,
            bool winnerIsFirst,
            PresentationParticipantHandle winner,
            PresentationParticipantHandle loser,
            PresentationHitMarkerData marker,
            ref int combatHitIndex,
            ref bool anyCombatDamageCommitted,
            ref bool anyLoserReactionPlayed,
            bool isConsecutiveHit,
            Callbacks callbacks)
        {
            if (marker == null) return;

            string impactKey = $"{ctx.ActionExecutionId}_{snapshot.SequenceOrderIndex}_{marker.MarkerId}_{marker.Frame}";
            if (!ctx.TryMarkImpactApplied(impactKey))
                return;

            // 1. Resolve exact Socket (use actual TargetPart from Battle Logic when present!)
            Transform impactAnchor = null;
            Vector3 impactWorldPos = loser?.EffectiveTransform != null ? loser.EffectiveTransform.position + Vector3.up * 1.15f : Vector3.zero;
            if (loser?.Sockets != null)
            {
                if (snapshot.TargetPart != null)
                {
                    impactAnchor = loser.Sockets.ResolveSocketForBodyPart(snapshot.TargetPart, out Vector3 fb);
                    impactWorldPos = impactAnchor.TransformPoint(fb + marker.LocalOffset);
                }
                else
                {
                    loser.Sockets.TryGetSocket(marker.ImpactSocket, marker.CustomSocketName, out impactAnchor, out Vector3 fb);
                    Transform a = impactAnchor != null ? impactAnchor : loser.EffectiveTransform;
                    if (a != null) impactWorldPos = a.TransformPoint(fb + marker.LocalOffset);
                }
            }

            // 2. Impact VFX & SFX (skipped cleanly during instant skip)
            if (!ctx.Clock.IsSkipped)
            {
                if (marker.ImpactVfxDefinition != null || marker.ImpactVfxPrefab != null)
                {
                    float impactScale = BattlePresentationContext.ResolveActorVisualScale(winner);
                    ctx.VfxController?.Spawn(
                        marker.ImpactVfxDefinition,
                        marker.ImpactVfxPrefab,
                        impactAnchor,
                        impactWorldPos,
                        Quaternion.identity,
                        attachToAnchor: false,
                        scale: impactScale,
                        lifetimeSeconds: 1.8f,
                        ownerIsFirst: winnerIsFirst,
                        cancelOnClashLose: false,
                        stopOnSegmentEnd: false);
                }

                if (marker.ImpactSfx != null)
                {
                    ctx.AudioController?.Play(
                        marker.ImpactSfx,
                        impactWorldPos,
                        marker.ImpactSfxVolume,
                        pitch: 1f,
                        scaleWithSlowMo: false,
                        loop: false,
                        ownerIsFirst: winnerIsFirst,
                        cancelOnClashLose: false);
                }

                // 3. HitStop & Camera Shake
                if (marker.HitStopDuration > 0.001f)
                    ctx.Clock.TriggerHitStop(marker.HitStopDuration, marker.HitStopScope, ctx.Config.MaxHitStopDuration);

                if (marker.TriggerCameraShake && marker.CameraShakeForce > 0.001f && ctx.CinemachineRigController?.Pulse(marker.CameraShakeForce)!=true)
                {
                    if (ctx.CameraDirector != null)
                    {
                        ctx.CameraDirector.PlayShake(new BattleCameraShakeSettings
                        {
                            UseImpulse = true,
                            ImpulseForce = marker.CameraShakeForce
                        });
                    }
                    else
                    {
                        ctx.PreviewCameraShake?.Invoke(marker.CameraShakeForce);
                    }
                }
            }

            // 4. Target Reaction (respecting Death > PartBreak > Stagger > Requested priority)
            PresentationReactionType resolvedReaction = ctx.ReactionController.ResolveOutcomeReaction(snapshot, marker.ReactionType);
            if (loser?.AnimationPlayer != null)
                loser.AnimationPlayer.SetHoldPose(false);
            ctx.ReactionController.PlayReaction(loser, resolvedReaction, marker.CustomReactionKey, isConsecutiveHit || anyLoserReactionPlayed);
            anyLoserReactionPlayed = true;

            // 5. Commit HUD / PresentationState damage ONCE per combat damage marker (only when actual damage exists)
            if (marker.AppliesCombatDamage && snapshot.HasDamage)
            {
                callbacks?.OnCombatDamageHitMarker?.Invoke(snapshot, combatHitIndex);
                combatHitIndex++;
                anyCombatDamageCommitted = true;
            }
        }

        private struct RetreatMotionSpan
        {
            public bool HasClip;
            public float Duration;
            public float MoveStartSec;
            public float MoveEndSec;
        }

        private IEnumerator RunRetreatMovement(BattlePresentationContext ctx, ClashPresentationConfigSO cfg, Callbacks callbacks = null)
        {
            bool ret1 = ctx.First != null && !ctx.First.IsDeadInPresentation &&
                        ctx.First.EffectiveTransform != null &&
                        (ctx.First.SkillPresentation == null || ctx.First.SkillPresentation.ReturnPolicy == PresentationReturnPolicy.ReturnAtClashEnd);
            bool ret2 = ctx.Second != null && !ctx.Second.IsDeadInPresentation &&
                        ctx.Second.EffectiveTransform != null &&
                        (ctx.Second.SkillPresentation == null || ctx.Second.SkillPresentation.ReturnPolicy == PresentationReturnPolicy.ReturnAtClashEnd);

            Vector3 s1 = ret1 ? ctx.First.EffectiveTransform.position : Vector3.zero;
            Vector3 s2 = ret2 ? ctx.Second.EffectiveTransform.position : Vector3.zero;
            Quaternion q1 = ret1 ? ctx.First.EffectiveTransform.rotation : Quaternion.identity;
            Quaternion q2 = ret2 ? ctx.Second.EffectiveTransform.rotation : Quaternion.identity;
            float d1 = ret1 ? Vector3.Distance(s1, ctx.First.OriginalWorldPosition) : 0f;
            float d2 = ret2 ? Vector3.Distance(s2, ctx.Second.OriginalWorldPosition) : 0f;
            float maxDist = Mathf.Max(d1, d2);

            if (maxDist <= cfg.ArriveThreshold)
            {
                RestoreLivePositionsImmediate(ctx);
                yield break;
            }

            callbacks?.OnPhaseChanged?.Invoke("전투 후퇴");

            RetreatMotionSpan span1 = default;
            RetreatMotionSpan span2 = default;

            if (ret1 && d1 > cfg.ArriveThreshold)
            {
                float retBlend1 = ctx.First.SkillPresentation != null
                    ? ctx.First.SkillPresentation.ResolveLastRollToRetreatBlend(cfg)
                    : cfg.LastRollToRetreatBlend;
                span1 = PlayRetreatClip(ctx.First, ctx.First.SkillPresentation?.RetreatClipOverride, retBlend1, ctx);
            }
            if (ret2 && d2 > cfg.ArriveThreshold)
            {
                float retBlend2 = ctx.Second.SkillPresentation != null
                    ? ctx.Second.SkillPresentation.ResolveLastRollToRetreatBlend(cfg)
                    : cfg.LastRollToRetreatBlend;
                span2 = PlayRetreatClip(ctx.Second, ctx.Second.SkillPresentation?.RetreatClipOverride, retBlend2, ctx);
            }

            float fallbackDur = Mathf.Clamp(maxDist / Mathf.Max(0.5f, cfg.RetreatSpeed), 0.55f, Mathf.Max(0.55f, cfg.RetreatMaxDuration));
            float duration = Mathf.Max(span1.Duration, span2.Duration);
            if (duration <= 0.05f)
                duration = fallbackDur;

            float elapsed = 0f;
            AnimationCurve curve = ctx.First?.SkillPresentation?.RetreatCurve;

            while (elapsed < duration && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                elapsed += ctx.Clock.RawDeltaTime;

                ctx.First?.AnimationPlayer?.Advance(ctx.Clock.AttackerDeltaTime);
                ctx.Second?.AnimationPlayer?.Advance(ctx.Clock.DefenderDeltaTime);

                float fallbackU = Mathf.Clamp01(elapsed / duration);

                if (ret1)
                {
                    float u1 = span1.HasClip && ctx.First.AnimationPlayer != null
                        ? Mathf.InverseLerp(span1.MoveStartSec, span1.MoveEndSec, ctx.First.AnimationPlayer.CurrentTime)
                        : fallbackU;
                    float eval1 = curve != null ? curve.Evaluate(u1) : u1;
                    ctx.PositionController.ApplyWorldPosition(
                        ctx.First,
                        Vector3.Lerp(s1, ctx.First.OriginalWorldPosition, eval1),
                        Quaternion.Slerp(q1, ctx.First.OriginalWorldRotation, eval1));
                }

                if (ret2)
                {
                    float u2 = span2.HasClip && ctx.Second.AnimationPlayer != null
                        ? Mathf.InverseLerp(span2.MoveStartSec, span2.MoveEndSec, ctx.Second.AnimationPlayer.CurrentTime)
                        : fallbackU;
                    float eval2 = curve != null ? curve.Evaluate(u2) : u2;
                    ctx.PositionController.ApplyWorldPosition(
                        ctx.Second,
                        Vector3.Lerp(s2, ctx.Second.OriginalWorldPosition, eval2),
                        Quaternion.Slerp(q2, ctx.Second.OriginalWorldRotation, eval2));
                }

                ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.WeaponController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.CinemachineRigController?.Tick(ctx.Clock.CameraDeltaTime);
                yield return null;
            }

            RestoreLivePositionsImmediate(ctx);
        }

        private struct ActiveChargeState
        {
            public bool Enabled;
            public Vector3 StartPosition;
            public Vector3 ImpactPosition;
            public float StartTime;
            public float EndTime;
            public AnimationCurve Curve;
        }

        private static ActiveChargeState BeginOriginToStartCharge(
            PresentationParticipantHandle actor,
            RollSegmentData seg,
            Vector3 stagedStartPosition,
            Quaternion stagedStartRotation,
            AnimationClip defaultClip)
        {
            if (actor?.EffectiveTransform == null || seg == null || !seg.EnableChargeMovement ||
                (actor.SkillPresentation != null && actor.SkillPresentation.IsRangedSkill))
                return default;

            Vector3 originPos = actor.OriginalWorldPosition;
            // 출발 지점(아군 원래 자리)에서 상대를 바라보며 시작 → 돌진 종료 시 아군 시작 위치에 정확히 도착!
            actor.EffectiveTransform.SetPositionAndRotation(originPos, stagedStartRotation);

            return new ActiveChargeState
            {
                Enabled = true,
                StartPosition = originPos,
                ImpactPosition = stagedStartPosition,
                StartTime = seg.GetChargeStartTime(defaultClip),
                EndTime = seg.GetChargeEndTime(defaultClip),
                Curve = seg.ChargeCurve
            };
        }

        private static void UpdateChargeState(PresentationParticipantHandle actor, in ActiveChargeState charge, float clipTime)
        {
            if (!charge.Enabled || actor?.EffectiveTransform == null)
                return;

            float u = charge.EndTime > charge.StartTime + 0.0001f
                ? Mathf.InverseLerp(charge.StartTime, charge.EndTime, clipTime)
                : (clipTime >= charge.EndTime ? 1f : 0f);
            float eval = charge.Curve != null ? Mathf.Clamp01(charge.Curve.Evaluate(u)) : u;
            actor.EffectiveTransform.position = Vector3.Lerp(charge.StartPosition, charge.ImpactPosition, eval);
        }

        private void TickSlowHold(
            PresentationParticipantHandle handle,
            RollSegmentPlaybackHandle segHandle,
            float clampTime,
            float dt,
            bool isFirst,
            BattlePresentationContext ctx,
            in ActiveChargeState charge)
        {
            if (handle?.AnimationPlayer == null || !handle.AnimationPlayer.IsControllingAnimator)
                return;

            if (segHandle.CurrentTime >= clampTime - 0.001f)
                handle.AnimationPlayer.SetHoldPose(true);

            float t = handle.AnimationPlayer.Advance(dt, clampTime);
            segHandle.UpdateTime(t);
            UpdateChargeState(handle, in charge, t);
            eventScheduler.TickActor(ctx, isFirst, t, dt);
        }

        private IEnumerator AdvanceBothForDuration(BattlePresentationContext ctx, float duration)
        {
            float elapsed = 0f;
            float safeDur = Mathf.Max(0.01f, duration);
            while (elapsed < safeDur && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                ctx.Clock.Tick(Time.unscaledDeltaTime, !ctx.IsPreviewMode);
                elapsed += ctx.Clock.RawDeltaTime;
                ctx.First?.AnimationPlayer?.Advance(ctx.Clock.AttackerDeltaTime);
                ctx.Second?.AnimationPlayer?.Advance(ctx.Clock.DefenderDeltaTime);
                ctx.VfxController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.WeaponController?.Tick(ctx.Clock.VfxDeltaTime);
                ctx.CinemachineRigController?.Tick(ctx.Clock.CameraDeltaTime);
                yield return null;
            }
        }

        private static IEnumerator RunTrackedNestedCoroutine(IEnumerator routine, Action onDone)
        {
            try
            {
                yield return routine;
            }
            finally
            {
                onDone?.Invoke();
            }
        }

        private bool StartActorSegment(
            PresentationParticipantHandle actor,
            RollSegmentPlaybackHandle handle,
            RollSegmentData seg,
            float speed,
            float blendIn,
            Callbacks callbacks)
        {
            if (actor?.AnimationPlayer == null || handle.Clip == null)
            {
                if (actor?.SkillPresentation != null)
                {
                    callbacks?.OnDiagnosticWarning?.Invoke(
                        $"[ClashPresentation] AnimationClip 또는 AnimationPlayer 누락: Actor={actor?.DisplayName ?? "NULL"}, Roll={seg?.RollIndex ?? -1}");
                }
                handle.BeginCursor();
                return false;
            }

            PresentationRootMotionPolicy rm = actor.SkillPresentation != null
                ? actor.SkillPresentation.ResolveRootMotionPolicy(seg)
                : (seg != null ? seg.RootMotionPolicy : PresentationRootMotionPolicy.ExternalMovementOnly);

            bool ok = actor.AnimationPlayer.PlayClipSegment(
                handle.Clip,
                handle.StartTime,
                handle.EndTime,
                speed,
                blendIn,
                loop: false,
                holdLastPose: true,
                rootMotionPolicy: rm,
                rootMotionTarget: actor.EffectiveTransform);

            handle.BeginCursor();
            return ok;
        }

        private void PlayApproachClip(
            PresentationParticipantHandle actor,
            AnimationClip overrideClip,
            float blendIn,
            BattlePresentationContext ctx)
        {
            if (actor?.AnimationPlayer == null) return;
            AnimationClip clip = overrideClip != null
                ? overrideClip
                : ctx.ReactionController.ResolveReactionClip(actor, PresentationReactionType.CombatMove);
            if (clip == null) return;

            float startSec = 0f;
            float endSec = clip.length;
            float speed = 1f;
            if (overrideClip == null && actor.ReactionProfile != null)
            {
                startSec = Mathf.Clamp(actor.ReactionProfile.ApproachStartTime, 0f, Mathf.Max(0f, clip.length - 0.05f));
                endSec = actor.ReactionProfile.ApproachEndTime > startSec
                    ? Mathf.Min(actor.ReactionProfile.ApproachEndTime, clip.length)
                    : clip.length;
                speed = Mathf.Clamp(actor.ReactionProfile.ApproachPlaybackSpeed, 0.25f, 3.0f);
            }

            actor.AnimationPlayer.PlayClipSegment(clip, startSec, endSec, speed, blendIn, loop: true, holdLastPose: false);
        }

        private RetreatMotionSpan PlayRetreatClip(
            PresentationParticipantHandle actor,
            AnimationClip overrideClip,
            float blendIn,
            BattlePresentationContext ctx)
        {
            if (actor?.AnimationPlayer == null) return default;
            AnimationClip clip = overrideClip != null
                ? overrideClip
                : ctx.ReactionController.ResolveReactionClip(actor, PresentationReactionType.CombatRetreat);
            if (clip == null) return default;

            float startSec = 0f;
            float endSec = clip.length;
            float moveStartSec = 0f;
            float moveEndSec = clip.length;
            float speed = 1f;

            if (overrideClip == null && actor.ReactionProfile != null)
            {
                startSec = Mathf.Clamp(actor.ReactionProfile.RetreatStartTime, 0f, Mathf.Max(0f, clip.length - 0.05f));
                endSec = actor.ReactionProfile.RetreatEndTime > startSec
                    ? Mathf.Min(actor.ReactionProfile.RetreatEndTime, clip.length)
                    : clip.length;
                moveStartSec = actor.ReactionProfile.RetreatMoveStartTime > startSec
                    ? Mathf.Min(actor.ReactionProfile.RetreatMoveStartTime, endSec - 0.05f)
                    : startSec;
                moveEndSec = actor.ReactionProfile.RetreatMoveEndTime > moveStartSec
                    ? Mathf.Min(actor.ReactionProfile.RetreatMoveEndTime, endSec)
                    : endSec;
                speed = Mathf.Clamp(actor.ReactionProfile.RetreatPlaybackSpeed, 0.3f, 3.5f);
            }

            actor.AnimationPlayer.PlayClipSegment(clip, startSec, endSec, speed, blendIn, loop: false, holdLastPose: true);

            return new RetreatMotionSpan
            {
                HasClip = true,
                Duration = Mathf.Max(0.15f, (endSec - startSec) / speed),
                MoveStartSec = moveStartSec,
                MoveEndSec = Mathf.Max(moveStartSec + 0.05f, moveEndSec)
            };
        }

        private void PlayLocomotionClip(
            PresentationParticipantHandle actor,
            AnimationClip overrideClip,
            PresentationReactionType reactionType,
            float blendIn,
            BattlePresentationContext ctx)
        {
            if (actor?.AnimationPlayer == null) return;
            AnimationClip clip = overrideClip != null
                ? overrideClip
                : ctx.ReactionController.ResolveReactionClip(actor, reactionType);
            if (clip == null) return;

            bool shouldLoop = reactionType == PresentationReactionType.CombatMove;
            actor.AnimationPlayer.PlayClipSegment(clip, 0f, clip.length, 1f, blendIn, loop: shouldLoop, holdLastPose: !shouldLoop);
        }

        private void AdjustExchangeSpacingIfNeeded(
            BattlePresentationContext ctx,
            RollSegmentData seg1,
            RollSegmentData seg2,
            bool isOneSided,
            int orderIndex,
            int rollIndex1,
            int rollIndex2)
        {
            bool preserve1 = ShouldPreserveMovedPosition(ctx.First, seg1, rollIndex1, orderIndex);
            bool preserve2 = ShouldPreserveMovedPosition(ctx.Second, seg2, rollIndex2, orderIndex);

            bool hasCustom1 = seg1 != null &&
                (seg1.ClashDistanceOverride > 0.01f ||
                 seg1.AttackDistanceOverride > 0.01f ||
                 seg1.AttackerOffset.sqrMagnitude > 0.0001f ||
                 seg1.TargetOffset.sqrMagnitude > 0.0001f);
            bool hasCustom2 = seg2 != null &&
                (seg2.ClashDistanceOverride > 0.01f ||
                 seg2.AttackDistanceOverride > 0.01f ||
                 seg2.AttackerOffset.sqrMagnitude > 0.0001f ||
                 seg2.TargetOffset.sqrMagnitude > 0.0001f);

            // 이전 굴림에서 오프셋이 적용된 뒤 다음 굴림이 기본(0,0,0)으로 돌아오는 경우도 복원되도록 항상 원래 자리 기준으로 계산합니다.
            if (!hasCustom1 && !hasCustom2 && orderIndex == 0)
                return;
            if (preserve1 && preserve2)
                return;

            var targets = ctx.PositionController.ComputeStagingTargets(
                ctx.First, ctx.Second,
                ctx.First?.SkillPresentation, ctx.Second?.SkillPresentation,
                seg1, seg2, ctx.Config, isOneSided,
                useOriginalOrigins: true);

            if (!preserve1)
                ctx.PositionController.ApplyWorldPosition(ctx.First, targets.FirstPosition, targets.FirstRotation);
            if (!preserve2)
                ctx.PositionController.ApplyWorldPosition(ctx.Second, targets.SecondPosition, targets.SecondRotation);
        }

        private static bool ShouldPreserveMovedPosition(
            PresentationParticipantHandle actor,
            RollSegmentData currentSeg,
            int currentRollIndex,
            int orderIndex)
        {
            if (orderIndex <= 0 || actor?.SkillPresentation == null)
                return false;

            // 이 굴림에 명시적인 거리/오프셋 덮어쓰기가 있으면 그 위치를 우선 적용합니다.
            if (currentSeg != null &&
                (currentSeg.ClashDistanceOverride > 0.01f ||
                 currentSeg.AttackDistanceOverride > 0.01f ||
                 currentSeg.AttackerOffset.sqrMagnitude > 0.0001f))
                return false;

            SkillPresentationSO skill = actor.SkillPresentation;
            if (skill.DefaultRootMotionPolicy != PresentationRootMotionPolicy.ExternalMovementOnly)
                return true;

            if (currentRollIndex > 0)
            {
                RollSegmentData prevSeg = skill.ResolveSegment(currentRollIndex - 1);
                if (prevSeg != null && skill.ResolveRootMotionPolicy(prevSeg) != PresentationRootMotionPolicy.ExternalMovementOnly)
                    return true;
            }

            return false;
        }

        private static void CaptureOriginalPoses(BattlePresentationContext ctx)
        {
            if (ctx.First?.EffectiveTransform != null)
            {
                ctx.First.OriginalWorldPosition = ctx.First.EffectiveTransform.position;
                ctx.First.OriginalWorldRotation = ctx.First.EffectiveTransform.rotation;
            }
            if (ctx.Second?.EffectiveTransform != null)
            {
                ctx.Second.OriginalWorldPosition = ctx.Second.EffectiveTransform.position;
                ctx.Second.OriginalWorldRotation = ctx.Second.EffectiveTransform.rotation;
            }
        }

        private static void ApplyInitialWeapons(BattlePresentationContext ctx)
        {
            if (ctx.First?.SkillPresentation != null)
                ctx.WeaponController.ApplyWeaponState(ctx.First, ctx.First.SkillPresentation.InitialWeaponState, ctx.Second);
            if (ctx.Second?.SkillPresentation != null)
                ctx.WeaponController.ApplyWeaponState(ctx.Second, ctx.Second.SkillPresentation.InitialWeaponState, ctx.First);
        }

        private static void MarkLoserDead(BattlePresentationContext ctx, ClashExchangeSnapshot snapshot)
        {
            if (snapshot.Outcome == ClashExchangeOutcome.FirstWon || snapshot.Outcome == ClashExchangeOutcome.OneSidedFirst)
            {
                if (ctx.Second != null) ctx.Second.IsDeadInPresentation = true;
            }
            else if (snapshot.Outcome == ClashExchangeOutcome.SecondWon || snapshot.Outcome == ClashExchangeOutcome.OneSidedSecond)
            {
                if (ctx.First != null) ctx.First.IsDeadInPresentation = true;
            }
        }

        private void CommitRemainingDamageOnSkip(
            BattlePresentationContext ctx,
            ClashExchangeSnapshot snapshot,
            Callbacks callbacks)
        {
            if (!snapshot.HasDamage) return;
            string key = $"{ctx.ActionExecutionId}_{snapshot.SequenceOrderIndex}_skip_commit";
            if (ctx.TryMarkImpactApplied(key))
                callbacks?.OnCombatDamageHitMarker?.Invoke(snapshot, 0);
        }

        private static void RestoreLivePositionsImmediate(BattlePresentationContext ctx)
        {
            ctx.PositionController?.RestoreOriginalPoseImmediate(ctx.First);
            ctx.PositionController?.RestoreOriginalPoseImmediate(ctx.Second);
        }

        private void CleanupAndRestore(BattlePresentationContext ctx)
        {
            if (ctx == null) return;

            ctx.Clock?.ClearHitStop();
            eventScheduler.ClearAll(ctx, cancelled: ctx.IsCancelled);

            // Stepwise 후속 굴림이 바로 이어지는 경우: 현재 포즈·Playables 제어권·Cinemachine Camera Rig를 유지해 끊김 없이 전환
            if (ctx.KeepSessionAliveOnExit && !ctx.IsCancelled && !ctx.Clock.IsSkipped)
            {
                return;
            }

            ctx.VfxController?.ReleaseAll();
            ctx.CinemachineRigController?.Dispose();
            ctx.AudioController?.StopAll();
            ctx.WeaponController?.StopAllTrails();
            ctx.FacialShaderController?.RestoreAll();

            if (ctx.First?.SkillPresentation != null && ctx.First.SkillPresentation.FinalWeaponState != PresentationWeaponState.KeepCurrent)
                ctx.WeaponController?.ApplyWeaponState(ctx.First, ctx.First.SkillPresentation.FinalWeaponState, ctx.Second);
            if (ctx.Second?.SkillPresentation != null && ctx.Second.SkillPresentation.FinalWeaponState != PresentationWeaponState.KeepCurrent)
                ctx.WeaponController?.ApplyWeaponState(ctx.Second, ctx.Second.SkillPresentation.FinalWeaponState, ctx.First);
            ctx.WeaponController?.RestoreSavedStates();

            // Release Playables control for surviving actors ONLY; preserve dead pose for killed actors!
            ReleaseParticipantAnimation(ctx.First);
            ReleaseParticipantAnimation(ctx.Second);

            if (ctx.CameraDirector != null && !ctx.IsPreviewMode)
                ctx.CameraDirector.Return();
        }

        private static void ReleaseParticipantAnimation(PresentationParticipantHandle handle)
        {
            if (handle == null) return;

            if (handle.IsDeadInPresentation)
            {
                // 사망한 캐릭터는 강제로 Idle로 되돌리지 않고 사망 마지막 포즈 유지
                handle.AnimationPlayer?.SetHoldPose(true);
                return;
            }

            handle.AnimationPlayer?.ReleaseControlImmediate();
            handle.View?.RefreshVisualState();
        }
    }
}
