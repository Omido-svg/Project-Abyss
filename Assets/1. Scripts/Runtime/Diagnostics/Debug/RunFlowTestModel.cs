using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public enum RunFlowTestPhase
{
    CharacterSelect = 0,
    EmotionSelect = 1,
    NodeMap = 2,
    NodeDetail = 3,
    RunComplete = 4
}

public enum RunFlowTestNodeType
{
    NormalBattle = 0,
    EliteBattle = 1,
    TurnLimitBattle = 2,
    GoldNode = 3,
    Encounter = 4,
    MysteryLegacyRouter = 5,
    GoldShop = 6,
    HealthShop = 7,
    Maintenance = 8,
    BossBattle = 9
}

public enum RunFlowTestPartState
{
    Normal = 0,
    Weakened = 1,
    Broken = 2
}

[Serializable]
public sealed class RunFlowTestPart
{
    public PartType Type;
    public string Name;
    public RunFlowTestPartState State;

    // Live Battle에서 왕복한 정확한 부위 HP 스냅샷.
    // 첫 전투 전에는 HasExactHp=false로 두어 기존 상태 기반 fixture와 호환한다.
    public float CurrentHp;
    public float MaximumHp;
    public bool HasExactHp;

    public RunFlowTestPart(PartType type, string name)
    {
        Type = type;
        Name = name;
        State = RunFlowTestPartState.Normal;
        CurrentHp = 0f;
        MaximumHp = 0f;
        HasExactHp = false;
    }

    public void SetSnapshot(
        RunFlowTestPartState state,
        float currentHp,
        float maximumHp)
    {
        State = state;
        MaximumHp = Mathf.Max(1f, maximumHp);
        CurrentHp = Mathf.Clamp(currentHp, 0f, MaximumHp);
        HasExactHp = true;
    }

    public void ClearExactHp()
    {
        CurrentHp = 0f;
        MaximumHp = 0f;
        HasExactHp = false;
    }
}

/// <summary>
/// RunFlowTestScene 전용 전투 외부 HP/부위 proxy.
/// 실제 Character를 대체하려는 생산 코드가 아니라, 아직 Run Scene이 없는 동안
/// 정비/체력상점/스테이지 전회복 흐름을 검증하기 위한 테스트 상태다.
/// </summary>
public sealed class RunFlowTestAvatarState
{
    public const int CanonicalBaseMaximumHp = 600;

    private readonly RunProgressionState progression;

    public int CurrentHp { get; private set; }
    public int MaximumHp => CanonicalBaseMaximumHp + (progression?.TotalMaximumHpBonus ?? 0);
    public IReadOnlyList<RunFlowTestPart> Parts => parts;

    private readonly List<RunFlowTestPart> parts = new()
    {
        new RunFlowTestPart(PartType.HEAD, "머리"),
        new RunFlowTestPart(PartType.LEFT_HAND, "왼팔"),
        new RunFlowTestPart(PartType.RIGHT_HAND, "오른팔"),
        new RunFlowTestPart(PartType.LEGS, "다리")
    };

    public RunFlowTestAvatarState(RunProgressionState progression)
    {
        this.progression = progression;
        Reset();
    }

    public void Reset()
    {
        CurrentHp = MaximumHp;
        for (int i = 0; i < parts.Count; i++)
        {
            parts[i].State = RunFlowTestPartState.Normal;
            parts[i].ClearExactHp();
        }
    }

    public void FullHeal()
    {
        CurrentHp = MaximumHp;

        // 스테이지 전회복은 HP만 회복한다. 약화/파괴 상태는 별도 규칙이다.
        // 파괴 부위는 회복 대상이 아니므로 0을 유지한다.
        for (int i = 0; i < parts.Count; i++)
        {
            RunFlowTestPart part = parts[i];
            if (!part.HasExactHp)
                continue;

            if (part.State == RunFlowTestPartState.Broken)
                part.CurrentHp = 0f;
            else
                part.CurrentHp = Mathf.Max(1f, part.MaximumHp);
        }
    }

    /// <summary>
    /// 일회성 런 증강 「현재 체력 회복」 — 모든 부위가 자기 최대 HP의 N%만큼 회복(최대치를 넘지 않음).
    /// 전체 HP도 최대의 N% 회복. 파괴 부위는 회복 대상이 아니고(FullHeal과 같은 규칙) 약화 상태는 그대로 둔다.
    /// 반환 = 전체 HP 회복량.
    /// </summary>
    public int HealPercent(int percent)
    {
        percent = Mathf.Clamp(percent, 0, 100);
        int before = CurrentHp;
        CurrentHp = Mathf.Clamp(CurrentHp + Mathf.FloorToInt(MaximumHp * percent / 100f), 1, MaximumHp);

        for (int i = 0; i < parts.Count; i++)
        {
            RunFlowTestPart part = parts[i];
            if (!part.HasExactHp || part.State == RunFlowTestPartState.Broken)
                continue;

            part.CurrentHp = Mathf.Min(part.MaximumHp, part.CurrentHp + part.MaximumHp * percent / 100f);
        }

        return CurrentHp - before;
    }

    public void SetCurrentHpFromBattle(int currentHp)
    {
        CurrentHp = Mathf.Clamp(currentHp, 1, MaximumHp);
    }

    public void Damage(int amount)
    {
        CurrentHp = Mathf.Clamp(CurrentHp - Mathf.Max(0, amount), 1, MaximumHp);
    }

    public void Heal(int amount)
    {
        CurrentHp = Mathf.Clamp(CurrentHp + Mathf.Max(0, amount), 1, MaximumHp);
    }

    /// <summary>최대 체력이 줄었을 때(아이템 판매) 현재 체력을 새 최대치로 깎는다.</summary>
    public void ClampToMaximum()
    {
        CurrentHp = Mathf.Clamp(CurrentHp, 1, MaximumHp);
    }

    public void SetPartState(int index, RunFlowTestPartState state)
    {
        if (index < 0 || index >= parts.Count)
            return;
        parts[index].State = state;
    }

    public void SetPartSnapshot(
        int index,
        RunFlowTestPartState state,
        float currentHp,
        float maximumHp)
    {
        if (index < 0 || index >= parts.Count)
            return;

        parts[index].SetSnapshot(state, currentHp, maximumHp);
    }

    public void SetPartSnapshot(
        PartType type,
        RunFlowTestPartState state,
        float currentHp,
        float maximumHp)
    {
        RunFlowTestPart part = GetPart(type);
        part?.SetSnapshot(state, currentHp, maximumHp);
    }

    public RunFlowTestPart GetPart(PartType type)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i] != null && parts[i].Type == type)
                return parts[i];
        }
        return null;
    }

    /// <summary>약화 · 파괴 부위가 하나라도 있는지(정비 때 부위를 골라야 하는지).</summary>
    public bool HasDamagedPart =>
        parts.Exists(p => p != null && p.State != RunFlowTestPartState.Normal);

    /// <summary>
    /// 정비(규칙서 16.3) — 부위 1곳 상태 회복(약화 · 파괴 해제) + 최대체력 25% 회복.
    /// partIndex &lt; 0이면 체력만 회복한다(상태를 되돌릴 부위가 없을 때). 비용은 settings.MaintenanceCost(현행 0 = 무료).
    /// </summary>
    public bool TryMaintenanceRestore(
        RunProgressionState runState,
        RunEconomySettings settings,
        int partIndex,
        out string message)
    {
        message = string.Empty;
        if (runState == null || settings == null)
        {
            message = "Run state/settings가 없습니다.";
            return false;
        }

        RunFlowTestPart part = null;
        if (partIndex >= 0)
        {
            if (partIndex >= parts.Count)
            {
                message = "부위를 선택하세요.";
                return false;
            }

            part = parts[partIndex];
            if (part.State == RunFlowTestPartState.Normal)
            {
                message = "정상 부위는 정비 상태 회복 대상이 아닙니다.";
                return false;
            }
        }
        else if (HasDamagedPart)
        {
            message = "상태를 되돌릴 부위를 고르세요.";
            return false;
        }

        int cost = Mathf.Max(0, settings.MaintenanceCost);
        if (!runState.TrySpendGold(cost))
        {
            message = $"골드 부족: 필요 {cost}G";
            return false;
        }

        if (part != null)
        {
            part.State = RunFlowTestPartState.Normal;
            // 정비는 구조 상태 자체를 복구하므로 이전 전투의 exact-part HP 스냅샷을
            // 그대로 재사용하지 않는다. 다음 Battle 진입은 정상 부위 기본 HP 규칙을 사용한다.
            part.ClearExactHp();
        }
        int heal = Mathf.Max(1, Mathf.FloorToInt(MaximumHp * settings.MaintenanceHealMaxHpRatio));
        Heal(heal);
        message = (part != null ? $"정비 완료: {part.Name} 상태 회복 + " : "정비 완료: ") +
                  $"HP {heal} 회복" + (cost > 0 ? $" / -{cost}G" : " (무료)");
        return true;
    }

    /// <summary>111 수선공 — 정비의 둘째 부위 상태 회복(체력 회복 없이 약화 · 파괴만 해제).</summary>
    public bool TryRestorePartStateOnly(int partIndex, out string message)
    {
        if (partIndex < 0 || partIndex >= parts.Count)
        {
            message = "부위를 선택하세요.";
            return false;
        }
        RunFlowTestPart part = parts[partIndex];
        if (part.State == RunFlowTestPartState.Normal)
        {
            message = "정상 부위는 정비 상태 회복 대상이 아닙니다.";
            return false;
        }
        part.State = RunFlowTestPartState.Normal;
        part.ClearExactHp();
        message = $"수선공: {part.Name} 상태 회복";
        return true;
    }

    public bool TryBuyMaximumHp(
        RunProgressionState runState,
        RunEconomyService economy,
        int maximumHpAmount,
        out string message)
    {
        message = string.Empty;
        if (runState == null || economy == null || maximumHpAmount <= 0)
        {
            message = "잘못된 요청입니다.";
            return false;
        }

        int hpCost = economy.GetCurrentHpCostForMaximumHp(maximumHpAmount);
        if (hpCost <= 0 || CurrentHp - hpCost < 1)
        {
            message = $"현재 HP가 부족합니다. MaxHP +{maximumHpAmount} 비용 = 현재 HP {hpCost}";
            return false;
        }

        CurrentHp -= hpCost;
        runState.AddMaximumHpBonus(maximumHpAmount);
        message = $"MaxHP +{maximumHpAmount}, 현재 HP -{hpCost}";
        return true;
    }

    public bool TryExchangeCurrentHpForGoldTestOnly(
        RunProgressionState runState,
        RunEconomyService economy,
        int hp,
        out string message)
    {
        message = string.Empty;
        if (runState == null || economy == null || hp <= 0)
        {
            message = "잘못된 요청입니다.";
            return false;
        }

        if (!economy.TryGetCurrentHpToGoldQuote(hp, out int gold))
        {
            message = "현재HP→골드 환율은 0916에서 (미정)입니다. TEST RATE를 먼저 켜세요.";
            return false;
        }

        if (CurrentHp - hp < 1)
        {
            message = "거래 후 HP 1 이상을 남겨야 합니다.";
            return false;
        }

        CurrentHp -= hp;
        runState.AddGold(gold);
        message = $"TEST ONLY: 현재 HP -{hp} → +{gold}G";
        return true;
    }
}

public sealed class RunFlowTestSession : IDisposable
{
    public RunFlowTestPhase Phase { get; private set; } = RunFlowTestPhase.CharacterSelect;
    public RunFlowTestNodeType? ActiveNode { get; private set; }

    public string SelectedCharacterKey { get; private set; } = string.Empty;
    public EmotionType? SelectedEmotion { get; private set; }

    public RunProgressionState Progression { get; } = new();
    public RunEconomySettings EconomySettings { get; } = new();
    public ItemEconomySettings ItemEconomy { get; } = new();
    public RunEconomyService Economy { get; private set; }
    public RunFlowTestAvatarState Avatar { get; private set; }

    public float RewardVariance { get; set; } = 1f;
    public int TestRerollBaseCost { get; set; } = 50;
    public int GoldShopRerollCount { get; private set; }
    public int MockSkillCount { get; private set; }
    public int MockEliteBonusRewardCount { get; private set; }
    public bool RunCompleted { get; private set; }

    // 11-24 스테이지 맵(RunMapGenerator). 현재 위치 = (MapFloor, MapIndex) · 시작 전 MapFloor = −1
    public RunMap Map { get; private set; }
    public int MapFloor { get; private set; } = -1;
    public int MapIndex { get; private set; }
    public int RunSeed { get; set; } = Environment.TickCount;
    public bool AwaitingBossShopChoice { get; private set; }
    public IReadOnlyList<RunMapNode> ReachableMapNodes =>
        RunMapGenerator.Reachable(Map, MapFloor, MapIndex);

    public void GenerateStageMap()
    {
        Map = RunMapGenerator.Generate(Progression.Stage, RunSeed * 31 + Progression.Stage);
        MapFloor = -1; MapIndex = 0; AwaitingBossShopChoice = false;
        var errors = RunMapGenerator.Validate(Map);
        Log($"Stage {Progression.Stage} 맵 생성: 분기 {Map.BranchFloorCount}층 + 상점 + 보스 · 시드 {Map.Seed}" +
            (errors.Count > 0 ? " · ⚠ 규칙 위반 " + string.Join(", ", errors) : ""));
    }

    /// <summary>맵 위에서 갈 수 있는 노드로 이동해 진입한다. 물음표는 들어갈 때 조우 / 골드 50:50(시드).</summary>
    public bool EnterMapNode(RunMapNode node)
    {
        if (Map == null || node == null || !ReachableMapNodes.Contains(node)) return false;
        MapFloor = node.Floor; MapIndex = node.Index;
        switch (node.Type)
        {
            case RunMapNodeType.NormalBattle: EnterNode(RunFlowTestNodeType.NormalBattle); break;
            case RunMapNodeType.EliteBattle: EnterNode(RunFlowTestNodeType.EliteBattle); break;
            case RunMapNodeType.TurnLimitBattle: EnterNode(RunFlowTestNodeType.TurnLimitBattle); break;
            case RunMapNodeType.GoldShop: EnterNode(RunFlowTestNodeType.GoldShop); break;
            case RunMapNodeType.HealthShop: EnterNode(RunFlowTestNodeType.HealthShop); break;
            case RunMapNodeType.Boss: EnterNode(RunFlowTestNodeType.BossBattle); break;
            case RunMapNodeType.Mystery:
                var rng = new System.Random(Map.Seed * 997 + node.Floor * 31 + node.Index);
                bool encounter = rng.Next(2) == 0;
                Log("물음표 → " + (encounter ? "조우(이벤트 미작성)" : "골드 노드"));
                EnterNode(encounter ? RunFlowTestNodeType.Encounter : RunFlowTestNodeType.GoldNode);
                break;
            case RunMapNodeType.BossShop:
                AwaitingBossShopChoice = true;   // 보스 직전 고정 상점 — 골드 / 체력 중 플레이어가 고른다
                Log("보스 직전 고정 상점 — 골드 상점 / 제련소 선택");
                break;
        }
        return true;
    }

    // ---------------- 상점 공통 정비 (13a · 규칙서 16.3) ----------------

    private bool shopMaintenanceUsed;
    private int shopMaintenanceBonusParts;   // 111 수선공 — 정비 뒤 부위 상태 회복을 한 곳 더
    private bool shopFreeRerollAvailable;   // 69 단골 — 상점마다 첫 리롤 무료

    // ---------------- 아이템 런 효과 (첫 묶음 12-16) ----------------

    // 62 두꺼운 가죽 — 얻으면 현재 체력도 +60 · 팔면 최대치가 줄어 현재 체력을 깎는다(12-16 사용자)
    private void OnItemAcquired(RunItemDefinition item)
    {
        if (item != null && item.ItemId == RunItemIds.ThickHide)
            Avatar?.Heal(RunItemRunEffects.ThickHideMaximumHp);
    }

    private void OnItemSold(RunItemDefinition item) => Avatar?.ClampToMaximum();

    /// <summary>전투 승리 직후 아이템 효과 — 63 숨 고르기(회복) · 99 현상금(엘리트 · 보스 골드).</summary>
    public void ApplyVictoryItemEffects(RunFlowTestNodeType node)
    {
        int heal = RunItemRunEffects.VictoryHeal(Progression);
        if (heal > 0)
        {
            Avatar.Heal(heal);
            Log($"숨 고르기: 체력 +{heal}");
        }

        if (node == RunFlowTestNodeType.EliteBattle || node == RunFlowTestNodeType.BossBattle)
        {
            int bounty = RunItemRunEffects.EliteOrBossGoldBonus(Progression);
            if (bounty > 0)
            {
                Progression.AddGold(bounty);
                Log($"현상금: +{bounty}G");
            }
        }
    }

    public static bool IsShopNode(RunFlowTestNodeType? node) =>
        node == RunFlowTestNodeType.GoldShop || node == RunFlowTestNodeType.HealthShop;

    /// <summary>이번 상점 방문의 무료 정비를 아직 안 썼는지.</summary>
    public bool ShopMaintenanceAvailable =>
        IsShopNode(ActiveNode) && (!shopMaintenanceUsed || ShopMaintenanceBonusPartPending);

    /// <summary>정비를 받은 뒤 수선공으로 부위 한 곳을 더 되돌릴 수 있는지(체력 회복 없음).</summary>
    public bool ShopMaintenanceBonusPartPending =>
        IsShopNode(ActiveNode) && shopMaintenanceUsed && shopMaintenanceBonusParts > 0 &&
        Avatar != null && Avatar.HasDamagedPart;

    /// <summary>상점에 들어가면 바로 한 번, 무료 — 부위 1곳 상태 회복 + 최대체력 25%. partIndex &lt; 0 = 체력만.</summary>
    public bool TryShopMaintenance(int partIndex, out string message)
    {
        if (!ShopMaintenanceAvailable)
        {
            message = IsShopNode(ActiveNode) ? "이번 방문의 정비는 이미 받았습니다." : "정비는 상점에서만 받습니다.";
            return false;
        }

        if (shopMaintenanceUsed)
        {
            if (!Avatar.TryRestorePartStateOnly(partIndex, out message))
                return false;
            shopMaintenanceBonusParts--;
            Log(message);
            return true;
        }

        if (!Avatar.TryMaintenanceRestore(Progression, EconomySettings, partIndex, out message))
            return false;

        shopMaintenanceUsed = true;
        Log(message);
        return true;
    }

    /// <summary>
    /// 정비의 스킬 교체 — 장착한 스킬(equipped)을 보유 사본(replacement, level 단계)으로 바꾼다.
    /// 같은 스킬이면 끼운 사본의 단계만 바뀐다. 상점(정비) 안에서만.
    /// </summary>
    public bool TrySwapSkill(SkillDefinition equipped, SkillDefinition replacement, int level, out string message)
    {
        if (!IsShopNode(ActiveNode))
        {
            message = "스킬 교체는 상점의 정비에서만 할 수 있습니다.";
            return false;
        }

        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        if (loadout == null)
        {
            message = "캐릭터 로드아웃을 찾지 못했습니다.";
            return false;
        }

        bool ok = equipped != null
            ? loadout.TryReplaceInMaintenance(equipped, replacement, level, out string reason)
            : loadout.TryEquip(replacement, level, out reason);
        if (!ok)
        {
            message = $"스킬 교체 실패: {reason}";
            return false;
        }

        Progression.PlayerSkillLoadout = loadout.CaptureState();
        message = equipped == null
            ? $"장착: {replacement.SkillName}{LevelSuffix(level)}"
            : $"교체: {equipped.SkillName} → {replacement.SkillName}{LevelSuffix(level)}";
        Log(message);
        return true;
    }

    // ---------------- 제련소 (13c · 규칙서 16.3 — 코드 이름은 옛 HealthShop) ----------------

    private bool smithyFreeCopyUsed;
    private System.Random smithyRandom;
    private readonly SkillDefinition[] smithyShelf = new SkillDefinition[3];   // 평타 · 결투 · 도사림 1칸씩

    public bool InSmithy => ActiveNode == RunFlowTestNodeType.HealthShop;
    public bool SmithyFreeCopyAvailable => InSmithy && !smithyFreeCopyUsed;
    public IReadOnlyList<SkillDefinition> SmithyShelf => smithyShelf;

    /// <summary>제련소에 들어갈 때 — 무료 사본 1회를 되살리고 스킬 매대 3칸을 새로 깐다(리롤 없음).</summary>
    private void OpenSmithy()
    {
        smithyFreeCopyUsed = false;
        smithyRandom ??= new System.Random(Progression.Seed ^ 0x5317);
        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        for (int i = 0; i < smithyShelf.Length; i++)
        {
            smithyShelf[i] = loadout == null
                ? null
                : RunSkillRewardService.PickForLine(loadout, RunSkillRewardService.OfferLines[i], smithyRandom);
        }
    }

    /// <summary>무료 사본 — 방문당 1회, 가진 카드 하나의 기본 사본 1장.</summary>
    public bool TrySmithyFreeCopy(SkillDefinition skill, out string message)
    {
        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        if (!SmithyFreeCopyAvailable || loadout == null)
        {
            message = InSmithy ? "이번 방문의 무료 사본은 이미 받았습니다." : "제련소에서만 받을 수 있습니다.";
            return false;
        }
        if (!loadout.Owns(skill))
        {
            message = "가진 카드만 무료 사본을 받을 수 있습니다.";
            return false;
        }
        if (!loadout.TryAcquire(skill, 0, out string reason))
        {
            message = "무료 사본 실패: " + reason;
            return false;
        }

        smithyFreeCopyUsed = true;
        return CommitSmithy($"무료 사본: {skill.SkillName} 기본 +1 (보유 {DescribeCopies(skill)})", out message);
    }

    /// <summary>스킬 강화 — 같은 카드 · 같은 단계 2장 → 한 단계 위, 합칠 때마다 골드(평타 50 · 도사림 100 · 결투 125).</summary>
    public bool TrySmithyMerge(SkillDefinition skill, int level, out string message)
    {
        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        if (!InSmithy || loadout == null)
        {
            message = "강화는 제련소에서만 합니다.";
            return false;
        }
        int cost = SkillUpgradeService.GetMergeCost(skill.ActionType);
        if (!SkillUpgradeService.TryMergeSkill(Progression, loadout, skill, level, out string reason))
        {
            message = $"강화 실패: {skill.SkillName}{LevelSuffix(level)} — {reason}";
            return false;
        }

        int upgradeHeal = RunItemRunEffects.SkillUpgradeHeal(Progression);   // 153 노련한 손 — 강화 1회마다
        if (upgradeHeal > 0)
        {
            Avatar.Heal(upgradeHeal);
            Log($"노련한 손: 체력 +{upgradeHeal}");
        }

        return CommitSmithy(
            $"강화: {skill.SkillName}{LevelSuffix(level)} 2장 → {skill.SkillName}{LevelSuffix(level + 1)} / -{cost}G (보유 {DescribeCopies(skill)})",
            out message);
    }

    /// <summary>스킬 교환 — 같은 라인 기본 사본 2장 → 그 라인에서 원하는 스킬의 기본 사본 1장.</summary>
    public bool TrySmithyExchange(SkillDefinition first, SkillDefinition second, SkillDefinition result, out string message)
    {
        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        if (!InSmithy || loadout == null)
        {
            message = "교환은 제련소에서만 합니다.";
            return false;
        }
        if (!loadout.TryExchange(first, second, result, out string reason))
        {
            message = "교환 실패: " + reason;
            return false;
        }

        return CommitSmithy(
            $"교환: {first.SkillName} + {second.SkillName} → {result.SkillName} 기본 1장" +
            (loadout.IsEquipped(result) ? " (장착 중)" : string.Empty),
            out message);
    }

    /// <summary>스킬 매대 구매 — 산 칸은 같은 라인의 다른 카드로 바로 채운다(후보가 없으면 빈 칸).</summary>
    public bool TryBuySmithySkill(int slot, out string message)
    {
        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        if (!InSmithy || loadout == null || slot < 0 || slot >= smithyShelf.Length || smithyShelf[slot] == null)
        {
            message = "살 수 있는 칸이 아닙니다.";
            return false;
        }

        SkillDefinition skill = smithyShelf[slot];
        int price = RunItemRunEffects.ApplyCost(
            RunSkillRewardService.GetShopPrice(skill.ActionType),
            RunItemRunEffects.OtherGoldCostMultiplier(Progression));   // 164 VIP
        if (!Progression.TrySpendGold(price))
        {
            message = $"골드 부족: {skill.SkillName} {price}G";
            return false;
        }
        if (!loadout.TryAcquire(skill, 0, out string reason))
        {
            Progression.AddGold(price);
            message = "구매 실패: " + reason;
            return false;
        }

        smithyShelf[slot] = RunSkillRewardService.PickForLine(
            loadout, RunSkillRewardService.OfferLines[slot], smithyRandom, exclude: skill);
        return CommitSmithy(
            $"스킬 매대 구매: {skill.SkillName} -{price}G → " +
            (smithyShelf[slot] != null ? $"새 상품 {smithyShelf[slot].SkillName}" : "채울 카드 없음"),
            out message);
    }

    private bool CommitSmithy(string text, out string message)
    {
        Progression.PlayerSkillLoadout = SkillLoadout.CaptureState();
        message = text;
        Log(message);
        return true;
    }

    public static string LevelSuffix(int level) => level switch
    {
        1 => " +",
        2 => " ++",
        _ => string.Empty
    };

    public void ChooseBossShop(bool goldShop)
    {
        if (!AwaitingBossShopChoice) return;
        AwaitingBossShopChoice = false;
        EnterNode(goldShop ? RunFlowTestNodeType.GoldShop : RunFlowTestNodeType.HealthShop);
    }

    public IReadOnlyList<RunItemDefinition> CurrentShopOffer => currentShopOffer;
    // 11-24 증강 상점 — 아이템 상점과 별도 페이지 · 리롤 독립
    public RunAugmentShop AugmentShop { get; private set; }

    // 11-24 턴제한 전투 보상 — 런 증강 3택 1(시트 풀 · 티어 확률 스테이지별 — 규칙서 16.4 · 일회성 포함)
    private readonly List<RunAugmentDefinition> pendingAugmentOffer = new();
    private RunAugmentOfferService augmentOffers;
    public IReadOnlyList<RunAugmentDefinition> PendingAugmentOffer => pendingAugmentOffer;

    public void PrepareTurnLimitAugmentOffer()
    {
        augmentOffers ??= new RunAugmentOfferService(Progression.Seed ^ 0x5A17);
        pendingAugmentOffer.Clear();
        pendingAugmentOffer.AddRange(augmentOffers.CreateTurnLimitOffer(Progression.Stage, 3));
        Log($"턴제한 보상: 증강 3택 1 — {string.Join(" / ", pendingAugmentOffer.ConvertAll(a => $"[{a.Tier}]{a.DisplayName}"))}");
    }

    public bool TryPickAugment(int index, out string message)
    {
        message = string.Empty;
        if (index < 0 || index >= pendingAugmentOffer.Count) { message = "잘못된 증강 선택입니다."; return false; }
        RunAugmentDefinition aug = pendingAugmentOffer[index];
        if (aug.IsOneShot)
        {
            switch (aug.Effect)
            {
                case RunAugmentEffect.GoldInstant:
                    Progression.AddGold(aug.Value);
                    message = $"일회성 증강 [{aug.DisplayName}]: +{aug.Value}G";
                    break;
                case RunAugmentEffect.HealPercent:
                    int heal = Avatar.HealPercent(aug.Value);
                    message = $"일회성 증강 [{aug.DisplayName}]: 전체 HP +{heal} · 모든 부위 최대 HP의 {aug.Value}% 회복(파괴 부위 제외)";
                    break;
                case RunAugmentEffect.RandomPick:
                    augmentOffers ??= new RunAugmentOfferService(Progression.Seed ^ 0x5A17);
                    var got = augmentOffers.ResolveRandomPick(aug);
                    foreach (var g in got) Progression.Augments.Add(g);
                    message = $"일회성 증강 [{aug.DisplayName}]: " + string.Join(", ", got.ConvertAll(g => $"[{g.Tier}]{g.DisplayName}"));
                    break;
            }
        }
        else
        {
            Progression.Augments.Add(aug);
            message = $"증강 획득: [{aug.Tier}] {aug.DisplayName} ({aug.Description})";
        }
        pendingAugmentOffer.Clear();
        Log(message);
        BackToNodeMap();
        return true;
    }
    // ---------------- 전투 보상 스킬 3택 1 (13b · 규칙서 16.3) ----------------

    private CharacterSkillLoadoutRuntime skillLoadout;
    private System.Random skillRewardRandom;
    private readonly List<SkillDefinition> pendingSkillOffer = new();
    public IReadOnlyList<SkillDefinition> PendingSkillOffer => pendingSkillOffer;

    /// <summary>
    /// 런의 스킬 보유 풀. 선택한 캐릭터 prefab의 로드아웃 에셋 위에 Progression.PlayerSkillLoadout을 얹는다.
    /// 처음 열 때(런 상태 없음) 에셋 시작 로드아웃을 런 상태로 담는다. 캐릭터를 못 찾으면 null.
    /// </summary>
    public CharacterSkillLoadoutRuntime SkillLoadout
    {
        get
        {
            if (skillLoadout != null || string.IsNullOrWhiteSpace(SelectedCharacterKey))
                return skillLoadout;

            CharacterCombatLoadout source = RunFlowLiveContentRegistry.Load()
                ?.ResolvePlayerPrefab(SelectedCharacterKey)
                ?.CombatLoadoutSource;
            if (source == null)
                return null;

            CharacterSkillLoadoutRuntime runtime = new(null, source);
            if (Progression.PlayerSkillLoadout != null &&
                !runtime.TryRestoreState(Progression.PlayerSkillLoadout, out string reason))
            {
                Log("스킬 보유 풀 복원 실패 — 시작 로드아웃으로 다시 시작: " + reason);
                Progression.PlayerSkillLoadout = null;
                runtime = new CharacterSkillLoadoutRuntime(null, source);
            }

            Progression.PlayerSkillLoadout ??= runtime.CaptureState();
            skillLoadout = runtime;
            return skillLoadout;
        }
    }

    /// <summary>전투 승리 뒤 스킬 3택 1을 만든다. 낼 카드가 없으면 false(보상 없이 넘어간다).</summary>
    public bool PrepareSkillRewardOffer()
    {
        pendingSkillOffer.Clear();
        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        if (loadout == null)
        {
            Log("스킬 보상 3택 1 생략 — 캐릭터 로드아웃을 찾지 못했습니다(Registry prefab 확인).");
            return false;
        }

        skillRewardRandom ??= new System.Random(Progression.Seed ^ 0x51C1);
        pendingSkillOffer.AddRange(RunSkillRewardService.CreateOffer(
            loadout, skillRewardRandom, RunItemRunEffects.SkillRewardExtraLines(Progression)));   // 70 보상 확장 — 4택 1
        if (pendingSkillOffer.Count == 0)
        {
            Log("스킬 보상 3택 1 — 후보 없음");
            return false;
        }

        Log("스킬 보상 3택 1: " + string.Join(" / ",
            pendingSkillOffer.ConvertAll(d => $"[{GetLineName(d.ActionType)}] {d.SkillName}")));
        return true;
    }

    public bool TryPickSkillReward(int index, out string message)
    {
        if (index < 0 || index >= pendingSkillOffer.Count)
        {
            message = "잘못된 스킬 선택입니다.";
            return false;
        }

        SkillDefinition picked = pendingSkillOffer[index];
        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        if (!RunSkillRewardService.TryGrant(loadout, picked, out string reason))
        {
            message = $"스킬 획득 실패: {picked.SkillName} — {reason}";
            Log(message);
            return false;
        }

        Progression.PlayerSkillLoadout = loadout.CaptureState();
        message = $"스킬 보상: [{GetLineName(picked.ActionType)}] {picked.SkillName} 기본 사본 +1 " +
                  $"(보유 {DescribeCopies(picked)})";
        Log(message);
        FinishSkillReward();
        return true;
    }

    public void SkipSkillReward()
    {
        if (pendingSkillOffer.Count == 0)
            return;
        Log("스킬 보상 3택 1 건너뜀");
        FinishSkillReward();
    }

    /// <summary>그 스킬의 사본 표기 — 예 「기본 2 · + 1」. 없으면 「없음」.</summary>
    public string DescribeCopies(SkillDefinition definition)
    {
        CharacterSkillLoadoutRuntime loadout = SkillLoadout;
        if (loadout == null || definition == null)
            return "없음";

        List<string> parts = new();
        string[] labels = { "기본", "+", "++" };
        for (int level = 0; level <= CharacterSkillLoadoutRuntime.MaxSkillLevel; level++)
        {
            int count = loadout.GetCopyCount(definition, level);
            if (count > 0)
                parts.Add($"{labels[level]} {count}");
        }
        string text = parts.Count > 0 ? string.Join(" · ", parts) : "없음";
        return loadout.IsEquipped(definition) ? text + " · 장착 중" : text;
    }

    public static string GetLineName(ActionType type) => type switch
    {
        ActionType.NormalAttack => "평타",
        ActionType.Duel => "결투",
        ActionType.Preparation => "도사림",
        ActionType.Prestige => "위세",
        _ => type.ToString()
    };

    /// <summary>
    /// 스킬 보상이 끝난 뒤 — 일반 · 엘리트는 맵으로, 턴제한은 증강 3택 1이 남아 있으면 머문다,
    /// 보스는 직업 아이템 3택 1(스테이지 클리어)이 남아 있으니 머문다.
    /// </summary>
    private void FinishSkillReward()
    {
        pendingSkillOffer.Clear();
        if (ActiveNode == RunFlowTestNodeType.BossBattle)
            return;
        if (ActiveNode == RunFlowTestNodeType.TurnLimitBattle && pendingAugmentOffer.Count > 0)
            return;
        BackToNodeMap();
    }

    public IReadOnlyList<RunItemDefinition> CurrentBossOffer => currentBossOffer;
    // 보스 보상 3택 1을 만들었는데 풀이 비었다(직업 아이템이 아직 구현 안 됨) — 아이템 없이 스테이지를 넘긴다.
    public bool BossOfferPreparedEmpty { get; private set; }
    public IReadOnlyList<string> History => history;

    private readonly List<RunItemDefinition> transientItems = new();
    private readonly List<RunItemDefinition> currentShopOffer = new();
    private readonly List<RunItemDefinition> currentBossOffer = new();
    private readonly List<string> history = new();

    private RunItemCatalog transientCatalog;
    private RunItemOfferService itemOfferService;

    public RunFlowTestSession()
    {
        EconomySettings.Normalize();
        Economy = new RunEconomyService(EconomySettings);
        Avatar = new RunFlowTestAvatarState(Progression);
        Progression.Inventory.Acquired += OnItemAcquired;
        Progression.Inventory.Sold += OnItemSold;
        BuildTransientItemCatalog();
        ResetAll();
    }

    public void Dispose()
    {
        for (int i = 0; i < transientItems.Count; i++)
        {
            if (transientItems[i] != null)
                UnityEngine.Object.Destroy(transientItems[i]);
        }

        if (transientCatalog != null)
            UnityEngine.Object.Destroy(transientCatalog);

    }

    public void ResetAll()
    {
        Progression.Reset(0, 1);
        Avatar.Reset();
        SelectedCharacterKey = string.Empty;
        SelectedEmotion = null;
        RewardVariance = 1f;
        TestRerollBaseCost = 50;
        GoldShopRerollCount = 0;
        MockSkillCount = 0;
        MockEliteBonusRewardCount = 0;
        RunCompleted = false;
        Map = null; MapFloor = -1; MapIndex = 0; AwaitingBossShopChoice = false;
        ActiveNode = null;
        currentShopOffer.Clear();
        AugmentShop = null;
        pendingAugmentOffer.Clear();
        augmentOffers = null;
        skillLoadout = null;
        skillRewardRandom = null;
        pendingSkillOffer.Clear();
        smithyRandom = null;
        Array.Clear(smithyShelf, 0, smithyShelf.Length);
        currentBossOffer.Clear();
        BossOfferPreparedEmpty = false;
        history.Clear();
        Phase = RunFlowTestPhase.CharacterSelect;
        EconomySettings.HasCurrentHpToGoldRate = false;
        EconomySettings.CurrentHpToGoldRate = 0f;
        EconomySettings.Normalize();
        Log("새 테스트 런 시작: Stage 1 / Gold 0 / HP Full");
    }

    public void SelectCharacter(string characterKey)
    {
        if (string.IsNullOrWhiteSpace(characterKey))
            return;

        SelectedCharacterKey = characterKey.Trim();
        // 캐릭터가 바뀌면 보유 풀도 그 캐릭터 시작 로드아웃부터 다시 만든다.
        skillLoadout = null;
        Progression.PlayerSkillLoadout = null;
        pendingSkillOffer.Clear();
        Phase = RunFlowTestPhase.EmotionSelect;
        Log($"캐릭터 선택: {SelectedCharacterKey}");
    }

    public void SelectEmotion(EmotionType emotion)
    {
        SelectedEmotion = emotion;
        Phase = RunFlowTestPhase.NodeMap;
        Log($"감정 선택: {GetEmotionDisplayName(emotion)}");
        GenerateStageMap();
    }

    public void SetStage(int stage)
    {
        Progression.SetStage(Mathf.Clamp(stage, 1, 3));
        Log($"DEBUG Stage 변경: {Progression.Stage}");
    }

    public void EnterNode(RunFlowTestNodeType node)
    {
        ActiveNode = node;
        Phase = RunFlowTestPhase.NodeDetail;
        Log($"노드 진입: {GetNodeDisplayName(node)}");

        if (IsShopNode(node))
        {
            shopMaintenanceUsed = false;   // 상점마다 들어가면 무료 정비 1회
            shopMaintenanceBonusParts = RunItemRunEffects.MaintenanceExtraParts(Progression);   // 111 수선공
            int interest = RunItemRunEffects.ShopEntryInterest(Progression);   // 103 이자 — 골드 상점 · 제련소 둘 다
            if (interest > 0)
            {
                Progression.AddGold(interest);
                Log($"이자: +{interest}G");
            }
        }
        if (node == RunFlowTestNodeType.GoldShop)
            shopFreeRerollAvailable = RunItemRunEffects.HasFreeFirstReroll(Progression);
        if (node == RunFlowTestNodeType.HealthShop)
            OpenSmithy();                  // 제련소 — 무료 사본 1회 · 스킬 매대 3칸

        if (node == RunFlowTestNodeType.GoldShop)
        {
            RefreshGoldShopOffer();
            if (AugmentShop == null) AugmentShop = new RunAugmentShop(Progression.Seed);
            else AugmentShop.Open();
        }
        else if (node == RunFlowTestNodeType.BossBattle)
            currentBossOffer.Clear();
    }

    public void BackToNodeMap()
    {
        if (pendingSkillOffer.Count > 0)
        {
            Log("스킬 보상 3택 1 건너뜀(노드를 떠남)");
            pendingSkillOffer.Clear();
        }
        ActiveNode = null;
        Phase = RunCompleted ? RunFlowTestPhase.RunComplete : RunFlowTestPhase.NodeMap;
    }

    public int GrantBattleReward(RunFlowTestNodeType node)
    {
        RunNodeRewardKind rewardKind = node switch
        {
            RunFlowTestNodeType.NormalBattle => RunNodeRewardKind.NormalBattle,
            RunFlowTestNodeType.EliteBattle => RunNodeRewardKind.EliteBattle,
            RunFlowTestNodeType.TurnLimitBattle => RunNodeRewardKind.TurnLimitBattle,
            _ => RunNodeRewardKind.NormalBattle
        };

        int amount = Economy.GrantNodeGold(Progression, rewardKind, RewardVariance);
        Log($"{GetNodeDisplayName(node)} 승리 보상: +{amount}G");
        return amount;
    }

    public int ResolveGoldNode()
    {
        int amount = Economy.GrantNodeGold(Progression, RunNodeRewardKind.GoldNode, RewardVariance);
        Log($"골드 노드 해결: +{amount}G");
        BackToNodeMap();
        return amount;
    }

    public RunItemDefinition GrantEliteMockItem()
    {
        List<RunItemDefinition> offer = itemOfferService.CreateOffer(
            RunItemOfferSource.EliteRandom,
            Progression.Inventory,
            SelectedCharacterKey,
            1);

        if (offer.Count <= 0 || offer[0] == null)
        {
            Log("엘리트 아이템 지급 실패: 풀에 구현된 아이템 없음");
            return null;
        }

        RunItemDefinition item = offer[0];
        if (!Progression.Inventory.Acquire(item))
            return null;

        MockEliteBonusRewardCount++;
        Log($"엘리트 추가 보상(아이템): {item.DisplayName}");
        return item;
    }

    public void ResolveEncounterMockSkill()
    {
        MockSkillCount++;
        Log("조우 노드: Mock Skill 1개 획득. 실제 조우 콘텐츠/풀은 아직 미정·Phase E 이후 연결 대상.");
        BackToNodeMap();
    }

    public void ResolveEncounterNoReward()
    {
        Log("조우 노드: 테스트용 무보상 종료. 현재 0916 MD에는 조우 세부 보상표가 없음.");
        BackToNodeMap();
    }

    public void RouteMysteryTo(RunFlowTestNodeType target)
    {
        if (target != RunFlowTestNodeType.GoldNode && target != RunFlowTestNodeType.Encounter)
            return;

        Log($"Legacy 물음표 Router → {GetNodeDisplayName(target)}");
        EnterNode(target);
    }

    public void RefreshGoldShopOffer()
    {
        currentShopOffer.Clear();
        int count = ItemEconomy.RollShopSlotCount() + RunItemRunEffects.ShopSlotBonus(Progression);   // 104 매대 확장
        List<RunItemDefinition> offer = itemOfferService.CreateOffer(
            RunItemOfferSource.Shop,
            Progression.Inventory,
            SelectedCharacterKey,
            count);

        currentShopOffer.AddRange(offer);
        Log($"골드 상점 매대 생성: {currentShopOffer.Count}칸 (0916: 5~6칸)");
    }

    public bool TryBuyShopItem(int index, out string message)
    {
        message = string.Empty;
        if (index < 0 || index >= currentShopOffer.Count)
        {
            message = "잘못된 상점 슬롯입니다.";
            return false;
        }

        RunItemDefinition item = currentShopOffer[index];
        int paidPrice = RunEconomyService.GetItemPrice(Progression, item, ItemEconomy);
        int refund = RunItemRunEffects.PurchaseRefund(Progression);
        if (!Economy.TryBuyItem(Progression, item, ItemEconomy))
        {
            message = $"구매 실패: {item?.DisplayName ?? "<null>"} / 골드 또는 상태 확인";
            return false;
        }

        currentShopOffer.RemoveAt(index);

        // 16.3 — 산 칸은 바로 새 아이템으로 채운다(매대에 이미 있는 아이템은 빼고, 후보가 없으면 빈 칸)
        RunItemDefinition refill = itemOfferService
            .CreateOffer(RunItemOfferSource.Shop, Progression.Inventory, SelectedCharacterKey, int.MaxValue)
            .FirstOrDefault(candidate => candidate != null && candidate != item && !currentShopOffer.Contains(candidate));
        if (refill != null)
            currentShopOffer.Insert(index, refill);

        message = $"구매 완료: {item.DisplayName} ({paidPrice}G{(refund > 0 ? $" · 상인의 덤 +{refund}G" : string.Empty)})" +
                  (refill != null ? $" → 새 상품 {refill.DisplayName}" : " → 채울 상품 없음");
        Log(message);
        return true;
    }

    public bool TrySellOwnedItem(int index, out string message)
    {
        message = string.Empty;
        IReadOnlyList<RunItemDefinition> owned = Progression.Inventory.Owned;
        if (index < 0 || index >= owned.Count)
        {
            message = "잘못된 보유 아이템 인덱스입니다.";
            return false;
        }

        RunItemDefinition item = owned[index];
        int sellPrice = RunEconomyService.GetSellPrice(Progression, item, ItemEconomy);
        if (!Economy.TrySellItem(Progression, item, ItemEconomy))
        {
            message = "판매 실패";
            return false;
        }

        message = $"판매 완료: {item.DisplayName} +{sellPrice}G (획득 이력은 유지)";
        Log(message);
        return true;
    }

    public bool TryRerollGoldShop(out string message)
    {
        message = string.Empty;
        if (shopFreeRerollAvailable && ActiveNode == RunFlowTestNodeType.GoldShop)
        {
            // 69 단골 — 공짜 리롤은 1.5배 누적에 넣지 않는다(12-16 사용자)
            shopFreeRerollAvailable = false;
            RefreshGoldShopOffer();
            message = "리롤 완료: 단골 — 무료";
            Log(message);
            return true;
        }

        if (!Economy.TryPayGoldShopReroll(
                Progression,
                Mathf.Max(0, TestRerollBaseCost),
                GoldShopRerollCount,
                out int paid,
                ItemEconomy))
        {
            message = "리롤 결제 실패: 골드 부족";
            return false;
        }

        GoldShopRerollCount++;
        RefreshGoldShopOffer();
        message = $"리롤 완료: -{paid}G / 다음 누적 x{Mathf.Pow(ItemEconomy.RerollCostMultiplier, GoldShopRerollCount):0.##}";
        Log(message);
        return true;
    }

    public int GetNextRerollCost()
    {
        if (shopFreeRerollAvailable && ActiveNode == RunFlowTestNodeType.GoldShop)
            return 0;
        float multiplier = Mathf.Pow(ItemEconomy.RerollCostMultiplier, GoldShopRerollCount);
        return RunItemRunEffects.ApplyCost(
            Mathf.FloorToInt(Mathf.Max(0, TestRerollBaseCost) * multiplier),
            RunItemRunEffects.ItemRerollMultiplier(Progression));
    }

    public void EnableTestOnlyCurrentHpGoldRate(bool enabled)
    {
        EconomySettings.HasCurrentHpToGoldRate = enabled;
        EconomySettings.CurrentHpToGoldRate = enabled ? 2.5f : 0f;
        EconomySettings.Normalize();
        Log(enabled
            ? "TEST ONLY: (미정) 현재HP→Gold 환율을 2.5로 임시 활성화"
            : "현재HP→Gold 테스트 환율 비활성화 (canonical Unset)");
    }

    private bool bossOfferRerollUsed;   // 108 다시 보기 — 보스마다 1회

    /// <summary>108 다시 보기 — 보스 직업 아이템 3택 1 화면에서 다시 뽑기를 쓸 수 있는지.</summary>
    public bool BossClassRerollAvailable =>
        !bossOfferRerollUsed && currentBossOffer.Count > 0 && RunItemRunEffects.HasBossOfferReroll(Progression);

    /// <summary>108 다시 보기 — 3종을 전부 새로 뽑는다(보스마다 1회).</summary>
    public bool TryRerollBossClassOffer(out string message)
    {
        if (!BossClassRerollAvailable)
        {
            message = "다시 보기를 쓸 수 없습니다.";
            return false;
        }
        bossOfferRerollUsed = true;
        currentBossOffer.Clear();
        currentBossOffer.AddRange(itemOfferService.CreateOffer(
            RunItemOfferSource.BossClassChoice, Progression.Inventory, SelectedCharacterKey, 3));
        message = $"다시 보기: 보스 직업 아이템 {currentBossOffer.Count}개 새로 뽑음";
        Log(message);
        return true;
    }

    public void PrepareBossClassOffer()
    {
        currentBossOffer.Clear();
        bossOfferRerollUsed = false;
        if (Progression.Stage >= 3)
        {
            Log("Stage 3 보스: 구 맵 기획 기준 최종 보스 테스트. 0916 §16.2의 직업 아이템 3택은 Stage 1·2에만 적용.");
            return;
        }

        List<RunItemDefinition> offer = itemOfferService.CreateOffer(
            RunItemOfferSource.BossClassChoice,
            Progression.Inventory,
            SelectedCharacterKey,
            3);
        currentBossOffer.AddRange(offer);
        BossOfferPreparedEmpty = currentBossOffer.Count == 0;
        Log($"보스 직업 아이템 3택 생성: {currentBossOffer.Count}개" +
            (BossOfferPreparedEmpty ? " — 구현된 직업 아이템 없음, 아이템 없이 클리어" : string.Empty));
    }

    public bool ChooseBossClassItemAndCompleteStage(int index, out string message)
    {
        message = string.Empty;
        if (Progression.Stage >= 3)
        {
            message = "Stage 3에서는 이 선택을 사용하지 않습니다.";
            return false;
        }

        if (index < 0 || index >= currentBossOffer.Count)
        {
            message = "보스 직업 아이템을 선택하세요.";
            return false;
        }

        RunItemDefinition item = currentBossOffer[index];
        if (!Progression.Inventory.Acquire(item))
        {
            message = "아이템 획득 실패";
            return false;
        }

        int clearedStage = Progression.Stage;
        Avatar.FullHeal();
        Progression.AdvanceStage();
        GenerateStageMap();
        currentBossOffer.Clear();
        BossOfferPreparedEmpty = false;
        ActiveNode = null;
        Phase = RunFlowTestPhase.NodeMap;
        message = $"Stage {clearedStage} 클리어: {item.DisplayName} 획득 + HP 전회복 → Stage {Progression.Stage}";
        Log(message);
        return true;
    }

    public bool CompleteBossStageWithoutClassItem(out string message)
    {
        message = string.Empty;
        if (Progression.Stage >= 3 || !BossOfferPreparedEmpty)
            return false;

        int clearedStage = Progression.Stage;
        Avatar.FullHeal();
        Progression.AdvanceStage();
        GenerateStageMap();
        currentBossOffer.Clear();
        BossOfferPreparedEmpty = false;
        ActiveNode = null;
        Phase = RunFlowTestPhase.NodeMap;
        message = $"Stage {clearedStage} 클리어: 직업 아이템 없음(미구현) + HP 전회복 → Stage {Progression.Stage}";
        Log(message);
        return true;
    }

    public void CompleteStageThreeRun()
    {
        Avatar.FullHeal();
        RunCompleted = true;
        ActiveNode = null;
        Phase = RunFlowTestPhase.RunComplete;
        Log("Stage 3 보스 클리어: 테스트 런 완료 (구 맵 기획의 3스테이지 구조를 테스트 shell에만 사용)");
    }


    public List<string> RunSelfTest()
    {
        List<string> results = new();
        RunEconomySettings s = new();
        RunEconomyService e = new(s);

        Check(results, e.GetStageBaseGold(1) == 75, "Stage1 n = 75");
        Check(results, e.GetStageBaseGold(2) == 100, "Stage2 n = 100");
        Check(results, e.GetStageBaseGold(3) == 125, "Stage3 n = 125");
        Check(results, e.CalculateNodeGold(1, RunNodeRewardKind.NormalBattle, 1f) == 75, "일반전투 = n");
        Check(results, e.CalculateNodeGold(1, RunNodeRewardKind.EliteBattle, 1f) == 112, "엘리트 = floor(1.5n)");
        Check(results, e.CalculateNodeGold(1, RunNodeRewardKind.TurnLimitBattle, 1f) == 112, "턴제한 = floor(1.5n)");
        Check(results, e.CalculateNodeGold(1, RunNodeRewardKind.GoldNode, 1f) == 187, "골드 노드 = floor(2.5n)");
        Check(results, s.MaintenanceCost == 0, "정비 무료(상점 입장 시 1회)");
        Check(results, Mathf.Approximately(s.MaintenanceHealMaxHpRatio, 0.25f), "정비 최대HP 25% 회복");
        Check(results, !s.HasCurrentHpToGoldRate, "현재HP→Gold 환율 기본 Unset");
        Check(results, s.CurrentHpCostPerMaximumHp == 3, "MaxHP +1 = CurrentHP 3");
        Check(results, ItemEconomy.ShopSlotMinimum == 5 && ItemEconomy.ShopSlotMaximum == 6, "골드 상점 5~6칸");
        Check(results, Mathf.Approximately(ItemEconomy.RerollCostMultiplier, 1.5f), "리롤 누적 x1.5");
        Check(results, ItemEconomy.GetPrice(RunItemTier.Tier1) == 400 && ItemEconomy.GetPrice(RunItemTier.Class) == 900, "아이템 가격표 연결");
        Check(results, Enum.GetValues(typeof(RunFlowTestNodeType)).Length == 10, "테스트 노드 타입 10종 접근 가능");
        return results;
    }

    public static string GetNodeDisplayName(RunFlowTestNodeType node) => node switch
    {
        RunFlowTestNodeType.NormalBattle => "일반 전투",
        RunFlowTestNodeType.EliteBattle => "엘리트 전투",
        RunFlowTestNodeType.TurnLimitBattle => "턴제한 전투",
        RunFlowTestNodeType.GoldNode => "골드 노드",
        RunFlowTestNodeType.Encounter => "조우 노드",
        RunFlowTestNodeType.MysteryLegacyRouter => "물음표 (Legacy Router)",
        RunFlowTestNodeType.GoldShop => "골드 상점",
        RunFlowTestNodeType.HealthShop => "제련소",
        RunFlowTestNodeType.Maintenance => "정비",
        RunFlowTestNodeType.BossBattle => "보스 전투",
        _ => node.ToString()
    };

    public static string GetEmotionDisplayName(EmotionType emotion) => emotion switch
    {
        EmotionType.Awe => "경외",
        EmotionType.Faith => "신의",
        EmotionType.Admiration => "동경",
        EmotionType.Impression => "감복",
        EmotionType.Compassion => "연민",
        EmotionType.Longing => "그리움",
        EmotionType.Detachment => "초연",
        _ => emotion.ToString()
    };

    public void Log(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        history.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
        while (history.Count > 80)
            history.RemoveAt(0);
    }


    // 12-16 S5 — Mock 아이템 대신 규칙서 16장 160종 카탈로그. 효과가 구현된 아이템만 매대 · 보상 · 합성 풀에 나온다(사용자).
    private void BuildTransientItemCatalog()
    {
        transientCatalog = CanonicalRunItemCatalog.CreateRuntimeCatalog(true, transientItems);
        itemOfferService = new RunItemOfferService(transientCatalog, ItemEconomy);
    }

    private static void Check(List<string> destination, bool passed, string label)
    {
        destination.Add($"{(passed ? "PASS" : "FAIL")} | {label}");
    }
}
