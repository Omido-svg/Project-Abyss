using System;
using System.Collections.Generic;
using UnityEngine;

// 아이템 효과 틀(S5) — 규칙서 16장 아이템 160종의 효과를 코드로 정의한다.
//   전투 효과 : RunItemEffect 하위 클래스 → RunItemApplier(CharacterItem 하나)가 전투 빌드에 올린다
//              (스탯 · 부위 · 장착 칸 · CombatMechanic — 기존 CharacterItem 확장점 그대로)
//   런 효과   : 매대 · 보상 · 가격 등 전투 밖 효과는 RunLevelIds에 등록하고, 런 코드가 RunItemEffects.Count로 묻는다
// 등록된 아이템만 「구현됨」 — 매대 · 보상 · 합성 풀에 나온다(12-16 사용자).
// 같은 공용 아이템은 한 번에 하나만 가진다(가진 공용은 다시 안 뜸 · 12-16 사용자) — 효과 중첩 계산 없음.
public abstract class RunItemEffect
{
    public string ItemId { get; internal set; }

    public virtual void ModifyStatus(Character owner, CurrentStatus status) { }
    public virtual void ModifyBodyPart(Character owner, BodyPart part) { }
    public virtual int ModifySkillEquipLimit(Character owner, ActionType actionType, int currentLimit) => currentLimit;
    public virtual void CreateMechanics(CharacterBuildMechanicContext context, List<CombatMechanic> output) { }
}

public static class RunItemEffects
{
    // 전투 효과가 있는 아이템 — 묶음을 구현할 때마다 여기에 등록한다.
    private static readonly Dictionary<string, Func<RunItemEffect>> CombatFactories =
        new(StringComparer.Ordinal)
        {
            // 첫 묶음(12-16) — 값 = 규칙서 16.1 · 명세 아이템 목록
            [RunItemIds.FirstMove] = () => new MechanicItemEffect(() => new ItemFirstTurnMomentumMechanic(10)),
            [RunItemIds.RegenCharm] = () => new MechanicItemEffect(() => new ItemBattleStartRegenMechanic(2, 3)),
            [RunItemIds.FirstStrikeBlade] = () => new MechanicItemEffect(() => new ItemFirstTurnRollMechanic(1)),
            [RunItemIds.LightFeet] = () => new MinSpeedItemEffect(1),
            [RunItemIds.KillShout] = () => new MechanicItemEffect(() => new ItemKillPrestigeMechanic(5)),
            [RunItemIds.FirstAidBandage] = () => new MechanicItemEffect(() => new ItemBattleStartHealMechanic(20)),
            [RunItemIds.FirstShield] = () => new MechanicItemEffect(() => new ItemFirstTurnBlockMechanic(12)),
            [RunItemIds.FirmResolve] = () => new MechanicItemEffect(() => new ItemStaggerMaximumMechanic(20)),
            [RunItemIds.Initiative] = () => new MechanicItemEffect(() => new ItemBattleStartEnemyStaggerMechanic(20)),
            [RunItemIds.LastBreath] = () => new MechanicItemEffect(() => new ItemKillHealMechanic(10)),
            [RunItemIds.Spoils] = () => new MechanicItemEffect(() => new ItemPartBreakHealMechanic(15)),
            [RunItemIds.FirstBlood] = () => new MechanicItemEffect(() => new ItemFirstWeakenHealMechanic(15)),
            // 둘째 묶음(12-21) — 1티어 · 시점 = 명세 「아이템 목록」 비고 「시점 —」
            [RunItemIds.GritTeeth] = () => new MechanicItemEffect(() => new ItemLastStandProtectionMechanic(2, 1)),
            [RunItemIds.Endure] = () => new MechanicItemEffect(() => new ItemPushResistMechanic(3)),
            [RunItemIds.Foothold] = () => new MechanicItemEffect(() => new ItemBalanceFervorMechanic(2)),
            [RunItemIds.HeavyHand] = () => new MechanicItemEffect(() => new ItemFlatStaggerDamageMechanic(4)),
            [RunItemIds.StandingGround] = () => new MechanicItemEffect(() => new ItemBalanceDuelRollMechanic(1)),
            [RunItemIds.SpareHand] = () => new EquipLimitItemEffect(ActionType.NormalAttack, 1),
            [RunItemIds.DeepWound] = () => new MechanicItemEffect(() => new ItemWeakenEnemyStaggerMechanic(30)),
            [RunItemIds.EvenBreath] = () => new MechanicItemEffect(() => new ItemTurnEndStaggerRecoverMechanic(5)),
            [RunItemIds.FirstDuel] = () => new MechanicItemEffect(() => new ItemFirstDuelVictoryPushMechanic(15)),
            // 셋째 묶음(12-21) — 2티어
            [RunItemIds.FourthDuel] = () => new EquipLimitItemEffect(ActionType.Duel, 1),
            [RunItemIds.FifthHand] = () => new EquipLimitItemEffect(ActionType.Preparation, 1),
            [RunItemIds.MomentumPrice] = () => new MechanicItemEffect(() => new ItemOverwhelmTurnEndBlockMechanic(20)),
            [RunItemIds.TradeOff] = () => new MechanicItemEffect(() => new ItemSelfWeakenProtectionMechanic(4, 2)),
            [RunItemIds.PartHunt] = () => new MechanicItemEffect(() => new ItemWeakenEnemyNextTurnWeaknessMechanic(1, 1)),
            [RunItemIds.Riposte] = () => new MechanicItemEffect(() => new ItemSelfWeakenNextTurnRollMechanic(2)),
            [RunItemIds.DesperateBlade] = () => new MechanicItemEffect(() => new ItemLastStandTurnRollMechanic(2)),
            [RunItemIds.TasteOfDuel] = () => new MechanicItemEffect(() => new ItemDuelClashWinSwiftMechanic(1)),
        };

    // 전투 밖(런) 효과만 있는 아이템 — 효과는 런 코드가 Count(inventory, id)로 묻는다.
    private static readonly HashSet<string> RunLevelIds =
        new(StringComparer.Ordinal)
        {
            RunItemIds.ThickHide, RunItemIds.CatchBreath, RunItemIds.LootPouch, RunItemIds.Bounty,
            RunItemIds.MerchantBonus, RunItemIds.Interest, RunItemIds.Junkdealer, RunItemIds.Regular,
            RunItemIds.Haggle, RunItemIds.VipCard, RunItemIds.ShelfExtension,
            RunItemIds.Repairer, RunItemIds.SkilledHand, RunItemIds.RewardExpansion,   // 둘째 묶음(12-21)
            RunItemIds.SecondLook,
        };

    public static bool IsImplemented(string itemId) =>
        !string.IsNullOrEmpty(itemId) &&
        (CombatFactories.ContainsKey(itemId) || RunLevelIds.Contains(itemId));

    public static bool HasCombatEffect(string itemId) =>
        !string.IsNullOrEmpty(itemId) && CombatFactories.ContainsKey(itemId);

    public static int ImplementedCount
    {
        get
        {
            var ids = new HashSet<string>(CombatFactories.Keys, StringComparer.Ordinal);
            ids.UnionWith(RunLevelIds);
            return ids.Count;
        }
    }

    public static bool TryCreateCombatEffect(string itemId, out RunItemEffect effect)
    {
        effect = null;
        if (string.IsNullOrEmpty(itemId) || !CombatFactories.TryGetValue(itemId, out var factory))
            return false;
        effect = factory();
        if (effect != null)
            effect.ItemId = itemId;
        return effect != null;
    }

    /// <summary>가진 개수(같은 공용은 하나뿐이라 보통 0 또는 1).</summary>
    public static int Count(RunInventory inventory, string itemId)
    {
        if (inventory?.Owned == null || string.IsNullOrEmpty(itemId))
            return 0;
        int count = 0;
        foreach (RunItemDefinition item in inventory.Owned)
            if (item != null && string.Equals(item.ItemId, itemId, StringComparison.Ordinal))
                count++;
        return count;
    }

    public static bool Owns(RunInventory inventory, string itemId) => Count(inventory, itemId) > 0;
}

/// <summary>런이 가진 아이템의 전투 효과를 한데 모아 전투 빌드에 올리는 어댑터(RunAugmentApplier와 같은 방식).</summary>
public sealed class RunItemApplier : CharacterItem
{
    private readonly List<RunItemEffect> effects = new();

    public int EffectCount => effects.Count;
    public bool HasAnyCombatEffect => effects.Count > 0;

    public static RunItemApplier Create(RunInventory inventory)
    {
        var applier = CreateInstance<RunItemApplier>();
        applier.name = "RunItemApplier";
        applier.hideFlags = HideFlags.DontSave;

        if (inventory?.Owned != null)
        {
            foreach (RunItemDefinition item in inventory.Owned)
            {
                if (item != null && RunItemEffects.TryCreateCombatEffect(item.ItemId, out RunItemEffect effect))
                    applier.effects.Add(effect);
            }
        }
        return applier;
    }

    public override void ModifyStatus(Character owner, CurrentStatus status)
    {
        if (owner == null || status == null) return;
        foreach (RunItemEffect effect in effects)
            effect.ModifyStatus(owner, status);
    }

    public override void ModifyBodyPart(Character owner, BodyPart part)
    {
        if (owner == null || part == null) return;
        foreach (RunItemEffect effect in effects)
            effect.ModifyBodyPart(owner, part);
    }

    public override int ModifySkillEquipLimit(Character owner, ActionType actionType, int currentLimit)
    {
        int limit = currentLimit;
        foreach (RunItemEffect effect in effects)
            limit = effect.ModifySkillEquipLimit(owner, actionType, limit);
        return limit;
    }

    public override void CreateMechanics(CharacterBuildMechanicContext context, List<CombatMechanic> output)
    {
        if (output == null || !context.IsValid) return;
        foreach (RunItemEffect effect in effects)
            effect.CreateMechanics(context, output);
    }
}

/// <summary>첫 묶음 아이템 id(카탈로그 item.common.NNN).</summary>
public static class RunItemIds
{
    public const string FirstMove = "item.common.001";        // 첫 수
    public const string GritTeeth = "item.common.002";        // 이를 악물다
    public const string Endure = "item.common.003";           // 버팀
    public const string HeavyHand = "item.common.011";        // 무거운 손
    public const string EvenBreath = "item.common.013";       // 고른 숨
    public const string Foothold = "item.common.081";         // 발 디딤
    public const string StandingGround = "item.common.095";   // 맞선 자리
    public const string SpareHand = "item.common.110";        // 여분의 손
    public const string DeepWound = "item.common.152";        // 깊은 상처
    public const string FirstDuel = "item.common.158";        // 첫 맞대결
    public const string MomentumPrice = "item.common.006";    // 기세의 값
    public const string FifthHand = "item.common.048";        // 다섯 번째 손
    public const string FourthDuel = "item.common.078";       // 네 번째 결투
    public const string TradeOff = "item.common.082";         // 맞바꾸기
    public const string PartHunt = "item.common.090";         // 부위 사냥
    public const string Riposte = "item.common.091";          // 역습
    public const string TasteOfDuel = "item.common.092";      // 결투의 맛
    public const string DesperateBlade = "item.common.096";   // 발악의 칼날
    public const string FirmResolve = "item.common.012";      // 굳은 심지
    public const string Initiative = "item.common.014";       // 기선 제압
    public const string Spoils = "item.common.025";           // 전리
    public const string FirstAidBandage = "item.common.026";  // 응급 붕대
    public const string RegenCharm = "item.common.037";       // 재생의 부적
    public const string KillShout = "item.common.049";        // 처치의 함성
    public const string LightFeet = "item.common.056";        // 가벼운 발
    public const string ThickHide = "item.common.062";        // 두꺼운 가죽
    public const string CatchBreath = "item.common.063";      // 숨 고르기
    public const string FirstShield = "item.common.064";      // 첫 방패
    public const string LastBreath = "item.common.065";       // 마지막 숨
    public const string Regular = "item.common.069";          // 단골
    public const string LootPouch = "item.common.071";        // 전리품 주머니
    public const string MerchantBonus = "item.common.085";    // 상인의 덤
    public const string FirstBlood = "item.common.087";       // 첫 피
    public const string FirstStrikeBlade = "item.common.094"; // 선제의 날
    public const string Bounty = "item.common.099";           // 현상금
    public const string Haggle = "item.common.100";           // 흥정
    public const string Junkdealer = "item.common.101";       // 고물상
    public const string Interest = "item.common.103";         // 이자
    public const string ShelfExtension = "item.common.104";   // 매대 확장
    public const string Repairer = "item.common.111";         // 수선공
    public const string RewardExpansion = "item.common.070";  // 보상 확장(가칭)
    public const string SecondLook = "item.common.108";       // 다시 보기
    public const string SkilledHand = "item.common.153";      // 노련한 손
    public const string VipCard = "item.common.164";          // VIP 카드
}

/// <summary>
/// 전투 밖(런) 아이템 효과의 값 — 런 코드는 여기만 묻는다(값 = 규칙서 16.1 · 명세 아이템 목록, 12-16).
/// 할인 퍼센트는 런 증강 할인과 합산한다(곱연산 금지 · 상한 90%).
/// </summary>
public static class RunItemRunEffects
{
    public const int ThickHideMaximumHp = 60;
    public const int CatchBreathHeal = 30;
    public const int LootPouchGold = 25;
    public const int BountyGold = 50;
    public const int MerchantRefund = 50;
    public const int InterestPercent = 10;
    public const int InterestMaximum = 50;
    public const float JunkdealerSellRate = 0.40f;
    public const int HagglePercent = 10;
    public const int VipPercent = 50;
    public const int ShelfExtensionSlots = 1;
    public const int RepairerExtraParts = 1;
    public const int SkilledHandHeal = 30;

    private static bool Has(RunProgressionState state, string id) =>
        state != null && RunItemEffects.Owns(state.Inventory, id);

    public static int MaximumHpBonus(RunInventory inventory) =>
        RunItemEffects.Owns(inventory, RunItemIds.ThickHide) ? ThickHideMaximumHp : 0;

    private static float Discount(int percent) => 1f - Math.Min(90, Math.Max(0, percent)) / 100f;

    private static int VipPct(RunProgressionState state) => Has(state, RunItemIds.VipCard) ? VipPercent : 0;

    /// <summary>골드 상점 아이템 구매가 배율 — 증강 할인 + 흥정 + VIP.</summary>
    public static float ItemPriceMultiplier(RunProgressionState state) =>
        state == null ? 1f : Discount(
            state.Augments.SumShopDiscountPercent +
            (Has(state, RunItemIds.Haggle) ? HagglePercent : 0) +
            VipPct(state));

    /// <summary>아이템 리롤 비용 배율 — 증강 리롤 할인 + VIP.</summary>
    public static float ItemRerollMultiplier(RunProgressionState state) =>
        state == null ? 1f : Discount(state.Augments.SumRerollDiscountPercent + VipPct(state));

    /// <summary>증강 상점 구매가 배율 — 증강 할인 + VIP(흥정은 「아이템」 가격만).</summary>
    public static float AugmentPriceMultiplier(RunProgressionState state) =>
        state == null ? 1f : Discount(state.Augments.SumShopDiscountPercent + VipPct(state));

    /// <summary>그 밖의 골드 비용(증강 리롤 · 제련소 스킬 매대) — VIP만.</summary>
    public static float OtherGoldCostMultiplier(RunProgressionState state) => Discount(VipPct(state));

    // float 배율 오차(400 × 0.9 = 359.99…) 때문에 내림 전에 작은 여유를 더한다
    public static int ApplyCost(int cost, float multiplier) => Math.Max(0, (int)Math.Floor(cost * (double)multiplier + 1e-4));

    public static float SellRate(RunProgressionState state, float baseRate) =>
        Has(state, RunItemIds.Junkdealer) ? Math.Max(baseRate, JunkdealerSellRate) : baseRate;

    public static int ShopSlotBonus(RunProgressionState state) =>
        Has(state, RunItemIds.ShelfExtension) ? ShelfExtensionSlots : 0;

    public static bool HasFreeFirstReroll(RunProgressionState state) => Has(state, RunItemIds.Regular);

    public static int PurchaseRefund(RunProgressionState state) =>
        Has(state, RunItemIds.MerchantBonus) ? MerchantRefund : 0;

    public static int ShopEntryInterest(RunProgressionState state) =>
        !Has(state, RunItemIds.Interest) ? 0 :
        Math.Min(InterestMaximum, Math.Max(0, state.Gold) * InterestPercent / 100);

    public static int MaintenanceExtraParts(RunProgressionState state) =>
        Has(state, RunItemIds.Repairer) ? RepairerExtraParts : 0;

    public static bool HasBossOfferReroll(RunProgressionState state) => Has(state, RunItemIds.SecondLook);

    public static int SkillRewardExtraLines(RunProgressionState state) =>
        Has(state, RunItemIds.RewardExpansion) ? 1 : 0;

    public static int SkillUpgradeHeal(RunProgressionState state) =>
        Has(state, RunItemIds.SkilledHand) ? SkilledHandHeal : 0;

    public static int VictoryHeal(RunProgressionState state) =>
        Has(state, RunItemIds.CatchBreath) ? CatchBreathHeal : 0;

    public static int NormalBattleGoldBonus(RunProgressionState state) =>
        Has(state, RunItemIds.LootPouch) ? LootPouchGold : 0;

    public static int EliteOrBossGoldBonus(RunProgressionState state) =>
        Has(state, RunItemIds.Bounty) ? BountyGold : 0;
}

// ---------------- 전투 효과 (첫 묶음) ----------------

/// <summary>CombatMechanic 하나를 전투에 올리는 아이템.</summary>
public sealed class MechanicItemEffect : RunItemEffect
{
    private readonly Func<CombatMechanic> create;
    public MechanicItemEffect(Func<CombatMechanic> create) { this.create = create; }

    public override void CreateMechanics(CharacterBuildMechanicContext context, List<CombatMechanic> output)
    {
        CombatMechanic mechanic = create?.Invoke();
        if (mechanic != null) output.Add(mechanic);
    }
}

/// <summary>56 가벼운 발 — 모든 슬롯 속도 최솟값 +N(최댓값을 넘지 않음).</summary>
public sealed class MinSpeedItemEffect : RunItemEffect
{
    private readonly int amount;
    public MinSpeedItemEffect(int amount) { this.amount = Mathf.Max(0, amount); }

    public override void ModifyStatus(Character owner, CurrentStatus status) =>
        status.minSpeed = Mathf.Min(status.minSpeed + amount, Mathf.Max(status.minSpeed, status.maxSpeed));
}

/// <summary>전투 첫 턴 시작 때 한 번 실행하는 아이템 기계의 바탕(기세 바는 턴마다 새로 시작하므로 턴 시작 뒤에 건다).</summary>
public abstract class ItemFirstTurnMechanic : CombatMechanic
{
    protected int CurrentTurn { get; private set; }

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnStart += HandleTurnStart,
            () => battleEvent.OnTurnStart -= HandleTurnStart,
            "OnTurnStart");
    }

    private void HandleTurnStart(int turn)
    {
        CurrentTurn = turn;
        if (turn == 1 && owner != null && !owner.IsDead)
            OnFirstTurnStart();
    }

    protected virtual void OnFirstTurnStart() { }
}

/// <summary>1 첫 수 — 전투 시작 시 기세 바 +N.</summary>
public sealed class ItemFirstTurnMomentumMechanic : ItemFirstTurnMechanic
{
    private readonly int amount;
    public ItemFirstTurnMomentumMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / First Move";
    protected override void OnFirstTurnStart() =>
        battleContext?.ResolveMomentumManager()?.ApplySkillShift(owner, amount);
}

/// <summary>64 첫 방패 — 전투 첫 턴 방어도 +N.</summary>
public sealed class ItemFirstTurnBlockMechanic : ItemFirstTurnMechanic
{
    private readonly int amount;
    public ItemFirstTurnBlockMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / First Shield";
    protected override void OnFirstTurnStart() => owner.AddBlock(amount);
}

/// <summary>94 선제의 날 — 전투 첫 턴 모든 굴림 위력 +N.</summary>
public sealed class ItemFirstTurnRollMechanic : ItemFirstTurnMechanic
{
    private readonly int amount;
    public ItemFirstTurnRollMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / First Strike Blade";
    public override int ModifyRoll(BattleAction action, int roll) =>
        CurrentTurn == 1 && action != null && action.Owner == owner ? roll + amount : roll;
}

/// <summary>전투 시작 때 한 번 실행하는 아이템 기계의 바탕.</summary>
public abstract class ItemBattleStartMechanic : CombatMechanic
{
    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnBattleStarted += HandleBattleStarted,
            () => battleEvent.OnBattleStarted -= HandleBattleStarted,
            "OnBattleStarted");
    }

    private void HandleBattleStarted()
    {
        if (owner != null && !owner.IsDead)
            OnBattleStart();
    }

    protected abstract void OnBattleStart();
}

/// <summary>26 응급 붕대 — 전투 시작 시 체력 N 회복(출처 없음 → 최저 생존 부위, 규칙서 1.7).</summary>
public sealed class ItemBattleStartHealMechanic : ItemBattleStartMechanic
{
    private readonly int amount;
    public ItemBattleStartHealMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / First Aid Bandage";
    protected override void OnBattleStart() => owner.RestoreCurrentHP(amount);
}

/// <summary>37 재생의 부적 — 전투 시작 시 재생 N / T턴.</summary>
public sealed class ItemBattleStartRegenMechanic : ItemBattleStartMechanic
{
    private readonly int value;
    private readonly int duration;
    public ItemBattleStartRegenMechanic(int value, int duration) { this.value = value; this.duration = duration; }
    public override string MechanicName => "Item / Regen Charm";
    protected override void OnBattleStart()
    {
        StatusEffect status = StatusEffectFactory.CreateCanonical0922(StatusEffectId.Regeneration, value, duration);
        if (status != null)
            battleContext?.EffectResolver?.ApplyCharacterStatus(EffectRequest.CharacterStatus(owner, owner, status));
    }
}

/// <summary>12 굳은 심지 — 자신의 최대 흐트러짐 +N(늘어난 만큼 채운다).</summary>
public sealed class ItemStaggerMaximumMechanic : ItemBattleStartMechanic
{
    private readonly int amount;
    public ItemStaggerMaximumMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Firm Resolve";
    protected override void OnBattleStart() =>
        owner.GetMechanic<StaggerGaugeMechanic>()?.AdjustMaximum(amount, true);
}

/// <summary>14 기선 제압 — 전투 시작 시 모든 적 흐트러짐 −N.</summary>
public sealed class ItemBattleStartEnemyStaggerMechanic : ItemBattleStartMechanic
{
    private readonly int amount;
    public ItemBattleStartEnemyStaggerMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Initiative";
    protected override void OnBattleStart()
    {
        if (battleContext?.Enemies == null) return;
        foreach (Character enemy in battleContext.Enemies)
            if (enemy != null && !enemy.IsDead)
                enemy.GetMechanic<StaggerGaugeMechanic>()?.SacrificeGauge(amount);
    }
}

/// <summary>49 처치의 함성 — 적 처치 위세 충전 +N(+5 → +10).</summary>
public sealed class ItemKillPrestigeMechanic : CombatMechanic, IPrestigeChargeModifier
{
    private readonly int bonus;
    public ItemKillPrestigeMechanic(int bonus) { this.bonus = Mathf.Max(0, bonus); }
    public override string MechanicName => "Item / Kill Shout";
    public int ModifyPrestigeCharge(PrestigeChargeContext context, int currentAmount) =>
        context != null && context.Reason == PrestigeChargeReason.Kill && context.Recipient == owner
            ? currentAmount + bonus
            : currentAmount;
}

/// <summary>65 마지막 숨 — 적을 처치하면 체력 N 회복.</summary>
public sealed class ItemKillHealMechanic : CombatMechanic
{
    private readonly int amount;
    public ItemKillHealMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Last Breath";

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnKillResolved += HandleKill,
            () => battleEvent.OnKillResolved -= HandleKill,
            "OnKillResolved");
    }

    private void HandleKill(KillEventContext context)
    {
        if (context == null || context.IsSelfKill || context.Killer != owner ||
            context.Victim == null || context.Victim == owner || owner.IsDead)
            return;
        owner.RestoreCurrentHP(amount);
    }
}

/// <summary>25 전리 — 적 부위를 파괴하면 체력 N 회복.</summary>
public sealed class ItemPartBreakHealMechanic : CombatMechanic
{
    private readonly int amount;
    public ItemPartBreakHealMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Spoils";

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnBodyPartBreakResolved += HandleBreak,
            () => battleEvent.OnBodyPartBreakResolved -= HandleBreak,
            "OnBodyPartBreakResolved");
    }

    private void HandleBreak(BodyPartBreakEventContext context)
    {
        if (context == null || context.Source != owner || context.Target == null ||
            context.Target == owner || owner.IsDead)
            return;
        owner.RestoreCurrentHP(amount);
    }
}

/// <summary>87 첫 피 — 전투에서 처음 적 부위를 약화하면 체력 N 회복(전투당 1회).</summary>
public sealed class ItemFirstWeakenHealMechanic : CombatMechanic
{
    private readonly int amount;
    private bool used;
    public ItemFirstWeakenHealMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / First Blood";

    public override void OnRegister()
    {
        used = false;
        SubscribeToBattleEvent(
            () => battleEvent.OnBodyPartWeakenResolved += HandleWeaken,
            () => battleEvent.OnBodyPartWeakenResolved -= HandleWeaken,
            "OnBodyPartWeakenResolved");
    }

    private void HandleWeaken(BodyPartWeakenEventContext context)
    {
        if (used || context == null || context.Source != owner || context.Target == null ||
            context.Target == owner || owner.IsDead)
            return;
        used = true;
        owner.RestoreCurrentHP(amount);
    }
}

// ---------------- 전투 효과 (둘째 묶음 · 1티어 · 12-21) ----------------

/// <summary>110 여분의 손 — 그 라인 장착 칸 +N(전투 빌드 때 적용 → 다음 전투부터).</summary>
public sealed class EquipLimitItemEffect : RunItemEffect
{
    private readonly ActionType line;
    private readonly int amount;
    public EquipLimitItemEffect(ActionType line, int amount) { this.line = line; this.amount = amount; }

    public override int ModifySkillEquipLimit(Character owner, ActionType actionType, int currentLimit) =>
        actionType == line ? currentLimit + amount : currentLimit;
}

/// <summary>2 이를 악물다 — 턴 종료 정산 때 최종 기세가 짓눌림이면 다음 턴 시작에 보호 N / T턴.</summary>
public sealed class ItemLastStandProtectionMechanic : CombatMechanic
{
    private readonly int value;
    private readonly int duration;
    private bool reserved;
    public ItemLastStandProtectionMechanic(int value, int duration) { this.value = value; this.duration = duration; }
    public override string MechanicName => "Item / Grit Teeth";

    public override void OnRegister()
    {
        reserved = false;
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnEnd += HandleTurnEnd,
            () => battleEvent.OnTurnEnd -= HandleTurnEnd,
            "OnTurnEnd");
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnStart += HandleTurnStart,
            () => battleEvent.OnTurnStart -= HandleTurnStart,
            "OnTurnStart");
    }

    // OnTurnEnd는 기세 바 리셋(다음 턴 BeginTurn) 전에 온다 — 리셋 전 위치로 본다(2.2).
    private void HandleTurnEnd(int turn)
    {
        if (owner == null || owner.IsDead) return;
        MomentumManager momentum = battleContext?.ResolveMomentumManager();
        if (momentum != null && momentum.GetState(owner) == MomentumState.LastStand)
            reserved = true;
    }

    private void HandleTurnStart(int turn)
    {
        if (!reserved) return;
        reserved = false;
        if (owner == null || owner.IsDead) return;
        StatusEffect status = StatusEffectFactory.CreateCanonical0922(StatusEffectId.Protection, value, duration);
        if (status != null)
            battleContext?.EffectResolver?.ApplyCharacterStatus(EffectRequest.CharacterStatus(owner, owner, status));
    }
}

/// <summary>3 버팀 — 푸시 적용 전 바가 열세 · 짓눌림 구간이면 받는 푸시 −N(최소 0, 교환마다).</summary>
public sealed class ItemPushResistMechanic : CombatMechanic, IMomentumPushReceivedModifier
{
    private readonly int amount;
    public ItemPushResistMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Endure";

    public int ModifyReceivedPush(MomentumState receiverStateBeforePush, int push) =>
        receiverStateBeforePush == MomentumState.Disadvantage || receiverStateBeforePush == MomentumState.LastStand
            ? Mathf.Max(0, push - amount)
            : push;
}

/// <summary>81 발 디딤 — 턴 종료 고조 적립 때 최종 기세가 중립이면 칸 +N.</summary>
public sealed class ItemBalanceFervorMechanic : CombatMechanic, IFervorTurnEndGainModifier
{
    private readonly int amount;
    public ItemBalanceFervorMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Foothold";

    public int ModifyTurnEndFervorGain(MomentumState finalState, int currentGain) =>
        finalState == MomentumState.Balance ? currentGain + amount : currentGain;
}

/// <summary>11 무거운 손 — 적중한 타격의 흐트러짐 피해 +N(타입 내성 적용 전). 표식 발화 · 출혈 등 타격이 아닌 피해는 이 경로를 타지 않는다.</summary>
public sealed class ItemFlatStaggerDamageMechanic : CombatMechanic, IAdditionalStaggerDamageProvider
{
    private readonly int amount;
    public ItemFlatStaggerDamageMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Heavy Hand";

    public int GetAdditionalStaggerDamage(BattleAction action, Character target) =>
        action != null && action.Owner == owner && target != null && target != owner ? amount : 0;
}

/// <summary>95 맞선 자리 — 결투 굴림 위력 계산 때 그 시점의 바가 중립이면 +N(합 처리 중 실시간 위치).</summary>
public sealed class ItemBalanceDuelRollMechanic : CombatMechanic
{
    private readonly int amount;
    public ItemBalanceDuelRollMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Standing Ground";

    public override int ModifyRoll(BattleAction action, int roll)
    {
        if (action == null || action.Owner != owner || action.ActionType != ActionType.Duel)
            return roll;
        MomentumManager momentum = battleContext?.ResolveMomentumManager();
        return momentum != null && momentum.GetState(owner) == MomentumState.Balance ? roll + amount : roll;
    }
}

/// <summary>152 깊은 상처 — 적 부위를 정상 → 약화로 만들면 그 적 흐트러짐 −N(흐트러짐 피해 · 방어도 무시, 0이면 바로 창).</summary>
public sealed class ItemWeakenEnemyStaggerMechanic : CombatMechanic
{
    private readonly int amount;
    public ItemWeakenEnemyStaggerMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Deep Wound";

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnBodyPartWeakenResolved += HandleWeaken,
            () => battleEvent.OnBodyPartWeakenResolved -= HandleWeaken,
            "OnBodyPartWeakenResolved");
    }

    private void HandleWeaken(BodyPartWeakenEventContext context)
    {
        if (context == null || context.Source != owner || context.Target == null ||
            context.Target == owner || context.Target.IsDead || owner.IsDead)
            return;
        context.Target.GetMechanic<StaggerGaugeMechanic>()?.SacrificeGauge(amount);
    }
}

/// <summary>13 고른 숨 — 턴 종료 처리 때(상태 정산 뒤) 흐트러짐 +N. 흐트러진(창 열림) 동안은 회복하지 않는다.</summary>
public sealed class ItemTurnEndStaggerRecoverMechanic : CombatMechanic
{
    private readonly int amount;
    public ItemTurnEndStaggerRecoverMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Even Breath";

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnEnd += HandleTurnEnd,
            () => battleEvent.OnTurnEnd -= HandleTurnEnd,
            "OnTurnEnd");
    }

    private void HandleTurnEnd(int turn)
    {
        if (owner == null || owner.IsDead) return;
        owner.GetMechanic<StaggerGaugeMechanic>()?.Recover(amount);   // 창이 열려 있으면 Recover가 무시한다
    }
}

/// <summary>158 첫 맞대결 — 전투에서 처음 결투 대 결투 교환을 이기면 바 +N(전투당 1회, 일반 푸시와 따로).</summary>
public sealed class ItemFirstDuelVictoryPushMechanic : CombatMechanic
{
    private readonly int amount;
    private bool used;
    public ItemFirstDuelVictoryPushMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / First Duel";

    public override void OnRegister()
    {
        used = false;
        SubscribeToBattleEvent(
            () => battleEvent.OnExchangeResolved += HandleExchange,
            () => battleEvent.OnExchangeResolved -= HandleExchange,
            "OnExchangeResolved");
    }

    private void HandleExchange(ClashExchangeResult exchange)
    {
        if (used || exchange == null || !exchange.IsDuelExchange || exchange.IsTie || exchange.WasCancelled ||
            exchange.IsContentError || exchange.WinnerAction?.Owner != owner || owner.IsDead)
            return;
        used = true;
        battleContext?.ResolveMomentumManager()?.ApplySkillShift(owner, amount);
    }
}

// ---------------- 전투 효과 (셋째 묶음 · 2티어 · 12-21) ----------------

/// <summary>상태 하나를 걸어 주는 작은 도움(효과 해석기 경유 — 면역 · 수정자를 그대로 탄다).</summary>
internal static class ItemStatus
{
    public static void Apply(BattleContext context, Character source, Character target, StatusEffectId id, int value, int duration)
    {
        if (context == null || target == null || target.IsDead) return;
        StatusEffect status = StatusEffectFactory.CreateCanonical0922(id, value, duration);
        if (status != null)
            context.EffectResolver?.ApplyCharacterStatus(EffectRequest.CharacterStatus(source, target, status));
    }
}

/// <summary>6 기세의 값 — 턴 종료 정산 때 최종 기세가 짓누름이면 방어도 +N(바 리셋 전 위치).</summary>
public sealed class ItemOverwhelmTurnEndBlockMechanic : CombatMechanic
{
    private readonly int amount;
    public ItemOverwhelmTurnEndBlockMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Momentum Price";

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnEnd += HandleTurnEnd,
            () => battleEvent.OnTurnEnd -= HandleTurnEnd,
            "OnTurnEnd");
    }

    private void HandleTurnEnd(int turn)
    {
        if (owner == null || owner.IsDead) return;
        if (battleContext?.ResolveMomentumManager()?.GetState(owner) == MomentumState.Overwhelm)
            owner.AddBlock(amount);
    }
}

/// <summary>82 맞바꾸기 — 자기 부위가 정상 → 약화가 될 때마다 보호 N / T턴(이번 턴 포함).</summary>
public sealed class ItemSelfWeakenProtectionMechanic : CombatMechanic
{
    private readonly int value;
    private readonly int duration;
    public ItemSelfWeakenProtectionMechanic(int value, int duration) { this.value = value; this.duration = duration; }
    public override string MechanicName => "Item / Trade Off";

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnBodyPartWeakenResolved += HandleWeaken,
            () => battleEvent.OnBodyPartWeakenResolved -= HandleWeaken,
            "OnBodyPartWeakenResolved");
    }

    private void HandleWeaken(BodyPartWeakenEventContext context)
    {
        if (context == null || context.Target != owner || owner.IsDead) return;
        ItemStatus.Apply(battleContext, owner, owner, StatusEffectId.Protection, value, duration);
    }
}

/// <summary>90 부위 사냥 — 적 부위를 약화하면 그 적에게 쇠약 N / T턴을 다음 턴(0단계)으로 예약.</summary>
public sealed class ItemWeakenEnemyNextTurnWeaknessMechanic : CombatMechanic
{
    private readonly int value;
    private readonly int duration;
    private readonly List<Character> reserved = new();
    public ItemWeakenEnemyNextTurnWeaknessMechanic(int value, int duration) { this.value = value; this.duration = duration; }
    public override string MechanicName => "Item / Part Hunt";

    public override void OnRegister()
    {
        reserved.Clear();
        SubscribeToBattleEvent(
            () => battleEvent.OnBodyPartWeakenResolved += HandleWeaken,
            () => battleEvent.OnBodyPartWeakenResolved -= HandleWeaken,
            "OnBodyPartWeakenResolved");
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnStart += HandleTurnStart,
            () => battleEvent.OnTurnStart -= HandleTurnStart,
            "OnTurnStart");
    }

    private void HandleWeaken(BodyPartWeakenEventContext context)
    {
        if (context == null || context.Source != owner || context.Target == null ||
            context.Target == owner || owner.IsDead)
            return;
        reserved.Add(context.Target);   // 한 턴에 여러 부위를 약화하면 그만큼 예약(쇠약은 상태 규칙대로 합쳐진다)
    }

    private void HandleTurnStart(int turn)
    {
        if (reserved.Count == 0) return;
        var targets = new List<Character>(reserved);
        reserved.Clear();
        if (owner == null || owner.IsDead) return;
        foreach (Character target in targets)
            ItemStatus.Apply(battleContext, owner, target, StatusEffectId.Weakness, value, duration);
    }
}

/// <summary>91 역습 — 자기 부위가 정상 → 약화가 되면 다음 턴 내 모든 굴림 위력 +N(1턴).</summary>
public sealed class ItemSelfWeakenNextTurnRollMechanic : CombatMechanic
{
    private readonly int amount;
    private int currentTurn;
    private int reservedTurn = -1;
    public ItemSelfWeakenNextTurnRollMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Riposte";

    public override void OnRegister()
    {
        currentTurn = 0;
        reservedTurn = -1;
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnStart += HandleTurnStart,
            () => battleEvent.OnTurnStart -= HandleTurnStart,
            "OnTurnStart");
        SubscribeToBattleEvent(
            () => battleEvent.OnBodyPartWeakenResolved += HandleWeaken,
            () => battleEvent.OnBodyPartWeakenResolved -= HandleWeaken,
            "OnBodyPartWeakenResolved");
    }

    private void HandleTurnStart(int turn) => currentTurn = turn;

    private void HandleWeaken(BodyPartWeakenEventContext context)
    {
        if (context == null || context.Target != owner || owner.IsDead) return;
        reservedTurn = currentTurn + 1;
    }

    public override int ModifyRoll(BattleAction action, int roll) =>
        action != null && action.Owner == owner && currentTurn == reservedTurn ? roll + amount : roll;
}

/// <summary>96 발악의 칼날 — 지난 턴 최종 기세가 짓눌림이면 이번 턴 내 모든 굴림 위력 +N(반격 굴림 포함 · 턴 시작에 판정).</summary>
public sealed class ItemLastStandTurnRollMechanic : CombatMechanic
{
    private readonly int amount;
    private bool active;
    public ItemLastStandTurnRollMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Desperate Blade";

    public override void OnRegister()
    {
        active = false;
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnStart += HandleTurnStart,
            () => battleEvent.OnTurnStart -= HandleTurnStart,
            "OnTurnStart");
    }

    // OnTurnStart는 MomentumManager.BeginTurn 뒤에 온다 — 지난 턴 최종 위치 스냅샷은 지워지지 않는다.
    private void HandleTurnStart(int turn) =>
        active = turn > 1 && owner != null &&
                 battleContext?.ResolveMomentumManager()?.GetPreviousTurnFinalState(owner) == MomentumState.LastStand;

    public override int ModifyRoll(BattleAction action, int roll) =>
        active && action != null && action.Owner == owner ? roll + amount : roll;
}

/// <summary>92 결투의 맛 — 결투 대 결투 합을 이길 때마다 다음 턴 신속 N / 1턴 예약(합마다 따로 쌓인다).</summary>
public sealed class ItemDuelClashWinSwiftMechanic : CombatMechanic
{
    private readonly int amount;
    private int pending;
    public ItemDuelClashWinSwiftMechanic(int amount) { this.amount = Mathf.Max(0, amount); }
    public override string MechanicName => "Item / Taste of Duel";

    public override void OnRegister()
    {
        pending = 0;
        SubscribeToBattleEvent(
            () => battleEvent.OnClashResolved += HandleClash,
            () => battleEvent.OnClashResolved -= HandleClash,
            "OnClashResolved");
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnStart += HandleTurnStart,
            () => battleEvent.OnTurnStart -= HandleTurnStart,
            "OnTurnStart");
    }

    private void HandleClash(ClashResultContext context)
    {
        if (context == null || !context.IsClash || context.IsDraw || context.WinnerAction?.Owner != owner ||
            context.FirstAction?.ActionType != ActionType.Duel || context.SecondAction?.ActionType != ActionType.Duel)
            return;
        pending += amount;
    }

    private void HandleTurnStart(int turn)
    {
        if (pending <= 0) return;
        int value = pending;
        pending = 0;
        if (owner != null && !owner.IsDead)
            ItemStatus.Apply(battleContext, owner, owner, StatusEffectId.Swift, value, 1);
    }
}
