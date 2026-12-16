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

        [Header("Unassigned presentations (excluded from battle lookup)")]
        public List<SkillPresentationSO> UnassignedPresentations = new();

        static string WeaponKey(YujinWeaponType weapon)=>weapon switch{
            YujinWeaponType.Nakil=>"nakil",
            YujinWeaponType.Jeokseol=>"jeokseol",
            _=>"baeku"
        };

        public static string WeaponTemplateId(YujinWeaponType weapon,string suffix)
            => $"yujin.weapon.{WeaponKey(weapon)}.{suffix}";

        public bool IsWeaponTemplate(SkillPresentationSO asset){
            if(!asset || FindSkillPresentation(asset.SkillId)!=asset)return false;
            foreach(var weapon in new[]{YujinWeaponType.Baeku,YujinWeaponType.Jeokseol,YujinWeaponType.Nakil})
                foreach(var suffix in new[]{"normal_red","duel_red","blue","repeat"})
                    if(string.Equals(WeaponTemplateId(weapon,suffix),asset.SkillId,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }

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

            var direct = action.Skill.Definition?.PresentationAsset as SkillPresentationSO;
            if (direct && !(action.Owner is Yujin))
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

            if (action.Owner is Yujin actor && actor.YujinMechanic != null)
            {
                var mechanic = actor.YujinMechanic;
                bool switching = id == "yujin.preparation.hwanhyeong.attack" || id == "yujin.preparation.hwanhyeong.defense";
                var weapon = mechanic.CurrentWeapon;
                if (switching)
                {
                    if (Enum.TryParse(action.Slot?.PlanningChoiceId, true, out YujinWeaponType chosen) &&
                        Enum.IsDefined(typeof(YujinWeaponType), chosen))
                        weapon = chosen;
                    else if (mechanic.HasPendingWeapon)
                        weapon = mechanic.PendingWeapon;
                }
                return ResolveYujin(id, action.ActionType, action.Skill.Definition?.Color == SkillColor.Blue,
                    weapon, direct, action.Skill.SkillName);
            }
            return direct ? direct : FindSkillPresentation(id, action.Skill.SkillName);
        }

        public SkillPresentationSO ResolveYujin(string id, ActionType type, bool blue, YujinWeaponType weapon,
            SkillPresentationSO direct = null, string displayName = null)
        {
            var source = direct ? direct : FindSkillPresentation(id);
            if (source && source.HasWeaponFollowUp)
            {
                var target = source.ResolveWeaponFollowUp(weapon);
                if (!target) return null;
                if (!Application.isPlaying) return source.ComposeWithWeaponFollowUp(weapon);
                var key = (source, target);
                if (!compositions.TryGetValue(key, out var combined) || !combined)
                {
                    combined = source.ComposeWithWeaponFollowUp(weapon);
                    combined.hideFlags = HideFlags.DontSave;
                    compositions[key] = combined;
                }
                return combined;
            }
            if (source) return source;
            if (type != ActionType.NormalAttack && type != ActionType.Duel)
                return FindSkillPresentation(id, displayName);
            string suffix = blue ? "blue" : type == ActionType.Duel ? "duel_red" : "normal_red";
            return FindSkillPresentation(WeaponTemplateId(weapon, suffix));
        }

        private readonly Dictionary<(SkillPresentationSO, SkillPresentationSO), SkillPresentationSO> compositions = new();

        private void OnDisable()
        {
            foreach (var copy in compositions.Values)
            {
                if (!copy)
                    continue;

                if (Application.isPlaying)
                    Destroy(copy);
                else
                    DestroyImmediate(copy);
            }
            compositions.Clear();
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
