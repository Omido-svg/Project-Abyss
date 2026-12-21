#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 13b 전투 보상 스킬 3택 1(규칙서 16.3) EditMode 검증 — 라인별 1장 · 고정 스킬 · ++ 제외 · 획득 · 런 상태 왕복.
/// 메뉴 Project Abyss/검증/전투 보상 스킬 3택 1 (또는 RunSkillRewardVerification.Run()).
/// </summary>
public static class RunSkillRewardVerification
{
    [MenuItem("Project Abyss/검증/전투 보상 스킬 3택 1")]
    public static void Run()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("EditMode only");

        int pass = 0, fail = 0;
        void Check(string name, bool ok)
        {
            if (ok) { pass++; Debug.Log("[RunSkillReward] PASS " + name); }
            else { fail++; Debug.LogError("[RunSkillReward] FAIL " + name); }
        }

        var created = new List<UnityEngine.Object>();
        SkillDefinition Make(string name, ActionType type)
        {
            var d = ScriptableObject.CreateInstance<SkillDefinition>();
            d.name = name;
            d.SkillName = name;
            d.ActionType = type;
            created.Add(d);
            return d;
        }

        var n1 = Make("VERIFY_REWARD_N1", ActionType.NormalAttack);
        var n2 = Make("VERIFY_REWARD_N2", ActionType.NormalAttack);
        var d1 = Make("VERIFY_REWARD_D1", ActionType.Duel);
        var d2 = Make("VERIFY_REWARD_D2", ActionType.Duel);
        var p1 = Make("VERIFY_REWARD_P1", ActionType.Preparation);
        var common = Make("VERIFY_REWARD_PCOMMON", ActionType.Preparation);
        var fix = Make("VERIFY_REWARD_FIXED", ActionType.Preparation);
        var source = ScriptableObject.CreateInstance<CharacterCombatLoadout>();
        created.Add(source);

        try
        {
            source.NormalSkills.Add(n1);
            source.DuelSkills.Add(d1);
            source.PreparationSkills.Add(p1);
            source.FixedSkills.Add(fix);
            source.NormalSkillPool.AddRange(new[] { n1, n2 });
            source.DuelSkillPool.AddRange(new[] { d1, d2 });
            source.CharacterPreparationPool.AddRange(new[] { p1, fix });
            source.CommonPreparationPool.Add(common);

            var loadout = new CharacterSkillLoadoutRuntime(null, source);
            string reason;

            // R1 — 라인마다 1장, 순서 평타 · 결투 · 도사림
            var offer = RunSkillRewardService.CreateOffer(loadout, new System.Random(1));
            Check("R1 3장 · 평타 · 결투 · 도사림 1장씩",
                offer.Count == 3 &&
                offer[0].ActionType == ActionType.NormalAttack &&
                offer[1].ActionType == ActionType.Duel &&
                offer[2].ActionType == ActionType.Preparation);

            // R1b — 70 보상 확장: 3장 뒤에 무작위 라인 1장(이미 나온 카드 제외) → 4택 1
            var wide = RunSkillRewardService.CreateOffer(loadout, new System.Random(1), 1);
            Check("R1b 보상 확장 4장 · 넷째는 앞 3장과 다른 카드",
                wide.Count == 4 && !wide.GetRange(0, 3).Contains(wide[3]));

            // R2 — 고정 스킬(환형)은 후보가 아니다 · 공용 도사림은 후보다
            var prep = RunSkillRewardService.GetCandidates(loadout, ActionType.Preparation);
            Check("R2 고정 스킬 제외 · 공용 도사림 포함",
                !prep.Contains(fix) && prep.Contains(common) && prep.Contains(p1));

            // R3 — 가진 카드도 나온다
            var normal = RunSkillRewardService.GetCandidates(loadout, ActionType.NormalAttack);
            Check("R3 가진 카드(장착 중)도 후보", normal.Contains(n1) && normal.Contains(n2));

            // R4 — ++ 사본을 가진 카드는 빠진다
            loadout.TryAcquire(d1, out reason);
            loadout.TryMerge(d1, 0, out reason);     // 기본 2 → +
            loadout.TryAcquire(d1, 1, out reason);
            loadout.TryMerge(d1, 1, out reason);     // + 2 → ++
            var duel = RunSkillRewardService.GetCandidates(loadout, ActionType.Duel);
            Check("R4 ++ 사본을 가진 카드 제외",
                loadout.GetCopyCount(d1, 2) == 1 && !duel.Contains(d1) && duel.Contains(d2));

            // R5 — 시드가 같으면 같은 제시
            var a = RunSkillRewardService.CreateOffer(loadout, new System.Random(77));
            var b = RunSkillRewardService.CreateOffer(loadout, new System.Random(77));
            Check("R5 같은 시드 = 같은 제시", a.SequenceEqual(b));

            // R6 — 고르면 기본 사본 1장 · 장착은 안 바뀐다
            bool granted = RunSkillRewardService.TryGrant(loadout, n2, out reason);
            Check("R6 획득 = 기본 사본 +1 · 장착 그대로",
                granted && loadout.GetCopyCount(n2, 0) == 1 && !loadout.IsEquipped(n2) &&
                loadout.IsEquipped(n1));

            // R7 — 런 상태로 담아 새 로드아웃(다음 전투)에 복원하면 보유 풀이 그대로
            var state = loadout.CaptureState();
            var next = new CharacterSkillLoadoutRuntime(null, source);
            bool restored = next.TryRestoreState(state, out reason);
            Check("R7 런 상태 왕복 — 보유 풀 · 장착 · 단계 유지",
                restored &&
                next.GetCopyCount(n2, 0) == 1 &&
                next.GetCopyCount(d1, 2) == 1 &&
                next.IsEquipped(d1) && next.GetEquippedLevel(d1) == 2 &&
                next.IsEquipped(n1) && !next.IsEquipped(n2));

            // R8 — 전투 단계 창구: 복원한 로드아웃을 묶으면 장착 사본 단계를 답한다
            var upgrades = new SkillUpgradeState { EquippedSource = next };
            Check("R8 전투 단계 창구 = 장착 사본 단계(++)", upgrades.GetLevel(d1) == 2);

            // ── 13c 제련소 · 스킬 교환 (기본 사본만 재료 · 장착 사본 재료면 결과가 그 칸에) ──
            var ex = new CharacterSkillLoadoutRuntime(null, source);   // 장착 n1 · d1 · p1, 각 기본 1장
            ex.TryAcquire(n2, out reason);                             // n2 기본 1장(미장착)

            bool okEx = ex.TryExchange(n1, n2, n2, out reason);
            Check("X1 장착 사본(n1 마지막 1장) + n2 → n2 : 결과가 n1 칸에 · n1 사본 0",
                okEx && ex.GetTotalCopyCount(n1) == 0 && ex.GetCopyCount(n2, 0) == 1 &&
                ex.IsEquipped(n2) && !ex.IsEquipped(n1) &&
                ex.GetEquipped(ActionType.NormalAttack).Count == 1);

            ex.TryAcquire(n1, out reason);
            ex.TryAcquire(n1, out reason);
            int equippedBefore = ex.GetEquipped(ActionType.NormalAttack).Count;
            bool okSame = ex.TryExchange(n1, n1, n2, out reason);   // 결과 n2가 이미 장착 중
            Check("X2 같은 스킬 2장도 재료 · 결과가 이미 장착 중이면 칸 변화 없음(미장착 재료)",
                okSame && ex.GetTotalCopyCount(n1) == 0 && ex.GetCopyCount(n2, 0) == 2 &&
                ex.GetEquipped(ActionType.NormalAttack).Count == equippedBefore);

            ex.TryAcquire(d2, out reason);
            ex.TryAcquire(d2, out reason);
            ex.TryMerge(d2, 0, out reason);                           // d2 + 1장
            bool upgradedMaterial = ex.TryExchange(d2, d1, d1, out reason);
            Check("X3 + 사본은 교환 재료가 아니다 · 실패 시 아무것도 안 바뀜",
                !upgradedMaterial && ex.GetCopyCount(d2, 1) == 1 && ex.GetCopyCount(d1, 0) == 1 &&
                ex.IsEquipped(d1));

            bool crossLine = ex.TryExchange(n2, d1, n2, out reason);
            Check("X4 다른 라인끼리는 교환 불가", !crossLine && ex.GetCopyCount(n2, 0) == 2);

            bool toFixed = ex.TryExchange(p1, common, fix, out reason);
            Check("X5 고정 스킬은 교환으로 받을 수 없다", !toFixed && ex.GetTotalCopyCount(fix) == 0);

            // 교환 결과를 담아 다음 전투에 복원
            var exNext = new CharacterSkillLoadoutRuntime(null, source);
            Check("X6 교환 뒤 런 상태 왕복",
                exNext.TryRestoreState(ex.CaptureState(), out reason) &&
                exNext.IsEquipped(n2) && !exNext.IsEquipped(n1) && exNext.GetCopyCount(d2, 1) == 1);

            // ── 스킬 매대 ──
            Check("S1 매대 가격 평타 50 · 도사림 100 · 결투 125",
                RunSkillRewardService.GetShopPrice(ActionType.NormalAttack) == 50 &&
                RunSkillRewardService.GetShopPrice(ActionType.Preparation) == 100 &&
                RunSkillRewardService.GetShopPrice(ActionType.Duel) == 125);

            var refill = RunSkillRewardService.PickForLine(loadout, ActionType.NormalAttack, new System.Random(3), exclude: n1);
            Check("S2 산 칸 보충 = 같은 라인 다른 카드", refill == n2);

            var only = RunSkillRewardService.PickForLine(loadout, ActionType.Duel, new System.Random(3), exclude: d2);
            Check("S3 보충 후보가 없으면 빈 칸(d1 ++ 제외 · d2 제외)", only == null);
        }
        finally
        {
            foreach (var o in created)
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
        }

        Debug.Log($"[RunSkillReward] 결과 {pass} 통과 / {fail} 실패");
        if (fail > 0)
            throw new Exception($"RunSkillRewardVerification {fail}건 실패");
    }
}
#endif
