#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using ProjectAbyss.Presentation.Clash;

namespace ProjectAbyss.Editor.ClashPresentation
{
    /// <summary>
    /// 전투 시스템 규칙.md (17장 빌야르 / 18장 천명 / 19장 히후미) 정본 굴림 수 및 굴림별 타격 타입과
    /// AnimationClipImpactAnalyzer(무기·손 본 각속도 피크 검출)를 결합하여
    /// 전체 플레이어블 캐릭터 스킬 연출 에셋(SkillPresentationSO)과 중앙 Registry를 일괄 생성합니다.
    /// </summary>
    public static class ClashPresentationPilotBuilder
    {
        private const string ResourcesDir = "Assets/Resources";
        private const string BaseDataDir = "Assets/2. Data/ClashPresentation";
        private const string ProfilesDir = BaseDataDir + "/ReactionProfiles";
        private const string SkillsDir = BaseDataDir + "/Skills";
        private const string BilyarSkillsDir = SkillsDir + "/Bilyar";
        private const string MSSkillsDir = SkillsDir + "/Myeongseong";
        private const string HifumiSkillsDir = SkillsDir + "/Hifumi";

        private const string BilyarAnimDir = "Assets/4. Model/Characters/Bilyar/Animations";
        private const string MSAnimDir = "Assets/4. Model/Characters/Myeongseong/Animations";
        private const string HifumiAnimDir = "Assets/4. Model/Characters/Hifumi/Animations";

        private enum HitKind { Cut, Pierce, Blunt }

        private struct CanonicalSkillSpec
        {
            public string FileName;
            public string SkillId;
            public string CharacterKey;
            public string DisplayName;
            public string AnimDir;
            public string ClipName;
            public int RollCount;
            public HitKind[] PerRollTypes;
            public float ClashDist;
            public float AttackDist;
            public bool IsRanged;
            public PresentationWeaponState WeaponState;
            public string ApproachClipName;
            public bool NonDamage;
        }

        [MenuItem("Tools/Project Abyss/Build Canonical Skill Presentations (Rulebook + Curve Peaks)")]
        public static SkillPresentationRegistrySO BuildAllPilotAssets()
        {
            EnsureFolder(ResourcesDir);
            EnsureFolder(BaseDataDir);
            EnsureFolder(ProfilesDir);
            EnsureFolder(SkillsDir);
            EnsureFolder(BilyarSkillsDir);
            EnsureFolder(MSSkillsDir);
            EnsureFolder(HifumiSkillsDir);

            BattleVfxDefinition bloodSplash = AssetDatabase.LoadAssetAtPath<BattleVfxDefinition>(
                "Assets/2. Data/BattleVisual/VFXDefinitions/Skills/Olaf/Olaf_Duel_BloodSplash_VFX.asset");

            var config = LoadOrCreate<ClashPresentationConfigSO>($"{ResourcesDir}/ClashPresentationConfig.asset");
            EditorUtility.SetDirty(config);

            // Character Reaction Profiles
            var bilyarProfile = BuildReactionProfile(
                $"{ProfilesDir}/Bilyar_ReactionProfile.asset",
                "olaf", "빌야르",
                idle: LoadClip(BilyarAnimDir, "Idle 모션"),
                move: LoadClip(BilyarAnimDir, "전투 이동 모션"),
                retreat: LoadClip(BilyarAnimDir, "전투 후퇴 모션"),
                clashLose: LoadClip(BilyarAnimDir, "굴림 패배"),
                lightHit: LoadClip(BilyarAnimDir, "피격 모션"),
                heavyHit: LoadClip(BilyarAnimDir, "피격 모션"),
                stagger: LoadClip(BilyarAnimDir, "흐트러짐"),
                partBreak: LoadClip(BilyarAnimDir, "파괴발생"),
                death: LoadClip(BilyarAnimDir, "사망 모션"));

            var msProfile = BuildReactionProfile(
                $"{ProfilesDir}/Myeongseong_ReactionProfile.asset",
                "yujin", "천명 (명성)",
                idle: LoadClip(MSAnimDir, "백우_Idle"),
                move: LoadClip(MSAnimDir, "백우_전투이동"),
                retreat: LoadClip(MSAnimDir, "전투 후퇴"),
                clashLose: LoadClip(MSAnimDir, "낙일_굴림패배"),
                lightHit: LoadClip(MSAnimDir, "피격 모션"),
                heavyHit: LoadClip(MSAnimDir, "피격 모션"),
                stagger: LoadClip(MSAnimDir, "흐트러짐 창 개방"),
                partBreak: LoadClip(MSAnimDir, "파괴발생"),
                death: LoadClip(MSAnimDir, "사망 모션"));

            var hifumiProfile = BuildReactionProfile(
                $"{ProfilesDir}/Hifumi_ReactionProfile.asset",
                "hifumi", "히후미 유지",
                idle: LoadClip(HifumiAnimDir, "Idle 모션"),
                move: LoadClip(HifumiAnimDir, "전투 이동 모션"),
                retreat: LoadClip(HifumiAnimDir, "전투 후퇴"),
                clashLose: LoadClip(HifumiAnimDir, "굴림 패배 모션"),
                lightHit: LoadClip(HifumiAnimDir, "피격 모션"),
                heavyHit: LoadClip(HifumiAnimDir, "피격 모션"),
                stagger: LoadClip(HifumiAnimDir, "흐트러짐 창 개방"),
                partBreak: LoadClip(HifumiAnimDir, "파괴 발생 모션"),
                death: LoadClip(HifumiAnimDir, "사망 모션"));

            var registry = LoadOrCreate<SkillPresentationRegistrySO>($"{ResourcesDir}/SkillPresentationRegistry.asset");
            registry.GlobalConfig = config;
            registry.ReactionProfiles.Clear();
            registry.ReactionProfiles.Add(bilyarProfile);
            registry.ReactionProfiles.Add(msProfile);
            registry.ReactionProfiles.Add(hifumiProfile);
            // Retain authored multi-weapon chains and their linked timelines when rebuilding pilots.
            var retained = new HashSet<SkillPresentationSO>();
            foreach (var skill in registry.SkillPresentations)
            {
                if (!skill || !skill.HasWeaponFollowUp) continue;
                retained.Add(skill);
                if (skill.FollowUpBaekuSkill) retained.Add(skill.FollowUpBaekuSkill);
                if (skill.FollowUpJeokseolSkill) retained.Add(skill.FollowUpJeokseolSkill);
                if (skill.FollowUpNakilSkill) retained.Add(skill.FollowUpNakilSkill);
            }
            registry.SkillPresentations.RemoveAll(s => !retained.Contains(s));

            var specs = new List<CanonicalSkillSpec>();
            AddBilyarCanonicalSpecs(specs);
            AddMyeongseongCanonicalSpecs(specs);
            AddHifumiCanonicalSpecs(specs);

            int totalRolls = 0;
            foreach (var spec in specs)
            {
                string folder = spec.CharacterKey == "olaf" ? BilyarSkillsDir
                    : (spec.CharacterKey == "yujin" ? MSSkillsDir : HifumiSkillsDir);
                string assetPath = $"{folder}/{spec.FileName}.asset";

                var existing=AssetDatabase.LoadAssetAtPath<SkillPresentationSO>(assetPath);
                if(existing && (retained.Contains(existing) || registry.UnassignedPresentations.Contains(existing)))continue;
                SkillPresentationSO asset = BuildFromSpec(assetPath, spec, bloodSplash);
                registry.SkillPresentations.Add(asset);
                totalRolls += asset.RollSegments.Count;
            }

            registry.InvalidateLookup();
            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ClashCanonicalBuilder] Built {registry.SkillPresentations.Count} canonical SkillPresentationSOs ({totalRolls} curve-analyzed RollSegments) & {registry.ReactionProfiles.Count} ReactionProfiles.");
            return registry;
        }

        private static void AddBilyarCanonicalSpecs(List<CanonicalSkillSpec> list)
        {
            HitKind C = HitKind.Cut, P = HitKind.Pierce, B = HitKind.Blunt;
            void Add(string file, string id, string name, string clip, int rolls, HitKind[] types, bool nonDmg = false, float dist = 2.3f)
            {
                list.Add(new CanonicalSkillSpec
                {
                    FileName = file, SkillId = id, CharacterKey = "olaf", DisplayName = name,
                    AnimDir = BilyarAnimDir, ClipName = clip, RollCount = rolls, PerRollTypes = types,
                    ClashDist = dist, AttackDist = dist - 0.25f, IsRanged = false,
                    WeaponState = PresentationWeaponState.KeepCurrent, ApproachClipName = "전투 이동 모션", NonDamage = nonDmg
                });
            }

            // 17.2 활성 평타 11종 (17.7 정확한 굴림 수 + 굴림별 타입)
            Add("Bilyar_N01_OldWolfFang",    "olaf.normal.bite",         "늙은 늑대의 이빨", "늙은 늑대의 이빨", 3, new[] { P, P, B });
            Add("Bilyar_N02_ShieldWall",     "olaf.normal.shield_wall",  "혼자 선 방패벽",   "혼자 선 방패벽",   3, new[] { B, B, B });
            Add("Bilyar_N03_NotYet",         "olaf.normal.endure",       "때가 아니다",      "때가 아니다",      2, new[] { P, B });
            Add("Bilyar_N04_CrowsShare",     "olaf.normal.smash",        "까마귀의 몫",      "까마귀의 몫",      2, new[] { C, P });
            Add("Bilyar_N05_EndlessStorm",   "olaf.normal.flurry",       "그치지 않는 폭풍", "그치지 않는 폭풍", 5, new[] { C, C, C, B, B });
            Add("Bilyar_N06_UnbendingKnee",  "olaf.normal.rise_again",   "꺾이지 않는 무릎", "꺾이지 않는 무릎", 4, new[] { B, B, P, P });
            Add("Bilyar_N07_Cover",          "olaf.normal.cover",        "감싸기",           "감싸기",           2, new[] { B, B });
            Add("Bilyar_N08_WhosNext",       "olaf.normal.exploit_gap",  "다음은 누구냐",    "다음은 누구냐",    1, new[] { P });
            Add("Bilyar_N09_Vanguard",       "olaf.normal.first_strike", "선봉",             "선봉",             2, new[] { P, B });
            Add("Bilyar_N10_OpenWound",      "olaf.normal.aim_weakness", "벌어진 상처",      "벌어진 상처",      3, new[] { P, P, C });
            Add("Bilyar_N11_SliceThin",      "olaf.normal.slice_thin",   "저며내기",         "저며내기",         2, new[] { C, C });

            // 17.3 활성 결투 15종 (보유 클립 전체 1:1 매칭)
            Add("Bilyar_D01_Blodorn",        "olaf.duel.standard",       "블로드외른",       "블로드외른",       2, new[] { C, C });
            Add("Bilyar_D02_Holmganga",      "olaf.duel.tenacious",      "홀름강",           "홀름강",           3, new[] { C, C, B });
            Add("Bilyar_D03_SingleCut",      "olaf.duel.single_cut",     "배 가르기",        "배 가르기",        1, new[] { C });
            Add("Bilyar_D04_Frenzy",         "olaf.duel.mad_bite",       "광란",             "광란",             3, new[] { P, P, C });
            Add("Bilyar_D05_Svinfylking",    "olaf.duel.blood_charge",   "스빈퓔킹",         "스빈퓔킹",         2, new[] { P, C });
            Add("Bilyar_D06_ToughVeteran",   "olaf.duel.hold_on",        "질긴 노병",        "질긴 노병",        3, new[] { P, P, P });
            Add("Bilyar_D07_SelfCut",        "olaf.duel.self_cut",       "제살깎기",         "제살깎기",         2, new[] { B, P });
            Add("Bilyar_D08_NoRetreat",      "olaf.duel.no_retreat",     "이번엔 도망치지 않아", "이번엔 도망치지 않아", 2, new[] { B, B });
            Add("Bilyar_D09_HeadOn",         "olaf.duel.head_on",        "정면승부",         "정면승부",         2, new[] { B, B });
            Add("Bilyar_D10_WarCry",         "olaf.duel.fortify",        "함성",             "함성",             3, new[] { C, P, B });
            Add("Bilyar_D11_DeeperWound",    "olaf.duel.blood_price",    "상처가 깊을수록",  "상처가 깊을수록",  2, new[] { B, C });
            Add("Bilyar_D12_CupOfOath",      "olaf.duel.blood_oath",     "맹세의 잔",        "맹세의 잔",        2, new[] { C, C });
            Add("Bilyar_D13_WhateverComes",  "olaf.duel.whatever_comes", "닥치는 대로",      "닥치는 대로",      5, new[] { P, P, P, B, B });
            Add("Bilyar_D14_Glima",          "olaf.duel.honorable_fight","글리마",           "글리마",           1, new[] { B });
            Add("Bilyar_D15_Einvigi",        "olaf.duel.single_combat",  "에인비기",         "에인비기",         3, new[] { C, C, B });

            // 17.4 도사림 7종 (굴림 없음 — NonDamage)
            Add("Bilyar_P01_Bloto",          "olaf.preparation.bloto",                    "블로토",          "블로토",          1, new[] { B }, nonDmg: true);
            Add("Bilyar_P02_BloodBrothers",  "olaf.preparation.blood_oath",               "피를 나눈 형제",  "피를 나눈 형제",  1, new[] { B }, nonDmg: true);
            Add("Bilyar_P03_ShamefulRelief", "olaf.preparation.breath_bought_with_blood", "수치스러운 안도", "수치스러운 안도", 1, new[] { B }, nonDmg: true);
            Add("Bilyar_P04_CalmMadness",    "olaf.preparation.calm_madness",             "광기를 재우다",   "광기를 재우다",   1, new[] { B }, nonDmg: true);
            Add("Bilyar_P05_BloodBlade",     "olaf.preparation.erase_wound",              "피를 먹은 칼날",  "피를 먹은 칼날",  1, new[] { C }, nonDmg: true);
            Add("Bilyar_P06_CloudedMind",    "olaf.preparation.devour_stagger",           "흐린 정신",       "흐린 정신",       1, new[] { B }, nonDmg: true);
            Add("Bilyar_P07_CorneredBeast",  "olaf.preparation.last_resistance",          "궁지의 짐승",     "궁지의 짐승",     1, new[] { B }, nonDmg: true);

            // 17.5 위세 3형 (합 없는 준비 행동; 곰의 일격만 직접 피해 타격 1회)
            Add("Bilyar_R01_RuneCarving",    "olaf.prestige.rune_carving", "룬 비문",    "룬 비문",    1, new[] { P }, nonDmg: true);
            Add("Bilyar_R02_BearStrike",     "olaf.prestige.berserk",      "곰의 일격",  "곰의 일격",  1, new[] { B }, nonDmg: false);
            Add("Bilyar_R03_Ragnarok",       "olaf.prestige.ragnarok",     "라그나로크", "라그나로크", 1, new[] { B }, nonDmg: true);
        }

        private static void AddMyeongseongCanonicalSpecs(List<CanonicalSkillSpec> list)
        {
            HitKind C = HitKind.Cut, P = HitKind.Pierce, B = HitKind.Blunt;
            void Add(string file, string id, string name, string clip, int rolls, HitKind[] types,
                PresentationWeaponState wState, float dist, bool ranged, string approach, bool nonDmg = false)
            {
                list.Add(new CanonicalSkillSpec
                {
                    FileName = file, SkillId = id, CharacterKey = "yujin", DisplayName = name,
                    AnimDir = MSAnimDir, ClipName = clip, RollCount = rolls, PerRollTypes = types,
                    ClashDist = dist, AttackDist = ranged ? dist + 0.4f : dist - 0.25f, IsRanged = ranged,
                    WeaponState = wState, ApproachClipName = approach, NonDamage = nonDmg
                });
            }

            // 18.1 무기 3종 공용 공격 템플릿 (규칙 정본: 백우 3굴림 관통 / 적설 2굴림 타격 / 낙일 1굴림 절단)
            Add("MS_W_Baeku_NormalRed",   "yujin.weapon.baeku.normal_red",    "백우 RED 평타 (3굴림)",    "백우 RED 평타", 3, new[] { P, P, P }, PresentationWeaponState.Slot0_Baeku, 4.4f, true, "백우_전투이동");
            Add("MS_W_Baeku_DuelRed",     "yujin.weapon.baeku.duel_red",      "백우 RED 결투 (3굴림)",    "백우 RED 결투", 3, new[] { P, P, P }, PresentationWeaponState.Slot0_Baeku, 4.4f, true, "백우_전투이동");
            Add("MS_W_Baeku_Blue",        "yujin.weapon.baeku.blue",          "백우 BLUE (3굴림)",        "백우 BLUE",     3, new[] { P, P, P }, PresentationWeaponState.Slot0_Baeku, 4.4f, true, "백우_전투이동");

            Add("MS_W_Jeokseol_NormalRed","yujin.weapon.jeokseol.normal_red", "적설 RED 평타 (2굴림)",    "적설 RED 평타", 2, new[] { B, B },    PresentationWeaponState.Slot2_Jeokseol, 3.1f, false, "적설_전투이동");
            Add("MS_W_Jeokseol_DuelRed",  "yujin.weapon.jeokseol.duel_red",   "적설 RED 결투 (2굴림)",    "적설 RED 결투", 2, new[] { B, B },    PresentationWeaponState.Slot2_Jeokseol, 3.1f, false, "적설_전투이동");
            Add("MS_W_Jeokseol_Blue",     "yujin.weapon.jeokseol.blue",       "적설 BLUE (2굴림)",        "적설 BLUE",     2, new[] { B, B },    PresentationWeaponState.Slot2_Jeokseol, 3.1f, false, "적설_전투이동");

            Add("MS_W_Nakil_NormalRed",   "yujin.weapon.nakil.normal_red",    "낙일 RED 평타 (1굴림)",    "낙일 RED 평타", 1, new[] { C },       PresentationWeaponState.Slot1_Nakil, 2.6f, false, "낙일_전투이동");
            Add("MS_W_Nakil_DuelRed",     "yujin.weapon.nakil.duel_red",      "낙일 RED 결투 (1굴림)",    "낙일 RED 결투", 1, new[] { C },       PresentationWeaponState.Slot1_Nakil, 2.6f, false, "낙일_전투이동");
            Add("MS_W_Nakil_Blue",        "yujin.weapon.nakil.blue",          "낙일 BLUE (1굴림)",        "낙일 BLUE",     1, new[] { C },       PresentationWeaponState.Slot1_Nakil, 2.6f, false, "낙일_전투이동");

            // 고유 모션 보유 스킬 (18.3~18.6)
            Add("MS_N03_LedgerCleanup",   "yujin.normal.ledger_cleanup",      "장부 정리",                "장부 정리",          3, new[] { P, P, P }, PresentationWeaponState.KeepCurrent, 3.0f, false, "백우_전투이동");
            Add("MS_D03_Jupil",           "yujin.duel.designate_target",      "주필(朱筆)",               "주필(朱筆)",         2, new[] { B, B },    PresentationWeaponState.KeepCurrent, 2.8f, false, "적설_전투이동");
            Add("MS_D04_Mumyeong",        "yujin.duel.into_shadows",          "눈속임 · 무명(無名)",      "눈속임 · 무명(無名)",2, new[] { P, P },    PresentationWeaponState.KeepCurrent, 2.8f, false, "백우_전투이동");
            Add("MS_D11_Trap",            "yujin.duel.trap",                  "심어 둔 불안 (덫 던지기)", "덫 던지기",          2, new[] { P, P },    PresentationWeaponState.KeepCurrent, 3.4f, true,  "백우_전투이동");

            // 도사림 (18.5 — 굴림 없음 NonDamage)
            Add("MS_P01_Norimsu",         "yujin.preparation.read",           "노림수",                   "노림수",             1, new[] { P }, PresentationWeaponState.KeepCurrent, 3.0f, false, "백우_전투이동", nonDmg: true);
            Add("MS_P02_Chaksugum",       "yujin.preparation.advance_pay",    "착수금",                   "착수금",             1, new[] { P }, PresentationWeaponState.KeepCurrent, 3.0f, false, "백우_전투이동", nonDmg: true);
            Add("MS_P06_Jajung",          "yujin.preparation.hold_breath",    "자중(自重)",               "자중(自重)",         1, new[] { B }, PresentationWeaponState.KeepCurrent, 3.0f, false, "백우_전투이동", nonDmg: true);
            Add("MS_P07_Gusang",          "yujin.preparation.sharpen",        "구상(構想)",               "구상(構想)",         1, new[] { C }, PresentationWeaponState.KeepCurrent, 3.0f, false, "백우_전투이동", nonDmg: true);
            Add("MS_P_Hwanhyeong_Baeku",  "yujin.preparation.hwanhyeong.baeku",    "환형 · 백우",         "환형 (백우)",        1, new[] { P }, PresentationWeaponState.Slot0_Baeku,    3.0f, false, "백우_전투이동", nonDmg: true);
            Add("MS_P_Hwanhyeong_Jeokseol","yujin.preparation.hwanhyeong.jeokseol","환형 · 적설",         "환형 (적설)",        1, new[] { B }, PresentationWeaponState.Slot2_Jeokseol, 3.0f, false, "적설_전투이동", nonDmg: true);
            Add("MS_P_Hwanhyeong_Nakil",  "yujin.preparation.hwanhyeong.nakil",    "환형 · 낙일",         "환형 (낙일)",        1, new[] { C }, PresentationWeaponState.Slot1_Nakil,    3.0f, false, "낙일_전투이동", nonDmg: true);

            // 위세 (18.6)
            Add("MS_R01_Poseok",          "yujin.prestige.prep_work",         "포석(布石)",               "처형 준비",          1, new[] { P }, PresentationWeaponState.KeepCurrent, 3.0f, false, "낙일_전투이동", nonDmg: true);
            Add("MS_R02_Ilsacheonri",     "yujin.prestige.certain_execution", "일사천리(一瀉千里)",       "처형 마무리",        1, new[] { C }, PresentationWeaponState.Slot1_Nakil, 2.5f, false, "낙일_전투이동", nonDmg: false);
        }

        private static void AddHifumiCanonicalSpecs(List<CanonicalSkillSpec> list)
        {
            HitKind C = HitKind.Cut, P = HitKind.Pierce, B = HitKind.Blunt;
            void Add(string file, string id, string name, string clip, int rolls, HitKind[] types, bool nonDmg = false, float dist = 2.2f)
            {
                list.Add(new CanonicalSkillSpec
                {
                    FileName = file, SkillId = id, CharacterKey = "hifumi", DisplayName = name,
                    AnimDir = HifumiAnimDir, ClipName = clip, RollCount = rolls, PerRollTypes = types,
                    ClashDist = dist, AttackDist = dist - 0.25f, IsRanged = false,
                    WeaponState = PresentationWeaponState.Unsheathed, ApproachClipName = "전투 이동 모션", NonDamage = nonDmg
                });
            }

            // 19.5 결투 11종 (19.9 정확한 굴림 수 + 굴림별 타입)
            Add("Hifumi_DA_Yukcham",         "hifumi.duel.yukcham",              "육참(肉斬)",               "육참",             4, new[] { C, C, C, P });
            Add("Hifumi_DB_Goldan",          "hifumi.duel.goldan",               "골단(骨斷)",               "골단",             2, new[] { C, P });
            Add("Hifumi_DC_RecklessBet",     "hifumi.duel.reckless_bet",         "모 아니면 도(一か八か)",   "모 아니면 도",     5, new[] { P, P, P, P, P });
            Add("Hifumi_DE_RaiseStake",      "hifumi.duel.e.raise_stake",        "웃돈(上乗せ)",             "웃돈",             2, new[] { C, P });
            Add("Hifumi_DG_DoubleOrNothing", "hifumi.duel.g.double_or_nothing",  "칼끝에 건 판돈",           "칼끝에 건 판돈",   3, new[] { P, B, B });
            Add("Hifumi_DH_ShakeFate",       "hifumi.duel.h.shake_fate",         "던져진 주사위",            "던져진 주사위",    2, new[] { B, B });
            Add("Hifumi_DI_Iljasangjeon",    "hifumi.duel.i.engrave_body",       "일자상전(一子相傳)",       "일자상전",         4, new[] { C, C, C, C });
            Add("Hifumi_DJ_RollCompendium",  "hifumi.duel.j.roll_compendium",    "노름꾼의 셈",              "노름꾼의 셈",      3, new[] { P, B, B });
            Add("Hifumi_DK_FlipTable",       "hifumi.duel.k.flip_table",         "셈 무르기(御破算)",        "셈 무르기",        3, new[] { C, P, P });
            Add("Hifumi_DL_Provoke",         "hifumi.duel.l.provoke",            "유인(誘い)",               "유인",             2, new[] { C, C });
            Add("Hifumi_DM_CleanseAll",      "hifumi.duel.m.cleanse_all",        "물에 흘려보내기(水に流す)","물에 흘려보내기",  2, new[] { P, P });

            // 19.6 평타 11종 (19.9 정확한 굴림 수 + 굴림별 타입)
            Add("Hifumi_N01_SmallChange",    "hifumi.normal.small_change",       "푼돈 걸기",                "푼돈 걸기",        2, new[] { B, B });
            Add("Hifumi_N02_BoldJudgment",   "hifumi.normal.bold_judgment",      "허세(はったり)",           "허세",             3, new[] { C, P, P });
            Add("Hifumi_N03_Matbegi",        "hifumi.normal.mutual_destruction", "맞베기(相討ち)",           "맞베기",           1, new[] { C }); // 굴림 없음 고정 피해 1타
            Add("Hifumi_N04_Seigan",         "hifumi.normal.seigan",             "세이간(正眼)",             "세이간",           3, new[] { C, C, P });
            Add("Hifumi_N05_Ryobari",        "hifumi.normal.ryobari",            "료바리(両張り)",           "료바리",           2, new[] { C, C });
            Add("Hifumi_N06_Sutebachi",      "hifumi.normal.sutebachi",          "자포자기(捨て鉢)",         "자포자기",         2, new[] { P, P });
            Add("Hifumi_N07_Yakuotoshi",     "hifumi.normal.yakuotoshi",         "액땜(厄落とし)",           "액땜",             2, new[] { C, P });
            Add("Hifumi_N08_Shichiire",      "hifumi.normal.shichiire",          "전당 잡히기(質入れ)",      "전당 잡히기",      3, new[] { C, P, P });
            Add("Hifumi_N09_Kote",           "hifumi.normal.kote",               "코테(小手)",               "코테",             2, new[] { C, C });
            Add("Hifumi_N10_Tsuki",          "hifumi.normal.tsuki",              "끗발(ツキ)",               "끗발",             2, new[] { B, B });
            Add("Hifumi_N11_Karasugane",     "hifumi.normal.karasugane",         "가라스가네(烏金)",         "가라스가네",       1, new[] { B });

            // 19.3 반격 2종 (절단 고정)
            Add("Hifumi_C01_CommonCounter",  "hifumi.counter.common",            "공용 반격",                "공용 반격",        1, new[] { C });
            Add("Hifumi_C02_GoldanCounter",  "hifumi.counter.goldan",            "골단 반격",                "골단 반격",        1, new[] { C });

            // 19.7 도사림 8종 (NonDamage)
            Add("Hifumi_P01_PokerFace",      "hifumi.preparation.poker_face",    "가죽 한 겹(皮一枚)",       "가죽 한 겹",       1, new[] { B }, nonDmg: true);
            Add("Hifumi_P02_EngraveBone",    "hifumi.preparation.engrave_bone",  "각골(刻骨)",               "각골",             1, new[] { B }, nonDmg: true);
            Add("Hifumi_P03_GiveFlesh",      "hifumi.preparation.give_flesh",    "살은 내주지",              "살은 내주지",      1, new[] { B }, nonDmg: true);
            Add("Hifumi_P04_Mikiri",         "hifumi.preparation.fold_hand",     "미키리(見切り)",           "미키리",           1, new[] { B }, nonDmg: true);
            Add("Hifumi_P05_Sonmat",         "hifumi.preparation.sonmat",        "손맛",                     "손맛",             1, new[] { B }, nonDmg: true);
            Add("Hifumi_P06_WindRises",      "hifumi.preparation.kazetachinu",   "바람이 분다(風立ちぬ)",    "바람이 분다",      1, new[] { B }, nonDmg: true);
            Add("Hifumi_P07_Gonosen",        "hifumi.preparation.gonosen",       "고노센(後の先)",           "고노센",           1, new[] { B }, nonDmg: true);
            Add("Hifumi_P08_LoseToWin",      "hifumi.preparation.makerugakachi", "지는 게 이기는 것",        "지는 게 이기는 것",1, new[] { B }, nonDmg: true);

            // 19.8 위세 3형 (NonDamage)
            Add("Hifumi_R01_Seungbu",        "hifumi.prestige.gambler_move",     "승부(勝負)",               "승부",             1, new[] { C }, nonDmg: true);
            Add("Hifumi_R02_AllIn",          "hifumi.prestige.all_in",           "건곤일척(乾坤一擲)",       "건곤일척",         1, new[] { C }, nonDmg: true);
            Add("Hifumi_R03_Trick",          "hifumi.prestige.trick",            "속임수(イカサマ)",         "속임수",           1, new[] { C }, nonDmg: true);
        }

        private static SkillPresentationSO BuildFromSpec(string assetPath, CanonicalSkillSpec spec, BattleVfxDefinition impactVfx)
        {
            AnimationClip clip = LoadClip(spec.AnimDir, spec.ClipName);
            AnimationClip approach = !string.IsNullOrEmpty(spec.ApproachClipName) ? LoadClip(spec.AnimDir, spec.ApproachClipName) : null;

            var so = LoadOrCreate<SkillPresentationSO>(assetPath);
            so.SkillId = spec.SkillId;
            so.CharacterKey = spec.CharacterKey;
            so.DisplayName = spec.DisplayName;
            so.DefaultClip = clip;
            so.DefaultClashDistance = spec.ClashDist;
            so.DefaultAttackDistance = spec.AttackDist;
            so.IsRangedSkill = spec.IsRanged;
            so.InitialWeaponState = spec.WeaponState;
            so.ApproachClipOverride = approach;
            so.RollSegments.Clear();

            List<DetectedRollFrames> frames = AnimationClipImpactAnalyzer.AnalyzeClip(clip, spec.RollCount, spec.NonDamage);

            for (int r = 0; r < frames.Count; r++)
            {
                DetectedRollFrames df = frames[r];
                HitKind hk = (spec.PerRollTypes != null && spec.PerRollTypes.Length > 0)
                    ? spec.PerRollTypes[Mathf.Min(r, spec.PerRollTypes.Length - 1)]
                    : HitKind.Cut;

                PresentationReactionType reaction = MapHitKindToReaction(hk);
                string kindKr = hk == HitKind.Cut ? "절단" : (hk == HitKind.Pierce ? "관통" : "타격");

                var seg = new RollSegmentData
                {
                    RollIndex = r,
                    RollId = $"{spec.SkillId}_r{r}",
                    Label = spec.NonDamage ? "준비 연출" : $"Roll {r + 1} ({kindKr})",
                    IsNonDamageRoll = spec.NonDamage,
                    Clip = null,
                    StartFrame = df.StartFrame,
                    SlowFrame = df.SlowFrame,
                    HitFrame = df.HitFrame,
                    EndFrame = df.EndFrame,
                    BlendInSeconds = 0.08f,
                    BlendOutSeconds = 0.08f,
                    BasePlaybackSpeed = 1.0f,
                    SlowMotionSpeed = 0.10f,
                    OneSidedPlaybackSpeed = 1.38f,
                    WeaponState = spec.WeaponState,
                    DefaultReaction = reaction,
                    DefaultImpactSocket = PresentationSocketType.Chest
                };

                if (!spec.NonDamage)
                {
                    seg.HitMarkers.Add(new PresentationHitMarkerData
                    {
                        MarkerId = $"r{r}_hit0",
                        Frame = df.HitFrame,
                        AppliesCombatDamage = true,
                        ImpactSocket = PresentationSocketType.Chest,
                        ReactionType = reaction,
                        HitStopDuration = hk == HitKind.Blunt ? 0.07f : 0.05f,
                        HitStopScope = PresentationHitStopScope.BothCharacters,
                        TriggerCameraShake = true,
                        CameraShakeForce = hk == HitKind.Blunt ? 0.42f : 0.30f,
                        ImpactVfxDefinition = impactVfx
                    });

                    seg.Events.Add(new PresentationEventData
                    {
                        EventId = $"r{r}_trail",
                        DisplayName = "Weapon Trail",
                        EventType = PresentationEventType.Weapon,
                        TriggerFrame = df.SlowFrame,
                        DurationFrames = Mathf.Max(2, df.EndFrame - df.SlowFrame),
                        Condition = PresentationEventCondition.OnClashWin,
                        TargetSide = PresentationActorSide.Attacker,
                        WeaponState = PresentationWeaponState.TrailOn,
                        CancelOnClashLose = true,
                        StopOnSegmentEnd = true
                    });
                }

                so.RollSegments.Add(seg);
            }

            EditorUtility.SetDirty(so);
            return so;
        }

        private static PresentationReactionType MapHitKindToReaction(HitKind kind)
        {
            return kind switch
            {
                HitKind.Cut => PresentationReactionType.SlashHit,
                HitKind.Pierce => PresentationReactionType.LightHit,
                HitKind.Blunt => PresentationReactionType.BluntHit,
                _ => PresentationReactionType.HeavyHit
            };
        }

        private static CharacterReactionProfileSO BuildReactionProfile(
            string path, string key, string displayName,
            AnimationClip idle, AnimationClip move, AnimationClip retreat,
            AnimationClip clashLose, AnimationClip lightHit, AnimationClip heavyHit,
            AnimationClip stagger, AnimationClip partBreak, AnimationClip death)
        {
            var p = LoadOrCreate<CharacterReactionProfileSO>(path);
            p.CharacterKey = key;
            p.DisplayName = displayName;
            p.IdleClip = idle;
            p.CombatMoveClip = move;
            p.CombatRetreatClip = retreat;
            p.ClashLoseClip = clashLose;
            p.LightHitClip = lightHit;
            p.HeavyHitClip = heavyHit;
            p.SlashHitClip = heavyHit;
            p.BluntHitClip = heavyHit;
            p.KnockbackClip = clashLose ?? heavyHit;
            p.StaggerClip = stagger;
            p.PartBreakClip = partBreak;
            p.DeathClip = death;
            EditorUtility.SetDirty(p);
            return p;
        }

        private static AnimationClip LoadClip(string dir, string clipName)
        {
            return AssetDatabase.LoadAssetAtPath<AnimationClip>($"{dir}/{clipName}.anim");
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            T created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath);
            Directory.CreateDirectory(full);
            AssetDatabase.Refresh();
        }
    }
}
#endif
