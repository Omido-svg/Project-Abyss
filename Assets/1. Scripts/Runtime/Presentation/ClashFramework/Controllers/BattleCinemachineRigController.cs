using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 스킬 전용 Cinemachine 3 Camera Rig(SkillCutsceneCameraRig) 런타임 & 에디터 프리뷰 공용 컨트롤러.
    /// - 스킬 프리팹 내부의 CinemachineCamera(위치·각도·Dutch·Dolly·Composer·Noise·Animator 등)를 100% 그대로 실행합니다.
    /// - 전투 좌표계(공격자↔피격자 기준)에 맞춰 Rig를 자동 정렬하고, 동적 Follow/LookAt(공격자/피격자/중앙/소켓) 바인딩을 지원합니다.
    /// - 에디터 프리뷰에서는 전용 OutputChannels(예: Channel15)와 Preview CinemachineBrain에 격리 연결하여 씬 카메라를 오염시키지 않습니다.
    /// </summary>
    public sealed partial class BattleCinemachineRigController : IDisposable
    {
        public const string ReturnOverviewKey = "__ReturnOverview__";

        private readonly Dictionary<SkillCutsceneCameraRig, SkillCutsceneCameraRig> spawnedRigs = new();
        private readonly Dictionary<CinemachineCamera, float> baseFovCache = new();
        private readonly Dictionary<CinemachineCamera, Vector3> baseLocalPosCache = new();
        private readonly Dictionary<CinemachineCamera, Transform> savedFollowCache = new();
        private readonly Dictionary<CinemachineCamera, Transform> savedLookAtCache = new();

        private SkillCutsceneCameraRig activeRig;
        private SkillPresentationSO activeRigSkill;
        private bool activeRigSourceIsFirst = true;
        private GameObject midpointHelper;
        private GameObject attackerTargetHelper;
        private GameObject defenderTargetHelper;

        private BattlePresentationContext boundContext;

        public SkillCutsceneCameraRig ActiveRig => activeRig;
        public bool HasActiveRigCamera { get; private set; }

        public void BindContext(BattlePresentationContext context)
        {
            boundContext = context;
        }

        public bool ActivateCamera(
            BattlePresentationContext ctx,
            PresentationEventData ev,
            bool sourceIsFirst)
        {
            if (ctx == null || ev == null)
                return false;

            boundContext = ctx;

            if (ev.Shot != null) return BeginShot(ctx,ev,sourceIsFirst);
            // 명시적 복귀 키
            if (string.Equals(ev.CinemachineCameraKey, ReturnOverviewKey, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(ev.CinemachineCameraKey))
            {
                RestoreOverview(ev.CameraBlendStyle, ev.CameraBlendDuration, ev.CameraBlendCustomCurve);
                return true;
            }

            PresentationParticipantHandle owner = ctx.GetActor(sourceIsFirst);
            SkillPresentationSO skill = owner?.SkillPresentation;
            if (skill == null || skill.CameraRigPrefab == null)
            {
                // 상대 스킬 쪽에 Rig가 연결되어 있으면 폴백 탐색
                PresentationParticipantHandle opp = ctx.GetOpponent(sourceIsFirst);
                if (opp?.SkillPresentation?.CameraRigPrefab != null)
                {
                    skill = opp.SkillPresentation;
                }
                else
                {
                    return false;
                }
            }

            SkillCutsceneCameraRig rig = EnsureRigInstance(ctx, skill);
            if (rig == null)
                return false;

            // 기존에 다른 Rig가 켜져 있었다면 우선순위를 내려 충돌 방지
            if (activeRig != null && activeRig != rig)
            {
                activeRig.RestoreOverview();
            }

            activeRig = rig;
            activeRigSkill = skill;
            activeRigSourceIsFirst = sourceIsFirst;

            UpdateHelperTransforms(ctx, sourceIsFirst);
            AlignRigToCombatFrame(rig, ctx, skill.CameraRigAnchor, sourceIsFirst);

            CinemachineCamera targetCam = rig.GetCamera(ev.CinemachineCameraKey);
            if (targetCam == null)
                return false;

            // Follow / LookAt 동적 바인딩
            ApplyTargetBinding(targetCam, ctx, ev, sourceIsFirst);

            // FOV Delta 적용 (0이면 Rig 카메라에 제작자가 설정한 Lens.FieldOfView 원본 그대로 유지)
            if (!baseFovCache.ContainsKey(targetCam))
                baseFovCache[targetCam] = targetCam.Lens.FieldOfView;

            var lens = targetCam.Lens;
            lens.FieldOfView = Mathf.Clamp(baseFovCache[targetCam] + ev.CameraFovDelta, 12f, 100f);
            targetCam.Lens = lens;

            // 카메라에 Animator가 붙어 있으면 처음부터 재생 (카메라 패닝/줌 애니메이션 클립 지원)
            Animator camAnim = targetCam.GetComponent<Animator>();
            if (camAnim != null && camAnim.runtimeAnimatorController != null)
            {
                camAnim.Rebind();
                camAnim.Update(0f);
            }

            // Keep authored composers, evaluate their pose once on the presentation clock.
            // Rigs with other modules retain native Brain evaluation and extensions.
            bool standard=true;
            foreach(var component in targetCam.GetComponents<Component>())
                if(component is not Transform && component is not CinemachineCamera && component is not CinemachineRotationComposer)
                    standard=false;
            if(standard && BeginShot(ctx,ev,sourceIsFirst,targetCam))return true;
            LowerShot();
            targetCam.OutputChannel=ctx.OverrideOutputChannel!=0?ctx.OverrideOutputChannel:OutputChannels.Default;
            CinemachineBlendDefinition.Styles cmStyle = ToCinemachineBlendStyle(ev.CameraBlendStyle);
            bool ok = rig.Activate(ev.CinemachineCameraKey, cmStyle, Mathf.Max(0f, ev.CameraBlendDuration), ev.CameraBlendCustomCurve);
            HasActiveRigCamera = ok;
            return ok;
        }

        public void RestoreOverview(
            PresentationCameraBlendStyle blendStyle = PresentationCameraBlendStyle.EaseOut,
            float duration = 0.22f,
            AnimationCurve customCurve = null)
        {
            if(BeginReturn(blendStyle,duration,customCurve))return;
            HasActiveRigCamera = false;
            if (liveCamera && shotBrain)
                shotBrain.DefaultBlend = new CinemachineBlendDefinition(ToCinemachineBlendStyle(blendStyle),duration) { CustomCurve = customCurve };
            LowerShot();
            if (activeRig == null)
                return;

            CinemachineBrain brain = activeRig.Brain;
            if (brain != null)
            {
                var def = new CinemachineBlendDefinition(ToCinemachineBlendStyle(blendStyle), Mathf.Max(0f, duration));
                brain.DefaultBlend = def;
            }

            // 모든 Rig 카메라 Priority를 낮춰 기존 Battle Overview(또는 Editor Preview Orbit CM)로 자연스럽게 블렌드 복귀
            foreach (var kv in spawnedRigs)
            {
                if (kv.Value == null) continue;
                var cams = kv.Value.GetComponentsInChildren<CinemachineCamera>(true);
                for (int i = 0; i < cams.Length; i++)
                {
                    if (cams[i] != null)
                        cams[i].Priority = -10;
                }
            }
        }

        public void Tick(float deltaTime)
        {
            if (boundContext == null)
                return;

            if (activeRig != null && HasActiveRigCamera)
            {
                UpdateHelperTransforms(boundContext, activeRigSourceIsFirst);
                if (activeRigSkill != null)
                    AlignRigToCombatFrame(activeRig, boundContext, activeRigSkill.CameraRigAnchor, activeRigSourceIsFirst);

                // Edit Mode 프리뷰에서는 카메라 Animator도 수동 스텝
                if (!Application.isPlaying && deltaTime > 0f)
                {
                    var anims = activeRig.GetComponentsInChildren<Animator>(true);
                    for (int i = 0; i < anims.Length; i++)
                    {
                        if (anims[i] != null && anims[i].runtimeAnimatorController != null)
                            anims[i].Update(deltaTime);
                    }
                }
            }
            EvaluateShot(deltaTime);
        }

        public void Dispose()
        {
            HasActiveRigCamera = false;

            foreach (var kv in spawnedRigs)
            {
                SkillCutsceneCameraRig rig = kv.Value;
                if (rig == null) continue;
                rig.RestoreOverview();
                rig.RestoreOriginalBlend();
                DestroyObjectSafe(rig.gameObject);
            }
            spawnedRigs.Clear();
            ReleaseShots();
            baseFovCache.Clear();
            baseLocalPosCache.Clear();
            savedFollowCache.Clear();
            savedLookAtCache.Clear();
            activeRig = null;
            activeRigSkill = null;

            DestroyObjectSafe(midpointHelper);
            DestroyObjectSafe(attackerTargetHelper);
            DestroyObjectSafe(defenderTargetHelper);
            midpointHelper = null;
            attackerTargetHelper = null;
            defenderTargetHelper = null;
            boundContext = null;
        }

        private SkillCutsceneCameraRig EnsureRigInstance(BattlePresentationContext ctx, SkillPresentationSO skill)
        {
            SkillCutsceneCameraRig prefab = skill.CameraRigPrefab;
            if (prefab == null)
                return null;

            if (spawnedRigs.TryGetValue(prefab, out SkillCutsceneCameraRig existing) && existing != null)
                return existing;

            SkillCutsceneCameraRig instance = UnityEngine.Object.Instantiate(prefab);
            instance.name = $"[ClashCMRig]_{prefab.name}";

            if (ctx.IsPreviewMode || !Application.isPlaying)
                SetHideFlagsRecursive(instance.gameObject, HideFlags.HideAndDontSave);

            if (ctx.OverrideCinemachineBrain != null)
                instance.ConfigureBrain(ctx.OverrideCinemachineBrain);

            instance.Rebuild();

            // 에디터 프리뷰 격리 채널 또는 런타임 기본 채널 명시 적용
            var cams = instance.GetComponentsInChildren<CinemachineCamera>(true);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] == null) continue;
                if (!baseLocalPosCache.ContainsKey(cams[i]))
                    baseLocalPosCache[cams[i]] = cams[i].transform.localPosition;

                if (ctx.OverrideOutputChannel != 0)
                    cams[i].OutputChannel = ctx.OverrideOutputChannel;
                else if (!ctx.IsPreviewMode)
                    cams[i].OutputChannel = OutputChannels.Default;
            }

            spawnedRigs[prefab] = instance;
            return instance;
        }

        private void EnsureHelperTransforms(BattlePresentationContext ctx)
        {
            HideFlags flags = (ctx.IsPreviewMode || !Application.isPlaying) ? HideFlags.HideAndDontSave : HideFlags.DontSave;
            if (midpointHelper == null)
            {
                midpointHelper = new GameObject("[ClashCM_Midpoint]");
                midpointHelper.hideFlags = flags;
            }
            if (attackerTargetHelper == null)
            {
                attackerTargetHelper = new GameObject("[ClashCM_AttackerFocus]");
                attackerTargetHelper.hideFlags = flags;
            }
            if (defenderTargetHelper == null)
            {
                defenderTargetHelper = new GameObject("[ClashCM_DefenderFocus]");
                defenderTargetHelper.hideFlags = flags;
            }
        }

        private void UpdateHelperTransforms(BattlePresentationContext ctx, bool sourceIsFirst)
        {
            EnsureHelperTransforms(ctx);

            PresentationParticipantHandle atkHandle = ctx.GetActor(sourceIsFirst);
            PresentationParticipantHandle defHandle = ctx.GetOpponent(sourceIsFirst);
            Transform atkT = atkHandle?.EffectiveTransform;
            Transform defT = defHandle?.EffectiveTransform;

            Vector3 pAtk = atkT != null ? atkT.position : Vector3.zero;
            Vector3 pDef = defT != null ? defT.position : (pAtk + Vector3.right * 2f);
            float scaleAtk = BattlePresentationContext.ResolveActorVisualScale(atkHandle);
            float scaleDef = defHandle != null ? BattlePresentationContext.ResolveActorVisualScale(defHandle) : scaleAtk;
            float chestAtk = 0.64f * scaleAtk;
            float chestDef = 0.64f * scaleDef;

            attackerTargetHelper.transform.SetPositionAndRotation(pAtk + Vector3.up * chestAtk, Quaternion.identity);
            defenderTargetHelper.transform.SetPositionAndRotation(pDef + Vector3.up * chestDef, Quaternion.identity);
            midpointHelper.transform.SetPositionAndRotation((pAtk + pDef) * 0.5f + Vector3.up * ((chestAtk + chestDef) * 0.5f), Quaternion.identity);
        }

        private void AlignRigToCombatFrame(
            SkillCutsceneCameraRig rig,
            BattlePresentationContext ctx,
            PresentationCameraRigAnchor anchorMode,
            bool sourceIsFirst)
        {
            if (rig == null)
                return;

            PresentationParticipantHandle atkHandle = ctx.GetActor(sourceIsFirst);
            PresentationParticipantHandle defHandle = ctx.GetOpponent(sourceIsFirst);
            float visualScale = BattlePresentationContext.ResolveActorVisualScale(atkHandle);

            // 캐릭터 실제 스케일(에디터 1.0x vs 인게임 2.0x)에 맞춰 자식 카메라 로컬 오프셋을 비례 스케일링
            // (RigRoot.localScale은 1.0 유지 → Cinemachine 비균일 스케일 왜곡 0%)
            ApplyRigScale(rig, visualScale);

            if (anchorMode == PresentationCameraRigAnchor.WorldOrigin)
            {
                Vector3 worldBase = ctx.IsPreviewMode ? ctx.PreviewStageOrigin : Vector3.zero;
                rig.RigRoot.SetPositionAndRotation(worldBase, Quaternion.identity);
                return;
            }

            Transform atkT = atkHandle?.EffectiveTransform;
            Transform defT = defHandle?.EffectiveTransform;
            if (atkT == null && defT == null)
                return;

            Vector3 pAtk = atkT != null ? atkT.position : defT.position;
            Vector3 pDef = defT != null ? defT.position : (pAtk + (atkT != null ? atkT.forward : Vector3.right) * 2f);

            // 실제 전투 축(공격자 → 피격자, 단독 버프는 공격자 정면)을 에디터 기준 +X 축과 1:1 정렬!
            // 검증: 에디터 프리뷰(attackAxis == +X)에서는 Cross(+X, +Y) == +Z → LookRotation(+Z, +Y) == Quaternion.identity.
            // 인게임(대각선 51.65° 또는 임의의 적 슬롯·적 반격 방향)에서도 에디터와 100% 동일한 구도를 재현합니다.
            Vector3 attackAxis;
            if (anchorMode == PresentationCameraRigAnchor.AttackerRoot && (defT == null || Vector3.SqrMagnitude(pDef - pAtk) < 0.01f))
            {
                attackAxis = atkT != null ? atkT.forward : Vector3.right;
            }
            else
            {
                attackAxis = pDef - pAtk;
                if (attackAxis.sqrMagnitude < 0.0001f && atkT != null)
                    attackAxis = atkT.forward;
            }
            attackAxis.y = 0f;
            if (attackAxis.sqrMagnitude < 0.0001f)
                attackAxis = Vector3.right;
            attackAxis.Normalize();

            Vector3 rigForwardZ = Vector3.Cross(attackAxis, Vector3.up).normalized;
            Quaternion combatBasisRot = Quaternion.LookRotation(rigForwardZ, Vector3.up);

            Vector3 pos = anchorMode switch
            {
                PresentationCameraRigAnchor.AttackerRoot => pAtk,
                PresentationCameraRigAnchor.DefenderRoot => pDef,
                _ => new Vector3((pAtk.x + pDef.x) * 0.5f, Mathf.Min(pAtk.y, pDef.y), (pAtk.z + pDef.z) * 0.5f)
            };

            rig.RigRoot.SetPositionAndRotation(pos, combatBasisRot);
        }

        private void ApplyRigScale(SkillCutsceneCameraRig rig, float scale)
        {
            if (rig == null) return;
            float safeScale = Mathf.Clamp(scale, 0.25f, 5f);
            rig.RigRoot.localScale = Vector3.one;
            var cams = rig.GetComponentsInChildren<CinemachineCamera>(true);
            for (int i = 0; i < cams.Length; i++)
            {
                CinemachineCamera cam = cams[i];
                if (cam == null) continue;
                if (!baseLocalPosCache.TryGetValue(cam, out Vector3 basePos))
                {
                    basePos = cam.transform.localPosition;
                    baseLocalPosCache[cam] = basePos;
                }
                cam.transform.localPosition = basePos * safeScale;
            }
        }

        private void ApplyTargetBinding(
            CinemachineCamera cam,
            BattlePresentationContext ctx,
            PresentationEventData ev,
            bool sourceIsFirst)
        {
            if (!savedFollowCache.ContainsKey(cam))
                savedFollowCache[cam] = cam.Follow;
            if (!savedLookAtCache.ContainsKey(cam))
                savedLookAtCache[cam] = cam.LookAt;

            cam.Follow = ResolveBindingTransform(
                ev.CameraFollowTarget,
                ev.CameraFollowSocket,
                savedFollowCache[cam],
                ctx,
                sourceIsFirst);

            cam.LookAt = ResolveBindingTransform(
                ev.CameraLookAtTarget,
                ev.CameraLookAtSocket,
                savedLookAtCache[cam],
                ctx,
                sourceIsFirst);
        }

        private Transform ResolveBindingTransform(
            PresentationCameraTargetBinding binding,
            PresentationSocketType socket,
            Transform rigDefault,
            BattlePresentationContext ctx,
            bool sourceIsFirst)
        {
            switch (binding)
            {
                case PresentationCameraTargetBinding.KeepRigDefault:
                    return rigDefault;
                case PresentationCameraTargetBinding.None:
                    return null;
                case PresentationCameraTargetBinding.Attacker:
                    return attackerTargetHelper != null ? attackerTargetHelper.transform : ctx.GetActor(sourceIsFirst)?.EffectiveTransform;
                case PresentationCameraTargetBinding.Defender:
                    return defenderTargetHelper != null ? defenderTargetHelper.transform : ctx.GetOpponent(sourceIsFirst)?.EffectiveTransform;
                case PresentationCameraTargetBinding.Midpoint:
                    return midpointHelper != null ? midpointHelper.transform : ctx.GetActor(sourceIsFirst)?.EffectiveTransform;
                case PresentationCameraTargetBinding.AttackerSocket:
                    return ResolveSocketTransform(ctx.GetActor(sourceIsFirst), socket, attackerTargetHelper?.transform);
                case PresentationCameraTargetBinding.DefenderSocket:
                    return ResolveSocketTransform(ctx.GetOpponent(sourceIsFirst), socket, defenderTargetHelper?.transform);
                default:
                    return rigDefault;
            }
        }

        private static Transform ResolveSocketTransform(
            PresentationParticipantHandle handle,
            PresentationSocketType socket,
            Transform fallback)
        {
            if (handle?.Sockets != null &&
                handle.Sockets.TryGetSocket(socket, null, out Transform socketT, out _) &&
                socketT != null)
            {
                return socketT;
            }
            return fallback != null ? fallback : handle?.EffectiveTransform;
        }

        public static CinemachineBlendDefinition.Styles ToCinemachineBlendStyle(PresentationCameraBlendStyle style)
        {
            return style switch
            {
                PresentationCameraBlendStyle.Cut => CinemachineBlendDefinition.Styles.Cut,
                PresentationCameraBlendStyle.EaseIn => CinemachineBlendDefinition.Styles.EaseIn,
                PresentationCameraBlendStyle.EaseOut => CinemachineBlendDefinition.Styles.EaseOut,
                PresentationCameraBlendStyle.HardIn => CinemachineBlendDefinition.Styles.HardIn,
                PresentationCameraBlendStyle.HardOut => CinemachineBlendDefinition.Styles.HardOut,
                PresentationCameraBlendStyle.Linear => CinemachineBlendDefinition.Styles.Linear,
                PresentationCameraBlendStyle.Custom => CinemachineBlendDefinition.Styles.Custom,
                _ => CinemachineBlendDefinition.Styles.EaseInOut
            };
        }

        private static void SetHideFlagsRecursive(GameObject go, HideFlags flags)
        {
            if (go == null) return;
            go.hideFlags = flags;
            foreach (Transform child in go.transform)
                SetHideFlagsRecursive(child.gameObject, flags);
        }

        private static void DestroyObjectSafe(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go);
            else UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
