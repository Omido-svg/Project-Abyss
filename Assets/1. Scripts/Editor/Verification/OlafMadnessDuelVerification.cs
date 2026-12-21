#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 12-16 빌야르 수치 1묶음 EditMode 검증 — 규칙서 17.2 다음은 누구냐 · 17.3 광기 소비 결투 2장
/// (방패 깨물기 · 베르세르크스강그르)의 에셋 값 · 강화 · 로드아웃 · 굴림 수 구간.
/// 전투 동작(광기 소비 · 공포 · 승리 출혈 · 굴림 수 · 위력 감소 · 최고 구간 출혈)은 Play 모드에서 확인.
/// 메뉴 Project Abyss/검증/빌야르 광기 소비 결투 (또는 OlafMadnessDuelVerification.Run()).
/// </summary>
public static class OlafMadnessDuelVerification
{
    private const string Root = "Assets/2. Data/Progression/PhaseE/TEMP_BALANCE_V1/Skills/Olaf/";
    private const string LoadoutPath = "Assets/2. Data/Characters/Design2026/Olaf/Olaf_TODO_Loadout.asset";

    [MenuItem("Project Abyss/검증/빌야르 광기 소비 결투")]
    public static void Run()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("EditMode only");

        int pass = 0, fail = 0;
        void Check(string name, bool ok)
        {
            if (ok) { pass++; Debug.Log("[OlafMadnessDuel] PASS " + name); }
            else { fail++; Debug.LogError("[OlafMadnessDuel] FAIL " + name); }
        }

        bool Ranges(SkillDefinition d, params (int min, int max)[] expected) =>
            d != null && d.Rolls != null && d.Rolls.Count == expected.Length &&
            d.Rolls.Select((r, i) => r != null && r.DiceMode == DicePowerMode.AbsoluteRange &&
                                     r.SafeMinPower == expected[i].min && r.SafeMaxPower == expected[i].max).All(x => x);

        bool AllPierce(SkillDefinition d) =>
            d?.Rolls != null && d.Rolls.All(r => r != null && r.OverridePhysicalType &&
                                                 r.PhysicalType == PhysicalDamageType.Pierce);

        bool Upgrade(SkillDefinition d, int u1, int u2) =>
            d?.UpgradeProfile != null &&
            d.UpgradeProfile.Upgrade1.AllRollMinPowerDelta == u1 && d.UpgradeProfile.Upgrade1.AllRollMaxPowerDelta == u1 &&
            d.UpgradeProfile.Upgrade2.AllRollMinPowerDelta == u2 && d.UpgradeProfile.Upgrade2.AllRollMaxPowerDelta == u2;

        // ── 다음은 누구냐(17.2 · 16 · 17~24 · 관통 · 강화 +3 / +3) ──
        var next = AssetDatabase.LoadAssetAtPath<SkillDefinition>(Root + "Normal/Olaf_N_11.asset");
        Check("N1 다음은 누구냐 id", next?.SkillId == OlafSkillIds.ExploitGap);
        Check("N2 16 · 17~24", next != null && next.BasePower == 16 && Ranges(next, (17, 24)));
        Check("N3 관통 · 파괴 권한", AllPierce(next) && next.CanBreakPart);
        Check("N4 강화 +3 / +3", Upgrade(next, 3, 3));

        // ── 방패 깨물기(17.3 · RED · 유틸형 · 2·1 · 14 · 16~21 / 12~25 · 관통 · 관통 · 강화 +2 / +2) ──
        var bite = AssetDatabase.LoadAssetAtPath<SkillDefinition>(Root + "Duel/Olaf_D_22.asset");
        Check("S1 방패 깨물기 id · 결투", bite?.SkillId == OlafSkillIds.ShieldBite && bite.ActionType == ActionType.Duel);
        Check("S2 RED · 유틸형(파괴 권한 없음)", bite != null && bite.Color == SkillColor.Red && !bite.CanBreakPart);
        Check("S3 2굴림 · 빛 1", bite != null && bite.ExchangeRollCount == 2 && PowerFormulaService.GetEffectiveEnergyCost(bite) == 1);
        Check("S4 14 · 16~21 / 12~25", bite != null && bite.BasePower == 14 && Ranges(bite, (16, 21), (12, 25)));
        Check("S5 관통 · 관통", AllPierce(bite));
        Check("S6 강화 +2 / +2", Upgrade(bite, 2, 2));
        Check("S7 광기 소비량 2", OlafMadnessMechanic.ShieldBiteMadnessCost == 2);
        Check("S8 공포 3턴(12-16 사용자 — 블로토와 같음)", OlafFearStatus.DefaultDuration == 3);

        // ── 베르세르크스강그르(17.3 · RED · 파괴형 · 빛 2 · 2~5굴림 · 2굴림 값 13~20 · 전부 관통 · 강화 +1 / +2) ──
        var bers = AssetDatabase.LoadAssetAtPath<SkillDefinition>(Root + "Duel/Olaf_D_23.asset");
        Check("B1 베르세르크스강그르 id · 결투", bers?.SkillId == OlafSkillIds.Berserksgangr && bers.ActionType == ActionType.Duel);
        Check("B2 RED · 파괴형", bers != null && bers.Color == SkillColor.Red && bers.CanBreakPart);
        Check("B3 시트 2굴림 · 빛 2", bers != null && bers.ExchangeRollCount == 2 && PowerFormulaService.GetEffectiveEnergyCost(bers) == 2);
        Check("B4 굴림 칸 5개 모두 13~20(2굴림 값)", bers != null && bers.BasePower == 12 &&
                                               Ranges(bers, (13, 20), (13, 20), (13, 20), (13, 20), (13, 20)));
        Check("B5 전부 관통", AllPierce(bers));
        Check("B6 강화 +1 / +2", Upgrade(bers, 1, 2));

        int[] expectedRolls = { 2, 2, 3, 3, 4, 4, 5, 5, 5 };
        bool bands = true;
        for (int m = 0; m <= 8; m++)
            bands &= OlafMadnessMechanic.GetBerserksgangrRollCount(m) == expectedRolls[m];
        Check("B7 구간 0~1 = 2 · 2~3 = 3 · 4~5 = 4 · 6~8 = 5", bands);

        // 위력 = 최종 굴림 수 곡선값: 2굴림 13~20에서 3굴림 −1(12~19) · 4굴림 −3(10~17) · 5굴림 −4(9~16).
        int Offset(int rolls)
        {
            PowerFormulaService.TryGetCurveValue(rolls, out int c);
            PowerFormulaService.TryGetCurveValue(2, out int two);
            return c - two;
        }
        Check("B8 위력 차 0 / −1 / −3 / −4", Offset(2) == 0 && Offset(3) == -1 && Offset(4) == -3 && Offset(5) == -4);

        // ── 로드아웃 · id 목록 ──
        var loadout = AssetDatabase.LoadAssetAtPath<CharacterCombatLoadout>(LoadoutPath);
        Check("L1 결투 풀에 두 장", loadout?.DuelSkillPool != null &&
                                  loadout.DuelSkillPool.Contains(bite) && loadout.DuelSkillPool.Contains(bers));
        Check("L2 결투 풀 17장(규칙서 17.3)", loadout?.DuelSkillPool?.Count(x => x != null) == 17);
        Check("L3 CanonicalDuel에 두 id", OlafSkillIds.CanonicalDuel.Contains(OlafSkillIds.ShieldBite) &&
                                          OlafSkillIds.CanonicalDuel.Contains(OlafSkillIds.Berserksgangr));

        Debug.Log($"[OlafMadnessDuel] {pass}/{pass + fail} PASS");
    }
}
#endif
