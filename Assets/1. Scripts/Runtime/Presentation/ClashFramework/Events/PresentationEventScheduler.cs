using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// Roll Segment별 일회성/지속 연출 이벤트를 시간 순으로 스케줄링하고 실행합니다.
    /// - 합 패배/동률 시 실행되면 안 되는 공격 성공 이벤트를 안전하게 취소 (이미 시작된 준비 VFX/SFX는 정책에 따라 보존)
    /// - 낮은 FPS/고배속에서 한 프레임에 여러 이벤트를 통과해도 누락 없이 실행
    /// - BattlePresentationContext의 EventKey로 중복 실행 원천 차단
    /// </summary>
    public sealed class PresentationEventScheduler
    {
        private readonly PresentationEventRegistry registry;
        private readonly List<PresentationEventRuntimeInstance> activeInstances = new();

        public PresentationEventScheduler(PresentationEventRegistry registry)
        {
            this.registry = registry ?? new PresentationEventRegistry();
        }

        public void ScheduleSegmentEvents(
            BattlePresentationContext context,
            RollSegmentData segment,
            AnimationClip fallbackClip,
            bool sourceIsFirst,
            bool allowResultConditionEvents)
        {
            if (context == null || segment?.Events == null || segment.Events.Count == 0)
                return;

            float sampleRate = segment.ResolveSampleRate(fallbackClip);
            ClashExchangeSnapshot exchange = context.ActiveExchange;
            int exId = exchange != null ? exchange.SequenceOrderIndex : context.CurrentExchangeIndex;
            string actorTag = sourceIsFirst ? "A" : "B";

            for (int i = 0; i < segment.Events.Count; i++)
            {
                PresentationEventData data = segment.Events[i];
                if (data == null || data.Muted) continue;

                if (!allowResultConditionEvents && data.Condition != PresentationEventCondition.Always)
                    continue;

                if (exchange != null && !exchange.EvaluateCondition(data.Condition, sourceIsFirst))
                    continue;

                string stableKey = $"{context.ActionExecutionId}_{exId}_{actorTag}_{segment.RollIndex}_{data.GetStableId(i)}";
                if (context.HasEventFired(stableKey))
                    continue;

                activeInstances.Add(new PresentationEventRuntimeInstance
                {
                    Data = data,
                    RuntimeKey = stableKey,
                    SourceIsFirst = sourceIsFirst,
                    TriggerTime = data.ResolveFrame(segment,sampleRate)/Mathf.Max(1,sampleRate),
                    EndTime = (data.ResolveFrame(segment,sampleRate)+Mathf.Max(0,data.DurationFrames))/Mathf.Max(1,sampleRate)
                });
            }
        }

        /// <summary>
        /// 합 결과가 확정된 뒤 조건부(OnClashWin/OnDamageDealt 등) 이벤트를 추가 등록합니다.
        /// </summary>
        public void SchedulePostResultEvents(
            BattlePresentationContext context,
            RollSegmentData segment,
            AnimationClip fallbackClip,
            bool sourceIsFirst)
        {
            if (context == null || segment?.Events == null) return;
            float sampleRate = segment.ResolveSampleRate(fallbackClip);
            ClashExchangeSnapshot exchange = context.ActiveExchange;
            int exId = exchange != null ? exchange.SequenceOrderIndex : context.CurrentExchangeIndex;
            string actorTag = sourceIsFirst ? "A" : "B";

            for (int i = 0; i < segment.Events.Count; i++)
            {
                PresentationEventData data = segment.Events[i];
                if (data == null || data.Muted || data.Condition == PresentationEventCondition.Always) continue;
                if (exchange != null && !exchange.EvaluateCondition(data.Condition, sourceIsFirst)) continue;

                string stableKey = $"{context.ActionExecutionId}_{exId}_{actorTag}_{segment.RollIndex}_{data.GetStableId(i)}";
                if (context.HasEventFired(stableKey)) continue;

                activeInstances.Add(new PresentationEventRuntimeInstance
                {
                    Data = data,
                    RuntimeKey = stableKey,
                    SourceIsFirst = sourceIsFirst,
                    TriggerTime = data.ResolveFrame(segment,sampleRate)/Mathf.Max(1,sampleRate),
                    EndTime = (data.ResolveFrame(segment,sampleRate)+Mathf.Max(0,data.DurationFrames))/Mathf.Max(1,sampleRate)
                });
            }
        }

        public void TickActor(BattlePresentationContext context, bool sourceIsFirst, float currentClipTime, float deltaTime)
        {
            if (context == null || activeInstances.Count == 0)
                return;

            for (int i = activeInstances.Count - 1; i >= 0; i--)
            {
                PresentationEventRuntimeInstance inst = activeInstances[i];
                if (inst == null || inst.SourceIsFirst != sourceIsFirst || inst.HasEnded)
                    continue;

                if (!registry.TryGetHandler(inst.Data.EventType, out IPresentationEventHandler handler))
                {
                    inst.HasEnded = true;
                    continue;
                }

                if (!inst.HasBegun && currentClipTime >= inst.TriggerTime - 0.0005f)
                {
                    if (context.TryMarkEventFired(inst.RuntimeKey))
                    {
                        inst.HasBegun = true;
                        handler.Begin(context, inst);
                        if (inst.Data.Shot != null)
                            context.CinemachineRigController?.SetShotTime(inst.Data, (currentClipTime-inst.TriggerTime)/Mathf.Max(.001f,inst.EndTime-inst.TriggerTime));
                        if (!inst.Data.IsContinuous)
                        {
                            inst.HasEnded = true;
                            handler.End(context, inst, cancelled: false);
                        }
                    }
                    else
                    {
                        inst.HasEnded = true;
                    }
                }
                else if (inst.HasBegun && inst.Data.IsContinuous)
                {
                    float span = Mathf.Max(0.001f, inst.EndTime - inst.TriggerTime);
                    float norm = Mathf.Clamp01((currentClipTime - inst.TriggerTime) / span);
                    if (inst.Data.Shot != null) context.CinemachineRigController?.SetShotTime(inst.Data,norm);
                    handler.Update(context, inst, norm, deltaTime);

                    if (currentClipTime >= inst.EndTime - 0.0005f)
                    {
                        inst.HasEnded = true;
                        handler.End(context, inst, cancelled: false);
                    }
                }
            }
        }

        /// <summary>
        /// 패배/동률 시 해당 액터의 미실행 이벤트 및 취소 가능한 공격 이벤트를 정리합니다.
        /// </summary>
        public void CancelForLoser(BattlePresentationContext context, bool actorIsFirst)
        {
            for (int i = activeInstances.Count - 1; i >= 0; i--)
            {
                PresentationEventRuntimeInstance inst = activeInstances[i];
                if (inst == null || inst.SourceIsFirst != actorIsFirst)
                    continue;

                if (!inst.HasBegun)
                {
                    // 아직 실행되지 않은 패자의 공격/타격 이벤트는 즉시 제거
                    if (inst.Data.CancelOnClashLose)
                    {
                        inst.HasEnded = true;
                        activeInstances.RemoveAt(i);
                    }
                }
                else if (!inst.HasEnded && inst.Data.CancelOnClashLose)
                {
                    if (registry.TryGetHandler(inst.Data.EventType, out IPresentationEventHandler handler))
                        handler.End(context, inst, cancelled: true);
                    inst.HasEnded = true;
                    activeInstances.RemoveAt(i);
                }
            }

            context?.VfxController?.CancelForActor(actorIsFirst, onlyCancelableOnLose: true);
            context?.AudioController?.CancelForActor(actorIsFirst, onlyCancelableOnLose: true);
        }

        static bool handlerOwnsResources(PresentationEventRuntimeInstance inst) => inst.Effect!=null || inst.Data.EventType==PresentationEventType.TimeScale || inst.Data.EventType==PresentationEventType.CameraNoise;
        public void EndSegmentForActor(BattlePresentationContext context, bool actorIsFirst, bool cancelled)
        {
            for (int i = activeInstances.Count - 1; i >= 0; i--)
            {
                PresentationEventRuntimeInstance inst = activeInstances[i];
                if (inst == null || inst.SourceIsFirst != actorIsFirst)
                    continue;

                if (inst.HasBegun && !inst.HasEnded && (cancelled || inst.Data.StopOnSegmentEnd || handlerOwnsResources(inst)))
                {
                    if (registry.TryGetHandler(inst.Data.EventType, out IPresentationEventHandler handler))
                        handler.End(context, inst, cancelled);
                }

                activeInstances.RemoveAt(i);
            }

            if (cancelled)
            {
                context?.VfxController?.CancelForActor(actorIsFirst, onlyCancelableOnLose: false);
                context?.AudioController?.CancelForActor(actorIsFirst, onlyCancelableOnLose: false);
            }
            else
            {
                context?.VfxController?.StopSegmentScoped(actorIsFirst);
            }
        }

        public void ClearAll(BattlePresentationContext context, bool cancelled)
        {
            for (int i = activeInstances.Count - 1; i >= 0; i--)
            {
                PresentationEventRuntimeInstance inst = activeInstances[i];
                if (inst != null && inst.HasBegun && !inst.HasEnded &&
                    registry.TryGetHandler(inst.Data.EventType, out IPresentationEventHandler handler))
                {
                    handler.End(context, inst, cancelled);
                }
            }
            activeInstances.Clear();
        }
    }
}
