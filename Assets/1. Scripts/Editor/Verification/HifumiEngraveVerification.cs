#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 12-21 히후미 「일자상전」(규칙서 19.5) EditMode 검증 — 굴림별 기본위력 · 단계 임계치(강화 포함) ·
/// 먼저 닿은 축 확정 · 전투 종료 성장 · 단계별 보상(가불 · 뼈 · 핏값 · 반격 +1) · 4단계 파괴 권한.
/// 메뉴 Project Abyss/검증/히후미 일자상전 (또는 HifumiEngraveVerification.Run()).
/// </summary>
public static class HifumiEngraveVerification
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Project Abyss/검증/히후미 일자상전")]
    public static void Run()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("EditMode only");

        int pass = 0, fail = 0;
        void Check(string name, bool ok)
        {
            if (ok) { pass++; Debug.Log("[HifumiEngrave] PASS " + name); }
            else { fail++; Debug.LogError("[HifumiEngrave] FAIL " + name); }
        }

        // ── 순수 규칙 ──
        Check("E01 굴림별 기본위력 15 / 12 / 13 / 11",
            HifumiMechanic.EngraveRollBaseDelta(0) == 0 && HifumiMechanic.EngraveRollBaseDelta(1) == -3 &&
            HifumiMechanic.EngraveRollBaseDelta(2) == -2 && HifumiMechanic.EngraveRollBaseDelta(3) == -4);
        Check("E02 임계치 8 / 12 / 18",
            HifumiMechanic.EngraveThreshold(1, 0) == 8 && HifumiMechanic.EngraveThreshold(2, 0) == 12 &&
            HifumiMechanic.EngraveThreshold(3, 0) == 18 && HifumiMechanic.EngraveThreshold(4, 0) == 0);
        Check("E03 강화 ① 6 / 9 / 14 · ② 5 / 8 / 12",
            HifumiMechanic.EngraveThreshold(1, 1) == 6 && HifumiMechanic.EngraveThreshold(2, 1) == 9 &&
            HifumiMechanic.EngraveThreshold(3, 1) == 14 && HifumiMechanic.EngraveThreshold(1, 2) == 5 &&
            HifumiMechanic.EngraveThreshold(2, 2) == 8 && HifumiMechanic.EngraveThreshold(3, 2) == 12);

        var p = new HifumiEngraveRunProgression();
        for (int i = 0; i < 7; i++) p.RecordExchangeOutcome(false, 8);
        for (int i = 0; i < 7; i++) p.RecordExchangeOutcome(true, 8);
        Check("E04 임계 전에는 축 미확정", p.Branch == HifumiEngraveBranch.None && p.Stage == 1);
        p.RecordExchangeOutcome(true, 8);
        Check("E05 먼저 닿은 축(승리) 확정 · 단계는 그대로", p.Branch == HifumiEngraveBranch.Victory && p.Stage == 1);
        p.RecordExchangeOutcome(false, 8);
        Check("E06 확정 뒤 다른 축은 적립 안 함", p.DefeatProgress == 7);
        Check("E07 전투 끝 성장 → 2굴림 · 진행 초기화", p.TryAdvance(8, 8) && p.Stage == 2 && p.VictoryProgress == 0);

        // ── 메커닉 보상 ──
        using var f = new Fixture();
        HifumiMechanic m = f.Hifumi.GetMechanic<HifumiMechanic>();
        MethodInfo reward = typeof(HifumiMechanic).GetMethod("ApplyEngraveExchangeReward", Private);
        MethodInfo clashEnd = typeof(HifumiMechanic).GetMethod("ResolveEngraveClashEnd", Private);
        MethodInfo battleEnd = typeof(HifumiMechanic).GetMethod("OnBattleEndedEngraveGrowth", Private);
        Check("E10 보상 훅 존재", m != null && reward != null && clashEnd != null && battleEnd != null);
        if (m == null || reward == null || clashEnd == null || battleEnd == null)
        {
            Summary(pass, fail);
            return;
        }

        var skill = new HifumiDuelRuntimeSkill(f.EngraveSkill);
        skill.Initialize(f.Hifumi, f.Battle._battleEvent);
        long nextId = 900000;
        BattleAction Engrave() => new BattleAction
        {
            Slot = new ActionSlot { ActionId = ++nextId, Owner = f.Hifumi, Skill = skill }
        };
        void Hit(BattleAction a, bool won) => reward.Invoke(m, new object[] { a, won });
        int End(BattleAction a) => (int)clashEnd.Invoke(m, new object[] { a });

        m.SetEngraveProgressForVerification(2, HifumiEngraveBranch.Victory);
        int adv = m.AdvanceBone;
        var a2 = Engrave(); Hit(a2, true); Hit(a2, true); End(a2);
        Check("E11 승리 2단계 전승 가불 40", m.AdvanceBone - adv == 40);
        adv = m.AdvanceBone;
        var a2b = Engrave(); Hit(a2b, true); Hit(a2b, false); End(a2b);
        Check("E12 승리 2단계 1패 = 가불 없음", m.AdvanceBone == adv);

        m.SetEngraveProgressForVerification(3, HifumiEngraveBranch.Victory);
        adv = m.AdvanceBone;
        var a3 = Engrave(); Hit(a3, true); Hit(a3, false); Hit(a3, true); End(a3);
        Check("E13 승리 3단계 이긴 굴림마다 가불 20", m.AdvanceBone - adv == 40);

        m.SetEngraveProgressForVerification(4, HifumiEngraveBranch.Victory);
        adv = m.AdvanceBone;
        var a4 = Engrave(); Hit(a4, true); Hit(a4, true); Hit(a4, false); End(a4);
        Check("E14 승리 4단계 이긴 굴림마다 가불 25", m.AdvanceBone - adv == 50);

        m.SetEngraveProgressForVerification(2, HifumiEngraveBranch.Defeat);
        int bone = m.Bone;
        var d2 = Engrave(); Hit(d2, false); Hit(d2, false); End(d2);
        Check("E15 패배 2단계 진 굴림마다 뼈 20", m.Bone - bone == 40);

        m.SetEngraveProgressForVerification(3, HifumiEngraveBranch.Defeat);
        bone = m.Bone;
        var d3 = Engrave(); Hit(d3, false); Hit(d3, false); Hit(d3, false);
        int extra3 = End(d3);
        Check("E16 패배 3단계 처음 두 패배 뼈 25 · 3패 = 반격 +1", m.Bone - bone == 50 && extra3 == 1);
        var d3b = Engrave(); Hit(d3b, false); Hit(d3b, true); Hit(d3b, false);
        Check("E17 패배 3단계 전패가 아니면 반격 +1 없음", End(d3b) == 0);

        m.SetEngraveProgressForVerification(4, HifumiEngraveBranch.Defeat);
        m.SetBloodPriceForVerification(0);
        bone = m.Bone;
        var d4 = Engrave();
        Hit(d4, false);
        bool price = m.BloodPriceThisTurn == 10;
        Hit(d4, false); Hit(d4, false); Hit(d4, false);
        int extra4 = End(d4);
        Check("E18 패배 4단계 1패 핏값 10(이번 합 동안)", price && m.BloodPriceThisTurn == 0);
        Check("E19 패배 4단계 2 · 3패 뼈 30 · 4패 없음 · 4패 = 반격 +1", m.Bone - bone == 60 && extra4 == 1);

        Check("E20 4단계 파괴 권한", skill.ResolvePartBreakMode(null, null) == PartBreakMode.WeakenedOnly);
        m.SetEngraveProgressForVerification(3, HifumiEngraveBranch.Defeat);
        Check("E21 3단계는 파괴 권한 없음", skill.ResolvePartBreakMode(null, null) != PartBreakMode.WeakenedOnly);

        m.SetEngraveProgressForVerification(1, HifumiEngraveBranch.Defeat, 0, 8);
        battleEnd.Invoke(m, null);
        Check("E22 전투 종료 = 확정 축 임계 도달 시 한 단계 성장", m.EngraveStage == 2 && m.EngraveBranch == HifumiEngraveBranch.Defeat);
        battleEnd.Invoke(m, null);
        Check("E23 임계 미달이면 성장 없음", m.EngraveStage == 2);

        Summary(pass, fail);
    }

    private static void Summary(int pass, int fail)
    {
        string summary = $"[HifumiEngrave] {pass}/{pass + fail} " + (fail == 0 ? "PASS" : "FAIL");
        if (fail == 0) Debug.Log(summary); else Debug.LogError(summary);
    }

    private sealed class Fixture : IDisposable
    {
        public readonly BattleContext Battle;
        public readonly Hifumi Hifumi;
        public readonly SkillDefinition EngraveSkill;
        private readonly List<UnityEngine.Object> objects = new();
        private readonly UnityEngine.SceneManagement.Scene preview;

        public Fixture()
        {
            preview = EditorSceneManager.NewPreviewScene();
            Battle = new BattleContext { SuppressPresentation = true, RunProgression = new RunProgressionState { Seed = 1221 } };
            Battle.Services = new BattleRuntimeServices();
            Battle.EffectResolver = new BattleEffectResolver(Battle);
            Battle.Services.MomentumManager = new MomentumManager(Battle);
            Battle.Services.ActionManager = new ActionManager();
            Battle.Services.DamageManager = new DamageManager(Battle, Battle.Services.MomentumManager);

            var go = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/2. Data/TestEncounters/Prefabs/Hifumi_Test.prefab"));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, preview);
            go.hideFlags = HideFlags.DontSave;
            objects.Add(go);
            Hifumi = go.GetComponent<Hifumi>();
            var data = UnityEngine.Object.Instantiate(Hifumi.Data);
            objects.Add(data);
            Hifumi.ConfigureAuthoringCore(data, Hifumi.Data.CombatLoadout);
            Hifumi.Initialize(Battle);
            Battle.Player = Hifumi;

            EngraveSkill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(
                "Assets/2. Data/Progression/Canonical0922/Phase8/Hifumi/I_EngraveBody.asset");
        }

        public void Dispose()
        {
            foreach (var o in objects)
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }
}
#endif
