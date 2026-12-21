#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using ProjectAbyss.Presentation.Clash;

namespace ProjectAbyss.Editor.ClashPresentation
{
    public enum ForcedClashPreviewPreset
    {
        AllyWin_SingleRoll,
        EnemyWin_SingleRoll,
        Tie_BothClashLose,
        AllyLoseThenWin_TwoRolls,
        EnemyLoseThenWin_TwoRolls,
        MultiRoll_ThreeExchanges,
        SameRollReuse_Twice,
        DifferentRollIndices_0vs2,
        ClashThenTwoOneSided,
        NonDamageDefenseWin,
        StaggerOnHit,
        PartBreakOnHit,
        InterruptCancelled,
        KillOnFinalHit
    }

    /// <summary>
    /// Phase 12.3: 실제 전투 시작 없이 다양한 강제 합 결과를 런타임과 동일한
    /// BattleClashPresentationCoordinator + CharacterAnimationPlayer로 미리보기하는 격리 실행기.
    /// 종료 시 모든 임시 오브젝트·PlayableGraph·RenderTexture를 완벽히 정리합니다.
    /// </summary>
    public sealed class SkillPresentationPreviewRunner : IDisposable
    {
        private static int nextStageSlot;
        private Vector3 stageOrigin = new Vector3((nextStageSlot++ % 16) * 40f, -250f, 0f);

        private GameObject stageRoot;
        bool hasBattleBase;
        Vector3 battlePosition;
        Quaternion battleRotation;
        float battleFov;
        void CaptureBattleBase(){
            var main=Camera.main;
            hasBattleBase=main && main.GetComponent<CinemachineBrain>();
            if(!hasBattleBase)return;
            battlePosition=stageOrigin+main.transform.position;
            battleRotation=main.transform.rotation;
            battleFov=main.fieldOfView;
            previewCamera.transform.SetPositionAndRotation(battlePosition,battleRotation);
            previewCamera.fieldOfView=battleFov;
        }
        private Camera previewCamera;
        private CinemachineBrain previewBrain;
        private CinemachineCamera previewOrbitBaseCam;
        private Light previewKeyLight;
        private RenderTexture previewRT;

        private const OutputChannels PreviewCameraChannel = OutputChannels.Channel15;
        private int previewBrainFrame = 1;
        private float pendingBrainStepDt;
        private BattleCinemachineRigController staticShotRigController;
        public bool IsStaticShotPreviewActive => staticShotRigController != null && staticShotRigController.HasActiveRigCamera;

        private GameObject attackerInstance;
        private GameObject defenderInstance;
        private GameObject loadedAttackerPrefab;
        private GameObject loadedDefenderPrefab;

        private PresentationParticipantHandle attackerHandle;
        private PresentationParticipantHandle defenderHandle;
        private BattleClashPresentationCoordinator coordinator;
        private BattlePresentationContext activeContext;
        private SkillPresentationSO activeComposedSkill;
        private SkillPresentationSO composedOpponent;
        private IEnumerator activeRoutine;
        private readonly Stack<IEnumerator> coroutineStack = new();

        private double lastUpdateTime;
        public bool IsPlaying { get; private set; }
        public bool IsPaused { get; private set; }
        public float PlaybackSpeed { get; set; } = 1f;
        public string StatusSummary { get; private set; } = "Idle";
        public string CurrentPhaseLabel { get; private set; } = "";
        public int LastObservedFrame { get; private set; }

        public float OrbitYaw { get; set; } = 18f;
        public float OrbitPitch { get; set; } = 12f;
        public float OrbitDistance { get; set; } = 6.2f;
        public float OrbitFov { get; set; } = 40f;
        public float OrbitDutch { get; set; } = 0f;
        public Vector3 CameraTargetOffset { get; set; } = new Vector3(0f, 1.05f, 0f);

        // Camera Scrub Track Override (타임라인 카메라 연동 스크럽 시 블렌드 중간값까지 정확히 표시)
        private bool hasScrubCameraPose;
        private Vector3 scrubCamPos;
        private Quaternion scrubCamRot;
        private float scrubCamFov = 40f;
        public string ActiveScrubCameraLabel { get; private set; } = "";

        // Camera & Shake Event Preview State (Playback 중 Camera/CameraShake 이벤트 시 부드럽게 연출, 종료 시 원복)
        private bool hasPreviewCameraOverride;
        private PresentationCameraPreset activeCameraPreset = PresentationCameraPreset.Overview;
        private Transform cameraFocusAttacker;
        private Transform cameraFocusDefender;
        private float cameraTargetDist;
        private float cameraTargetFov = 40f;
        private Vector3 smoothedCamFocus;
        private float smoothedCamDist = 6.2f;
        private float smoothedCamFov = 40f;
        private float shakeMagnitude;
        private float shakePhase;

        public RenderTexture PreviewTexture => previewRT;
        public Camera PreviewCamera => previewCamera;
        public PresentationParticipantHandle AttackerHandle => attackerHandle;
        public PresentationParticipantHandle DefenderHandle => defenderHandle;
        public Vector3 StageOrigin => stageOrigin;
        public Vector3 AttackerOriginWorld => stageOrigin + new Vector3(-2.6f, 0f, 0f);
        public Vector3 DefenderOriginWorld => stageOrigin + new Vector3(2.6f, 0f, 0f);
        public Vector3 CurrentAttackerWorldPos => attackerInstance != null ? attackerInstance.transform.position : AttackerOriginWorld;
        public Vector3 CurrentDefenderWorldPos => defenderInstance != null ? defenderInstance.transform.position : DefenderOriginWorld;
        public Vector3 StagedAttackerWorldPos { get; private set; }
        public Vector3 StagedDefenderWorldPos { get; private set; }

        public void EnsureStage(
            GameObject attackerPrefab,
            GameObject defenderPrefab,
            CharacterReactionProfileSO attackerReactions,
            CharacterReactionProfileSO defenderReactions)
        {
            if (stageRoot == null)
            {
                stageRoot = new GameObject("[SkillPresentationPreviewStage]");
                stageRoot.hideFlags = HideFlags.HideAndDontSave;
                stageRoot.transform.position = stageOrigin;

                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.name = "PreviewFloor";
                floor.hideFlags = HideFlags.HideAndDontSave;
                floor.transform.SetParent(stageRoot.transform, false);
                floor.transform.localScale = new Vector3(1.5f, 1f, 1.5f);
                var col = floor.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.DestroyImmediate(col);

                var camGo = new GameObject("PreviewCamera");
                camGo.hideFlags = HideFlags.HideAndDontSave;
                camGo.transform.SetParent(stageRoot.transform, false);
                previewCamera = camGo.AddComponent<Camera>();
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = new Color(0.14f, 0.16f, 0.20f, 1f);
                previewCamera.fieldOfView = 40f;
                previewCamera.nearClipPlane = 0.02f;
                previewCamera.farClipPlane = 200f;
                previewCamera.enabled = false;

                previewBrain = camGo.AddComponent<CinemachineBrain>();
                previewBrain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
                previewBrain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
                previewBrain.IgnoreTimeScale = true;
                previewBrain.ChannelMask = PreviewCameraChannel;

                var baseCmGo = new GameObject("PreviewOrbitBaseCM");
                baseCmGo.hideFlags = HideFlags.HideAndDontSave;
                baseCmGo.transform.SetParent(stageRoot.transform, false);
                previewOrbitBaseCam = baseCmGo.AddComponent<CinemachineCamera>();
                previewOrbitBaseCam.OutputChannel = PreviewCameraChannel;
                previewOrbitBaseCam.Priority = 10;
                var baseLens = previewOrbitBaseCam.Lens;
                baseLens.FieldOfView = 40f;
                baseLens.NearClipPlane = 0.02f;
                baseLens.FarClipPlane = 200f;
                previewOrbitBaseCam.Lens = baseLens;

                var lightGo = new GameObject("PreviewKeyLight");
                lightGo.hideFlags = HideFlags.HideAndDontSave;
                lightGo.transform.SetParent(stageRoot.transform, false);
                lightGo.transform.rotation = Quaternion.Euler(35f, -35f, 0f);
                previewKeyLight = lightGo.AddComponent<Light>();
                previewKeyLight.type = LightType.Directional;
                previewKeyLight.intensity = 1.4f;
                previewKeyLight.color = new Color(1f, 0.97f, 0.92f);
            }

            if (attackerPrefab != loadedAttackerPrefab || attackerInstance == null)
            {
                RebuildActor(ref attackerInstance, ref attackerHandle, attackerPrefab, stageOrigin + new Vector3(-2.6f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f), attackerReactions, "PreviewAttacker");
                loadedAttackerPrefab = attackerPrefab;
            }
            else if (attackerHandle != null)
            {
                attackerHandle.ReactionProfile = attackerReactions;
            }

            if (defenderPrefab != loadedDefenderPrefab || defenderInstance == null)
            {
                RebuildActor(ref defenderInstance, ref defenderHandle, defenderPrefab, stageOrigin + new Vector3(2.6f, 0f, 0f), Quaternion.Euler(0f, 270f, 0f), defenderReactions, "PreviewDefender");
                loadedDefenderPrefab = defenderPrefab;
            }
            else if (defenderHandle != null)
            {
                defenderHandle.ReactionProfile = defenderReactions;
            }
        }

        public void ApplyStagingPreviewPose(SkillPresentationSO skill, RollSegmentData segment, ClashPresentationConfigSO config = null, bool isOneSided = true)
        {
            if (attackerHandle == null || defenderHandle == null || skill == null)
                return;

            ResetActorPositions();
            var posCtrl = new BattlePositionController();
            var targets = posCtrl.ComputeStagingTargets(
                attackerHandle,
                defenderHandle,
                skill,
                null,
                segment,
                null,
                config ?? ClashPresentationConfigSO.CreateRuntimeDefaults(),
                isOneSided: isOneSided);

            StagedAttackerWorldPos = targets.FirstPosition;
            StagedDefenderWorldPos = targets.SecondPosition;

            posCtrl.ApplyWorldPosition(attackerHandle, targets.FirstPosition, targets.FirstRotation);
            posCtrl.ApplyWorldPosition(defenderHandle, targets.SecondPosition, targets.SecondRotation);
        }

        public void ScrubSegmentFrame(SkillPresentationSO skill, RollSegmentData segment, int frame, ClashPresentationConfigSO config = null, bool isOneSided = true)
        {
            StopPlayback();
            if (attackerHandle?.AnimationPlayer == null || skill == null)
                return;

            // 예비동작 전용 스킬(RollSegments 비어 있고 LeadInClips 존재) 스크럽 지원!
            if (segment == null)
            {
                if (!skill.HasLeadInClips)
                    return;

                LeadInClipEntry lead = skill.LeadInClips[0];
                if (lead?.Clip == null) return;

                ResetActorPositions();
                var wCtrlLead = new BattleWeaponController();
                if (lead.WeaponState != PresentationWeaponState.KeepCurrent)
                    wCtrlLead.ApplyWeaponState(attackerHandle, lead.WeaponState, defenderHandle);

                float lFps = lead.ResolveSampleRate();
                float lTime = Mathf.Clamp(frame / lFps, 0f, lead.Clip.length);
                if (attackerHandle.AnimationPlayer.ActiveClip != lead.Clip || !attackerHandle.AnimationPlayer.IsControllingAnimator)
                {
                    attackerHandle.AnimationPlayer.PlayClipSegment(
                        lead.Clip, lead.GetStartTime(), lead.Clip.length, 0f, 0f,
                        loop: false, holdLastPose: true,
                        rootMotionPolicy: PresentationRootMotionPolicy.ExternalMovementOnly,
                        rootMotionTarget: attackerHandle.EffectiveTransform);
                }
                attackerHandle.AnimationPlayer.SeekTime(lTime);
                LastObservedFrame = frame;
                StatusSummary = $"Scrub 예비동작 '{lead.Clip.name}' @ Frame {frame} ({lTime:F2}s)";
                return;
            }

            ApplyStagingPreviewPose(skill, segment, config, isOneSided);

            // Apply weapon/prop state during scrub so Ledger/Traps/Weapons render accurately in the viewport!
            PresentationWeaponState scrubWeapon = segment.WeaponState != PresentationWeaponState.KeepCurrent
                ? segment.WeaponState
                : skill.InitialWeaponState;
            if (scrubWeapon != PresentationWeaponState.KeepCurrent)
            {
                var wCtrl = new BattleWeaponController();
                wCtrl.ApplyWeaponState(attackerHandle, scrubWeapon, defenderHandle);
            }

            AnimationClip clip = segment.ResolveClip(skill.DefaultClip);
            if (clip == null) return;

            float fps = segment.ResolveSampleRate(skill.DefaultClip);
            float timeSec = Mathf.Clamp(frame / fps, 0f, clip.length);
            PresentationRootMotionPolicy rm = skill.ResolveRootMotionPolicy(segment);

            if (attackerHandle.AnimationPlayer.ActiveClip != clip ||
                !attackerHandle.AnimationPlayer.IsControllingAnimator ||
                attackerHandle.AnimationPlayer.ActiveRootMotionPolicy != rm)
            {
                float startSec = segment.GetStartTime(skill.DefaultClip);
                attackerHandle.AnimationPlayer.PlayClipSegment(
                    clip,
                    startSec,
                    clip.length,
                    0f,
                    0f,
                    loop: false,
                    holdLastPose: true,
                    rootMotionPolicy: rm,
                    rootMotionTarget: attackerHandle.EffectiveTransform);
            }
            else
            {
                attackerHandle.AnimationPlayer.ResetGenericRootMotionDelta();
            }

            attackerHandle.AnimationPlayer.SeekTime(timeSec);

            // 클립 내 달리기/돌진 진입: 지정 프레임 구간 동안 [아군 원래 자리 → 아군 시작 위치]로 이동합니다. ('제자리에서만 재생' 시 생략)
            if (!skill.IsRangedSkill && segment.EnableChargeMovement && attackerHandle.EffectiveTransform != null)
            {
                float eval = segment.EvaluateChargeProgress(timeSec, skill.DefaultClip);
                attackerHandle.EffectiveTransform.position = Vector3.Lerp(AttackerOriginWorld, StagedAttackerWorldPos, eval);
            }

            LastObservedFrame = frame;
            StatusSummary = $"Scrub Roll {segment.RollIndex} @ Frame {frame} ({timeSec:F2}s)";
        }

        public void StartForcedClashPreview(
            SkillPresentationSO attackerSkill,
            SkillPresentationSO defenderSkill,
            ForcedClashPreviewPreset preset,
            ClashPresentationConfigSO config,
            YujinWeaponType previewFollowUpWeapon = YujinWeaponType.Baeku)
        {
            StopPlayback();
            if (attackerHandle == null || defenderHandle == null)
                return;

            SkillPresentationSO effectiveSkill = attackerSkill;
            if (attackerSkill != null && attackerSkill.HasWeaponFollowUp)
            {
                activeComposedSkill = attackerSkill.ComposeWithWeaponFollowUp(previewFollowUpWeapon);
                effectiveSkill = activeComposedSkill;
            }

            ResetActorPositions();
            attackerHandle.SkillPresentation = effectiveSkill;
            if (defenderSkill && defenderSkill.HasWeaponFollowUp)
                composedOpponent = defenderSkill.ComposeWithWeaponFollowUp(previewFollowUpWeapon);
            defenderHandle.SkillPresentation = composedOpponent ? composedOpponent : defenderSkill ?? effectiveSkill;
            attackerHandle.IsDeadInPresentation = false;
            defenderHandle.IsDeadInPresentation = false;

            List<ClashExchangeSnapshot> exchanges = BuildPresetExchanges(preset);
            coordinator = new BattleClashPresentationCoordinator();

            ClearStaticShotPreview();
            activeContext = new BattlePresentationContext
            {
                ActionExecutionId = 999000 + (int)preset,
                Config = config != null ? config : ClashPresentationConfigSO.CreateRuntimeDefaults(),
                First = attackerHandle,
                Second = defenderHandle,
                IsPreviewMode = true,
                OverrideCinemachineBrain = previewBrain,
                OverrideOutputChannel = PreviewCameraChannel,
                PreviewStageOrigin = stageOrigin,
                PreviewCameraCommand = OnPreviewCameraCommand,
                PreviewCameraShake = OnPreviewCameraShake
            };
            ResetPreviewCameraOverride();
            activeContext.Clock.SetGlobalSpeedMultiplier(PlaybackSpeed);
            CaptureBattleBase();

            var callbacks = new BattleClashPresentationCoordinator.Callbacks
            {
                OnPhaseChanged = (phase) =>
                {
                    CurrentPhaseLabel = phase;
                    StatusSummary = $"[{phase}] 이동 중...";
                },
                OnExchangeStarted = (ex) =>
                {
                    CurrentPhaseLabel = $"합 Roll {ex.FirstRollIndex + 1} vs {ex.SecondRollIndex + 1}";
                    StatusSummary = $"[{preset}] Ex#{ex.ExchangeIndex} ({ex.Outcome}) R{ex.FirstRollIndex} vs R{ex.SecondRollIndex}";
                },
                OnCombatDamageHitMarker = (ex, idx) =>
                {
                    CurrentPhaseLabel = $"HIT! (Roll {ex.FirstRollIndex + 1})";
                    StatusSummary = $"[{preset}] HIT! Ex#{ex.ExchangeIndex} Dmg={ex.DisplayDamage} Hit#{idx}";
                },
                OnDiagnosticWarning = (msg) => StatusSummary = msg
            };

            activeRoutine = coordinator.RunSequence(activeContext, exchanges, callbacks);
            coroutineStack.Clear();
            coroutineStack.Push(activeRoutine);
            IsPlaying = true;
            IsPaused = false;
            lastUpdateTime = EditorApplication.timeSinceStartup;
        }

        /// <summary>
        /// 현재 스킬에 설정된 모든 Roll Segment 순서대로 일방공격 미리보기를 재생합니다 (타임라인 Space 단축키용).
        /// </summary>
        public void StartOneSidedRollsPreview(
            SkillPresentationSO attackerSkill,
            ClashPresentationConfigSO config,
            YujinWeaponType previewFollowUpWeapon = YujinWeaponType.Baeku)
        {
            StopPlayback();
            if (attackerHandle == null || defenderHandle == null || attackerSkill == null)
                return;

            SkillPresentationSO effectiveSkill = attackerSkill;
            if (attackerSkill.HasWeaponFollowUp)
            {
                activeComposedSkill = attackerSkill.ComposeWithWeaponFollowUp(previewFollowUpWeapon);
                effectiveSkill = activeComposedSkill;
            }

            ResetActorPositions();
            attackerHandle.SkillPresentation = effectiveSkill;
            defenderHandle.SkillPresentation = null;
            attackerHandle.IsDeadInPresentation = false;
            defenderHandle.IsDeadInPresentation = false;

            var definition = PresentationValidator.FindSkillDefinitionById(attackerSkill.SkillId);
            bool usesOpponent = !definition ||
                (definition.ActionType != ActionType.Preparation &&
                 (definition.ActionType != ActionType.Prestige || definition.ResolvePrestigeInCombat));
            var exchanges = new List<ClashExchangeSnapshot>();
            int segCount = effectiveSkill.RollSegments != null ? effectiveSkill.RollSegments.Count : 0;
            if (segCount == 0)
            {
                exchanges.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.OneSidedFirst, hasDamage: usesOpponent, displayDamage: usesOpponent ? 20 : 0));
            }
            else
            {
                for (int i = 0; i < segCount; i++)
                {
                    var seg = effectiveSkill.RollSegments[i];
                    int rIdx = seg != null ? seg.RollIndex : i;
                    bool hasDmg = usesOpponent && (seg == null || !seg.IsNonDamageRoll);
                    exchanges.Add(ClashExchangeSnapshot.CreatePreviewMock(
                        i,
                        rIdx,
                        0,
                        ClashExchangeOutcome.OneSidedFirst,
                        hasDamage: hasDmg,
                        displayDamage: hasDmg ? 20 : 0));
                }
            }

            coordinator = new BattleClashPresentationCoordinator();
            ClearStaticShotPreview();
            activeContext = new BattlePresentationContext
            {
                ActionExecutionId = 998000,
                Config = config != null ? config : ClashPresentationConfigSO.CreateRuntimeDefaults(),
                First = attackerHandle,
                Second = usesOpponent ? defenderHandle : null,
                IsPreviewMode = true,
                OverrideCinemachineBrain = previewBrain,
                OverrideOutputChannel = PreviewCameraChannel,
                PreviewStageOrigin = stageOrigin,
                PreviewCameraCommand = OnPreviewCameraCommand,
                PreviewCameraShake = OnPreviewCameraShake
            };
            ResetPreviewCameraOverride();
            activeContext.Clock.SetGlobalSpeedMultiplier(PlaybackSpeed);
            CaptureBattleBase();

            var callbacks = new BattleClashPresentationCoordinator.Callbacks
            {
                OnPhaseChanged = (phase) =>
                {
                    CurrentPhaseLabel = phase;
                    StatusSummary = $"[일방공격] {phase} 중...";
                },
                OnExchangeStarted = (ex) =>
                {
                    CurrentPhaseLabel = $"일방공격 Roll {ex.FirstRollIndex + 1}/{exchanges.Count}";
                    StatusSummary = $"[일방공격] Roll {ex.FirstRollIndex + 1}/{exchanges.Count}";
                },
                OnCombatDamageHitMarker = (ex, idx) =>
                {
                    CurrentPhaseLabel = $"HIT! Roll {ex.FirstRollIndex + 1}/{exchanges.Count}";
                    StatusSummary = $"[일방공격] HIT! Roll {ex.FirstRollIndex + 1} Dmg={ex.DisplayDamage}";
                },
                OnDiagnosticWarning = (msg) => StatusSummary = msg
            };

            activeRoutine = coordinator.RunSequence(activeContext, exchanges, callbacks);
            coroutineStack.Clear();
            coroutineStack.Push(activeRoutine);
            IsPlaying = true;
            IsPaused = false;
            lastUpdateTime = EditorApplication.timeSinceStartup;
        }

        public void SetPaused(bool paused)
        {
            IsPaused = paused;
            lastUpdateTime = EditorApplication.timeSinceStartup;
        }

        public void StopPlayback()
        {
            if (coordinator != null)
                coordinator.RequestCancel();

            // Pump once to execute finally cleanup cleanly
            if (coroutineStack.Count > 0)
            {
                int guard = 0;
                while (coroutineStack.Count > 0 && ++guard < 32)
                {
                    var top = coroutineStack.Peek();
                    if (!top.MoveNext()) coroutineStack.Pop();
                    else if (top.Current is IEnumerator nested) coroutineStack.Push(nested);
                }
            }

            coroutineStack.Clear();
            activeRoutine = null;
            activeContext = null;
            if (composedOpponent)
            {
                UnityEngine.Object.DestroyImmediate(composedOpponent);
                composedOpponent = null;
            }
            if (activeComposedSkill != null)
            {
                UnityEngine.Object.DestroyImmediate(activeComposedSkill);
                activeComposedSkill = null;
            }
            IsPlaying = false;
            IsPaused = false;
            CurrentPhaseLabel = "";
            ResetPreviewCameraOverride();
            ResetActorPositions();
            StatusSummary = "Stopped";
        }

        internal BattlePresentationContext PlaybackContext=>activeContext;
        internal void SetProbeOrigin(Vector3 origin) => stageOrigin=origin;
        internal void UseBattleOutput()
        {
            activeContext.IsPreviewMode=false;
            activeContext.First.IsPreviewParticipant=activeContext.Second.IsPreviewParticipant=false;
            activeContext.OverrideCinemachineBrain=null;
            activeContext.OverrideOutputChannel=0;
            activeContext.PreviewCameraCommand=null;
            activeContext.PreviewCameraShake=null;
            activeContext.CameraDirector=UnityEngine.Object.FindFirstObjectByType<BattleCameraDirector>();
            previewBrain.enabled=false;
            previewOrbitBaseCam.gameObject.SetActive(false);
            previewKeyLight.enabled=false;
            stageRoot.transform.Find("PreviewFloor").gameObject.SetActive(false);
        }

        public void TickEditorUpdate()
        {
            if (!IsPlaying || IsPaused || coroutineStack.Count == 0)
                return;

            double now = EditorApplication.timeSinceStartup;
            double dt = now - lastUpdateTime;
            if (dt < 0.008d) return;
            lastUpdateTime = now;

            Advance(Mathf.Clamp((float)dt, 0.001f, 0.05f));
        }

        internal void Advance(float stepDt)
        {
            if(!IsPlaying || IsPaused || coroutineStack.Count==0)return;
            pendingBrainStepDt += stepDt;
            if (activeContext != null)
            {
                activeContext.Clock.ExternalDeltaTimeOverride = stepDt;
                activeContext.Clock.SetGlobalSpeedMultiplier(PlaybackSpeed);
            }
            TickPreviewCameraEffects(stepDt);

            var top = coroutineStack.Peek();
            if (!top.MoveNext())
            {
                coroutineStack.Pop();
                if (coroutineStack.Count == 0)
                {
                    IsPlaying = false;
                    CurrentPhaseLabel = "";
                    ResetPreviewCameraOverride();
                    StatusSummary = "Preview Completed";
                }
            }
            else if (top.Current is IEnumerator nested)
            {
                coroutineStack.Push(nested);
            }

            if (attackerHandle?.AnimationPlayer?.ActiveClip != null)
            {
                float fps = attackerHandle.AnimationPlayer.ActiveClip.frameRate > 0.01f
                    ? attackerHandle.AnimationPlayer.ActiveClip.frameRate
                    : 30f;
                LastObservedFrame = Mathf.RoundToInt(attackerHandle.AnimationPlayer.CurrentTime * fps);
            }
        }

        public void RenderPreview(int width, int height)
        {
            if (previewCamera == null) return;
            int w = Mathf.Clamp(width, 128, 1920);
            int h = Mathf.Clamp(height, 128, 1080);

            if (previewRT == null || previewRT.width != w || previewRT.height != h)
            {
                if (previewRT != null)
                {
                    previewRT.Release();
                    UnityEngine.Object.DestroyImmediate(previewRT);
                }
                previewRT = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                previewRT.hideFlags = HideFlags.HideAndDontSave;
                previewRT.Create();
            }

            Vector3 defaultMid = stageOrigin + CameraTargetOffset;
            if (attackerInstance != null && defenderInstance != null)
                defaultMid = (attackerInstance.transform.position + defenderInstance.transform.position) * 0.5f + CameraTargetOffset;

            Vector3 focusPoint = hasPreviewCameraOverride ? smoothedCamFocus : defaultMid;
            float dist = hasPreviewCameraOverride ? smoothedCamDist : Mathf.Clamp(OrbitDistance, 0.15f, 60f);
            float orbitFov = hasPreviewCameraOverride ? smoothedCamFov : Mathf.Clamp(OrbitFov, 10f, 110f);
            float orbitDutch = hasPreviewCameraOverride ? 0f : Mathf.Clamp(OrbitDutch, -45f, 45f);

            Quaternion orbit = Quaternion.Euler(OrbitPitch, OrbitYaw, 0f);
            Vector3 shakeOffset = Vector3.zero;
            if (shakeMagnitude > 0.001f)
            {
                float sx = Mathf.Sin(shakePhase * 67f) * shakeMagnitude * 0.22f;
                float sy = Mathf.Cos(shakePhase * 83f) * shakeMagnitude * 0.18f;
                shakeOffset = orbit * new Vector3(sx, sy, 0f);
            }

            Vector3 orbitCamPos = focusPoint - (orbit * Vector3.forward) * Mathf.Clamp(dist, 0.15f, 60f);
            Quaternion orbitCamRot = Quaternion.LookRotation((focusPoint - orbitCamPos).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, orbitDutch);

            if(IsPlaying && hasBattleBase && !hasPreviewCameraOverride){
                orbitCamPos=battlePosition;orbitCamRot=battleRotation;orbitFov=battleFov;
            }
            if (previewOrbitBaseCam != null)
            {
                previewOrbitBaseCam.transform.SetPositionAndRotation(orbitCamPos, orbitCamRot);
                var l = previewOrbitBaseCam.Lens;
                l.FieldOfView = orbitFov;
                l.Dutch = 0f;
                previewOrbitBaseCam.Lens = l;
            }

            bool useCinemachineBrain = previewBrain != null &&
                ((activeContext?.CinemachineRigController != null && IsPlaying) ||
                 IsStaticShotPreviewActive);

            if (useCinemachineBrain)
            {
                float brainDt = pendingBrainStepDt > 0.0001f ? pendingBrainStepDt : IsPlaying ? 0f : 0.016f;
                pendingBrainStepDt = 0f;
                previewBrain.ManualUpdate(++previewBrainFrame, brainDt);
                // Manual Brain may still expose the previous pooled camera for its first frame.
                var current=activeContext?.CinemachineRigController?.CurrentShotCamera;
                if(current && IsPlaying){
                    previewCamera.transform.SetPositionAndRotation(current.transform.position,current.transform.rotation);
                    previewCamera.fieldOfView=current.Lens.FieldOfView;
                }
                if (shakeOffset.sqrMagnitude > 0.000001f)
                    previewCamera.transform.position += shakeOffset;
            }
            else if (hasScrubCameraPose && !IsPlaying)
            {
                pendingBrainStepDt = 0f;
                previewCamera.fieldOfView = scrubCamFov;
                previewCamera.transform.SetPositionAndRotation(scrubCamPos, scrubCamRot);
            }
            else
            {
                pendingBrainStepDt = 0f;
                previewCamera.fieldOfView = orbitFov;
                Vector3 finalPos = orbitCamPos + shakeOffset;
                Quaternion finalRot = Quaternion.LookRotation(((focusPoint + shakeOffset * 0.35f) - finalPos).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, orbitDutch);
                previewCamera.transform.SetPositionAndRotation(finalPos, finalRot);
            }

            previewCamera.targetTexture = previewRT;
            previewCamera.Render();
            previewCamera.targetTexture = null;
        }

        /// <summary>
        /// BattleCinemachineRigController와 100% 동일한 순수 월드 축 기준 Rig 앵커 위치를 반환합니다.
        /// </summary>
        public Vector3 ComputeRigAnchorWorldPosition(PresentationCameraRigAnchor anchorMode)
        {
            if (anchorMode == PresentationCameraRigAnchor.WorldOrigin)
                return stageOrigin;

            Vector3 pAtk = CurrentAttackerWorldPos;
            Vector3 pDef = CurrentDefenderWorldPos;

            return anchorMode switch
            {
                PresentationCameraRigAnchor.AttackerRoot => pAtk,
                PresentationCameraRigAnchor.DefenderRoot => pDef,
                _ => new Vector3((pAtk.x + pDef.x) * 0.5f, Mathf.Min(pAtk.y, pDef.y), (pAtk.z + pDef.z) * 0.5f)
            };
        }

        /// <summary>
        /// 현재 뷰포트 카메라의 정확한 월드 위치·회전(롤 제외)·FOV·Dutch 값을 추출해 CinemachineCamera로 그대로 저장할 수 있게 합니다.
        /// </summary>
        public void GetCurrentViewportCameraPose(out Vector3 worldPos, out Quaternion worldRotNoRoll, out float fov, out float dutch)
        {
            Vector3 defaultMid = stageOrigin + CameraTargetOffset;
            if (attackerInstance != null && defenderInstance != null)
                defaultMid = (attackerInstance.transform.position + defenderInstance.transform.position) * 0.5f + CameraTargetOffset;

            Quaternion orbit = Quaternion.Euler(OrbitPitch, OrbitYaw, 0f);
            float dist = Mathf.Clamp(OrbitDistance, 0.15f, 60f);
            worldPos = defaultMid - (orbit * Vector3.forward) * dist;
            worldRotNoRoll = Quaternion.LookRotation((defaultMid - worldPos).normalized, Vector3.up);
            fov = Mathf.Clamp(OrbitFov, 10f, 110f);
            dutch = Mathf.Clamp(OrbitDutch, -45f, 45f);
        }

        /// <summary>
        /// 타임라인 스크럽 중 현재 프레임에 해당하는 카메라 컷(및 블렌드 중간 상태)을 실시간으로 계산해 뷰포트에 반영합니다.
        /// </summary>
        public void EvaluateCameraTrackAtFrame(SkillPresentationSO skill, RollSegmentData currentSeg, int frame, float fps)
        {
            ClearStaticShotPreview();
            hasScrubCameraPose = false;
            ActiveScrubCameraLabel = "";

            if (skill == null || currentSeg == null || currentSeg.Events == null)
                return;

            // 현재 굴림의 모든 Camera 이벤트를 TriggerFrame 순으로 수집
            var camEvents = new List<PresentationEventData>();
            for (int i = 0; i < currentSeg.Events.Count; i++)
            {
                var ev = currentSeg.Events[i];
                if (ev != null && !ev.Muted && ev.EventType == PresentationEventType.Camera)
                    {
                        if(ev.Sync!=PresentationEventData.Timing.Frame){
                            ev=ev.Clone();
                            ev.TriggerFrame=ev.ResolveFrame(currentSeg,fps);
                        }
                        camEvents.Add(ev);
                    }
            }
            if (camEvents.Count == 0)
                return;

            camEvents.Sort((a, b) => a.TriggerFrame.CompareTo(b.TriggerFrame));

            PresentationEventData activeEv = null;
            PresentationEventData prevEv = null;
            for (int i = 0; i < camEvents.Count; i++)
            {
                if (camEvents[i].TriggerFrame <= frame)
                {
                    prevEv = activeEv;
                    activeEv = camEvents[i];
                }
            }
            if (activeEv == null)
                return;

            // 기본 Orbit 뷰 포즈 계산 (이전 컷이 없을 때 블렌드 출발점)
            GetCurrentViewportCameraPose(out Vector3 basePos, out Quaternion baseRotNoRoll, out float baseFov, out float baseDutch);
            Quaternion baseRot = baseRotNoRoll * Quaternion.Euler(0f, 0f, baseDutch);
            if(Camera.main && Camera.main.GetComponent<CinemachineBrain>()){
                basePos=stageOrigin+Camera.main.transform.position;
                baseRot=Camera.main.transform.rotation;
                baseFov=Camera.main.fieldOfView;
            }

            bool okCur = TryEvaluateCameraEventPose(skill, activeEv, frame, fps, basePos, baseRot, baseFov, out Vector3 curPos, out Quaternion curRot, out float curFov, out string curLabel);
            if (!okCur)
                return;

            float blendDur = activeEv.CameraMode == PresentationCameraMode.CinemachineRig
                ? (activeEv.CameraBlendStyle == PresentationCameraBlendStyle.Cut ? 0f : Mathf.Max(0f, activeEv.CameraBlendDuration))
                : 0.22f;

            float safeFps = Mathf.Max(1f, fps);
            float elapsedSinceTrigger = (frame - activeEv.TriggerFrame) / safeFps;

            if (blendDur > 0.001f && elapsedSinceTrigger < blendDur)
            {
                Vector3 fromPos = basePos;
                Quaternion fromRot = baseRot;
                float fromFov = baseFov;
                if (prevEv != null)
                    TryEvaluateCameraEventPose(skill, prevEv, frame, fps, basePos, baseRot, baseFov, out fromPos, out fromRot, out fromFov, out _);

                float u = Mathf.Clamp01(elapsedSinceTrigger / blendDur);
                float eval = BattleCinemachineRigController.BlendWeight(activeEv.CameraBlendStyle, activeEv.CameraBlendCustomCurve, u);
                scrubCamPos = Vector3.Lerp(fromPos, curPos, eval);
                scrubCamRot = Quaternion.Slerp(fromRot, curRot, eval);
                scrubCamFov = Mathf.Lerp(fromFov, curFov, eval);
                ActiveScrubCameraLabel = $"{curLabel} (블렌드 {Mathf.RoundToInt(eval * 100f)}%)";
            }
            else
            {
                scrubCamPos = curPos;
                scrubCamRot = curRot;
                scrubCamFov = curFov;
                ActiveScrubCameraLabel = curLabel;
            }

            hasScrubCameraPose = true;
        }

        public void ClearScrubCameraPose()
        {
            hasScrubCameraPose = false;
            ActiveScrubCameraLabel = "";
        }

        private bool TryEvaluateCameraEventPose(
            SkillPresentationSO skill,
            PresentationEventData ev, int frame, float fps,
            Vector3 orbitPos,
            Quaternion orbitRot,
            float orbitFov,
            out Vector3 pos,
            out Quaternion rot,
            out float fov,
            out string label)
        {
            pos = orbitPos;
            rot = orbitRot;
            fov = orbitFov;
            label = ev.DisplayName;
            if (ev.Shot != null)
            {
                var shot = ev.Shot;
                shot.Basis(attackerHandle,defenderHandle,out var center,out var axes);
                float length = shot.Clock == ShotClock.Animation ? ev.DurationFrames : shot.Seconds*fps;
                shot.Evaluate(center,axes,(frame-ev.TriggerFrame)/Mathf.Max(1,length),
                    Vector3.Distance(CurrentAttackerWorldPos,CurrentDefenderWorldPos),out pos,out rot,out fov,shot.AimCenter(attackerHandle,defenderHandle,center));
                return true;
            }

            if (ev.CameraMode == PresentationCameraMode.CinemachineRig)
            {
                if (string.Equals(ev.CinemachineCameraKey, BattleCinemachineRigController.ReturnOverviewKey, StringComparison.OrdinalIgnoreCase))
                {
                    label = "Overview 복귀";
                    return true;
                }
                if (skill.CameraRigPrefab == null || string.IsNullOrWhiteSpace(ev.CinemachineCameraKey))
                    return false;

                CinemachineCamera cm = null;
                var cams = skill.CameraRigPrefab.GetComponentsInChildren<CinemachineCamera>(true);
                for (int i = 0; i < cams.Length; i++)
                {
                    if (cams[i] != null && string.Equals(cams[i].name, ev.CinemachineCameraKey, StringComparison.OrdinalIgnoreCase))
                    {
                        cm = cams[i];
                        break;
                    }
                }
                if (cm == null) return false;

                Vector3 anchorWorld = ComputeRigAnchorWorldPosition(skill.CameraRigAnchor);
                Transform rigRoot = skill.CameraRigPrefab.transform;
                Vector3 relPos = rigRoot.InverseTransformPoint(cm.transform.position);
                Quaternion relRot = Quaternion.Inverse(rigRoot.rotation) * cm.transform.rotation;

                pos = anchorWorld + relPos;
                fov = Mathf.Clamp(cm.Lens.FieldOfView + ev.CameraFovDelta, 10f, 110f);

                Transform lookTarget = ResolvePreviewCameraTarget(ev.CameraLookAtTarget, ev.CameraLookAtSocket);
                if (lookTarget != null)
                {
                    Vector3 lookPos = (ev.CameraLookAtTarget == PresentationCameraTargetBinding.Attacker || ev.CameraLookAtTarget == PresentationCameraTargetBinding.Defender)
                        ? lookTarget.position + Vector3.up * 1.1f
                        : lookTarget.position;
                    Vector3 toTarget = lookPos - pos;
                    if (toTarget.sqrMagnitude > 0.0001f)
                        relRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                }

                rot = relRot * Quaternion.Euler(0f, 0f, cm.Lens.Dutch);
                label = cm.name;
                return true;
            }

            // Preset 모드 폴백
            Vector3 pAtk = CurrentAttackerWorldPos + Vector3.up * 1.05f;
            Vector3 pDef = CurrentDefenderWorldPos + Vector3.up * 1.05f;
            Vector3 mid = (pAtk + pDef) * 0.5f;
            Quaternion orbitQ = Quaternion.Euler(OrbitPitch, OrbitYaw, 0f);

            if (ev.CameraPreset == PresentationCameraPreset.Overview)
            {
                label = "Overview";
                return true;
            }

            Vector3 focus = ev.CameraPreset == PresentationCameraPreset.FocusAttacker ? pAtk
                : (ev.CameraPreset == PresentationCameraPreset.FocusDefender ? pDef : mid);
            float d = ev.CameraDistance > 0.1f ? ev.CameraDistance : (ev.CameraPreset == PresentationCameraPreset.ClashCloseUp ? 3.2f : 3.8f);
            pos = focus - (orbitQ * Vector3.forward) * d;
            rot = Quaternion.LookRotation((focus - pos).normalized, Vector3.up);
            fov = Mathf.Clamp((ev.CameraPreset == PresentationCameraPreset.ClashCloseUp ? 34f : 38f) + ev.CameraFovDelta, 10f, 110f);
            label = ev.CameraPreset.ToString();
            return true;
        }

        private Transform ResolvePreviewCameraTarget(PresentationCameraTargetBinding binding, PresentationSocketType socket)
        {
            switch (binding)
            {
                case PresentationCameraTargetBinding.Attacker:
                    return attackerInstance != null ? attackerInstance.transform : null;
                case PresentationCameraTargetBinding.Defender:
                    return defenderInstance != null ? defenderInstance.transform : null;
                case PresentationCameraTargetBinding.Midpoint:
                    if (attackerInstance != null && defenderInstance != null)
                    {
                        if (previewMidpointScratch == null)
                        {
                            previewMidpointScratch = new GameObject("[PreviewScrubMidpoint]");
                            previewMidpointScratch.hideFlags = HideFlags.HideAndDontSave;
                        }
                        previewMidpointScratch.transform.position = (CurrentAttackerWorldPos + CurrentDefenderWorldPos) * 0.5f + Vector3.up * 1.05f;
                        return previewMidpointScratch.transform;
                    }
                    return null;
                case PresentationCameraTargetBinding.AttackerSocket:
                    if (attackerHandle?.Sockets != null && attackerHandle.Sockets.TryGetSocket(socket, null, out Transform s1, out _))
                        return s1;
                    return attackerInstance != null ? attackerInstance.transform : null;
                case PresentationCameraTargetBinding.DefenderSocket:
                    if (defenderHandle?.Sockets != null && defenderHandle.Sockets.TryGetSocket(socket, null, out Transform s2, out _))
                        return s2;
                    return defenderInstance != null ? defenderInstance.transform : null;
                default:
                    return null;
            }
        }

        private GameObject previewMidpointScratch;

        private static float EvaluateBlendWeight(PresentationCameraBlendStyle style, AnimationCurve custom, float u)
        {
            u = Mathf.Clamp01(u);
            return style switch
            {
                PresentationCameraBlendStyle.Cut => 1f,
                PresentationCameraBlendStyle.Linear => u,
                PresentationCameraBlendStyle.EaseIn => u * u,
                PresentationCameraBlendStyle.EaseOut => 1f - (1f - u) * (1f - u),
                PresentationCameraBlendStyle.HardIn => u * u * u,
                PresentationCameraBlendStyle.HardOut => 1f - Mathf.Pow(1f - u, 3f),
                PresentationCameraBlendStyle.Custom => custom != null ? custom.Evaluate(u) : Mathf.SmoothStep(0f, 1f, u),
                _ => Mathf.SmoothStep(0f, 1f, u)
            };
        }

        public bool PreviewStaticCinemachineShot(SkillPresentationSO skill, PresentationEventData camEvent)
        {
            ClearStaticShotPreview();
            if (skill == null || skill.CameraRigPrefab == null || camEvent == null || previewBrain == null || attackerHandle == null)
                return false;

            attackerHandle.SkillPresentation = skill;
            var shotCtx = new BattlePresentationContext
            {
                First = attackerHandle,
                Second = defenderHandle,
                IsPreviewMode = true,
                OverrideCinemachineBrain = previewBrain,
                OverrideOutputChannel = PreviewCameraChannel,
                PreviewStageOrigin = stageOrigin
            };

            staticShotRigController = new BattleCinemachineRigController();
            staticShotRigController.BindContext(shotCtx);

            // 즉시 확인용이므로 컷 전환으로 카메라를 바로 배치
            var tempEv = new PresentationEventData
            {
                CameraMode = PresentationCameraMode.CinemachineRig,
                CinemachineCameraKey = camEvent.CinemachineCameraKey,
                CameraBlendStyle = PresentationCameraBlendStyle.Cut,
                CameraBlendDuration = 0f,
                CameraFollowTarget = camEvent.CameraFollowTarget,
                CameraFollowSocket = camEvent.CameraFollowSocket,
                CameraLookAtTarget = camEvent.CameraLookAtTarget,
                CameraLookAtSocket = camEvent.CameraLookAtSocket,
                CameraFovDelta = camEvent.CameraFovDelta
            };

            bool ok = staticShotRigController.ActivateCamera(shotCtx, tempEv, sourceIsFirst: true);
            if (ok)
            {
                previewBrain.ManualUpdate(++previewBrainFrame, 0.016f);
                StatusSummary = $"[CM 샷 미리보기] {camEvent.CinemachineCameraKey}";
            }
            else
            {
                ClearStaticShotPreview();
            }
            return ok;
        }

        public void ClearStaticShotPreview()
        {
            if (staticShotRigController != null)
            {
                staticShotRigController.Dispose();
                staticShotRigController = null;
                if (previewBrain != null)
                {
                    previewBrain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
                    previewBrain.ManualUpdate(++previewBrainFrame, 0.016f);
                }
            }
        }

        private void OnPreviewCameraCommand(PresentationCameraPreset preset, Transform atk, Transform def, float distance, float fovDelta)
        {
            if (preset == PresentationCameraPreset.KeepCurrent)
                return;

            if (!hasPreviewCameraOverride)
            {
                Vector3 curMid = (attackerInstance != null && defenderInstance != null)
                    ? (attackerInstance.transform.position + defenderInstance.transform.position) * 0.5f + CameraTargetOffset
                    : stageOrigin + CameraTargetOffset;
                smoothedCamFocus = curMid;
                smoothedCamDist = Mathf.Clamp(OrbitDistance, 2f, 16f);
                smoothedCamFov = 40f;
            }

            activeCameraPreset = preset;
            cameraFocusAttacker = atk != null ? atk : attackerInstance?.transform;
            cameraFocusDefender = def != null ? def : defenderInstance?.transform;

            if (preset == PresentationCameraPreset.Overview)
            {
                cameraTargetDist = Mathf.Clamp(OrbitDistance, 2f, 16f);
                cameraTargetFov = Mathf.Clamp(40f + fovDelta, 18f, 75f);
                hasPreviewCameraOverride = true;
            }
            else if (preset == PresentationCameraPreset.ClashCloseUp)
            {
                cameraTargetDist = distance > 0.1f ? distance : 3.2f;
                cameraTargetFov = Mathf.Clamp(34f + fovDelta, 18f, 75f);
                hasPreviewCameraOverride = true;
            }
            else
            {
                cameraTargetDist = distance > 0.1f ? distance : 3.8f;
                cameraTargetFov = Mathf.Clamp(38f + fovDelta, 18f, 75f);
                hasPreviewCameraOverride = true;
            }
        }

        private void OnPreviewCameraShake(float force)
        {
            shakeMagnitude = Mathf.Clamp(Mathf.Max(shakeMagnitude, force), 0f, 1.5f);
        }

        private void ResetPreviewCameraOverride()
        {
            hasPreviewCameraOverride = false;
            activeCameraPreset = PresentationCameraPreset.Overview;
            shakeMagnitude = 0f;
            if (previewCamera != null)
                previewCamera.fieldOfView = 40f;
        }

        private void TickPreviewCameraEffects(float dt)
        {
            if (shakeMagnitude > 0.001f)
            {
                shakePhase += dt;
                shakeMagnitude = Mathf.MoveTowards(shakeMagnitude, 0f, dt * 3.8f);
            }

            if (!hasPreviewCameraOverride)
                return;

            Vector3 desiredFocus = stageOrigin + CameraTargetOffset;
            if (activeCameraPreset == PresentationCameraPreset.FocusAttacker && cameraFocusAttacker != null)
                desiredFocus = cameraFocusAttacker.position + new Vector3(0f, 1.05f, 0f);
            else if (activeCameraPreset == PresentationCameraPreset.FocusDefender && cameraFocusDefender != null)
                desiredFocus = cameraFocusDefender.position + new Vector3(0f, 1.05f, 0f);
            else if (cameraFocusAttacker != null && cameraFocusDefender != null)
                desiredFocus = (cameraFocusAttacker.position + cameraFocusDefender.position) * 0.5f + new Vector3(0f, 1.0f, 0f);

            float lerpT = 1f - Mathf.Exp(-9f * dt);
            smoothedCamFocus = Vector3.Lerp(smoothedCamFocus, desiredFocus, lerpT);
            smoothedCamDist = Mathf.Lerp(smoothedCamDist, cameraTargetDist, lerpT);
            smoothedCamFov = Mathf.Lerp(smoothedCamFov, cameraTargetFov, lerpT);
        }

        /// <summary>
        /// ScaleMode.ScaleToFit으로 그려진 RenderTexture의 정확한 GUI 사각형을 계산합니다.
        /// </summary>
        public Rect GetDrawnTextureRect(Rect viewRect)
        {
            if (previewRT == null || previewRT.width <= 0 || previewRT.height <= 0 || viewRect.width <= 0f || viewRect.height <= 0f)
                return viewRect;

            float texAspect = (float)previewRT.width / previewRT.height;
            float rectAspect = viewRect.width / viewRect.height;

            if (rectAspect > texAspect)
            {
                float w = viewRect.height * texAspect;
                return new Rect(viewRect.x + (viewRect.width - w) * 0.5f, viewRect.y, w, viewRect.height);
            }
            else
            {
                float h = viewRect.width / texAspect;
                return new Rect(viewRect.x, viewRect.y + (viewRect.height - h) * 0.5f, viewRect.width, h);
            }
        }

        public bool TryWorldToGui(Rect imageRect, Vector3 worldPos, out Vector2 guiPos)
        {
            guiPos = Vector2.zero;
            if (previewCamera == null || imageRect.width <= 1f || imageRect.height <= 1f)
                return false;

            Vector3 vp = previewCamera.WorldToViewportPoint(worldPos);
            if (vp.z <= 0.01f)
                return false;

            guiPos = new Vector2(
                imageRect.x + vp.x * imageRect.width,
                imageRect.y + (1f - vp.y) * imageRect.height);
            return true;
        }

        public bool TryGuiToFloorWorld(Rect imageRect, Vector2 guiPos, out Vector3 worldPos)
        {
            worldPos = stageOrigin;
            if (previewCamera == null || imageRect.width <= 1f || imageRect.height <= 1f)
                return false;

            float vx = (guiPos.x - imageRect.x) / imageRect.width;
            float vy = 1f - ((guiPos.y - imageRect.y) / imageRect.height);
            Ray ray = previewCamera.ViewportPointToRay(new Vector3(vx, vy, 0f));
            Plane floor = new Plane(Vector3.up, stageOrigin);
            if (!floor.Raycast(ray, out float enter) || enter < 0f || enter > 100f)
                return false;

            worldPos = ray.GetPoint(enter);
            return true;
        }

        public void Dispose()
        {
            StopPlayback();
            ClearStaticShotPreview();
            ClearScrubCameraPose();
            if (previewMidpointScratch != null)
            {
                UnityEngine.Object.DestroyImmediate(previewMidpointScratch);
                previewMidpointScratch = null;
            }
            attackerHandle?.AnimationPlayer?.DisposeGraph();
            defenderHandle?.AnimationPlayer?.DisposeGraph();

            if (previewRT != null)
            {
                previewRT.Release();
                UnityEngine.Object.DestroyImmediate(previewRT);
                previewRT = null;
            }

            if (stageRoot != null)
            {
                UnityEngine.Object.DestroyImmediate(stageRoot);
                stageRoot = null;
            }

            attackerInstance = null;
            defenderInstance = null;
            attackerHandle = null;
            defenderHandle = null;
            loadedAttackerPrefab = null;
            loadedDefenderPrefab = null;
        }

        private void RebuildActor(
            ref GameObject instance,
            ref PresentationParticipantHandle handle,
            GameObject prefab,
            Vector3 worldPos,
            Quaternion worldRot,
            CharacterReactionProfileSO reactionProfile,
            string fallbackName)
        {
            handle?.AnimationPlayer?.DisposeGraph();
            if (instance != null)
                UnityEngine.Object.DestroyImmediate(instance);

            if (prefab != null)
            {
                instance = UnityEngine.Object.Instantiate(prefab, worldPos, worldRot, stageRoot.transform);
            }
            else
            {
                instance = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                instance.transform.SetParent(stageRoot.transform, false);
                instance.transform.SetPositionAndRotation(worldPos, worldRot);
                var col = instance.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.DestroyImmediate(col);
            }

            instance.name = fallbackName;
            SetHideFlagsRecursive(instance, HideFlags.HideAndDontSave);

            // Edit Mode의 수동 previewCamera.Render()는 PlayerLoop의 UpdateAllSkinnedMeshes를
            // 거치지 않으므로, SkinnedMeshRenderer가 본 변형을 매 렌더마다 즉시 반영하도록 강제합니다.
            foreach (var smr in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
                smr.forceMatrixRecalculationPerRender = true;
            }

            Animator anim = instance.GetComponentInChildren<Animator>(true);
            CharacterAnimationPlayer player = null;
            if (anim != null)
            {
                player = anim.gameObject.GetComponent<CharacterAnimationPlayer>() ?? anim.gameObject.AddComponent<CharacterAnimationPlayer>();
                player.BindAnimator(anim);
            }

            CharacterPresentationSockets sockets = instance.GetComponentInChildren<CharacterPresentationSockets>(true);
            if (sockets == null)
            {
                sockets = instance.AddComponent<CharacterPresentationSockets>();
                sockets.AutoDiscoverFromHierarchy();
            }

            handle = new PresentationParticipantHandle
            {
                RootObject = instance,
                VisualTransform = instance.transform,
                AnimationPlayer = player,
                Sockets = sockets,
                ReactionProfile = reactionProfile,
                OriginalWorldPosition = worldPos,
                OriginalWorldRotation = worldRot,
                IsPreviewParticipant = true
            };
        }

        private void ResetActorPositions()
        {
            if (attackerInstance != null)
                attackerInstance.transform.SetPositionAndRotation(stageOrigin + new Vector3(-2.6f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f));
            if (defenderInstance != null)
                defenderInstance.transform.SetPositionAndRotation(stageOrigin + new Vector3(2.6f, 0f, 0f), Quaternion.Euler(0f, 270f, 0f));
        }

        private static void SetHideFlagsRecursive(GameObject go, HideFlags flags)
        {
            if (go == null) return;
            go.hideFlags = flags;
            foreach (Transform child in go.transform)
                SetHideFlagsRecursive(child.gameObject, flags);
        }

        public static List<ClashExchangeSnapshot> BuildPresetExchanges(ForcedClashPreviewPreset preset)
        {
            var list = new List<ClashExchangeSnapshot>();
            switch (preset)
            {
                case ForcedClashPreviewPreset.AllyWin_SingleRoll:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, displayDamage: 24));
                    break;
                case ForcedClashPreviewPreset.EnemyWin_SingleRoll:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.SecondWon, hasDamage: true, displayDamage: 19));
                    break;
                case ForcedClashPreviewPreset.Tie_BothClashLose:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.Tie, hasDamage: false));
                    break;
                case ForcedClashPreviewPreset.AllyLoseThenWin_TwoRolls:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.SecondWon, hasDamage: true, displayDamage: 14));
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(1, 1, 1, ClashExchangeOutcome.FirstWon, hasDamage: true, displayDamage: 28));
                    break;
                case ForcedClashPreviewPreset.EnemyLoseThenWin_TwoRolls:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, displayDamage: 16));
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(1, 1, 1, ClashExchangeOutcome.SecondWon, hasDamage: true, displayDamage: 22));
                    break;
                case ForcedClashPreviewPreset.MultiRoll_ThreeExchanges:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.Tie, hasDamage: false));
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(1, 1, 1, ClashExchangeOutcome.SecondWon, hasDamage: true, displayDamage: 12));
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(2, 2, 2, ClashExchangeOutcome.FirstWon, hasDamage: true, isCritical: true, displayDamage: 35));
                    break;
                case ForcedClashPreviewPreset.SameRollReuse_Twice:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, displayDamage: 15));
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(1, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, displayDamage: 18));
                    break;
                case ForcedClashPreviewPreset.DifferentRollIndices_0vs2:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 2, ClashExchangeOutcome.FirstWon, hasDamage: true, displayDamage: 21));
                    break;
                case ForcedClashPreviewPreset.ClashThenTwoOneSided:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, displayDamage: 18));
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(1, 1, 0, ClashExchangeOutcome.OneSidedFirst, hasDamage: true, displayDamage: 14));
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(2, 2, 0, ClashExchangeOutcome.OneSidedFirst, hasDamage: true, isCritical: true, displayDamage: 26));
                    break;
                case ForcedClashPreviewPreset.NonDamageDefenseWin:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: false, wasDefenseResolution: true, displayDamage: 0));
                    break;
                case ForcedClashPreviewPreset.StaggerOnHit:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, triggeredStagger: true, displayDamage: 22));
                    break;
                case ForcedClashPreviewPreset.PartBreakOnHit:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, brokePart: true, displayDamage: 30));
                    break;
                case ForcedClashPreviewPreset.InterruptCancelled:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, displayDamage: 15));
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(1, 1, 1, ClashExchangeOutcome.Cancelled, hasDamage: false, displayDamage: 0));
                    break;
                case ForcedClashPreviewPreset.KillOnFinalHit:
                    list.Add(ClashExchangeSnapshot.CreatePreviewMock(0, 0, 0, ClashExchangeOutcome.FirstWon, hasDamage: true, wasKilled: true, isCritical: true, displayDamage: 99));
                    break;
            }
            return list;
        }
    }
}
#endif
