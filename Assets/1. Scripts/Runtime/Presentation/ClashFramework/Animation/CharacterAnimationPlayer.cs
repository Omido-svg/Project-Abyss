using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// Unity Playables API 기반 독립 캐릭터 애니메이션 플레이어.
    /// - Slot 0: 기존 AnimatorControllerPlayable (Idle/상태 머신 협력 유지)
    /// - Slot 1 & 2: 이중 A/B AnimationClipPlayable (클립 간 / 동일 클립 서로 다른 구간 간 부드러운 크로스페이드)
    /// - 그래프를 매 프레임 재생성하지 않고 수명 주기 동안 안전하게 재사용합니다.
    /// - Manual Time Update를 사용하여 BattlePresentationClock / 히트스톱 / 슬로우 / 에디터 스크럽을 100% 독립 제어합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterAnimationPlayer : MonoBehaviour
    {
        private const int SlotAnimatorController = 0;
        private const int SlotClipA = 1;
        private const int SlotClipB = 2;
        private const int MixerInputCount = 3;

        [SerializeField] private Animator targetAnimator;
        [SerializeField] private bool applyFootIK = false;

        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimatorControllerPlayable controllerPlayable;
        private AnimationClipPlayable slotAPlayable;
        private AnimationClipPlayable slotBPlayable;
        private AnimationPlayableOutput playableOutput;

        private bool hasControllerSlot;
        private bool isGraphBuilt;
        private bool isControllingAnimator;

        private int activeSlot = SlotAnimatorController;
        private int previousSlot = SlotAnimatorController;
        private float blendDuration;
        private float blendElapsed;
        private bool isBlending;

        private AnimationClip activeClip;
        private double activeClipTime;
        private double activeStartTime;
        private double activeEndTime;
        private bool activeLoop;
        private float playbackSpeed = 1f;
        private bool isPaused;
        private bool isHoldingPose;
        private bool holdAtEnd;

        private bool hasSavedAnimatorState;
        private bool savedApplyRootMotion;
        private bool savedFireEvents;
        private bool hasSavedAvatarOverride;
        private Avatar savedHumanoidAvatar;

        // Generic-rig Root Motion tracking (works identically in Play Mode & Edit Mode even when Animator.avatar == null)
        private PresentationRootMotionPolicy activeRootMotionPolicy = PresentationRootMotionPolicy.ExternalMovementOnly;
        private Transform rmTargetTransform;
        private Transform rmMeasureBone;
        private Transform rmCancelBone;
        private bool rmBaselineCaptured;
        private Vector3 rmRefLocalPos;
        private Vector3 rmLastAppliedLocalDeltaXZ;
        private Vector3 rmLastWorldCancelXZ;

        public Animator Animator => targetAnimator != null ? targetAnimator : (targetAnimator = GetComponentInChildren<Animator>(true));
        public bool IsGraphValid => isGraphBuilt && graph.IsValid();
        public bool IsControllingAnimator => isControllingAnimator && IsGraphValid;
        public AnimationClip ActiveClip => activeClip;
        public float CurrentTime => (float)activeClipTime;
        public float PlaybackSpeed => playbackSpeed;
        public bool IsPaused => isPaused;
        public bool IsHoldingPose => isHoldingPose;
        public bool IsClipFinished => !activeLoop && activeClip != null && activeClipTime >= activeEndTime - 0.0005d;
        public PresentationRootMotionPolicy ActiveRootMotionPolicy => activeRootMotionPolicy;
        public bool IsGenericRootMotionActive =>
            isControllingAnimator &&
            activeRootMotionPolicy != PresentationRootMotionPolicy.ExternalMovementOnly &&
            rmTargetTransform != null &&
            rmMeasureBone != null &&
            rmCancelBone != null &&
            (Animator == null || Animator.avatar == null);

        public void BindAnimator(Animator animator)
        {
            if (targetAnimator == animator)
                return;

            DisposeGraph();
            targetAnimator = animator;
        }

        private void OnDisable()
        {
            ReleaseControlImmediate();
        }

        private void OnDestroy()
        {
            DisposeGraph();
        }

        /// <summary>
        /// 그래프를 생성하거나 재사용 준비 상태로 활성화하고 애니메이션 제어권을 획득합니다.
        /// </summary>
        public bool AcquireControl(PresentationRootMotionPolicy rootMotionPolicy = PresentationRootMotionPolicy.ExternalMovementOnly)
        {
            Animator anim = Animator;
            if (anim == null || !anim.gameObject.activeInHierarchy)
                return false;

            if (!EnsureGraph(anim))
                return false;

            if (!hasSavedAnimatorState)
            {
                savedApplyRootMotion = anim.applyRootMotion;
                savedFireEvents = anim.fireEvents;
                hasSavedAnimatorState = true;
            }

            anim.applyRootMotion = rootMotionPolicy == PresentationRootMotionPolicy.UseAnimationRootMotion && anim.avatar != null;
            // 레거시 Animation Event와 새 PresentationEventScheduler의 중복 실행을 차단합니다.
            anim.fireEvents = false;

            if (playableOutput.IsOutputValid() && playableOutput.GetTarget() != anim)
                playableOutput.SetTarget(anim);

            if (Application.isPlaying && !graph.IsPlaying())
                graph.Play();

            isControllingAnimator = true;
            isPaused = false;
            isHoldingPose = false;
            return true;
        }

        /// <summary>
        /// 지정 AnimationClip의 [startTime, endTime] 구간을 독립적으로 재생합니다.
        /// 동일 클립의 다른 구간으로 전환할 때도 A/B 슬롯 교체로 자연스럽게 블렌딩됩니다.
        /// </summary>
        public bool PlayClipSegment(
            AnimationClip clip,
            float startTime,
            float endTime,
            float speed = 1f,
            float blendInSeconds = 0.08f,
            bool loop = false,
            bool holdLastPose = true,
            PresentationRootMotionPolicy rootMotionPolicy = PresentationRootMotionPolicy.ExternalMovementOnly,
            Transform rootMotionTarget = null)
        {
            if (clip == null)
                return false;

            Animator anim = Animator;
            if (anim != null && !clip.isHumanMotion && anim.avatar != null && anim.avatar.isHuman)
            {
                // Generic 본 커브(무기/치마/헤어 포함)가 Humanoid 머슬 솔버에 의해 찌그러지지 않도록
                // Playables 제어 동안만 Humanoid Avatar를 잠시 분리하고 종료 시 원복합니다.
                DisposeGraph();
                savedHumanoidAvatar = anim.avatar;
                hasSavedAvatarOverride = true;
                anim.avatar = null;
            }

            if (!AcquireControl(rootMotionPolicy))
                return false;

            float clipLen = Mathf.Max(0.001f, clip.length);
            double safeStart = Mathf.Clamp(startTime, 0f, clipLen);
            double safeEnd = endTime > safeStart ? Mathf.Min(endTime, clipLen) : clipLen;

            int nextSlot = activeSlot == SlotClipA ? SlotClipB : SlotClipA;
            ConnectClipToSlot(nextSlot, clip, safeStart);

            previousSlot = activeSlot;
            activeSlot = nextSlot;
            activeClip = clip;
            activeStartTime = safeStart;
            activeEndTime = safeEnd;
            activeClipTime = safeStart;
            activeLoop = loop;
            holdAtEnd = holdLastPose;
            playbackSpeed = Mathf.Max(0f, speed);
            isPaused = false;
            isHoldingPose = false;

            activeRootMotionPolicy = rootMotionPolicy;
            ConfigureGenericRootMotion(anim, rootMotionPolicy, rootMotionTarget);

            if (blendInSeconds > 0.001f && previousSlot != activeSlot)
            {
                isBlending = true;
                blendDuration = blendInSeconds;
                blendElapsed = 0f;
                ApplyBlendWeights(0f);
            }
            else
            {
                isBlending = false;
                blendDuration = 0f;
                blendElapsed = 0f;
                SetExclusiveWeight(activeSlot);
            }

            EvaluateGraphImmediate(0f);
            CaptureGenericRootMotionBaseline();
            return true;
        }

        public bool PlayClipFromFrame(
            AnimationClip clip,
            int startFrame,
            int endFrame,
            float speed = 1f,
            float blendInSeconds = 0.08f,
            bool loop = false,
            bool holdLastPose = true,
            PresentationRootMotionPolicy rootMotionPolicy = PresentationRootMotionPolicy.ExternalMovementOnly,
            Transform rootMotionTarget = null)
        {
            if (clip == null)
                return false;

            float fps = clip.frameRate > 0.01f ? clip.frameRate : 30f;
            float startSec = Mathf.Max(0, startFrame) / fps;
            float endSec = endFrame > startFrame ? endFrame / fps : clip.length;
            return PlayClipSegment(clip, startSec, endSec, speed, blendInSeconds, loop, holdLastPose, rootMotionPolicy, rootMotionTarget);
        }

        /// <summary>
        /// 에디터 스크럽 등에서 외부 위치가 리셋되었을 때 Generic Root Motion 누적 델타를 기준점 기준으로 초기화합니다.
        /// </summary>
        public void ResetGenericRootMotionDelta()
        {
            rmLastAppliedLocalDeltaXZ = Vector3.zero;
            rmLastWorldCancelXZ = Vector3.zero;
        }

        /// <summary>
        /// 특정 시간(초)으로 즉시 이동하여 포즈를 평가합니다. (에디터 스크럽 및 구간 점프용)
        /// </summary>
        public void SeekTime(float timeSeconds)
        {
            if (!IsGraphValid || activeClip == null || activeSlot == SlotAnimatorController)
                return;

            double clamped = Math.Max(0d, Math.Min(timeSeconds, activeClip.length));
            activeClipTime = clamped;
            ref AnimationClipPlayable p = ref GetClipPlayableRef(activeSlot);
            if (p.IsValid())
            {
                p.SetTime(clamped);
                p.SetTime(clamped);
            }

            EvaluateGraphImmediate(0f);
            ApplyGenericRootMotionStep();
        }

        public void SeekFrame(int frame)
        {
            if (activeClip == null) return;
            float fps = activeClip.frameRate > 0.01f ? activeClip.frameRate : 30f;
            SeekTime(Mathf.Max(0, frame) / fps);
        }

        public void SetPlaybackSpeed(float speed)
        {
            playbackSpeed = Mathf.Max(0f, speed);
        }

        public void SetPaused(bool paused)
        {
            isPaused = paused;
        }

        public void SetHoldPose(bool hold)
        {
            isHoldingPose = hold;
        }

        /// <summary>
        /// 외부 PresentationClock으로부터 전달된 deltaTime만큼 애니메이션과 블렌드를 정확히 전진합니다.
        /// maxTimeClamp를 지정하면(예: HitFrame 직전 안전 한계) 해당 시간을 절대 초과하지 않습니다.
        /// </summary>
        public float Advance(float deltaTime, float maxTimeClamp = -1f)
        {
            if (!IsGraphValid || !isControllingAnimator)
                return (float)activeClipTime;

            float safeDt = Mathf.Max(0f, deltaTime);

            // Update blend transition even when holding pose
            if (isBlending)
            {
                blendElapsed += safeDt;
                float t = blendDuration > 0.0001f ? Mathf.Clamp01(blendElapsed / blendDuration) : 1f;
                ApplyBlendWeights(t);
                if (t >= 1f)
                {
                    isBlending = false;
                    if (previousSlot == SlotClipA || previousSlot == SlotClipB)
                        DisconnectClipSlot(previousSlot);
                }
            }

            if (activeSlot == SlotAnimatorController)
            {
                EvaluateGraphImmediate(safeDt);
                return (float)activeClipTime;
            }

            if (!isPaused && !isHoldingPose && activeClip != null)
            {
                double nextTime = activeClipTime + safeDt * playbackSpeed;

                if (maxTimeClamp >= 0f && nextTime > maxTimeClamp)
                {
                    nextTime = maxTimeClamp;
                }

                if (nextTime >= activeEndTime)
                {
                    if (activeLoop)
                    {
                        double span = Math.Max(0.001d, activeEndTime - activeStartTime);
                        nextTime = activeStartTime + ((nextTime - activeStartTime) % span);
                    }
                    else
                    {
                        nextTime = activeEndTime;
                        if (holdAtEnd)
                            isHoldingPose = true;
                    }
                }

                activeClipTime = nextTime;
                ref AnimationClipPlayable p = ref GetClipPlayableRef(activeSlot);
                if (p.IsValid())
                    p.SetTime(activeClipTime);
            }

            EvaluateGraphImmediate(0f);
            ApplyGenericRootMotionStep();
            return (float)activeClipTime;
        }

        private void LateUpdate()
        {
            // Play Mode에서 Unity Director가 Update 이후 그래프를 재평가한 뒤에도 루트 본 이중 이동이 없도록 수평 오프셋을 상쇄합니다.
            if (Application.isPlaying && IsGenericRootMotionActive && rmBaselineCaptured && rmLastWorldCancelXZ.sqrMagnitude > 1e-8f)
            {
                rmCancelBone.position -= rmLastWorldCancelXZ;
            }
        }

        /// <summary>
        /// 기존 AnimatorController(Idle/상태 머신)로 부드럽게 블렌드 복귀합니다.
        /// </summary>
        public void BlendBackToAnimatorController(float blendOutSeconds = 0.12f)
        {
            if (!IsGraphValid || !hasControllerSlot)
            {
                ReleaseControlImmediate();
                return;
            }

            if (activeSlot == SlotAnimatorController)
                return;

            previousSlot = activeSlot;
            activeSlot = SlotAnimatorController;
            activeClip = null;
            isHoldingPose = false;
            isPaused = false;

            if (blendOutSeconds > 0.001f)
            {
                isBlending = true;
                blendDuration = blendOutSeconds;
                blendElapsed = 0f;
                ApplyBlendWeights(0f);
            }
            else
            {
                isBlending = false;
                SetExclusiveWeight(SlotAnimatorController);
                DisconnectClipSlot(SlotClipA);
                DisconnectClipSlot(SlotClipB);
            }

            EvaluateGraphImmediate(0f);
        }

        /// <summary>
        /// 그래프를 파괴하지 않고 제어권만 즉시 반환하여 기존 AnimatorController가 정상 동작하게 합니다.
        /// </summary>
        public void ReleaseControlImmediate()
        {
            isControllingAnimator = false;
            isBlending = false;
            isPaused = false;
            isHoldingPose = false;
            activeClip = null;
            activeSlot = SlotAnimatorController;
            previousSlot = SlotAnimatorController;
            ClearGenericRootMotionState();

            if (IsGraphValid)
            {
                DisconnectClipSlot(SlotClipA);
                DisconnectClipSlot(SlotClipB);
                if (hasControllerSlot)
                {
                    SetExclusiveWeight(SlotAnimatorController);
                }
                graph.Stop();
                if (playableOutput.IsOutputValid())
                    playableOutput.SetTarget(null);
            }

            RestoreAnimatorState();
        }

        /// <summary>
        /// PlayableGraph를 완전히 파괴하고 모든 네이티브 리소스를 해제합니다.
        /// </summary>
        public void DisposeGraph()
        {
            ReleaseControlImmediate();

            if (graph.IsValid())
                graph.Destroy();

            isGraphBuilt = false;
            hasControllerSlot = false;
            slotAPlayable = default;
            slotBPlayable = default;
            controllerPlayable = default;
            mixer = default;
            playableOutput = default;
        }

        private bool EnsureGraph(Animator anim)
        {
            if (isGraphBuilt && graph.IsValid())
            {
                if (playableOutput.IsOutputValid())
                {
                    Animator currentTarget = playableOutput.GetTarget();
                    if (currentTarget == anim || currentTarget == null)
                    {
                        if (currentTarget == null)
                            playableOutput.SetTarget(anim);
                        return true;
                    }
                }
                DisposeGraph();
            }

            graph = PlayableGraph.Create($"{anim.gameObject.name}_ClashPlayables");
            graph.SetTimeUpdateMode(Application.isPlaying ? DirectorUpdateMode.UnscaledGameTime : DirectorUpdateMode.Manual);

            mixer = AnimationMixerPlayable.Create(graph, MixerInputCount);

            hasControllerSlot = anim.runtimeAnimatorController != null;
            if (hasControllerSlot)
            {
                controllerPlayable = AnimatorControllerPlayable.Create(graph, anim.runtimeAnimatorController);
                graph.Connect(controllerPlayable, 0, mixer, SlotAnimatorController);
                mixer.SetInputWeight(SlotAnimatorController, 1f);
            }

            playableOutput = AnimationPlayableOutput.Create(graph, "ClashAnimationOutput", anim);
            playableOutput.SetSourcePlayable(mixer);

            if (Application.isPlaying)
                graph.Play();

            activeSlot = SlotAnimatorController;
            previousSlot = SlotAnimatorController;
            isGraphBuilt = true;
            return true;
        }

        private void ConnectClipToSlot(int slot, AnimationClip clip, double startTime)
        {
            DisconnectClipSlot(slot);

            AnimationClipPlayable clipPlayable = AnimationClipPlayable.Create(graph, clip);
            clipPlayable.SetApplyFootIK(applyFootIK);
            clipPlayable.SetApplyPlayableIK(false);
            clipPlayable.SetSpeed(0d); // Manual time stepping via SetTime()
            clipPlayable.SetTime(startTime);
            clipPlayable.SetTime(startTime);

            graph.Connect(clipPlayable, 0, mixer, slot);

            if (slot == SlotClipA) slotAPlayable = clipPlayable;
            else if (slot == SlotClipB) slotBPlayable = clipPlayable;
        }

        private void DisconnectClipSlot(int slot)
        {
            if (!IsGraphValid) return;

            if (mixer.GetInput(slot).IsValid())
                graph.Disconnect(mixer, slot);

            if (slot == SlotClipA && slotAPlayable.IsValid())
            {
                slotAPlayable.Destroy();
                slotAPlayable = default;
            }
            else if (slot == SlotClipB && slotBPlayable.IsValid())
            {
                slotBPlayable.Destroy();
                slotBPlayable = default;
            }

            mixer.SetInputWeight(slot, 0f);
        }

        private ref AnimationClipPlayable GetClipPlayableRef(int slot)
        {
            if (slot == SlotClipA) return ref slotAPlayable;
            return ref slotBPlayable;
        }

        private void SetExclusiveWeight(int targetSlot)
        {
            for (int i = 0; i < MixerInputCount; i++)
                mixer.SetInputWeight(i, i == targetSlot ? 1f : 0f);
        }

        private void ApplyBlendWeights(float normalizedT)
        {
            float w = Mathf.Clamp01(normalizedT);
            for (int i = 0; i < MixerInputCount; i++)
            {
                if (i == activeSlot) mixer.SetInputWeight(i, w);
                else if (i == previousSlot) mixer.SetInputWeight(i, 1f - w);
                else mixer.SetInputWeight(i, 0f);
            }
        }

        private void EvaluateGraphImmediate(float deltaTime)
        {
            if (!IsGraphValid) return;
            if (Application.isPlaying)
            {
                if (!graph.IsPlaying())
                    graph.Play();
                // UnscaledGameTime 모드에서는 Unity Director가 프레임 끝(렌더링 직전)에 자동 평가합니다.
                // 즉시 본 포즈가 필요한 호출을 위해 deltaTime=0으로 1회 동기 평가만 수행합니다.
                graph.Evaluate(0f);
            }
            else
            {
                graph.Evaluate(deltaTime);
            }
        }

        private void RestoreAnimatorState()
        {
            if (hasSavedAvatarOverride)
            {
                hasSavedAvatarOverride = false;
                if (targetAnimator != null)
                    targetAnimator.avatar = savedHumanoidAvatar;
                savedHumanoidAvatar = null;
            }

            if (!hasSavedAnimatorState) return;
            hasSavedAnimatorState = false;

            if (targetAnimator != null)
            {
                targetAnimator.applyRootMotion = savedApplyRootMotion;
                targetAnimator.fireEvents = savedFireEvents;
                if (targetAnimator.isActiveAndEnabled && targetAnimator.runtimeAnimatorController != null)
                    targetAnimator.Update(0f);
            }
        }

        private void ConfigureGenericRootMotion(Animator anim, PresentationRootMotionPolicy policy, Transform targetOverride)
        {
            ClearGenericRootMotionState();
            activeRootMotionPolicy = policy;

            if (policy == PresentationRootMotionPolicy.ExternalMovementOnly || anim == null || anim.avatar != null)
                return;

            rmTargetTransform = targetOverride != null ? targetOverride : anim.transform;
            ResolveGenericRootBones(anim.transform, out rmMeasureBone, out rmCancelBone);
        }

        private void CaptureGenericRootMotionBaseline()
        {
            if (!IsGenericRootMotionActive)
                return;

            rmRefLocalPos = rmTargetTransform.InverseTransformPoint(rmMeasureBone.position);
            rmLastAppliedLocalDeltaXZ = Vector3.zero;
            rmLastWorldCancelXZ = Vector3.zero;
            rmBaselineCaptured = true;
        }

        private void ApplyGenericRootMotionStep()
        {
            if (!IsGenericRootMotionActive || !rmBaselineCaptured)
                return;

            Vector3 curLocal = rmTargetTransform.InverseTransformPoint(rmMeasureBone.position);
            Vector3 deltaXZ = new Vector3(curLocal.x - rmRefLocalPos.x, 0f, curLocal.z - rmRefLocalPos.z);

            if (deltaXZ.sqrMagnitude < 1e-8f && rmLastAppliedLocalDeltaXZ.sqrMagnitude < 1e-8f)
                return;

            Vector3 stepLocalXZ = deltaXZ - rmLastAppliedLocalDeltaXZ;
            Vector3 stepWorldXZ = rmTargetTransform.TransformVector(stepLocalXZ);
            stepWorldXZ.y = 0f;
            rmTargetTransform.position += stepWorldXZ;

            Vector3 totalWorldCancel = rmTargetTransform.TransformVector(deltaXZ);
            totalWorldCancel.y = 0f;
            rmCancelBone.position -= totalWorldCancel;

            rmLastAppliedLocalDeltaXZ = deltaXZ;
            rmLastWorldCancelXZ = totalWorldCancel;
        }

        private void ClearGenericRootMotionState()
        {
            activeRootMotionPolicy = PresentationRootMotionPolicy.ExternalMovementOnly;
            rmTargetTransform = null;
            rmMeasureBone = null;
            rmCancelBone = null;
            rmBaselineCaptured = false;
            rmRefLocalPos = Vector3.zero;
            rmLastAppliedLocalDeltaXZ = Vector3.zero;
            rmLastWorldCancelXZ = Vector3.zero;
        }

        private static void ResolveGenericRootBones(Transform animRoot, out Transform measureBone, out Transform cancelBone)
        {
            measureBone = null;
            cancelBone = null;
            if (animRoot == null) return;

            Transform ctrlRoot = null;
            Transform hips = null;
            Transform[] children = animRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                Transform t = children[i];
                if (t == null || t == animRoot) continue;
                string n = t.name;
                if (ctrlRoot == null && (string.Equals(n, "CTRL_Root", StringComparison.OrdinalIgnoreCase) || string.Equals(n, "Root", StringComparison.OrdinalIgnoreCase)))
                    ctrlRoot = t;
                if (hips == null && n.IndexOf("Hips", StringComparison.OrdinalIgnoreCase) >= 0)
                    hips = t;
                if (ctrlRoot != null && hips != null)
                    break;
            }

            // Hips는 CTRL_Root의 자식이므로 Hips 월드 위치로 CTRL_Root + Hips 이동을 모두 포착하고,
            // 상쇄(Cancel)는 상위 CTRL_Root(없으면 Hips)에 적용해 스켈레톤 일체감을 유지합니다.
            measureBone = hips != null ? hips : ctrlRoot;
            cancelBone = ctrlRoot != null ? ctrlRoot : hips;
        }
    }
}
