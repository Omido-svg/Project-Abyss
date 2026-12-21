#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// S5 아이템 첫 묶음 23종(12-16) EditMode 검증 — 등록 · 런 효과 값(가격 · 리롤 · 판매 · 이자 · 골드 · 최대 체력).
/// 전투 효과(12종)는 등록 · 생성만 본다 — 동작은 Play 모드에서 확인.
/// 메뉴 Project Abyss/검증/아이템 첫 묶음 (또는 RunItemFirstBatchVerification.Run()).
/// </summary>
public static class RunItemFirstBatchVerification
{
    private static readonly string[] CombatIds =
    {
        RunItemIds.FirstMove, RunItemIds.RegenCharm, RunItemIds.FirstStrikeBlade, RunItemIds.LightFeet,
        RunItemIds.KillShout, RunItemIds.FirstAidBandage, RunItemIds.FirstShield, RunItemIds.FirmResolve,
        RunItemIds.Initiative, RunItemIds.LastBreath, RunItemIds.Spoils, RunItemIds.FirstBlood,
    };

    private static readonly string[] RunIds =
    {
        RunItemIds.ThickHide, RunItemIds.CatchBreath, RunItemIds.LootPouch, RunItemIds.Bounty,
        RunItemIds.MerchantBonus, RunItemIds.Interest, RunItemIds.Junkdealer, RunItemIds.Regular,
        RunItemIds.Haggle, RunItemIds.VipCard, RunItemIds.ShelfExtension,
    };

    [MenuItem("Project Abyss/검증/아이템 첫 묶음")]
    public static void Run()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("EditMode only");

        int pass = 0, fail = 0;
        void Check(string name, bool ok)
        {
            if (ok) { pass++; Debug.Log("[ItemBatch1] PASS " + name); }
            else { fail++; Debug.LogError("[ItemBatch1] FAIL " + name); }
        }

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
            // ── 등록 ──
            Check("R1 구현 23종 이상(둘째 묶음부터 늘어남)", RunItemEffects.ImplementedCount >= 23);
            bool allInCatalog = true, combatOk = true, runOk = true;
            foreach (string id in CombatIds)
            {
                allInCatalog &= CanonicalRunItemCatalog.TryGet(id, out _);
                combatOk &= RunItemEffects.HasCombatEffect(id) &&
                            RunItemEffects.TryCreateCombatEffect(id, out RunItemEffect e) && e != null && e.ItemId == id;
            }
            foreach (string id in RunIds)
            {
                allInCatalog &= CanonicalRunItemCatalog.TryGet(id, out _);
                runOk &= RunItemEffects.IsImplemented(id) && !RunItemEffects.HasCombatEffect(id);
            }
            Check("R2 23종 모두 카탈로그에 있음", allInCatalog);
            Check("R3 전투 효과 12종 생성", combatOk);
            Check("R4 런 효과 11종 등록(전투 효과 없음)", runOk);

            var economy = new ItemEconomySettings();
            var tier1 = Make(RunItemIds.FirstMove);   // 1티어 표본(정가 400)

            // ── 가격 · 리롤 · 판매 ──
            var state = new RunProgressionState();
            state.Reset(0, 1);
            Check("P1 할인 없음 = 400", RunEconomyService.GetItemPrice(state, tier1, economy) == 400);
            state.Inventory.Acquire(Make(RunItemIds.Haggle));
            Check("P2 흥정 = 360", RunEconomyService.GetItemPrice(state, tier1, economy) == 360);
            state.Inventory.Acquire(Make(RunItemIds.VipCard));
            Check("P3 흥정 + VIP = 160(−60% 합산)", RunEconomyService.GetItemPrice(state, tier1, economy) == 160);
            Check("P4 VIP 아이템 리롤 배율 0.5", Mathf.Approximately(RunItemRunEffects.ItemRerollMultiplier(state), 0.5f));
            Check("P5 VIP 스킬 매대 결투 125 → 62",
                RunItemRunEffects.ApplyCost(125, RunItemRunEffects.OtherGoldCostMultiplier(state)) == 62);
            Check("P6 증강 가격은 흥정 제외 · VIP만(0.5)",
                Mathf.Approximately(RunItemRunEffects.AugmentPriceMultiplier(state), 0.5f));

            var sellState = new RunProgressionState();
            sellState.Reset(0, 1);
            Check("P7 판매 기본 132", RunEconomyService.GetSellPrice(sellState, tier1, economy) == 132);
            sellState.Inventory.Acquire(Make(RunItemIds.Junkdealer));
            Check("P8 고물상 판매 160", RunEconomyService.GetSellPrice(sellState, tier1, economy) == 160);

            // ── 골드 · 이자 · 상인의 덤 · 매대 ──
            var gold = new RunProgressionState();
            gold.Reset(0, 1);
            var service = new RunEconomyService();
            Check("G1 일반전투 75", service.GrantNodeGold(gold, RunNodeRewardKind.NormalBattle, 1f) == 75);
            gold.Inventory.Acquire(Make(RunItemIds.LootPouch));
            Check("G2 전리품 주머니 일반전투 100", service.GrantNodeGold(gold, RunNodeRewardKind.NormalBattle, 1f) == 100);
            Check("G3 전리품 주머니는 엘리트에 안 붙음(112)", service.GrantNodeGold(gold, RunNodeRewardKind.EliteBattle, 1f) == 112);

            var interest = new RunProgressionState();
            interest.Reset(300, 1);
            interest.Inventory.Acquire(Make(RunItemIds.Interest));
            Check("G4 이자 300 → 30", RunItemRunEffects.ShopEntryInterest(interest) == 30);
            interest.AddGold(500);
            Check("G5 이자 상한 50", RunItemRunEffects.ShopEntryInterest(interest) == 50);

            var buy = new RunProgressionState();
            buy.Reset(1000, 1);
            buy.Inventory.Acquire(Make(RunItemIds.MerchantBonus));
            bool bought = service.TryBuyItem(buy, Make(RunItemIds.FirstShield), economy);
            Check("G6 상인의 덤 1000 − 400 + 50 = 650", bought && buy.Gold == 650);
            var buySelf = new RunProgressionState();
            buySelf.Reset(1000, 1);
            service.TryBuyItem(buySelf, Make(RunItemIds.MerchantBonus), economy);
            Check("G7 상인의 덤 자신을 살 때는 환급 없음(1000 − 550)", buySelf.Gold == 450);
            // 12-16 — 85 상인의 덤은 증강 매대 구매도 환급
            var augBuy = new RunProgressionState();
            augBuy.Reset(1000, 1);
            augBuy.Inventory.Acquire(Make(RunItemIds.MerchantBonus));
            var augShop = new RunAugmentShop(1221);
            augShop.Open();
            int augSlot = -1;
            for (int i = 0; i < augShop.Slots.Count && augSlot < 0; i++)
                if (augShop.Slots[i] != null) augSlot = i;
            int augPrice = augSlot >= 0 ? augShop.GetPrice(augShop.Slots[augSlot], augBuy) : -1;
            bool augBought = augSlot >= 0 && augShop.TryBuy(augSlot, augBuy, out _);
            Check("G7b 상인의 덤 증강 매대 구매도 +50", augBought && augBuy.Gold == 1000 - augPrice + 50);
            Check("G8 매대 확장 +1", RunItemRunEffects.ShopSlotBonus(state) == 0 &&
                  RunItemRunEffects.ShopSlotBonus(StateWith(Make(RunItemIds.ShelfExtension))) == 1);

            // ── 선제의 날 — 첫 턴에만 +1 (12-16 Play에서 굴림 범위로 판정이 안 돼 따로 잰다) ──
            var bladeGo = new GameObject("ItemBatch1_BladeOwner");
            created.Add(bladeGo);
            var bladeOwner = bladeGo.AddComponent<Olaf>();
            var otherGo = new GameObject("ItemBatch1_Other");
            created.Add(otherGo);
            var other = otherGo.AddComponent<Olaf>();
            var blade = new ItemFirstTurnRollMechanic(1);
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public;
            typeof(CombatMechanic).GetField("owner", bf).SetValue(blade, bladeOwner);
            var turnProp = typeof(ItemFirstTurnMechanic).GetProperty("CurrentTurn", bf);
            var mine = new BattleAction { Slot = new ActionSlot { ActionId = 960001, Owner = bladeOwner } };
            var theirs = new BattleAction { Slot = new ActionSlot { ActionId = 960002, Owner = other } };
            turnProp.SetValue(blade, 1);
            int t1 = blade.ModifyRoll(mine, 10), t1Other = blade.ModifyRoll(theirs, 10);
            turnProp.SetValue(blade, 2);
            int t2 = blade.ModifyRoll(mine, 10);
            Check($"B1 선제의 날 1턴 +1 · 2턴 0 · 남의 굴림 0 ({t1}/{t2}/{t1Other})", t1 == 11 && t2 == 10 && t1Other == 10);

            // ── 규칙서 12.2 체력 (12-16 Play에서 전투 쪽이 옛 값이던 것 수정) ──
            bool partsOk = true;
            foreach (var path in new[] {
                "Assets/2. Data/TestEncounters/Prefabs/Olaf_Test.prefab",
                "Assets/2. Data/TestEncounters/Prefabs/Yujin_Test.prefab",
                "Assets/2. Data/TestEncounters/Prefabs/Hifumi_Test.prefab" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var ch = prefab != null ? prefab.GetComponent<Character>() : null;
                var prop = ch != null ? new SerializedObject(ch).FindProperty("partHitPoints") : null;
                if (prop == null || prop.intValue != 100) { partsOk = false; Debug.LogError($"[ItemBatch1] {path} partHitPoints={(prop == null ? "-" : prop.intValue.ToString())}"); }
            }
            Check("V1 플레이어 테스트 프리팹 3종 부위 체력 100", partsOk);

            var playerData = ScriptableObject.CreateInstance<CharacterData>();
            created.Add(playerData);
            playerData.CombatantTier = CombatantTier.Player;
            playerData.TargetMode = CharacterTargetMode.BodyParts;
            var playerModel = CharacterTargetModel.CreateDefault(null, playerData) as ScaledBodyPartTargetModel;
            Check("V2 플레이어 전체 체력 = 100 × 4 × 1.5 = 600",
                playerModel != null && Mathf.Approximately(playerModel.WholeHpMultiplier, 1.5f) &&
                playerModel.ScaleForVerification(400) == 600);
            var enemyData = ScriptableObject.CreateInstance<CharacterData>();
            created.Add(enemyData);
            enemyData.CombatantTier = CombatantTier.NormalEnemy;
            enemyData.TargetMode = CharacterTargetMode.BodyParts;
            Check("V3 플레이어가 아니면 배수 없음", CharacterTargetModel.CreateDefault(null, enemyData) is BodyPartTargetModel);

            var eliteData = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/2. Data/Characters/Enemies/EliteEnemy/CharacterData/EliteEnemy Data.asset");
            Check("V4 Run Flow 엘리트 흐트러짐 최대 240",
                eliteData != null && StaggerGaugeMaximumResolver.Resolve(eliteData, true, null) == 240);

            // ── 최대 체력 · 런 세션 ──
            session = new RunFlowTestSession();
            int baseMax = session.Avatar.MaximumHp;
            session.Avatar.Damage(200);
            int before = session.Avatar.CurrentHp;
            var hide = Make(RunItemIds.ThickHide);
            session.Progression.Inventory.Acquire(hide);
            Check("H1 두꺼운 가죽 최대 +60", session.Avatar.MaximumHp == baseMax + 60 &&
                  session.Progression.TotalMaximumHpBonus == 60);
            Check("H2 얻으면 현재 체력 +60", session.Avatar.CurrentHp == before + 60);
            session.Avatar.Heal(1000);
            session.Progression.Inventory.Sell(hide);
            Check("H3 팔면 최대 −60 · 현재 체력을 최대치로 깎음",
                session.Avatar.MaximumHp == baseMax && session.Avatar.CurrentHp == baseMax);

            session.Progression.Inventory.Acquire(Make(RunItemIds.CatchBreath));
            session.Progression.Inventory.Acquire(Make(RunItemIds.Bounty));
            session.Avatar.Damage(100);
            int hp = session.Avatar.CurrentHp, g = session.Progression.Gold;
            session.ApplyVictoryItemEffects(RunFlowTestNodeType.NormalBattle);
            Check("H4 숨 고르기 승리 +30 · 일반전투엔 현상금 없음",
                session.Avatar.CurrentHp == hp + 30 && session.Progression.Gold == g);
            session.ApplyVictoryItemEffects(RunFlowTestNodeType.EliteBattle);
            Check("H5 엘리트 승리 현상금 +50", session.Progression.Gold == g + 50);

            session.Progression.Inventory.Acquire(Make(RunItemIds.Regular));
            session.Progression.AddGold(1000);
            session.EnterNode(RunFlowTestNodeType.GoldShop);
            int goldBefore = session.Progression.Gold;
            Check("F1 단골 — 첫 리롤 0G 표시", session.GetNextRerollCost() == 0);
            session.TryRerollGoldShop(out _);
            Check("F2 단골 — 첫 리롤 무료 · 누적 안 함",
                session.Progression.Gold == goldBefore && session.GoldShopRerollCount == 0);
            Check("F3 두 번째 리롤은 시작 비용 그대로", session.GetNextRerollCost() == session.TestRerollBaseCost);
        }
        finally
        {
            session?.Dispose();
            foreach (var o in created)
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
        }

        Debug.Log($"[ItemBatch1] 결과 {pass} 통과 / {fail} 실패");
        if (fail > 0)
            throw new Exception($"RunItemFirstBatchVerification {fail}건 실패");

        RunProgressionState StateWith(RunItemDefinition item)
        {
            var s = new RunProgressionState();
            s.Reset(0, 1);
            s.Inventory.Acquire(item);
            return s;
        }
    }
}
#endif
