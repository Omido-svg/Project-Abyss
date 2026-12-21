using System;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    [Serializable]
    public sealed class PresentationHitMarkerData
    {
        public string MarkerId = "hit_0";
        [Min(0)] public int Frame;
        [Tooltip("true면 전투 확정 피해(HP/부위/흐트러짐 HUD)를 이 시점에 반영합니다. false면 시각적 타격(VFX/SFX/짧은 반응)만 실행합니다.")]
        public bool AppliesCombatDamage = true;
        public PresentationSocketType ImpactSocket = PresentationSocketType.Chest;
        public string CustomSocketName;
        public Vector3 LocalOffset;
        public PresentationReactionType ReactionType = PresentationReactionType.HeavyHit;
        public string CustomReactionKey;
        [Min(0f)] public float HitStopDuration = 0.055f;
        public PresentationHitStopScope HitStopScope = PresentationHitStopScope.BothCharacters;
        public bool TriggerCameraShake = true;
        public float CameraShakeForce = 0.35f;
        public BattleVfxDefinition ImpactVfxDefinition;
        public GameObject ImpactVfxPrefab;
        public AudioClip ImpactSfx;
        [Range(0f, 1f)] public float ImpactSfxVolume = 1f;

        public float GetTimeSeconds(float sampleRate)
        {
            float safeRate = Mathf.Max(1f, sampleRate);
            return Mathf.Max(0, Frame) / safeRate;
        }

        public PresentationHitMarkerData Clone()
        {
            return (PresentationHitMarkerData)MemberwiseClone();
        }
    }

    [Serializable]
    public sealed class PresentationEventData
    {
        public bool Muted;
        public float Strength=1, Range=5, NoiseHz=16;
        public Color Tint=Color.white;
        public Sprite Graphic;
        public bool HideHud;
        public string CanvasNames;
        public UnityEngine.Rendering.VolumeProfile EffectProfile;
        public AnimationCurve Envelope=AnimationCurve.Linear(0,1,1,1);
        public enum Timing { Frame, FromSegment, Normalized, FromHit, Seconds }
        public Timing Sync;
        public string Marker;
        public float OffsetTime;
        public int ResolveFrame(RollSegmentData segment,float fps)
        {
            if(Sync==Timing.Frame)return TriggerFrame;
            int origin=segment.StartFrame;
            if(Sync==Timing.FromHit){
                origin=segment.HitFrame;
                if(!string.IsNullOrEmpty(Marker) && segment.HitMarkers!=null){
                    foreach(var point in segment.HitMarkers)
                        if(point!=null && point.MarkerId==Marker){origin=point.Frame;break;}
                }
            }
            if(Sync==Timing.Seconds)origin=0;
            float scale=Sync==Timing.Normalized?segment.EndFrame-segment.StartFrame:fps;
            return Mathf.Clamp(origin+Mathf.RoundToInt(OffsetTime*scale),segment.StartFrame,segment.EndFrame);
        }
        [SerializeReference] public CinematicShot Shot;
        public string EventId = "";
        public string DisplayName = "Event";
        public PresentationEventType EventType = PresentationEventType.Vfx;
        [Min(0)] public int TriggerFrame;
        [Tooltip("0이면 일회성 이벤트, 1 이상이면 해당 프레임 수만큼 지속(Begin/Update/End)됩니다.")]
        [Min(0)] public int DurationFrames;
        public PresentationEventCondition Condition = PresentationEventCondition.Always;
        public string ConditionTag;
        public PresentationActorSide TargetSide = PresentationActorSide.Attacker;
        public PresentationSocketType Socket = PresentationSocketType.Root;
        public string CustomSocketName;
        public Vector3 LocalOffset;
        public Vector3 LocalEulerOffset;
        public bool AttachToSocket = true;
        public bool CancelOnClashLose = true;
        public bool StopOnSegmentEnd = true;

        [Header("VFX")]
        public BattleVfxDefinition VfxDefinition;
        public GameObject VfxPrefab;
        public float VfxScale = 1f;

        [Header("SFX")]
        public AudioClip AudioClip;
        [Range(0f, 1f)] public float Volume = 1f;
        [Range(0.25f, 2f)] public float Pitch = 1f;
        public bool ScalePitchWithSlowMo = true;

        [Header("Camera / Shake")]
        public PresentationCameraMode CameraMode = PresentationCameraMode.Preset;
        public PresentationCameraPreset CameraPreset = PresentationCameraPreset.KeepCurrent;
        public float CameraDistance = 6f;
        public float CameraFovDelta = 0f;
        public float CameraShakeForce = 0.3f;

        [Header("Cinemachine 3 Rig Event Settings")]
        [Tooltip("SkillPresentationSO.CameraRigPrefab 내부 CinemachineCamera 이름 (또는 '__ReturnOverview__'로 원래 카메라 복귀)")]
        public string CinemachineCameraKey = "";
        public PresentationCameraBlendStyle CameraBlendStyle = PresentationCameraBlendStyle.EaseInOut;
        [Min(0f)] public float CameraBlendDuration = 0.22f;
        public AnimationCurve CameraBlendCustomCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        public PresentationCameraTargetBinding CameraFollowTarget = PresentationCameraTargetBinding.KeepRigDefault;
        public PresentationSocketType CameraFollowSocket = PresentationSocketType.Chest;
        public PresentationCameraTargetBinding CameraLookAtTarget = PresentationCameraTargetBinding.KeepRigDefault;
        public PresentationSocketType CameraLookAtSocket = PresentationSocketType.Chest;
        public bool CameraReturnToOverviewOnEnd = false;

        [Header("Weapon")]
        public PresentationWeaponState WeaponState = PresentationWeaponState.KeepCurrent;

        [Header("Reaction")]
        public PresentationReactionType ReactionType = PresentationReactionType.None;
        public string CustomReactionKey;

        [Header("Movement / Rotation")]
        public Vector3 MoveDeltaLocal;
        public AnimationCurve MoveCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        public PresentationFacingMode FacingMode = PresentationFacingMode.FaceOpponent;

        [Header("Facial / Shader")]
        public string BlendShapeName;
        [Range(0f, 100f)] public float BlendShapeWeight = 100f;
        public string ShaderPropertyName = "_HitFlash";
        public float ShaderFloatValue = 1f;
        public Color ShaderColorValue = Color.white;
        public bool UseShaderColor;

        [Header("Hit Stop")]
        [Min(0f)] public float HitStopDuration = 0.05f;
        public PresentationHitStopScope HitStopScope = PresentationHitStopScope.BothCharacters;

        [Header("Custom Payload")]
        public string CustomPayload;

        public bool IsContinuous => DurationFrames > 0;

        public float GetTriggerTimeSeconds(float sampleRate)
        {
            float safeRate = Mathf.Max(1f, sampleRate);
            return Mathf.Max(0, TriggerFrame) / safeRate;
        }

        public float GetEndTimeSeconds(float sampleRate)
        {
            float safeRate = Mathf.Max(1f, sampleRate);
            return Mathf.Max(TriggerFrame, TriggerFrame + DurationFrames) / safeRate;
        }

        public string GetStableId(int fallbackIndex)
        {
            return string.IsNullOrWhiteSpace(EventId)
                ? $"evt_{fallbackIndex}_{EventType}_{TriggerFrame}"
                : EventId;
        }

        public PresentationEventData Clone()
        {
            var copy = (PresentationEventData)MemberwiseClone();
            if(Envelope!=null)copy.Envelope=new AnimationCurve(Envelope.keys){preWrapMode=Envelope.preWrapMode,postWrapMode=Envelope.postWrapMode};
            if (Shot != null) copy.Shot = JsonUtility.FromJson<CinematicShot>(JsonUtility.ToJson(Shot));
            if (CameraBlendCustomCurve != null) copy.CameraBlendCustomCurve = new AnimationCurve(CameraBlendCustomCurve.keys);
            if (MoveCurve != null)
                copy.MoveCurve = new AnimationCurve(MoveCurve.keys);
            return copy;
        }
    }
}
