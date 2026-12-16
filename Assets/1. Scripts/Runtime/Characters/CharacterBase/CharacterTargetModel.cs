using System;
using System.Collections.Generic;

public enum CharacterTargetMode
{
    Auto,
    BodyParts,
    SingleHP
}

public sealed class CharacterTargetModel
{
    private readonly ICombatTargetModel model;

    public CharacterTargetModel(
        ICombatTargetModel model)
    {
        this.model =
            model ??
            new SingleHpTargetModel(1);
    }

    public ICombatTargetModel Model => model;

    public bool UsesBodyParts =>
        model.UsesBodyParts;

    public bool RequiresTargetPart =>
        model.RequiresTargetPart;

    public int CalculateInitialHp(
        Character owner)
    {
        return model.CalculateInitialHp(owner);
    }

    public int GetMaxHp(
        Character owner)
    {
        return model.GetMaxHp(owner);
    }

    public bool TrySetMaxHpForDebug(
        Character owner,
        int maxHp)
    {
        if (model is not SingleHpTargetModel singleHp)
            return false;

        return singleHp.SetMaxHpForDebug(
            maxHp);
    }

    public bool IsValidTargetPart(
        Character owner,
        BodyPart part,
        bool allowBrokenPart)
    {
        return model.IsValidTargetPart(
            owner,
            part,
            allowBrokenPart);
    }

    public bool IsStructureDestroyed(
        Character owner)
    {
        return model.IsStructureDestroyed(owner);
    }

    public IReadOnlyList<TargetPoint> GetTargetPoints(
        Character owner,
        bool includeBrokenParts)
    {
        return model.GetTargetPoints(
            owner,
            includeBrokenParts) ??
            Array.Empty<TargetPoint>();
    }

    /// <summary>
    /// 규칙서 12.2 — 플레이어 전체 체력 = 부위 체력 합 × 1.5(100 × 4 × 1.5 = 600). 부위 체력은 그대로 둔다.
    /// 엘리트 · 보스 배수는 EliteEnemy가 따로 건다.
    /// </summary>
    public const float PlayerWholeHpMultiplier = 1.5f;

    private static ICombatTargetModel CreateBodyPartModel(CharacterData data) =>
        data != null && data.CombatantTier == CombatantTier.Player
            ? new ScaledBodyPartTargetModel(PlayerWholeHpMultiplier)
            : new BodyPartTargetModel();

    public static ICombatTargetModel CreateDefault(
        Character owner,
        CharacterData data)
    {
        CharacterTargetMode mode =
            data == null
                ? CharacterTargetMode.Auto
                : data.TargetMode;

        switch (mode)
        {
            case CharacterTargetMode.BodyParts:
                return CreateBodyPartModel(data);

            case CharacterTargetMode.SingleHP:
                return new SingleHpTargetModel(
                    data == null
                        ? 1
                        : data.SingleHpMax);
        }

        if (owner?.BodyParts != null &&
            owner.BodyParts.Count > 0)
        {
            return CreateBodyPartModel(data);
        }

        return new SingleHpTargetModel(
            data == null
                ? 1
                : data.SingleHpMax);
    }
}