using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class SkillUpgradeEffectPayload
{
    [Tooltip("SkillEffectEntry.UpgradeKey와 매칭되는 안정 키. 비어 있으면 적용되지 않습니다.")]
    public string TargetEffectKey;

    [Header("Status")]
    public bool OverrideStack;
    [Min(1)] public int Stack = 1;
    public bool OverrideDuration;
    [Min(1)] public int Duration = 1;

    [Header("Numeric")]
    public bool OverrideAmount;
    public int Amount;
    public bool OverrideMinimum;
    public int Minimum;
    public bool OverrideMaximum;
    public int Maximum;
    public bool OverrideFlatValue;
    public int FlatValue;
    public bool OverrideMultiplier;
    public float Multiplier = 1f;

    [Header("Optional Contract")]
    public bool OverrideResourceKey;
    public string ResourceKey = string.Empty;
    public bool OverrideForceCharacterStatus;
    public bool ForceCharacterStatus;
    public bool OverrideGiveToSelectedTarget;
    public bool GiveToSelectedTarget;
}

[Serializable]
public sealed class SkillUpgradeStep
{
    [TextArea(1, 4)] public string DesignNote;

    [Header("Cost — 0 means Unset")]
    [Min(0)] public int CostOverride;

    [Header("Power")]
    public int BasePowerDelta;
    public int AllRollMinPowerDelta;
    public int AllRollMaxPowerDelta;
    public List<int> PerRollPowerDelta = new();

    [Header("Resource Cost")]
    public int EnergyCostDelta;
    public int PrestigeCostDelta;
    public int CustomResourceCostDelta;

    [Header("Effect Payload")]
    [Tooltip(
        "C-37: 상태량/자원량/잔효과/도사림 핵심값/위세 규모를 " +
        "SkillEffectEntry.UpgradeKey 단위로 정확히 덮어씁니다.")]
    public List<SkillUpgradeEffectPayload> EffectPayloads = new();
}

/// <summary>
/// 장착 중인 스킬이 어느 단계 사본인지 알려 주는 쪽(12-01 사본 모델 — <see cref="CharacterSkillLoadoutRuntime"/>).
/// 같은 스킬은 1장만 장착되므로 스킬 키마다 답이 하나다. 장착 중이 아니면 false.
/// </summary>
public interface ISkillEquippedLevelSource
{
    bool TryGetEquippedLevel(string uniqueKey, out int level);
}

/// <summary>
/// 전투가 「이 스킬의 강화 단계」를 묻는 창구. 12-01부터 단계의 정본은 보유 풀의 사본이다 —
/// <see cref="EquippedSource"/>(플레이어 로드아웃)가 묶여 있으면 장착 중인 스킬은 그 사본의 단계를 답한다.
/// 묶이지 않은 스킬(적 · 검증 하네스)은 <see cref="TrySetLevel"/>로 직접 정한 값을 답한다.
/// </summary>
public sealed class SkillUpgradeState
{
    private readonly Dictionary<string, int> levels =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>플레이어의 장착 사본 단계. 전투가 시작될 때 묶는다(없으면 null).</summary>
    public ISkillEquippedLevelSource EquippedSource { get; set; }

    private int Resolve(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return 0;
        if (EquippedSource != null &&
            EquippedSource.TryGetEquippedLevel(key, out int equippedLevel))
            return equippedLevel;
        return levels.TryGetValue(key, out int level) ? level : 0;
    }

    public int GetLevel(SkillDefinition definition)
    {
        if (definition == null)
            return 0;

        return Resolve(SkillIdentityContract.UniqueKey(definition));
    }

    // Native AbilityDefinition uses the stable key directly. The legacy
    // SkillDefinition overload remains only for compatibility with old callers.
    public int GetLevel(string stableDefinitionId)
    {
        return Resolve(stableDefinitionId);
    }

    // Use when a native command only carries stable ID + source asset GUID.
    // A collision SkillId alone cannot identify an upgrade profile safely.
    public int GetLevel(string stableDefinitionId,string assetGuid)
    {
        if(string.IsNullOrWhiteSpace(stableDefinitionId))return 0;
        if(!SkillIdentityContract.IsDuplicateId(stableDefinitionId))
            return GetLevel(stableDefinitionId);
        if(string.IsNullOrWhiteSpace(assetGuid))return 0;
        return Resolve("guid:"+assetGuid.ToLowerInvariant());
    }

    public bool TryUpgrade(SkillDefinition definition, int maximumLevel = 2)
    {
        if (definition == null)
            return false;

        int current = GetLevel(definition);
        if (current >= Mathf.Max(0, maximumLevel))
            return false;

        string key = SkillIdentityContract.UniqueKey(definition);
        if (string.IsNullOrWhiteSpace(key))
            return false;

        levels[key] = current + 1;
        return true;
    }

    public bool TrySetLevel(SkillDefinition definition, int level, int maximumLevel = 2)
    {
        if (definition == null)
            return false;

        string key = SkillIdentityContract.UniqueKey(definition);
        if (string.IsNullOrWhiteSpace(key))
            return false;

        levels[key] = Mathf.Clamp(level, 0, Mathf.Max(0, maximumLevel));
        return true;
    }

    public void Clear() => levels.Clear();
}

public static class SkillUpgradeService
{
    public const int DefaultMaximumLevel = 2;

    public static int GetLevel(
        SkillDefinition definition,
        SkillUpgradeState state) =>
        state?.GetLevel(definition) ?? 0;

    /// <summary>
    /// C-36:
    /// - Level 1: 50/100/125/150 (or BaseCostOverride).
    /// - Level 2: Upgrade2.CostOverride가 있으면 그 값, 없으면 1회차 × SecondUpgradeCostMultiplier(11-24 임시).
    /// </summary>
    public static bool TryGetUpgradeCost(
        SkillDefinition definition,
        int targetLevel,
        out int cost)
    {
        cost = 0;
        if (definition == null || targetLevel < 1 || targetLevel > 2)
            return false;

        SkillUpgradeProfile profile = definition.UpgradeProfile;

        if (targetLevel == 1)
        {
            cost = profile?.Upgrade1?.CostOverride > 0
                ? profile.Upgrade1.CostOverride
                : profile?.GetBaseCost(definition.ActionType) ??
                  GetCanonicalFirstUpgradeCost(definition.ActionType);
            return cost > 0;
        }

        int explicitSecondCost =
            profile?.Upgrade2?.CostOverride ?? 0;

        if (explicitSecondCost > 0)
        {
            cost = explicitSecondCost;
            return true;
        }

        // 11-24 임시(사용자) — 15장 2회차 비용 배율은 (미정). 배율이 정해질 때까지 1회차 × SecondUpgradeCostMultiplier.
        // 규칙서 수치 = 2회 강화 만렙값이라 2회차가 막혀 있으면 어떤 카드도 규칙서 수치에 닿지 못한다.
        if (!TryGetUpgradeCost(definition, 1, out int firstCost))
            return false;
        cost = firstCost * SecondUpgradeCostMultiplier;
        return cost > 0;
    }

    /// <summary>11-24 임시 2회차 비용 배율(규칙서 15장 (미정)). 정해지면 이 값만 고친다.</summary>
    public const int SecondUpgradeCostMultiplier = 2;

    // Legacy-friendly API. Unset은 0으로 반환한다.
    public static int GetUpgradeCost(
        SkillDefinition definition,
        int targetLevel) =>
        TryGetUpgradeCost(definition, targetLevel, out int cost)
            ? cost
            : 0;

    public static int GetCanonicalFirstUpgradeCost(ActionType type) => type switch
    {
        ActionType.NormalAttack => 50,
        ActionType.Preparation => 100,
        ActionType.Duel => 125,
        ActionType.Prestige => 150,
        _ => 0
    };

    public static bool TryPurchaseUpgrade(
        RunProgressionState runState,
        SkillDefinition definition,
        int maximumLevel = DefaultMaximumLevel)
    {
        if (runState == null || definition == null)
            return false;

        int current = runState.SkillUpgrades.GetLevel(definition);
        int target = current + 1;

        if (target > Mathf.Max(0, maximumLevel) ||
            !TryGetUpgradeCost(definition, target, out int cost) ||
            !runState.TrySpendGold(cost))
        {
            return false;
        }

        if (runState.SkillUpgrades.TryUpgrade(definition, maximumLevel))
            return true;

        runState.AddGold(cost);
        return false;
    }

    /// <summary>
    /// 사본 합성 비용(12-01 사용자) — 합칠 때마다 골드. 평타 50 · 도사림 100 · 결투 125,
    /// <b>단계와 무관하게 같은 값</b>(임시). 값이 바뀌면 이 함수만 고친다.
    /// </summary>
    public static int GetMergeCost(ActionType type) =>
        type == ActionType.Prestige ? 0 : GetCanonicalFirstUpgradeCost(type);

    /// <summary>
    /// 제련소 스킬 강화 — 같은 스킬 · 같은 단계 사본 2장 → 한 단계 위 1장, 골드를 낸다.
    /// 합성이 실패하면 골드는 그대로다. 장착 중인 사본이 재료면 합쳐진 사본이 그 칸에 들어간다.
    /// </summary>
    public static bool TryMergeSkill(
        RunProgressionState runState,
        CharacterSkillLoadoutRuntime loadout,
        SkillDefinition definition,
        int level,
        out string reason)
    {
        reason = string.Empty;
        if (runState == null || loadout == null || definition == null)
        {
            reason = "합성 대상이 올바르지 않습니다.";
            return false;
        }

        int cost = GetMergeCost(definition.ActionType);
        if (cost <= 0)
        {
            reason = "합성 비용이 없는 스킬 종류입니다.";
            return false;
        }
        if (loadout.GetCopyCount(definition, level) < 2 ||
            level < 0 || level >= CharacterSkillLoadoutRuntime.MaxSkillLevel)
        {
            // 사유는 TryMerge가 정한다(골드를 쓰기 전에 합성 가능 여부부터 확인).
            return loadout.TryMerge(definition, level, out reason);
        }
        if (!runState.TrySpendGold(cost))
        {
            reason = $"골드가 부족합니다(필요 {cost}G).";
            return false;
        }
        if (loadout.TryMerge(definition, level, out reason))
            return true;

        runState.AddGold(cost);
        return false;
    }

    public static int GetCumulativeBasePowerDelta(
        SkillDefinition definition,
        SkillUpgradeState state) =>
        SumInt(definition, state, step => step.BasePowerDelta);

    public static int GetCumulativeEnergyCostDelta(
        SkillDefinition definition,
        SkillUpgradeState state) =>
        SumInt(definition, state, step => step.EnergyCostDelta);

    public static int GetCumulativePrestigeCostDelta(
        SkillDefinition definition,
        SkillUpgradeState state) =>
        SumInt(definition, state, step => step.PrestigeCostDelta);

    public static int GetCumulativeCustomResourceCostDelta(
        SkillDefinition definition,
        SkillUpgradeState state) =>
        SumInt(definition, state, step => step.CustomResourceCostDelta);

    public static int ResolveEnergyCost(
        SkillDefinition definition,
        SkillUpgradeState state,
        int baseCost) =>
        Mathf.Max(0, baseCost + GetCumulativeEnergyCostDelta(definition, state));

    public static int ResolvePrestigeCost(
        SkillDefinition definition,
        SkillUpgradeState state,
        int baseCost) =>
        Mathf.Max(0, baseCost + GetCumulativePrestigeCostDelta(definition, state));

    public static int ResolveCustomResourceCost(
        SkillDefinition definition,
        SkillUpgradeState state,
        int baseCost) =>
        Mathf.Max(0, baseCost + GetCumulativeCustomResourceCostDelta(definition, state));

    public static SkillRollData ResolveRollData(
        SkillDefinition definition,
        SkillUpgradeState state,
        SkillRollData source,
        int rollIndex)
    {
        if (definition == null || source == null)
            return source;

        int level = GetLevel(definition, state);
        if (level <= 0)
            return source;

        int minDelta = 0;
        int maxDelta = 0;
        int perRollDelta = 0;

        ForEachAppliedStep(definition, level, step =>
        {
            minDelta += step.AllRollMinPowerDelta;
            maxDelta += step.AllRollMaxPowerDelta;

            if (step.PerRollPowerDelta != null &&
                rollIndex >= 0 &&
                rollIndex < step.PerRollPowerDelta.Count)
            {
                perRollDelta += step.PerRollPowerDelta[rollIndex];
            }
        });

        if (minDelta == 0 && maxDelta == 0 && perRollDelta == 0)
            return source;

        SkillRollData result = CloneRollData(source);

        result.MinPower = Mathf.Max(0, result.MinPower + minDelta + perRollDelta);
        result.MaxPower = Mathf.Max(result.MinPower, result.MaxPower + maxDelta + perRollDelta);

        // 비 Dice RNG는 각 결과가 곧 최종 위력이므로 per-roll/all-roll delta를 결과에도 반영한다.
        int exactDelta = perRollDelta + Mathf.FloorToInt((minDelta + maxDelta) * 0.5f);
        if (exactDelta != 0)
        {
            result.CoinBackPower = Mathf.Max(0, result.CoinBackPower + exactDelta);
            result.CoinFrontPower = Mathf.Max(0, result.CoinFrontPower + exactDelta);
            result.ChinchiroHifumiPower += exactDelta;
            result.ChinchiroBlankPower += exactDelta;
            result.ChinchiroMokuPower += exactDelta;
            result.ChinchiroShigoroPower += exactDelta;
            result.ChinchiroArashiPower += exactDelta;
        }

        return result;
    }

    public static SkillEffectOverrides ResolveEffectOverrides(
        SkillDefinition definition,
        SkillUpgradeState state,
        string upgradeKey,
        SkillEffectOverrides source)
    {
        SkillEffectOverrides result = CloneOverrides(source);

        if (definition == null ||
            string.IsNullOrWhiteSpace(upgradeKey))
        {
            return result;
        }

        int level = GetLevel(definition, state);
        if (level <= 0)
            return result;

        ForEachAppliedStep(definition, level, step =>
        {
            if (step.EffectPayloads == null)
                return;

            foreach (SkillUpgradeEffectPayload payload in step.EffectPayloads)
            {
                if (payload == null ||
                    !string.Equals(
                        payload.TargetEffectKey,
                        upgradeKey,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                ApplyPayload(result, payload);
            }
        });

        return result;
    }

    private static int SumInt(
        SkillDefinition definition,
        SkillUpgradeState state,
        Func<SkillUpgradeStep, int> selector)
    {
        if (definition == null || selector == null)
            return 0;

        int total = 0;
        int level = GetLevel(definition, state);
        ForEachAppliedStep(definition, level, step => total += selector(step));
        return total;
    }

    private static void ForEachAppliedStep(
        SkillDefinition definition,
        int level,
        Action<SkillUpgradeStep> visitor)
    {
        if (definition?.UpgradeProfile == null || visitor == null || level <= 0)
            return;

        if (level >= 1 && definition.UpgradeProfile.Upgrade1 != null)
            visitor(definition.UpgradeProfile.Upgrade1);

        if (level >= 2 && definition.UpgradeProfile.Upgrade2 != null)
            visitor(definition.UpgradeProfile.Upgrade2);
    }

    private static void ApplyPayload(
        SkillEffectOverrides target,
        SkillUpgradeEffectPayload payload)
    {
        if (target == null || payload == null)
            return;

        if (payload.OverrideStack)
        {
            target.OverrideStack = true;
            target.Stack = Mathf.Max(1, payload.Stack);
        }
        if (payload.OverrideDuration)
        {
            target.OverrideDuration = true;
            target.Duration = Mathf.Max(1, payload.Duration);
        }
        if (payload.OverrideAmount)
        {
            target.OverrideAmount = true;
            target.Amount = payload.Amount;
        }
        if (payload.OverrideMinimum)
        {
            target.OverrideMinimum = true;
            target.Minimum = payload.Minimum;
        }
        if (payload.OverrideMaximum)
        {
            target.OverrideMaximum = true;
            target.Maximum = payload.Maximum;
        }
        if (payload.OverrideFlatValue)
        {
            target.OverrideFlatValue = true;
            target.FlatValue = payload.FlatValue;
        }
        if (payload.OverrideMultiplier)
        {
            target.OverrideMultiplier = true;
            target.Multiplier = payload.Multiplier;
        }
        if (payload.OverrideResourceKey)
        {
            target.OverrideResourceKey = true;
            target.ResourceKey = payload.ResourceKey ?? string.Empty;
        }
        if (payload.OverrideForceCharacterStatus)
        {
            target.OverrideForceCharacterStatus = true;
            target.ForceCharacterStatus = payload.ForceCharacterStatus;
        }
        if (payload.OverrideGiveToSelectedTarget)
        {
            target.OverrideGiveToSelectedTarget = true;
            target.GiveToSelectedTarget = payload.GiveToSelectedTarget;
        }
    }

    private static SkillEffectOverrides CloneOverrides(SkillEffectOverrides source)
    {
        source ??= new SkillEffectOverrides();

        return new SkillEffectOverrides
        {
            OverrideStack = source.OverrideStack,
            Stack = source.Stack,
            OverrideDuration = source.OverrideDuration,
            Duration = source.Duration,
            OverrideAmount = source.OverrideAmount,
            Amount = source.Amount,
            OverrideMinimum = source.OverrideMinimum,
            Minimum = source.Minimum,
            OverrideMaximum = source.OverrideMaximum,
            Maximum = source.Maximum,
            OverrideFlatValue = source.OverrideFlatValue,
            FlatValue = source.FlatValue,
            OverrideMultiplier = source.OverrideMultiplier,
            Multiplier = source.Multiplier,
            OverrideResourceKey = source.OverrideResourceKey,
            ResourceKey = source.ResourceKey,
            OverrideForceCharacterStatus = source.OverrideForceCharacterStatus,
            ForceCharacterStatus = source.ForceCharacterStatus,
            OverrideGiveToSelectedTarget = source.OverrideGiveToSelectedTarget,
            GiveToSelectedTarget = source.GiveToSelectedTarget
        };
    }

    private static SkillRollData CloneRollData(SkillRollData source)
    {
        return new SkillRollData
        {
            Index = source.Index,
            Type = source.Type,
            OverridePhysicalType = source.OverridePhysicalType,
            PhysicalType = source.PhysicalType,
            DiceMode = source.DiceMode,
            MinPower = source.MinPower,
            MaxPower = source.MaxPower,
            RngSource = source.RngSource,
            CoinFrontChance = source.CoinFrontChance,
            CoinBackPower = source.CoinBackPower,
            CoinFrontPower = source.CoinFrontPower,
            CoinFrontIsCritical = source.CoinFrontIsCritical,
            SlotMinimum = source.SlotMinimum,
            SlotMaximum = source.SlotMaximum,
            ChinchiroHifumiPower = source.ChinchiroHifumiPower,
            ChinchiroBlankPower = source.ChinchiroBlankPower,
            ChinchiroMokuPower = source.ChinchiroMokuPower,
            ChinchiroShigoroPower = source.ChinchiroShigoroPower,
            ChinchiroArashiPower = source.ChinchiroArashiPower,
            JudgmentModifier = source.JudgmentModifier,
            ReuseValueAcrossAction = source.ReuseValueAcrossAction,
            EffectEntries = source.EffectEntries,
            OnWinEffectEntries = source.OnWinEffectEntries,
            OnLoseEffectEntries = source.OnLoseEffectEntries,
            OnWinEffects = source.OnWinEffects,
            OnLoseEffects = source.OnLoseEffects
        };
    }
}
