using System.Collections.Generic;

/// <summary>위세 조준 규격 — 몇 곳을 고르는가(0 = 조준 없는 위세).</summary>
public readonly struct PrestigeAimSpec
{
    public PrestigeAimSpec(int min, int max, bool distinct)
    {
        Min = min;
        Max = max;
        Distinct = distinct;
    }

    public int Min { get; }
    public int Max { get; }

    /// <summary>true면 같은 곳을 두 번 고를 수 없다(포석 적설 두 곳). 일사천리 순번은 같은 곳을 여러 번 넣어도 된다.</summary>
    public bool Distinct { get; }

    public bool RequiresAim => Max > 0;

    public static PrestigeAimSpec None => new(0, 0, true);
}

/// <summary>
/// 위세 조준(규칙서 9.2 · 17.5 · 18.6 — 12-16 S4 ①③④). 대상을 고르는 위세는 발동할 때 플레이어가 조준한다.
/// 조준 규칙은 슬롯 조준과 같다 — 적의 생존 부위(부위 없는 몹은 몹 하나) · 파괴된 부위는 못 고른다.
/// </summary>
public static class PrestigeAimPolicy
{
    /// <summary>일사천리 연쇄 순번 상한 — 기본 4 · ② 강화 5(18.6).</summary>
    public const int CertainExecutionMaxTargets = 4;
    public const int CertainExecutionMaxTargetsUpgraded = 5;

    public static PrestigeAimSpec Get(Character owner, Skill skill)
    {
        string id = skill?.Definition?.SkillId;
        if (string.IsNullOrEmpty(id))
            return PrestigeAimSpec.None;

        switch (id)
        {
            // 빌야르(코드 Olaf) — 룬 비문 · 곰의 일격: 조준 부위 1곳
            case OlafSkillIds.RuneCarving:
            case OlafSkillIds.Berserk:
                return new PrestigeAimSpec(1, 1, true);

            // 천명(코드 Yujin) 포석 — 조준 부위 1곳, 적설이면 서로 다른 두 곳까지(둘 다 플레이어가 조준)
            case YujinSkillIds.PrepWork:
                return owner?.GetMechanic<YujinMechanic>()?.CurrentWeapon == YujinWeaponType.Jeokseol
                    ? new PrestigeAimSpec(1, 2, true)
                    : new PrestigeAimSpec(1, 1, true);

            // 일사천리 — 1~4곳 순서(② 강화 5곳), 같은 적 · 같은 부위 중복 가능
            case YujinSkillIds.CertainExecution:
                int level = skill.Definition != null
                    ? owner?.BattleContext?.SkillUpgrades?.GetLevel(skill.Definition) ?? 0
                    : 0;
                return new PrestigeAimSpec(
                    1,
                    level >= 2 ? CertainExecutionMaxTargetsUpgraded : CertainExecutionMaxTargets,
                    false);
        }

        return PrestigeAimSpec.None;
    }

    public static bool IsValidPoint(Character owner, TargetPoint point) =>
        point.Character != null &&
        point.Character != owner &&
        !point.Character.IsDead &&
        point.Part?.IsBroken != true &&
        BattleTargetValidator.IsValid(point.Character, point.Part, TargetSelectionRule.StandardAttack);

    public static bool TryValidate(
        Character owner,
        Skill skill,
        IReadOnlyList<TargetPoint> points,
        out string reason)
    {
        PrestigeAimSpec spec = Get(owner, skill);
        int count = points?.Count ?? 0;
        if (!spec.RequiresAim)
        {
            reason = null;
            return true;
        }
        if (count < spec.Min || count > spec.Max)
        {
            reason = $"조준 {count}곳 — {spec.Min}~{spec.Max}곳을 골라야 합니다.";
            return false;
        }
        for (int i = 0; i < count; i++)
        {
            if (!IsValidPoint(owner, points[i]))
            {
                reason = $"{i + 1}번째 조준이 올바르지 않습니다(죽은 적 · 파괴된 부위).";
                return false;
            }
            if (!spec.Distinct)
                continue;
            for (int j = 0; j < i; j++)
            {
                if (points[j].Character == points[i].Character && points[j].Part == points[i].Part)
                {
                    reason = "같은 곳을 두 번 고를 수 없습니다.";
                    return false;
                }
            }
        }
        reason = null;
        return true;
    }
}
