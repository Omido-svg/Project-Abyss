using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    [Serializable]
    public sealed class CustomReactionEntry
    {
        public string Key = "";
        public AnimationClip Clip;
        [Min(0f)] public float BlendIn = 0.06f;
        [Min(0.1f)] public float PlaybackSpeed = 1f;
    }

    /// <summary>
    /// 캐릭터별 공용/피격/합 패배/상태 반응 애니메이션 라이브러리.
    /// 스킬은 의미 기반 ReactionType만 요청하고, 실제 재생할 AnimationClip은 이 프로파일에서 선택합니다.
    /// </summary>
    [CreateAssetMenu(
        menuName = "Project Abyss/Presentation/Character Reaction Profile SO",
        fileName = "NewCharacterReactionProfile")]
    public sealed class CharacterReactionProfileSO : ScriptableObject
    {
        [Header("Character Identity")]
        public string CharacterKey = "";
        public string DisplayName = "";

        [Header("Locomotion & Idle")]
        public AnimationClip IdleClip;
        public AnimationClip CombatMoveClip;
        public AnimationClip CombatRetreatClip;

        [Header("Approach / Retreat Clip Windows (0 = Full Clip)")]
        [Min(0f)] public float ApproachStartTime = 0f;
        [Min(0f)] public float ApproachEndTime = 0f;
        [Min(0.1f)] public float ApproachPlaybackSpeed = 1f;
        [Min(0f)] public float RetreatStartTime = 0f;
        [Min(0f)] public float RetreatEndTime = 0f;
        [Min(0.1f)] public float RetreatPlaybackSpeed = 1f;
        [Tooltip("후퇴 클립 내에서 실제 뒤로 이동(점프 도약)이 시작되는 시점(초). 0이면 RetreatStartTime을 사용합니다.")]
        [Min(0f)] public float RetreatMoveStartTime = 0f;
        [Tooltip("후퇴 클립 내에서 원래 자리에 정확히 착지/도착하는 시점(초). 0이면 RetreatEndTime을 사용합니다.")]
        [Min(0f)] public float RetreatMoveEndTime = 0f;

        [Header("Clash & Guard Reactions")]
        public AnimationClip ClashLoseClip;
        public AnimationClip BlockClip;
        public AnimationClip DodgeClip;

        [Header("Hit Reactions")]
        public AnimationClip LightHitClip;
        public AnimationClip HeavyHitClip;
        public AnimationClip SlashHitClip;
        public AnimationClip BluntHitClip;
        public AnimationClip KnockbackClip;

        [Header("Special Combat State Reactions")]
        public AnimationClip StaggerClip;
        public AnimationClip PartBreakClip;
        public AnimationClip DeathClip;

        [Header("Consecutive Hit & Blending Policy")]
        public PresentationRepeatHitPolicy ConsecutiveHitPolicy = PresentationRepeatHitPolicy.CrossFadeAlternate;
        [Min(0f)] public float DefaultReactionBlendIn = 0.05f;
        [Min(0f)] public float ShortConsecutiveHitBlendIn = 0.03f;
        [Min(0.1f)] public float ConsecutiveHitSpeedBoost = 1.18f;

        [Header("Custom Named Reactions")]
        public List<CustomReactionEntry> CustomReactions = new();

        public AnimationClip ResolveReaction(PresentationReactionType type, string customKey = null)
        {
            if (type == PresentationReactionType.Custom && !string.IsNullOrWhiteSpace(customKey))
            {
                if (CustomReactions != null)
                {
                    for (int i = 0; i < CustomReactions.Count; i++)
                    {
                        var entry = CustomReactions[i];
                        if (entry != null && string.Equals(entry.Key, customKey, StringComparison.OrdinalIgnoreCase) && entry.Clip != null)
                            return entry.Clip;
                    }
                }
            }

            return type switch
            {
                PresentationReactionType.None => null,
                PresentationReactionType.Idle => IdleClip,
                PresentationReactionType.CombatMove => CombatMoveClip ?? IdleClip,
                PresentationReactionType.CombatRetreat => CombatRetreatClip ?? CombatMoveClip ?? IdleClip,
                PresentationReactionType.ClashLose => ClashLoseClip ?? HeavyHitClip ?? LightHitClip,
                PresentationReactionType.Block => BlockClip ?? ClashLoseClip ?? LightHitClip,
                PresentationReactionType.Dodge => DodgeClip ?? CombatRetreatClip ?? LightHitClip,
                PresentationReactionType.LightHit => LightHitClip ?? HeavyHitClip ?? SlashHitClip,
                PresentationReactionType.HeavyHit => HeavyHitClip ?? LightHitClip ?? KnockbackClip,
                PresentationReactionType.SlashHit => SlashHitClip ?? HeavyHitClip ?? LightHitClip,
                PresentationReactionType.BluntHit => BluntHitClip ?? HeavyHitClip ?? LightHitClip,
                PresentationReactionType.Knockback => KnockbackClip ?? HeavyHitClip ?? LightHitClip,
                PresentationReactionType.Stagger => StaggerClip ?? ClashLoseClip ?? HeavyHitClip ?? LightHitClip,
                PresentationReactionType.PartBreak => PartBreakClip ?? StaggerClip ?? HeavyHitClip ?? LightHitClip,
                PresentationReactionType.Death => DeathClip ?? StaggerClip ?? HeavyHitClip ?? LightHitClip,
                _ => HeavyHitClip ?? LightHitClip
            };
        }

        public bool TryResolveCustom(string key, out CustomReactionEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(key) && CustomReactions != null)
            {
                for (int i = 0; i < CustomReactions.Count; i++)
                {
                    var candidate = CustomReactions[i];
                    if (candidate != null && string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = candidate;
                        return true;
                    }
                }
            }

            entry = null;
            return false;
        }
    }
}
