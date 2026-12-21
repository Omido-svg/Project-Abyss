using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// Time.timeScale에 의존하지 않는 독립 연출 시간 제어기.
    /// 공격자/수비자 애니메이션 시간, 이벤트 시간, UI 시간, 카메라 시간, VFX 시간 및 히트스톱을 분리합니다.
    /// 히트스톱 잔여 시간은 정지된 애니메이션 시간이 아닌 Unscaled/Presentation 시간으로 경과하므로 교착이 절대 발생하지 않습니다.
    /// </summary>
    public sealed class BattlePresentationClock
    {
        public float GlobalSpeedMultiplier { get; private set; } = 1f;
        public float AttackerScale { get; set; } = 1f;
        public float DefenderScale { get; set; } = 1f;
        public float EventScale { get; set; } = 1f;
        public float VfxScale { get; set; } = 1f;
        public float CameraScale { get; set; } = 1f;

        public bool IsSkipped { get; private set; }
        public float HitStopRemaining { get; private set; }
        public PresentationHitStopScope HitStopScope { get; private set; } = PresentationHitStopScope.BothCharacters;
        /// <summary>
        /// 에디터 미리보기처럼 Time.unscaledDeltaTime이 갱신되지 않는 환경에서 실제 경과 dt를 주입할 때 사용합니다.
        /// 0 미만이면 Unity Time.unscaledDeltaTime을 사용합니다.
        /// </summary>
        public float ExternalDeltaTimeOverride { get; set; } = -1f;

        public float RawDeltaTime { get; private set; }
        public float UiDeltaTime { get; private set; }
        public float AttackerDeltaTime { get; private set; }
        public float DefenderDeltaTime { get; private set; }
        public float EventDeltaTime { get; private set; }
        public float VfxDeltaTime { get; private set; }
        public float CameraDeltaTime { get; private set; }
        public float ElapsedSeconds { get; private set; }

        public bool IsInHitStop => HitStopRemaining > 0.0001f;

        readonly System.Collections.Generic.Dictionary<PresentationEventRuntimeInstance,float> cues=new();
        internal void SetCue(PresentationEventRuntimeInstance i,float? multiplier)
        {
            if(multiplier.HasValue)cues[i]=multiplier.Value;else cues.Remove(i);
        }
        public void Reset()
        {
            cues.Clear();
            GlobalSpeedMultiplier = 1f;
            AttackerScale = 1f;
            DefenderScale = 1f;
            EventScale = 1f;
            VfxScale = 1f;
            CameraScale = 1f;
            IsSkipped = false;
            HitStopRemaining = 0f;
            HitStopScope = PresentationHitStopScope.BothCharacters;
            RawDeltaTime = 0f;
            UiDeltaTime = 0f;
            AttackerDeltaTime = 0f;
            DefenderDeltaTime = 0f;
            EventDeltaTime = 0f;
            VfxDeltaTime = 0f;
            CameraDeltaTime = 0f;
            ElapsedSeconds = 0f;
        }

        public void SetGlobalSpeedMultiplier(float multiplier)
        {
            GlobalSpeedMultiplier = Mathf.Clamp(multiplier, 0.05f, 10f);
        }

        public void RequestSkip()
        {
            IsSkipped = true;
            HitStopRemaining = 0f;
        }

        public void TriggerHitStop(float duration, PresentationHitStopScope scope, float maxDuration = 0.25f)
        {
            if (IsSkipped || duration <= 0.0001f)
                return;

            float clamped = Mathf.Clamp(duration, 0f, Mathf.Max(0.01f, maxDuration));
            if (clamped > HitStopRemaining)
            {
                HitStopRemaining = clamped;
                HitStopScope = scope;
            }
        }

        public void ClearHitStop()
        {
            HitStopRemaining = 0f;
        }

        /// <summary>
        /// 매 프레임 한 번 호출합니다. BattlePlaybackSpeedController가 있으면 그 배속을 자동 반영합니다.
        /// </summary>
        public void Tick(float unscaledDeltaTime, bool usePlaybackSpeedController = true)
        {
            float rawDt = ExternalDeltaTimeOverride >= 0f ? ExternalDeltaTimeOverride : unscaledDeltaTime;
            float baseDt = Mathf.Clamp(rawDt, 0f, 0.1f);
            float playbackMul = usePlaybackSpeedController && BattlePlaybackSpeedController.Instance != null
                ? BattlePlaybackSpeedController.Instance.EffectiveMultiplier
                : 1f;

            float effectiveSpeed = GlobalSpeedMultiplier * Mathf.Max(0.1f, playbackMul);
            foreach(float k in cues.Values) effectiveSpeed*=k;
            RawDeltaTime = baseDt * effectiveSpeed;
            UiDeltaTime = RawDeltaTime;
            ElapsedSeconds += RawDeltaTime;

            bool freezeAttacker = false;
            bool freezeDefender = false;
            bool freezeVfx = false;

            if (HitStopRemaining > 0f)
            {
                // 히트스톱은 반드시 unscaled/raw 시간으로 감소시켜 애니메이션 정지 상태에서도 교착이 발생하지 않게 합니다.
                HitStopRemaining = Mathf.Max(0f, HitStopRemaining - RawDeltaTime);
                switch (HitStopScope)
                {
                    case PresentationHitStopScope.AttackerOnly:
                        freezeAttacker = true;
                        break;
                    case PresentationHitStopScope.DefenderOnly:
                        freezeDefender = true;
                        break;
                    case PresentationHitStopScope.CharactersAndVfx:
                        freezeAttacker = true;
                        freezeDefender = true;
                        freezeVfx = true;
                        break;
                    default:
                        freezeAttacker = true;
                        freezeDefender = true;
                        break;
                }
            }

            AttackerDeltaTime = freezeAttacker ? 0f : RawDeltaTime * Mathf.Max(0f, AttackerScale);
            DefenderDeltaTime = freezeDefender ? 0f : RawDeltaTime * Mathf.Max(0f, DefenderScale);
            EventDeltaTime = (freezeAttacker && freezeDefender) ? 0f : RawDeltaTime * Mathf.Max(0f, EventScale);
            VfxDeltaTime = freezeVfx ? 0f : RawDeltaTime * Mathf.Max(0f, VfxScale);
            CameraDeltaTime = RawDeltaTime * Mathf.Max(0f, CameraScale);
        }
    }
}
