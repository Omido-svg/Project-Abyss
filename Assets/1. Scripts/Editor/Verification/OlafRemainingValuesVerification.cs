#if UNITY_EDITOR
using System;
using System.Linq;
using ProjectAbyss.Abilities;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 12-16 빌야르 남은 수치 EditMode 검증 — 규칙서 17.3 함성 · 17.4 피를 나눈 형제의 네이티브 데이터 값.
/// 강화 단계별 효과(함성 ① 위세 +15 · ② 힘 2턴 / 피를 나눈 형제 ① 재생 6 · ② 7)는
/// OlafNativeAbilityRuntimeBinding이 강화 단계를 읽어 적용한다 — 전투 동작은 Play 모드에서 확인.
/// 메뉴 Project Abyss/검증/빌야르 남은 수치 (또는 OlafRemainingValuesVerification.Run()).
/// </summary>
public static class OlafRemainingValuesVerification
{
    private const string Root = "Assets/2. Data/Resources/ProjectAbyss/NativeOlaf/";

    [MenuItem("Project Abyss/검증/빌야르 남은 수치")]
    public static void Run()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("EditMode only");

        int pass = 0, fail = 0;
        void Check(string name, bool ok)
        {
            if (ok) { pass++; Debug.Log("[OlafRemaining] PASS " + name); }
            else { fail++; Debug.LogError("[OlafRemaining] FAIL " + name); }
        }

        var fortify = AssetDatabase.LoadAssetAtPath<OlafNativeAbilityDefinition>(Root + "Olaf_D_11_NativeOlaf.asset");
        var oath = AssetDatabase.LoadAssetAtPath<OlafNativeAbilityDefinition>(Root + "Olaf_P_02_NativeOlaf.asset");
        Check("F0 함성 네이티브 정의", fortify != null && fortify.StableId == OlafSkillIds.Fortify);
        Check("P0 피를 나눈 형제 네이티브 정의", oath != null && oath.StableId == OlafSkillIds.BloodOathPreparation);

        var f = fortify?.Operations ?? Array.Empty<OlafNativeEntry>();
        bool Op(OlafNativeOperation kind, int roll) =>
            f.Any(o => o.Operation == kind && o.RestrictToRoll && o.RollNumber == roll);
        Check("F1 1번째 = 출혈 2 소비 → 힘", Op(OlafNativeOperation.FortifyConsumeBleedingForStrength, 1));
        Check("F2 2번째 = 출혈 2 소비 → 신속", Op(OlafNativeOperation.FortifyConsumeBleedingForSwift, 2));
        Check("F3 3번째 = 힘 · 신속 있으면 위세", Op(OlafNativeOperation.FortifyPrestigeIfBuffsPresent, 3));

        var o2 = oath?.Operations ?? Array.Empty<OlafNativeEntry>();
        var bleed = o2.FirstOrDefault(o => o.Operation == OlafNativeOperation.OwnerBleeding);
        var regen = o2.FirstOrDefault(o => o.Operation == OlafNativeOperation.OwnerStatusImmediate && o.StatusId == StatusEffectId.Regeneration);
        Check("P1 자기 출혈 2", bleed != null && bleed.Amount == 2);
        Check("P2 재생 5 × 3턴(기본 — ① 6 / ② 7은 강화 단계 +1씩)", regen != null && regen.Amount == 5 && regen.Duration == 3);

        string summary = $"[OlafRemaining] {pass}/{pass + fail} " + (fail == 0 ? "PASS" : "FAIL");
        if (fail == 0) Debug.Log(summary); else Debug.LogError(summary);
    }
}
#endif
