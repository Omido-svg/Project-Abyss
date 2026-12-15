using UnityEngine;

/// <summary>
/// 천명 적설 두 곳 조준(규칙서 18.2 · 12-16 S4 ②).
/// - 슬롯 배치 때 첫 조준 뒤 두 번째 조준을 받는다 — 조준하는 순간 적설일 때만(12-16 사용자)
/// - 합은 첫 번째 조준과만. 첫 번째에 피해가 들어갈 때마다 두 번째에 합 없이 피해 × 비율
/// - 표식 · 카드 디버프도 두 번째에 똑같이 건다
/// - 해결 때 무기가 적설이 아니면(환형으로 바꿨으면) 첫 번째만
/// </summary>
public static class YujinJeokseolAim
{
    /// <summary>두 번째 조준 피해 비율 — 규칙서 18.2 (미정), 임시 50%(12-16 사용자).</summary>
    public const float SecondaryDamageRate = 0.5f;

    private static bool IsJeokseol(Character owner) =>
        owner != null &&
        owner.GetMechanic<YujinMechanic>()?.CurrentWeapon == YujinWeaponType.Jeokseol;

    private static bool IsAttackSkill(Skill skill) =>
        skill != null &&
        (skill.ActionType == ActionType.NormalAttack || skill.ActionType == ActionType.Duel);

    /// <summary>계획 단계 — 이 슬롯이 지금 두 번째 조준을 받을 수 있는가(천명 · 지금 적설 · 공격 슬롯).</summary>
    public static bool CanTakeSecondaryAim(ActionSlot slot) =>
        slot != null &&
        !slot.PlanningEffectCommitted &&
        IsAttackSkill(slot.Skill) &&
        IsJeokseol(slot.Owner);

    /// <summary>두 번째 조준으로 쓸 수 있는 부위 — 적의 생존 부위 · 첫 번째와 다른 곳(같은 적의 다른 부위 · 다른 적 모두 가능).</summary>
    public static bool IsValidSecondary(ActionSlot slot, BodyPart part) =>
        slot != null &&
        part?.Owner != null &&
        !part.Owner.IsDead &&
        !part.IsBroken &&
        part != slot.TargetPart &&
        part.Owner != slot.Owner &&
        BattleTargetValidator.IsValid(part.Owner, part, TargetSelectionRule.StandardAttack);

    /// <summary>해결 단계 — 이 행동이 실제로 칠 두 번째 조준(없으면 null).</summary>
    public static BodyPart ResolveSecondary(BattleAction action)
    {
        BodyPart part = action?.Slot?.SecondaryTargetPart;
        if (part?.Owner == null ||
            part.Owner.IsDead ||
            part.IsBroken ||
            part == action.TargetPart ||
            !IsAttackSkill(action.Skill) ||
            !IsJeokseol(action.Owner))
        {
            return null;
        }
        return part;
    }

    /// <summary>첫 번째 조준에 거는 상태를 두 번째에도 걸어야 하면 그 부위.</summary>
    public static BodyPart MirrorTarget(BattleAction action, Character to, BodyPart part)
    {
        if (action == null || to == null || to != action.Target || part != action.TargetPart)
            return null;
        return ResolveSecondary(action);
    }
}
