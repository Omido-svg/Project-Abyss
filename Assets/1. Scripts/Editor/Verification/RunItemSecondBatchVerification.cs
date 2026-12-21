#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 아이템 둘째 묶음(12-21 · 1티어 9종) EditMode 검증 — 시점은 명세 「아이템 목록」 비고 「시점 —」.
/// 이를 악물다 · 버팀 · 발 디딤 · 무거운 손 · 고른 숨 · 맞선 자리 · 여분의 손 · 깊은 상처 · 첫 맞대결.
/// 메뉴 Project Abyss/검증/아이템 둘째 묶음 (또는 RunItemSecondBatchVerification.Run()).
/// </summary>
public static class RunItemSecondBatchVerification
{
    private static readonly string[] Ids =
    {
        RunItemIds.GritTeeth, RunItemIds.Endure, RunItemIds.Foothold, RunItemIds.HeavyHand,
        RunItemIds.EvenBreath, RunItemIds.StandingGround, RunItemIds.SpareHand, RunItemIds.DeepWound,
        RunItemIds.FirstDuel,
    };

    [MenuItem("Project Abyss/검증/아이템 둘째 묶음")]
    public static void Run()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("EditMode only");

        int pass = 0, fail = 0;
        void Check(string name, bool ok)
        {
            if (ok) { pass++; Debug.Log("[ItemBatch2] PASS " + name); }
            else { fail++; Debug.LogError("[ItemBatch2] FAIL " + name); }
        }

        bool reg = true;
        foreach (string id in Ids)
            reg &= CanonicalRunItemCatalog.TryGet(id, out _) && RunItemEffects.HasCombatEffect(id) &&
                   RunItemEffects.TryCreateCombatEffect(id, out RunItemEffect e) && e != null && e.ItemId == id;
        Check("R1 1티어 9종 카탈로그 · 전투 효과 등록", reg);
        Check("R2 구현 합계 44종(첫 묶음 23 + 1티어 전투 9 + 런 4 + 2티어 8)", RunItemEffects.ImplementedCount == 44);
        bool t2 = true;
        foreach (string id in new[] { RunItemIds.MomentumPrice, RunItemIds.FifthHand, RunItemIds.FourthDuel, RunItemIds.TradeOff,
                                      RunItemIds.PartHunt, RunItemIds.Riposte, RunItemIds.TasteOfDuel, RunItemIds.DesperateBlade })
            t2 &= CanonicalRunItemCatalog.TryGet(id, out _) && RunItemEffects.HasCombatEffect(id);
        Check("R4 2티어 8종 카탈로그 · 전투 효과 등록", t2);
        bool runReg = true;
        foreach (string id in new[] { RunItemIds.Repairer, RunItemIds.SkilledHand, RunItemIds.RewardExpansion, RunItemIds.SecondLook })
            runReg &= CanonicalRunItemCatalog.TryGet(id, out _) && RunItemEffects.IsImplemented(id) && !RunItemEffects.HasCombatEffect(id);
        Check("R3 런 효과 4종 등록(수선공 · 노련한 손 · 보상 확장 · 다시 보기)", runReg);

        RunCheckRunLevel(Check);

        // 여분의 손 · 발 디딤 · 버팀 — 수정자 값
        var spare = new EquipLimitItemEffect(ActionType.NormalAttack, 1);
        Check("S1 여분의 손 평타 칸 +1 · 다른 라인 그대로",
            spare.ModifySkillEquipLimit(null, ActionType.NormalAttack, 3) == 4 &&
            spare.ModifySkillEquipLimit(null, ActionType.Duel, 2) == 2);
        var foot = new ItemBalanceFervorMechanic(2);
        Check("S2 발 디딤 중립 고조 2 → 4 · 우세는 그대로",
            foot.ModifyTurnEndFervorGain(MomentumState.Balance, 2) == 4 &&
            foot.ModifyTurnEndFervorGain(MomentumState.Advantage, 5) == 5);

        using var f = new Fixture();
        MomentumManager momentum = f.Battle.Services.MomentumManager;

        // 버팀 — 실제 푸시 경로(MomentumManager.ApplyShift)
        f.Player.AddRuntimeMechanic(new ItemPushResistMechanic(3));
        momentum.SetMomentumForDebug(0);
        momentum.ApplyHit(f.Enemy);
        int neutralPush = -momentum.CurrentMomentum;
        momentum.SetMomentumForDebug(-50);
        momentum.ApplyShift(f.Enemy, 10, MomentumShiftReason.Skill);
        int lowPush = -50 - momentum.CurrentMomentum;
        momentum.SetMomentumForDebug(-50);
        momentum.ApplyShift(f.Player, 10, MomentumShiftReason.Skill);
        int ownPush = momentum.CurrentMomentum + 50;
        Check($"S3 버팀 열세 · 짓눌림에서 받는 푸시 −3 · 중립은 그대로 · 내가 미는 건 그대로 ({neutralPush}/{lowPush}/{ownPush})",
            neutralPush == momentum.Settings.HitShift && lowPush == 7 && ownPush == 10);

        // 이를 악물다 — 턴 종료 짓눌림 → 다음 턴 시작에 보호
        f.Player.AddRuntimeMechanic(new ItemLastStandProtectionMechanic(2, 1));
        momentum.SetMomentumForDebug(-100);
        f.Battle._battleEvent.RaiseTurnEnd(1);
        bool notYet = !HasProtection(f.Player);
        momentum.SetMomentumForDebug(0);
        f.Battle._battleEvent.RaiseTurnStart(2);
        bool granted = HasProtection(f.Player);
        Check("S4 이를 악물다 짓눌림 턴 종료 → 다음 턴 시작에 보호(종료 시점엔 아직 없음)", notYet && granted);

        // 고른 숨 — 턴 종료 흐트러짐 +5, 창 열림 중엔 회복 없음
        f.Player.AddRuntimeMechanic(new ItemTurnEndStaggerRecoverMechanic(5));
        var gauge = f.Player.GetMechanic<StaggerGaugeMechanic>();
        gauge.SacrificeGauge(20);
        int g0 = gauge.CurrentGauge;
        momentum.SetMomentumForDebug(0);
        f.Battle._battleEvent.RaiseTurnEnd(2);
        Check($"S5 고른 숨 턴 종료 흐트러짐 +5 ({g0} → {gauge.CurrentGauge})", gauge.CurrentGauge == g0 + 5);

        // 무거운 손 — 타입 내성 전 +4, 상대에게만
        var heavy = new ItemFlatStaggerDamageMechanic(4);
        f.Player.AddRuntimeMechanic(heavy);
        var mine = new BattleAction { Slot = new ActionSlot { ActionId = 970001, Owner = f.Player } };
        var theirs = new BattleAction { Slot = new ActionSlot { ActionId = 970002, Owner = f.Enemy } };
        Check("S6 무거운 손 내 타격 +4 · 남의 타격 0",
            heavy.GetAdditionalStaggerDamage(mine, f.Enemy) == 4 && heavy.GetAdditionalStaggerDamage(theirs, f.Player) == 0);

        // 맞선 자리 — 결투만, 실시간 중립
        var stand = new ItemBalanceDuelRollMechanic(1);
        f.Player.AddRuntimeMechanic(stand);
        var duel = new BattleAction { Slot = new ActionSlot { ActionId = 970003, Owner = f.Player, Skill = f.DuelSkill } };
        momentum.SetMomentumForDebug(0);
        int neutral = stand.ModifyRoll(duel, 10), normal = stand.ModifyRoll(mine, 10);
        momentum.SetMomentumForDebug(80);
        int advantaged = stand.ModifyRoll(duel, 10);
        Check($"S7 맞선 자리 중립 결투 +1 · 평타 0 · 우위 0 ({neutral}/{normal}/{advantaged})",
            neutral == 11 && normal == 10 && advantaged == 10);

        // 깊은 상처 — 적 부위 약화 → 그 적 흐트러짐 −30
        f.Player.AddRuntimeMechanic(new ItemWeakenEnemyStaggerMechanic(30));
        var enemyGauge = f.Enemy.GetMechanic<StaggerGaugeMechanic>();
        int e0 = enemyGauge.CurrentGauge;
        BodyPart part = f.Enemy.GetBodyPart(PartType.LEFT_HAND);
        f.Battle._battleEvent.RaiseBodyPartWeakened(new BodyPartWeakenEventContext(
            f.Player, f.Enemy, part, mine, null, null, BodyPartState.Normal, BodyPartState.Weakened, true));
        int e1 = enemyGauge.CurrentGauge;
        f.Battle._battleEvent.RaiseBodyPartWeakened(new BodyPartWeakenEventContext(
            f.Enemy, f.Player, f.Player.GetBodyPart(PartType.LEFT_HAND), theirs, null, null,
            BodyPartState.Normal, BodyPartState.Weakened, true));
        Check($"S8 깊은 상처 적 흐트러짐 −30 · 내가 약화당하면 없음 ({e0} → {e1})",
            e1 == Mathf.Max(0, e0 - 30) && enemyGauge.CurrentGauge == e1);

        // 첫 맞대결 — 결투 대 결투 첫 승리 바 +15, 전투당 1회
        f.Player.AddRuntimeMechanic(new ItemFirstDuelVictoryPushMechanic(15));
        momentum.SetMomentumForDebug(0);
        f.Battle._battleEvent.RaiseExchangeResolved(new ClashExchangeResult { IsDuelExchange = false, WinnerAction = duel });
        int afterNonDuel = momentum.CurrentMomentum;
        f.Battle._battleEvent.RaiseExchangeResolved(new ClashExchangeResult { IsDuelExchange = true, WinnerAction = duel });
        int afterFirst = momentum.CurrentMomentum;
        f.Battle._battleEvent.RaiseExchangeResolved(new ClashExchangeResult { IsDuelExchange = true, WinnerAction = duel });
        Check($"S9 첫 맞대결 결투 대 결투 첫 승리만 +15 ({afterNonDuel}/{afterFirst}/{momentum.CurrentMomentum})",
            afterNonDuel == 0 && afterFirst == 15 && momentum.CurrentMomentum == 15);

        // ── 2티어 ──
        var fourth = new EquipLimitItemEffect(ActionType.Duel, 1);
        var fifth = new EquipLimitItemEffect(ActionType.Preparation, 1);
        Check("T1 네 번째 결투 결투 칸 +1 · 다섯 번째 손 도사림 칸 +1",
            fourth.ModifySkillEquipLimit(null, ActionType.Duel, 3) == 4 && fourth.ModifySkillEquipLimit(null, ActionType.NormalAttack, 3) == 3 &&
            fifth.ModifySkillEquipLimit(null, ActionType.Preparation, 3) == 4);

        f.Player.AddRuntimeMechanic(new ItemOverwhelmTurnEndBlockMechanic(20));
        int b0 = f.Player.RuntimeStatus.currentBlock;
        momentum.SetMomentumForDebug(0);
        f.Battle._battleEvent.RaiseTurnEnd(3);
        int bNeutral = f.Player.RuntimeStatus.currentBlock;
        momentum.SetMomentumForDebug(100);
        f.Battle._battleEvent.RaiseTurnEnd(3);
        Check($"T2 기세의 값 짓누름 턴 종료 방어도 +20 · 중립은 없음 ({b0}/{bNeutral}/{f.Player.RuntimeStatus.currentBlock})",
            bNeutral == b0 && f.Player.RuntimeStatus.currentBlock == b0 + 20);

        f.Player.AddRuntimeMechanic(new ItemSelfWeakenProtectionMechanic(4, 2));
        f.Player.AddRuntimeMechanic(new ItemSelfWeakenNextTurnRollMechanic(2));
        f.Player.AddRuntimeMechanic(new ItemWeakenEnemyNextTurnWeaknessMechanic(1, 1));
        ClearStatuses(f.Player);
        momentum.SetMomentumForDebug(0);
        f.Battle._battleEvent.RaiseTurnStart(4);
        int rollBase = new ItemSelfWeakenNextTurnRollMechanic(0).ModifyRoll(mine, 10);
        f.Battle._battleEvent.RaiseBodyPartWeakened(new BodyPartWeakenEventContext(
            f.Enemy, f.Player, f.Player.GetBodyPart(PartType.RIGHT_HAND), theirs, null, null,
            BodyPartState.Normal, BodyPartState.Weakened, true));
        Check("T3 맞바꾸기 자기 부위 약화 즉시 보호", HasProtection(f.Player));
        var riposte = f.Player.GetMechanic<ItemSelfWeakenNextTurnRollMechanic>();
        int sameTurn = riposte.ModifyRoll(mine, 10);
        f.Battle._battleEvent.RaiseBodyPartWeakened(new BodyPartWeakenEventContext(
            f.Player, f.Enemy, f.Enemy.GetBodyPart(PartType.RIGHT_HAND), mine, null, null,
            BodyPartState.Normal, BodyPartState.Weakened, true));
        bool noWeaknessYet = !HasStatus<WeaknessStatus>(f.Enemy);
        f.Battle._battleEvent.RaiseTurnStart(5);
        int nextTurn = riposte.ModifyRoll(mine, 10), theirsNext = riposte.ModifyRoll(theirs, 10);
        Check($"T4 역습 약화된 턴 0 · 다음 턴 내 굴림 +2 · 남의 굴림 0 ({rollBase}/{sameTurn}/{nextTurn}/{theirsNext})",
            sameTurn == 10 && nextTurn == 12 && theirsNext == 10);
        Check("T5 부위 사냥 적 약화 → 다음 턴 시작에 쇠약(그 턴엔 아직 없음)", noWeaknessYet && HasStatus<WeaknessStatus>(f.Enemy));
        f.Battle._battleEvent.RaiseTurnStart(6);
        Check("T6 역습은 1턴만", riposte.ModifyRoll(mine, 10) == 10);

        var blade = new ItemLastStandTurnRollMechanic(2);
        f.Player.AddRuntimeMechanic(blade);
        momentum.SetMomentumForDebug(-100);
        momentum.FinalizeTurn();
        momentum.BeginTurn();
        f.Battle._battleEvent.RaiseTurnStart(7);
        int desperate = blade.ModifyRoll(mine, 10);
        momentum.SetMomentumForDebug(0);
        momentum.FinalizeTurn();
        momentum.BeginTurn();
        f.Battle._battleEvent.RaiseTurnStart(8);
        Check($"T7 발악의 칼날 지난 턴 짓눌림 → 이번 턴 +2 · 아니면 0 ({desperate}/{blade.ModifyRoll(mine, 10)})",
            desperate == 12 && blade.ModifyRoll(mine, 10) == 10);

        f.Player.AddRuntimeMechanic(new ItemDuelClashWinSwiftMechanic(1));
        ClearStatuses(f.Player);
        var enemyDuel = new BattleAction { Slot = new ActionSlot { ActionId = 970010, Owner = f.Enemy, Skill = f.EnemyDuelSkill } };
        var normalWin = new ClashResultContext { FirstAction = mine, SecondAction = theirs, WinnerAction = mine, IsClash = true };
        var duelWin = new ClashResultContext { FirstAction = duel, SecondAction = enemyDuel, WinnerAction = duel, IsClash = true };
        f.Battle._battleEvent.RaiseClashResolved(normalWin);
        f.Battle._battleEvent.RaiseClashResolved(duelWin);
        f.Battle._battleEvent.RaiseClashResolved(duelWin);
        bool noSwiftYet = !HasStatus<SwiftStatus>(f.Player);
        f.Battle._battleEvent.RaiseTurnStart(9);
        Check($"T8 결투의 맛 결투 대 결투 합 2승 → 다음 턴 신속 2(평타 합 제외 · {SwiftValue(f.Player)})",
            noSwiftYet && SwiftValue(f.Player) == 2);

        string summary = $"[ItemBatch2] {pass}/{pass + fail} " + (fail == 0 ? "PASS" : "FAIL");
        if (fail == 0) Debug.Log(summary); else Debug.LogError(summary);
    }

    private static void RunCheckRunLevel(Action<string, bool> Check)
    {
        var created = new List<UnityEngine.Object>();
        RunItemDefinition Make(string id)
        {
            CanonicalRunItemCatalog.TryGet(id, out CanonicalRunItem entry);
            RunItemDefinition d = CanonicalRunItemCatalog.CreateDefinition(entry);
            created.Add(d);
            return d;
        }

        RunFlowTestSession session = null;
        try
        {
            var empty = new RunProgressionState();
            Check("L1 값 — 수선공 +1곳 · 노련한 손 30 · 보상 확장 +1장 · 다시 보기(없으면 0)",
                RunItemRunEffects.MaintenanceExtraParts(empty) == 0 && RunItemRunEffects.SkillUpgradeHeal(empty) == 0 &&
                RunItemRunEffects.SkillRewardExtraLines(empty) == 0 && !RunItemRunEffects.HasBossOfferReroll(empty));

            session = new RunFlowTestSession();
            session.Avatar.Parts[0].State = RunFlowTestPartState.Weakened;
            session.Avatar.Parts[1].State = RunFlowTestPartState.Broken;
            session.EnterNode(RunFlowTestNodeType.GoldShop);
            session.TryShopMaintenance(0, out _);
            Check("L2 수선공 없으면 정비 부위 1곳", !session.ShopMaintenanceAvailable &&
                  session.Avatar.Parts[1].State == RunFlowTestPartState.Broken);

            session.Progression.Inventory.Acquire(Make(RunItemIds.Repairer));
            session.Avatar.Parts[0].State = RunFlowTestPartState.Weakened;
            session.EnterNode(RunFlowTestNodeType.GoldShop);
            session.Avatar.Damage(100);
            session.TryShopMaintenance(0, out _);
            int hpAfterFirst = session.Avatar.CurrentHp;
            bool pending = session.ShopMaintenanceBonusPartPending && session.ShopMaintenanceAvailable;
            bool second = session.TryShopMaintenance(1, out _);
            Check("L3 수선공 둘째 부위 상태 회복 · 체력은 다시 안 채움",
                pending && second && session.Avatar.Parts[1].State == RunFlowTestPartState.Normal &&
                session.Avatar.CurrentHp == hpAfterFirst && !session.ShopMaintenanceAvailable);

            session.Progression.Inventory.Acquire(Make(RunItemIds.SkilledHand));
            session.Progression.Inventory.Acquire(Make(RunItemIds.RewardExpansion));
            session.Progression.Inventory.Acquire(Make(RunItemIds.SecondLook));
            Check("L4 보유 시 노련한 손 30 · 보상 확장 1 · 다시 보기 켜짐",
                RunItemRunEffects.SkillUpgradeHeal(session.Progression) == 30 &&
                RunItemRunEffects.SkillRewardExtraLines(session.Progression) == 1 &&
                RunItemRunEffects.HasBossOfferReroll(session.Progression));
        }
        finally
        {
            session?.Dispose();
            foreach (var o in created)
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
        }
    }

    private static bool HasStatus<T>(Character c) where T : StatusEffect
    {
        foreach (StatusEffect s in c.StatusEffects)
            if (s is T) return true;
        return false;
    }

    private static int SwiftValue(Character c)
    {
        foreach (StatusEffect s in c.StatusEffects)
            if (s is SwiftStatus swift) return swift.Stack;
        return 0;
    }

    private static void ClearStatuses(Character c)
    {
        foreach (StatusEffect s in new List<StatusEffect>(c.StatusEffects))
            c.RemoveStatus(s);
    }

    private static bool HasProtection(Character c)
    {
        foreach (StatusEffect s in c.StatusEffects)
            if (s is ProtectionStatus) return true;
        return false;
    }

    private sealed class Fixture : IDisposable
    {
        public readonly BattleContext Battle;
        public readonly Hifumi Player;
        public readonly Hifumi Enemy;
        public readonly Skill DuelSkill;
        public readonly Skill EnemyDuelSkill;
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
            Player = Spawn();
            Enemy = Spawn();
            Battle.Player = Player;
            Battle.Enemies.Add(Enemy);

            var def = ScriptableObject.CreateInstance<SkillDefinition>();
            objects.Add(def);
            def.name = "item2.duel"; def.SkillName = "item2.duel"; def.ActionType = ActionType.Duel; def.Color = SkillColor.Red;
            DuelSkill = new DataDuelSkill(def);
            DuelSkill.Initialize(Player, Battle._battleEvent);
            EnemyDuelSkill = new DataDuelSkill(def);
            EnemyDuelSkill.Initialize(Enemy, Battle._battleEvent);
        }

        private Hifumi Spawn()
        {
            var go = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/2. Data/TestEncounters/Prefabs/Hifumi_Test.prefab"));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, preview);
            go.hideFlags = HideFlags.DontSave;
            objects.Add(go);
            var actor = go.GetComponent<Hifumi>();
            var data = UnityEngine.Object.Instantiate(actor.Data);
            objects.Add(data);
            actor.ConfigureAuthoringCore(data, actor.Data.CombatLoadout);
            actor.Initialize(Battle);
            return actor;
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
