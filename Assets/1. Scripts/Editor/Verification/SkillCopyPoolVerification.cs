#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 12-01 스킬 사본 모델(규칙서 13.1 · 15장) EditMode 검증 — 보유 풀 · 장착 단계 · 합성 · 저장 · 전투 단계 창구.
/// 메뉴 Project Abyss/검증/스킬 사본 보유 풀 (또는 SkillCopyPoolVerification.Run()).
/// </summary>
public static class SkillCopyPoolVerification
{
    [MenuItem("Project Abyss/검증/스킬 사본 보유 풀")]
    public static void Run()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("EditMode only");

        int pass = 0, fail = 0;
        void Check(string name, bool ok)
        {
            if (ok) { pass++; Debug.Log("[SkillCopyPool] PASS " + name); }
            else { fail++; Debug.LogError("[SkillCopyPool] FAIL " + name); }
        }

        SkillDefinition Make(string name, ActionType type)
        {
            var d = ScriptableObject.CreateInstance<SkillDefinition>();
            d.name = name;
            d.ActionType = type;
            return d;
        }

        var a = Make("VERIFY_COPY_A", ActionType.Duel);
        var b = Make("VERIFY_COPY_B", ActionType.Duel);
        var c = Make("VERIFY_COPY_C", ActionType.Duel);
        var n = Make("VERIFY_COPY_N", ActionType.NormalAttack);
        var source = ScriptableObject.CreateInstance<CharacterCombatLoadout>();

        try
        {
            source.DuelSkills.Add(a);
            source.DuelSkillPool.AddRange(new[] { a, b, c });
            source.NormalSkillPool.Add(n);

            var loadout = new CharacterSkillLoadoutRuntime(null, source);
            string reason;

            // 시작 — 장착한 카드는 기본 사본 1장으로 시작
            Check("C1 시작 장착 카드는 기본 사본 1장",
                loadout.Owns(a) && loadout.GetCopyCount(a, 0) == 1 &&
                loadout.GetEquippedLevel(a) == 0 && loadout.IsEquipped(a));

            // 획득 — 같은 카드를 또 얻으면 사본이 는다
            loadout.TryAcquire(a, out reason);
            loadout.TryAcquire(a, out reason);
            Check("C2 같은 카드 획득 = 사본 수 증가", loadout.GetCopyCount(a, 0) == 3);

            // 같은 스킬 1장만 장착
            loadout.TryEquip(a, out reason);
            Check("C3 같은 스킬은 한 칸에만 장착",
                loadout.GetEquipped(ActionType.Duel).Count(x => x == a) == 1);

            // 합성 — 장착 중인 사본이 재료여도 칸은 비지 않고 합쳐진 사본이 들어간다
            bool merged = loadout.TryMerge(a, 0, out reason);
            Check("C4 기본 2장 → + 1장 (장착 사본이 재료 · 칸 유지)",
                merged && loadout.GetCopyCount(a, 0) == 1 &&
                loadout.GetCopyCount(a, 1) == 1 &&
                loadout.IsEquipped(a) && loadout.GetEquippedLevel(a) == 1);

            Check("C5 같은 단계 2장이 없으면 합성 불가",
                !loadout.TryMerge(a, 0, out reason) &&
                !loadout.TryMerge(a, 1, out reason) &&
                loadout.GetCopyCount(a, 1) == 1);

            // + 2장 → ++
            loadout.TryAcquire(a, 1, out reason);
            bool merged2 = loadout.TryMerge(a, 1, out reason);
            Check("C6 + 2장 → ++ 1장 · 장착 사본이 ++",
                merged2 && loadout.GetCopyCount(a, 1) == 0 &&
                loadout.GetCopyCount(a, 2) == 1 && loadout.GetEquippedLevel(a) == 2);
            Check("C7 ++는 더 합칠 수 없다", !loadout.TryMerge(a, 2, out reason));

            // 사본 단계별 장착
            Check("C8 가진 단계 사본만 장착 가능",
                loadout.TryEquip(a, 0, out reason) && loadout.GetEquippedLevel(a) == 0 &&
                !loadout.TryEquip(a, 1, out reason) && loadout.GetEquippedLevel(a) == 0 &&
                loadout.TryEquip(a, 2, out reason) && loadout.GetEquippedLevel(a) == 2);

            // 교체 — 다른 스킬로 바꾸면 옛 스킬의 장착 단계는 사라지고 새 스킬은 가진 최고 단계
            loadout.TryAcquire(b, out reason);
            bool replaced = loadout.TryReplaceInMaintenance(a, b, out reason);
            Check("C9 교체 — 새 스킬 기본 사본 장착 · 옛 스킬은 풀에 남는다",
                replaced && loadout.IsEquipped(b) && !loadout.IsEquipped(a) &&
                loadout.GetEquippedLevel(b) == 0 && loadout.GetEquippedLevel(a) == 0 &&
                loadout.Owns(a) && loadout.GetCopyCount(a, 2) == 1);

            // 전투가 묻는 창구 — 장착 사본 단계 우선, 장착 중이 아닌 스킬은 직접 정한 값
            var state = new SkillUpgradeState { EquippedSource = loadout };
            loadout.TryReplaceInMaintenance(b, a, out reason); // a(++) 다시 장착
            state.TrySetLevel(a, 0);                           // 직접 정한 값은 장착 스킬에서 무시된다
            state.TrySetLevel(c, 2);                           // 장착하지 않은 스킬은 직접 정한 값
            Check("C10 전투 단계 창구 = 장착 사본 단계(장착 중이 아니면 직접 값)",
                state.GetLevel(a) == 2 && state.GetLevel(c) == 2 &&
                state.GetLevel(b) == 0);

            // 저장 · 복원 왕복
            var saved = loadout.CaptureState();
            var restored = new CharacterSkillLoadoutRuntime(null, source);
            bool restoreOk = restored.TryRestoreState(saved, out reason);
            Check("C11 저장 · 복원 — 사본 수 · 장착 단계 그대로",
                restoreOk &&
                restored.GetCopyCount(a, 2) == 1 && restored.GetCopyCount(a, 0) == 1 &&
                restored.GetCopyCount(b, 0) == 1 &&
                restored.IsEquipped(a) && restored.GetEquippedLevel(a) == 2);

            // 옛 저장(ID만) — 보유 스킬마다 기본 단계 1장
            var old = new CharacterSkillLoadoutState();
            old.DuelSkillIds.Add(a.SkillId);
            old.OwnedSkillIds.Add(a.SkillId);
            old.OwnedSkillIds.Add(b.SkillId);
            var fromOld = new CharacterSkillLoadoutRuntime(null, source);
            bool oldOk = fromOld.TryRestoreState(old, out reason);
            Check("C12 옛 저장은 기본 단계 1장으로 읽는다",
                oldOk && fromOld.GetCopyCount(a, 0) == 1 &&
                fromOld.GetCopyCount(b, 0) == 1 && fromOld.GetEquippedLevel(a) == 0);

            // 깨진 저장은 거부하고 상태를 바꾸지 않는다
            var broken = new CharacterSkillLoadoutState();
            broken.DuelSkillIds.Add(a.SkillId);
            broken.DuelSkillLevels.Add(2);
            broken.Copies.Add(new SkillCopyRecord { SkillId = a.SkillId, Level = 0, Count = 1 });
            Check("C13 장착 사본이 풀에 없으면 복원 거부(상태 유지)",
                !restored.TryRestoreState(broken, out reason) &&
                restored.GetEquippedLevel(a) == 2);

            // 골드 합성 — 단계 무관 같은 비용, 부족하면 변화 없음
            var gold = new CharacterSkillLoadoutRuntime(null, source);
            gold.TryAcquire(c, out reason);
            gold.TryAcquire(c, out reason);
            var run = new RunProgressionState();
            run.AddGold(130);
            bool paid = SkillUpgradeService.TryMergeSkill(run, gold, c, 0, out reason);
            Check("C14 합성 비용 결투 125G · 성공 시 골드 차감",
                paid && run.Gold == 5 && gold.GetCopyCount(c, 1) == 1);
            gold.TryAcquire(c, 1, out reason);
            bool noGold = SkillUpgradeService.TryMergeSkill(run, gold, c, 1, out reason);
            Check("C15 골드 부족 — 합성 없음 · 골드 그대로",
                !noGold && run.Gold == 5 && gold.GetCopyCount(c, 1) == 2);
            run.AddGold(120);
            bool paid2 = SkillUpgradeService.TryMergeSkill(run, gold, c, 1, out reason);
            Check("C16 + → ++ 도 같은 비용",
                paid2 && run.Gold == 0 && gold.GetCopyCount(c, 2) == 1);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(a);
            UnityEngine.Object.DestroyImmediate(b);
            UnityEngine.Object.DestroyImmediate(c);
            UnityEngine.Object.DestroyImmediate(n);
            UnityEngine.Object.DestroyImmediate(source);
        }

        Debug.Log($"[SkillCopyPool] 결과 {pass} 통과 / {fail} 실패");
        if (fail > 0)
            throw new Exception($"SkillCopyPoolVerification {fail}건 실패");
    }
}
#endif
