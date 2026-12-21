using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 캐릭터별 피격·합 패배·흐트러짐·부위파괴·사망·전투 이동/후퇴 반응 재생기.
    /// CharacterReactionProfileSO → CharacterPresentationProfile → CharacterView 순으로 안전하게 폴백합니다.
    /// </summary>
    public sealed class BattleReactionController
    {
        private int consecutiveHitCounter;

        public void ResetConsecutiveCounter()
        {
            consecutiveHitCounter = 0;
        }

        public AnimationClip ResolveReactionClip(
            PresentationParticipantHandle handle,
            PresentationReactionType reactionType,
            string customKey = null)
        {
            if (handle == null || reactionType == PresentationReactionType.None)
                return null;

            if (handle.ReactionProfile != null)
            {
                // 명성(Yujin) 무기별 공용 모션(전투이동·굴림패배·Idle) 자동 분기 (런타임 + 에디터 프리뷰 모두 지원)
                if (string.IsNullOrEmpty(customKey) &&
                    (reactionType == PresentationReactionType.CombatMove ||
                     reactionType == PresentationReactionType.ClashLose ||
                     reactionType == PresentationReactionType.Idle))
                {
                    string wSuffix = null;
                    if (handle.Character is Yujin yujin && yujin.YujinMechanic != null)
                    {
                        wSuffix = yujin.YujinMechanic.CurrentWeapon switch
                        {
                            YujinWeaponType.Nakil => "Nakil",
                            YujinWeaponType.Jeokseol => "Jeokseol",
                            _ => "Baeku"
                        };
                    }
                    else if (handle.SkillPresentation != null)
                    {
                        var initW = handle.SkillPresentation.InitialWeaponState;
                        string sid = (handle.SkillPresentation.SkillId ?? "").ToLowerInvariant();
                        if (initW == PresentationWeaponState.Slot1_Nakil || sid.Contains("nakil"))
                            wSuffix = "Nakil";
                        else if (initW == PresentationWeaponState.Slot2_Jeokseol || sid.Contains("jeokseol"))
                            wSuffix = "Jeokseol";
                        else if (initW == PresentationWeaponState.Slot0_Baeku || sid.Contains("baeku"))
                            wSuffix = "Baeku";
                    }

                    if (!string.IsNullOrEmpty(wSuffix))
                    {
                        AnimationClip weaponSpecific = handle.ReactionProfile.ResolveReaction(
                            PresentationReactionType.Custom,
                            $"{reactionType}_{wSuffix}");
                        if (weaponSpecific != null)
                            return weaponSpecific;
                    }
                }

                AnimationClip fromProfile = handle.ReactionProfile.ResolveReaction(reactionType, customKey);
                if (fromProfile != null)
                    return fromProfile;
            }

            CharacterPresentationProfile legacy = handle.View?.PresentationProfile;
            if (legacy != null)
            {
                return reactionType switch
                {
                    PresentationReactionType.CombatMove => legacy.ResolveClashMotion(ClashMotionKey.Enter),
                    PresentationReactionType.CombatRetreat => legacy.ResolveClashMotion(ClashMotionKey.Exit),
                    PresentationReactionType.ClashLose => legacy.ResolveClashMotion(ClashMotionKey.Disadvantage),
                    PresentationReactionType.LightHit => legacy.ResolveReaction(HitReactionKey.LightHit),
                    PresentationReactionType.HeavyHit or PresentationReactionType.SlashHit or PresentationReactionType.BluntHit => legacy.ResolveReaction(HitReactionKey.HeavyHit),
                    PresentationReactionType.Knockback => legacy.ResolveReaction(HitReactionKey.Knockback),
                    PresentationReactionType.PartBreak => legacy.ResolveReaction(HitReactionKey.PartBreak),
                    PresentationReactionType.Stagger => legacy.ResolveReaction(HitReactionKey.Knockdown),
                    PresentationReactionType.Death => legacy.ResolveReaction(HitReactionKey.Death),
                    _ => legacy.ResolveReaction(HitReactionKey.HeavyHit)
                };
            }

            return null;
        }

        public bool PlayReaction(
            PresentationParticipantHandle handle,
            PresentationReactionType reactionType,
            string customKey = null,
            bool isConsecutiveHit = false,
            float speedMultiplier = 1f)
        {
            if (handle == null || reactionType == PresentationReactionType.None)
                return false;

            if (reactionType == PresentationReactionType.Death)
                handle.IsDeadInPresentation = true;

            AnimationClip clip = ResolveReactionClip(handle, reactionType, customKey);
            float blendIn = handle.ReactionProfile != null
                ? handle.ReactionProfile.DefaultReactionBlendIn
                : 0.05f;
            float speed = Mathf.Max(0.1f, speedMultiplier);

            if (isConsecutiveHit)
            {
                consecutiveHitCounter++;
                if (handle.ReactionProfile != null)
                {
                    switch (handle.ReactionProfile.ConsecutiveHitPolicy)
                    {
                        case PresentationRepeatHitPolicy.IgnoreIfPlaying:
                            if (handle.AnimationPlayer != null && handle.AnimationPlayer.ActiveClip == clip && !handle.AnimationPlayer.IsClipFinished)
                                return true;
                            break;
                        case PresentationRepeatHitPolicy.ShortenBlend:
                            blendIn = handle.ReactionProfile.ShortConsecutiveHitBlendIn;
                            speed *= handle.ReactionProfile.ConsecutiveHitSpeedBoost;
                            break;
                        case PresentationRepeatHitPolicy.CrossFadeAlternate:
                            blendIn = handle.ReactionProfile.ShortConsecutiveHitBlendIn;
                            speed *= handle.ReactionProfile.ConsecutiveHitSpeedBoost;
                            if ((consecutiveHitCounter & 1) == 1 && reactionType == PresentationReactionType.HeavyHit)
                            {
                                AnimationClip alt = ResolveReactionClip(handle, PresentationReactionType.LightHit);
                                if (alt != null) clip = alt;
                            }
                            break;
                    }
                }
            }
            else
            {
                consecutiveHitCounter = 0;
            }

            if (clip != null && handle.AnimationPlayer != null)
            {
                bool holdLastPose = reactionType == PresentationReactionType.Death ||
                                    reactionType == PresentationReactionType.Stagger;

                return handle.AnimationPlayer.PlayClipSegment(
                    clip,
                    0f,
                    clip.length,
                    speed,
                    blendIn,
                    loop: false,
                    holdLastPose: holdLastPose,
                    rootMotionPolicy: PresentationRootMotionPolicy.ExternalMovementOnly);
            }

            // Safe fallback to legacy CharacterView Animator reaction if no clip exists
            if (handle.View != null)
            {
                HitReactionKey legacyKey = reactionType switch
                {
                    PresentationReactionType.Death => HitReactionKey.Death,
                    PresentationReactionType.PartBreak => HitReactionKey.PartBreak,
                    PresentationReactionType.Stagger => HitReactionKey.Knockdown,
                    PresentationReactionType.Knockback => HitReactionKey.Knockback,
                    PresentationReactionType.LightHit => HitReactionKey.LightHit,
                    _ => HitReactionKey.HeavyHit
                };
                handle.View.PlayReaction(legacyKey, speed);
                return true;
            }

            return false;
        }

        /// <summary>
        /// 전투 확정 결과(사망/부위파괴/흐트러짐/방어/일반피격)에 따른 반응 우선순위를 결정합니다.
        /// (전투 Interrupt 규칙 자체를 바꾸지 않고 시각적 반응 선택만 수행합니다.)
        /// </summary>
        public PresentationReactionType ResolveOutcomeReaction(
            ClashExchangeSnapshot snapshot,
            PresentationReactionType requestedReaction)
        {
            if (snapshot == null)
                return requestedReaction;

            if (snapshot.WasKilled)
                return PresentationReactionType.Death;

            if (snapshot.BrokePart)
                return PresentationReactionType.PartBreak;

            if (snapshot.TriggeredStagger)
                return PresentationReactionType.Stagger;

            return requestedReaction != PresentationReactionType.None
                ? requestedReaction
                : PresentationReactionType.HeavyHit;
        }
    }
}
