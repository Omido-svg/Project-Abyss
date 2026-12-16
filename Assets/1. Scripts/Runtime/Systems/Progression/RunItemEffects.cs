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
        };

    // 전투 밖(런) 효과만 있는 아이템 — 효과는 런 코드가 Count(inventory, id)로 묻는다.
    private static readonly HashSet<string> RunLevelIds =
        new(StringComparer.Ordinal)
        {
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
