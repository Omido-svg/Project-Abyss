using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// SkillId → SkillPresentationSO 및 CharacterKey → CharacterReactionProfileSO 중앙 카탈로그.
    /// 전투 로직(SkillDefinition)을 수정하지 않고 Presentation 계층에서 O(1)로 조회합니다.
    /// </summary>
    [CreateAssetMenu(
        menuName = "Project Abyss/Presentation/Skill Presentation Registry SO",
        fileName = "SkillPresentationRegistry")]
    public sealed class SkillPresentationRegistrySO : ScriptableObject
    {
        [Header("Global Clash Choreography Config")]
        public ClashPresentationConfigSO GlobalConfig;

        [Header("Registered Skill Presentations")]
        public List<SkillPresentationSO> SkillPresentations = new();

        [Header("Registered Character Reaction Profiles")]
        public List<CharacterReactionProfileSO> ReactionProfiles = new();

        private Dictionary<string, SkillPresentationSO> skillLookup;
        private Dictionary<string, CharacterReactionProfileSO> reactionLookup;

        private void OnEnable()
        {
            InvalidateLookup();
        }

        private void OnValidate()
        {
            InvalidateLookup();
        }

        public void InvalidateLookup()
        {
            skillLookup = null;
            reactionLookup = null;
        }

        public SkillPresentationSO FindSkillPresentation(string skillId, string fallbackSkillName = null)
        {
            EnsureLookup();

            if (!string.IsNullOrWhiteSpace(skillId) &&
                skillLookup.TryGetValue(skillId.Trim(), out SkillPresentationSO found) &&
                found != null)
            {
                return found;
            }

            if (!string.IsNullOrWhiteSpace(fallbackSkillName) &&
                skillLookup.TryGetValue(fallbackSkillName.Trim(), out SkillPresentationSO byName) &&
                byName != null)
            {
                return byName;
            }

            return null;
        }

        public SkillPresentationSO FindForAction(BattleAction action)
        {
            if (action?.Skill == null)
                return null;

            // 1. Direct SkillPresentationSO if assigned on SkillDefinition.PresentationAsset
            if (action.Skill.Definition?.PresentationAsset is SkillPresentationSO direct)
                return direct;

            string id = action.Skill.Definition?.SkillId ?? string.Empty;

            // 2. Character-specific resolution for shared common skills (e.g. common.preparation.crouch)
            if (string.Equals(id, "common.preparation.crouch", StringComparison.OrdinalIgnoreCase))
            {
                if (action.Owner is Yujin)
                {
                    SkillPresentationSO msCrouch = FindSkillPresentation("yujin.preparation.hold_breath");
                    if (msCrouch != null) return msCrouch;
                }
                else if (action.Owner is Hifumi)
                {
                    SkillPresentationSO hfCrouch = FindSkillPresentation("hifumi.preparation.poker_face");
                    if (hfCrouch != null) return hfCrouch;
                }
                else
                {
                    SkillPresentationSO olafCrouch = FindSkillPresentation("olaf.normal.cover") ?? FindSkillPresentation("olaf.preparation.devour_stagger");
                    if (olafCrouch != null) return olafCrouch;
                }
            }

            // 3. Read-only weapon-dynamic resolution for Myeongseong (Yujin) special weapon-bound skills
            //    (일사천리 -> 백우/적설/낙일 반복 루프, 범용 환형 -> 현재 무기 환형)
            if (action.Owner is Yujin yujinSpecial && yujinSpecial.YujinMechanic != null)
            {
                string weaponKey = yujinSpecial.YujinMechanic.CurrentWeapon switch
                {
                    YujinWeaponType.Nakil => "nakil",
                    YujinWeaponType.Jeokseol => "jeokseol",
                    _ => "baeku"
                };

                if (string.Equals(id, "yujin.prestige.certain_execution", StringComparison.OrdinalIgnoreCase))
                {
                    SkillPresentationSO repeatTemplate = FindSkillPresentation($"yujin.weapon.{weaponKey}.repeat");
                    if (repeatTemplate != null)
                        return repeatTemplate;
                }

                if (string.Equals(id, "yujin.preparation.hwanhyeong.attack", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "yujin.preparation.hwanhyeong.defense", StringComparison.OrdinalIgnoreCase))
                {
                    SkillPresentationSO hwanTemplate = FindSkillPresentation($"yujin.preparation.hwanhyeong.{weaponKey}");
                    if (hwanTemplate != null)
                        return hwanTemplate;
                }
            }

            // 4. Lookup by SkillDefinition.SkillId or SkillName in registry
            SkillPresentationSO exact = FindSkillPresentation(id, action.Skill.SkillName);
            if (exact != null)
            {
                // 예비동작(장부 정리, 눈속임, 주필, 덫 던지기 등) + 현재 장착 무기 공통 평타/결투 자동 합성
                if (exact.HasWeaponFollowUp && action.Owner is Yujin yujinFollowUp && yujinFollowUp.YujinMechanic != null)
                    return exact.ComposeWithWeaponFollowUp(yujinFollowUp.YujinMechanic.CurrentWeapon);
                return exact;
            }

            // 5. Read-only fallback for Myeongseong (Yujin) weapon-driven attack skills (Rule 18.1: Baeku=3, Jeokseol=2, Nakil=1)
            if (action.Owner is Yujin yujin && yujin.YujinMechanic != null)
            {
                string weaponKey = yujin.YujinMechanic.CurrentWeapon switch
                {
                    YujinWeaponType.Nakil => "nakil",
                    YujinWeaponType.Jeokseol => "jeokseol",
                    _ => "baeku"
                };

                bool isBlue = action.Skill.Definition != null && action.Skill.Definition.Color == SkillColor.Blue;
                string suffix = isBlue
                    ? "blue"
                    : (action.ActionType == ActionType.Duel ? "duel_red" : "normal_red");

                SkillPresentationSO weaponTemplate = FindSkillPresentation($"yujin.weapon.{weaponKey}.{suffix}");
                if (weaponTemplate != null)
                    return weaponTemplate;
            }

            return null;
        }

        public CharacterReactionProfileSO FindReactionProfile(Character character)
        {
            if (character == null)
                return null;

            EnsureLookup();

            string charName = character.Data?.CharacterName;
            if (!string.IsNullOrWhiteSpace(charName) &&
                reactionLookup.TryGetValue(charName.Trim(), out CharacterReactionProfileSO byDataName) &&
                byDataName != null)
            {
                return byDataName;
            }

            string objName = character.name;
            if (!string.IsNullOrWhiteSpace(objName) &&
                reactionLookup.TryGetValue(objName.Trim(), out CharacterReactionProfileSO byObj) &&
                byObj != null)
            {
                return byObj;
            }

            // Substring heuristic for aliases (e.g. Olaf/Bilyar, Yujin/Myeongseong/천명, Hifumi/히후미)
            string probe = ((charName ?? "") + " " + (objName ?? "")).ToLowerInvariant();
            for (int i = 0; i < ReactionProfiles.Count; i++)
            {
                var p = ReactionProfiles[i];
                if (p == null) continue;
                if (!string.IsNullOrWhiteSpace(p.CharacterKey) &&
                    probe.Contains(p.CharacterKey.Trim().ToLowerInvariant()))
                {
                    return p;
                }
            }

            return null;
        }

        public CharacterReactionProfileSO FindReactionProfileByKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return null;

            EnsureLookup();
            reactionLookup.TryGetValue(key.Trim(), out CharacterReactionProfileSO profile);
            return profile;
        }

        private void EnsureLookup()
        {
            if (skillLookup == null)
            {
                skillLookup = new Dictionary<string, SkillPresentationSO>(StringComparer.OrdinalIgnoreCase);
                if (SkillPresentations != null)
                {
                    for (int i = 0; i < SkillPresentations.Count; i++)
                    {
                        var sp = SkillPresentations[i];
                        if (sp == null) continue;
                        if (!string.IsNullOrWhiteSpace(sp.SkillId))
                            skillLookup[sp.SkillId.Trim()] = sp;
                        if (!string.IsNullOrWhiteSpace(sp.DisplayName) && !skillLookup.ContainsKey(sp.DisplayName.Trim()))
                            skillLookup[sp.DisplayName.Trim()] = sp;
                    }
                }
            }

            if (reactionLookup == null)
            {
                reactionLookup = new Dictionary<string, CharacterReactionProfileSO>(StringComparer.OrdinalIgnoreCase);
                if (ReactionProfiles != null)
                {
                    for (int i = 0; i < ReactionProfiles.Count; i++)
                    {
                        var rp = ReactionProfiles[i];
                        if (rp == null) continue;
                        if (!string.IsNullOrWhiteSpace(rp.CharacterKey))
                            reactionLookup[rp.CharacterKey.Trim()] = rp;
                        if (!string.IsNullOrWhiteSpace(rp.DisplayName) && !reactionLookup.ContainsKey(rp.DisplayName.Trim()))
                            reactionLookup[rp.DisplayName.Trim()] = rp;
                    }
                }
            }
        }
    }
}
