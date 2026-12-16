using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    public sealed class PresentationEventRuntimeInstance
    {
        public PresentationEventData Data;
        public string RuntimeKey;
        public bool SourceIsFirst;
        public float TriggerTime;
        public float EndTime;
        public bool HasBegun;
        public bool HasEnded;
        public ActiveVfxHandle VfxHandle;
        public AudioSource AudioSource;
        public GameObject Effect;
        public Light Light;
        public UnityEngine.Rendering.Volume VolumeLayer;
        public UnityEngine.UI.Image[] Images;
        public Vector3 SavedStartPos;
        public Quaternion SavedStartRot;
    }

    /// <summary>
    /// 연출 이벤트 확장 인터페이스 (OCP 준수: 새 이벤트 유형 추가 시 거대한 switch 수정 없이 Handler만 등록).
    /// </summary>
    public interface IPresentationEventHandler
    {
        PresentationEventType EventType { get; }
        void Begin(BattlePresentationContext context, PresentationEventRuntimeInstance instance);
        void Update(BattlePresentationContext context, PresentationEventRuntimeInstance instance, float normalizedTime, float deltaTime);
        void End(BattlePresentationContext context, PresentationEventRuntimeInstance instance, bool cancelled);
    }

    public sealed class PresentationEventRegistry
    {
        private readonly Dictionary<PresentationEventType, IPresentationEventHandler> handlers = new();

        public PresentationEventRegistry()
        {
            Register(new VfxEventHandler());
            Register(new SfxEventHandler());
            Register(new CameraEventHandler());
            Register(new CameraShakeEventHandler());
            Register(new WeaponEventHandler());
            Register(new ReactionEventHandler());
            Register(new MovementEventHandler());
            Register(new RotationEventHandler());
            Register(new FacialExpressionEventHandler());
            Register(new ShaderEffectEventHandler());
            Register(new HitStopEventHandler());
            for(int i=14;i<=20;i++) Register(new CinematicEffects((PresentationEventType)i));
        }

        public void Register(IPresentationEventHandler handler)
        {
            if (handler != null)
                handlers[handler.EventType] = handler;
        }

        public bool TryGetHandler(PresentationEventType type, out IPresentationEventHandler handler)
        {
            return handlers.TryGetValue(type, out handler);
        }

        private sealed class VfxEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.Vfx;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                if (ctx?.VfxController == null || inst?.Data == null) return;
                PresentationParticipantHandle target = ctx.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                Transform anchor = null;
                Vector3 pos = Vector3.zero;
                Quaternion rot = Quaternion.identity;

                if (target != null)
                {
                    if (target.Sockets != null)
                    {
                        target.Sockets.TryGetSocket(inst.Data.Socket, inst.Data.CustomSocketName, out anchor, out Vector3 fallback);
                        pos = (anchor != null ? anchor : target.EffectiveTransform).TransformPoint(fallback + inst.Data.LocalOffset);
                        rot = (anchor != null ? anchor : target.EffectiveTransform).rotation * Quaternion.Euler(inst.Data.LocalEulerOffset);
                    }
                    else if (target.EffectiveTransform != null)
                    {
                        anchor = target.EffectiveTransform;
                        pos = anchor.TransformPoint(inst.Data.LocalOffset);
                        rot = anchor.rotation * Quaternion.Euler(inst.Data.LocalEulerOffset);
                    }
                }

                float visualScale = BattlePresentationContext.ResolveActorVisualScale(target);
                float parentScaleCompensation = (inst.Data.AttachToSocket && anchor != null && anchor.lossyScale.y > 0.05f)
                    ? anchor.lossyScale.y
                    : 1f;
                float resolvedVfxScale = inst.Data.VfxScale * (visualScale / parentScaleCompensation);

                float life = inst.Data.IsContinuous ? Mathf.Max(0.1f, inst.EndTime - inst.TriggerTime) : 2.0f;
                inst.VfxHandle = ctx.VfxController.Spawn(
                    inst.Data.VfxDefinition,
                    inst.Data.VfxPrefab,
                    anchor,
                    pos,
                    rot,
                    inst.Data.AttachToSocket,
                    resolvedVfxScale,
                    life,
                    inst.SourceIsFirst,
                    inst.Data.CancelOnClashLose,
                    inst.Data.StopOnSegmentEnd);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }

            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled)
            {
                if (inst?.VfxHandle != null && (cancelled || inst.Data.IsContinuous || inst.Data.StopOnSegmentEnd))
                {
                    ctx?.VfxController?.StopHandle(inst.VfxHandle);
                    inst.VfxHandle = null;
                }
            }
        }

        private sealed class SfxEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.Sfx;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                if (ctx?.AudioController == null || inst?.Data?.AudioClip == null) return;
                PresentationParticipantHandle target = ctx.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                Vector3 pos = target?.EffectiveTransform != null ? target.EffectiveTransform.position : Vector3.zero;
                float slowScale = inst.SourceIsFirst ? ctx.Clock.AttackerScale : ctx.Clock.DefenderScale;
                inst.AudioSource = ctx.AudioController.Play(
                    inst.Data.AudioClip,
                    pos,
                    inst.Data.Volume,
                    inst.Data.Pitch,
                    inst.Data.ScalePitchWithSlowMo,
                    inst.Data.IsContinuous,
                    inst.SourceIsFirst,
                    inst.Data.CancelOnClashLose,
                    slowScale);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }

            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled)
            {
                if (inst?.AudioSource != null && (cancelled || inst.Data.IsContinuous))
                {
                    inst.AudioSource.Stop();
                    inst.AudioSource = null;
                }
            }
        }

        private sealed class CameraEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.Camera;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                if (ctx == null || inst?.Data == null) return;

                // 1. Cinemachine 3 SkillCutsceneCameraRig 모드 (시네머신 전체 기능 100% 지원)
                if (inst.Data.CameraMode == PresentationCameraMode.CinemachineRig &&
                    ctx.CinemachineRigController != null)
                {
                    if (ctx.CinemachineRigController.ActivateCamera(ctx, inst.Data, inst.SourceIsFirst))
                        return;
                }

                // 2. 기존 Preset 모드 (BattleCameraDirector 또는 Editor Preview 폴백)
                if (ctx.CameraDirector != null && ctx.CameraDirector.IsAvailable)
                {
                    switch (inst.Data.CameraPreset)
                    {
                        case PresentationCameraPreset.Overview:
                            ctx.CinemachineRigController?.RestoreOverview();
                            ctx.CameraDirector.Return();
                            break;
                        case PresentationCameraPreset.FocusBetween:
                        case PresentationCameraPreset.ClashCloseUp:
                            if (ctx.First?.Character != null && ctx.Second?.Character != null)
                                ctx.CameraDirector.FocusBetween(ctx.First.Character, ctx.Second.Character);
                            break;
                        case PresentationCameraPreset.FocusAttacker:
                            var atk = ctx.GetActor(inst.SourceIsFirst);
                            if (atk?.Character != null)
                                ctx.CameraDirector.FocusCharacter(atk.Character, Vector3.zero, Vector3.up * 1.3f, inst.Data.CameraDistance);
                            break;
                        case PresentationCameraPreset.FocusDefender:
                            var def = ctx.GetOpponent(inst.SourceIsFirst);
                            if (def?.Character != null)
                                ctx.CameraDirector.FocusCharacter(def.Character, Vector3.zero, Vector3.up * 1.3f, inst.Data.CameraDistance);
                            break;
                    }
                    return;
                }

                if (ctx.PreviewCameraCommand != null)
                {
                    if (inst.Data.CameraPreset == PresentationCameraPreset.Overview)
                        ctx.CinemachineRigController?.RestoreOverview();

                    var atkT = ctx.GetActor(inst.SourceIsFirst)?.EffectiveTransform;
                    var defT = ctx.GetOpponent(inst.SourceIsFirst)?.EffectiveTransform;
                    ctx.PreviewCameraCommand.Invoke(
                        inst.Data.CameraPreset,
                        atkT,
                        defT,
                        inst.Data.CameraDistance,
                        inst.Data.CameraFovDelta);
                }
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }

            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled)
            {
                if (ctx == null || inst?.Data == null) return;
                if (inst.Data.CameraMode == PresentationCameraMode.CinemachineRig &&
                    inst.Data.CameraReturnToOverviewOnEnd &&
                    (inst.Data.Shot == null || ctx.CinemachineRigController?.OwnsShot(inst.Data) == true) &&
                    !cancelled)
                {
                    ctx.CinemachineRigController?.RestoreOverview(inst.Data.CameraBlendStyle, inst.Data.CameraBlendDuration, inst.Data.CameraBlendCustomCurve);
                }
            }
        }

        private sealed class CameraShakeEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.CameraShake;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                if (ctx == null || inst?.Data == null || inst.Data.CameraShakeForce <= 0.001f) return;
                if(ctx.CinemachineRigController?.Pulse(inst.Data.CameraShakeForce)==true)return;
                if (ctx.CameraDirector != null)
                {
                    var shake = new BattleCameraShakeSettings
                    {
                        UseImpulse = true,
                        ImpulseForce = inst.Data.CameraShakeForce
                    };
                    ctx.CameraDirector.PlayShake(shake);
                }
                else
                {
                    ctx.PreviewCameraShake?.Invoke(inst.Data.CameraShakeForce);
                }
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }
            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled) { }
        }

        private sealed class WeaponEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.Weapon;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                if (ctx?.WeaponController == null || inst?.Data == null) return;
                PresentationParticipantHandle target = ctx.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                PresentationParticipantHandle opponent = ctx.GetOpponent(inst.SourceIsFirst);
                ctx.WeaponController.ApplyWeaponState(target, inst.Data.WeaponState, opponent);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }

            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled)
            {
                if (inst?.Data?.WeaponState == PresentationWeaponState.TrailOn)
                {
                    PresentationParticipantHandle target = ctx?.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                    ctx?.WeaponController?.ApplyWeaponState(target, PresentationWeaponState.TrailOff);
                }
            }
        }

        private sealed class ReactionEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.Reaction;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                if (ctx?.ReactionController == null || inst?.Data == null) return;
                PresentationParticipantHandle target = ctx.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                ctx.ReactionController.PlayReaction(target, inst.Data.ReactionType, inst.Data.CustomReactionKey);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }
            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled) { }
        }

        private sealed class MovementEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.Movement;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                PresentationParticipantHandle target = ctx?.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                if (target?.EffectiveTransform == null) return;
                inst.SavedStartPos = target.EffectiveTransform.position;
                inst.SavedStartRot = target.EffectiveTransform.rotation;
                if (!inst.Data.IsContinuous)
                    ctx.PositionController?.ApplyLocalOffset(target, inst.SavedStartPos, inst.SavedStartRot, inst.Data.MoveDeltaLocal, 1f);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime)
            {
                PresentationParticipantHandle target = ctx?.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                if (target?.EffectiveTransform == null) return;
                float eval = inst.Data.MoveCurve != null ? inst.Data.MoveCurve.Evaluate(normalizedTime) : normalizedTime;
                ctx.PositionController?.ApplyLocalOffset(target, inst.SavedStartPos, inst.SavedStartRot, inst.Data.MoveDeltaLocal, eval);
            }

            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled) { }
        }

        private sealed class RotationEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.Rotation;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                PresentationParticipantHandle actor = ctx?.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                PresentationParticipantHandle opp = ctx?.GetOpponent(inst.SourceIsFirst);
                if (actor?.EffectiveTransform == null || opp?.EffectiveTransform == null) return;
                Vector3 flat = opp.EffectiveTransform.position - actor.EffectiveTransform.position;
                flat.y = 0f;
                if (flat.sqrMagnitude < 0.0001f) return;
                if (inst.Data.FacingMode == PresentationFacingMode.AwayFromOpponent) flat = -flat;
                if (inst.Data.FacingMode != PresentationFacingMode.KeepCurrent)
                    actor.EffectiveTransform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }
            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled) { }
        }

        private sealed class FacialExpressionEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.FacialExpression;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                PresentationParticipantHandle target = ctx?.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                ctx?.FacialShaderController?.ApplyBlendShape(target, inst.Data.BlendShapeName, inst.Data.BlendShapeWeight);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }

            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled)
            {
                if (inst.Data.IsContinuous)
                {
                    PresentationParticipantHandle target = ctx?.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                    ctx?.FacialShaderController?.ApplyBlendShape(target, inst.Data.BlendShapeName, 0f);
                }
            }
        }

        private sealed class ShaderEffectEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.ShaderEffect;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                PresentationParticipantHandle target = ctx?.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                if (inst.Data.UseShaderColor)
                    ctx?.FacialShaderController?.ApplyShaderColor(target, inst.Data.ShaderPropertyName, inst.Data.ShaderColorValue);
                else
                    ctx?.FacialShaderController?.ApplyShaderFloat(target, inst.Data.ShaderPropertyName, inst.Data.ShaderFloatValue);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }

            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled)
            {
                if (inst.Data.IsContinuous)
                {
                    PresentationParticipantHandle target = ctx?.ResolveTarget(inst.Data.TargetSide, inst.SourceIsFirst);
                    if (!inst.Data.UseShaderColor)
                        ctx?.FacialShaderController?.ApplyShaderFloat(target, inst.Data.ShaderPropertyName, 0f);
                }
            }
        }

        private sealed class HitStopEventHandler : IPresentationEventHandler
        {
            public PresentationEventType EventType => PresentationEventType.HitStop;

            public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst)
            {
                if (ctx?.Clock == null || inst?.Data == null) return;
                float maxDur = ctx.Config != null ? ctx.Config.MaxHitStopDuration : 0.25f;
                ctx.Clock.TriggerHitStop(inst.Data.HitStopDuration, inst.Data.HitStopScope, maxDur);
            }

            public void Update(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, float normalizedTime, float deltaTime) { }
            public void End(BattlePresentationContext ctx, PresentationEventRuntimeInstance inst, bool cancelled) { }
        }
    }
}
