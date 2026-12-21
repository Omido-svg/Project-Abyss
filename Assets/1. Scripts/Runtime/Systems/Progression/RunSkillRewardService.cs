using System;
using System.Collections.Generic;

/// <summary>
/// 전투 보상 스킬 3택 1 (규칙서 16.3).
/// 모든 전투 노드(일반 · 엘리트 · 턴제한 · 1 · 2스테이지 보스)를 이기면 노드 보상과 함께 받는다.
/// 평타 · 결투 · 도사림 1장씩, 그 캐릭터 풀에서 무작위 · 가진 카드도 나온다(++ 사본을 가진 카드 제외) · 건너뛸 수 있다.
/// 고른 카드는 보유 풀에 기본 단계 사본 1장으로 들어간다(장착은 정비에서).
/// </summary>
public static class RunSkillRewardService
{
    public static readonly ActionType[] OfferLines =
    {
        ActionType.NormalAttack,
        ActionType.Duel,
        ActionType.Preparation
    };

    /// <summary>라인마다 1장씩 뽑는다. 후보가 없는 라인은 건너뛴다(결과가 3장보다 적을 수 있다).</summary>
    /// <param name="extraRandomLines">70 보상 확장 — 3장 뒤에 무작위 라인 카드를 더한다(같은 라인 이미 나온 카드는 빼고).</param>
    public static List<SkillDefinition> CreateOffer(
        CharacterSkillLoadoutRuntime loadout,
        Random random,
        int extraRandomLines = 0)
    {
        List<SkillDefinition> offer = new();
        if (loadout == null || random == null)
            return offer;

        foreach (ActionType line in OfferLines)
        {
            List<SkillDefinition> candidates = GetCandidates(loadout, line);
            if (candidates.Count > 0)
                offer.Add(candidates[random.Next(candidates.Count)]);
        }

        for (int i = 0; i < extraRandomLines; i++)
        {
            ActionType line = OfferLines[random.Next(OfferLines.Length)];
            List<SkillDefinition> candidates = GetCandidates(loadout, line);
            candidates.RemoveAll(x => offer.Exists(o =>
                SkillIdentityContract.UniqueKey(o) == SkillIdentityContract.UniqueKey(x)));
            if (candidates.Count > 0)
                offer.Add(candidates[random.Next(candidates.Count)]);
        }

        return offer;
    }

    /// <summary>
    /// 그 라인의 보상 후보 — 캐릭터 풀(공용 도사림 포함)에서 고정 스킬(환형)과
    /// 이미 ++ 사본을 가진 카드를 뺀다. 같은 스킬(UniqueKey)은 한 번만.
    /// </summary>
    public static List<SkillDefinition> GetCandidates(
        CharacterSkillLoadoutRuntime loadout,
        ActionType line)
    {
        List<SkillDefinition> result = new();
        if (loadout == null)
            return result;

        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (SkillDefinition definition in loadout.EnumerateCandidates(line))
        {
            if (definition == null ||
                definition.ActionType != line ||
                loadout.IsFixedSkill(definition) ||
                loadout.GetCopyCount(definition, CharacterSkillLoadoutRuntime.MaxSkillLevel) > 0)
            {
                continue;
            }

            string key = SkillIdentityContract.UniqueKey(definition);
            if (string.IsNullOrEmpty(key) || !seen.Add(key))
                continue;

            result.Add(definition);
        }

        return result;
    }

    /// <summary>그 라인에서 사본을 1장 이상 가진 스킬(정비의 스킬 교체 후보). 같은 스킬은 한 번만.</summary>
    public static List<SkillDefinition> GetOwnedInLine(
        CharacterSkillLoadoutRuntime loadout,
        ActionType line)
    {
        List<SkillDefinition> result = new();
        if (loadout == null)
            return result;

        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (SkillDefinition definition in loadout.EnumerateCandidates(line))
        {
            if (definition == null ||
                definition.ActionType != line ||
                loadout.GetTotalCopyCount(definition) <= 0)
            {
                continue;
            }

            string key = SkillIdentityContract.UniqueKey(definition);
            if (string.IsNullOrEmpty(key) || !seen.Add(key))
                continue;

            result.Add(definition);
        }

        return result;
    }

    /// <summary>제련소 스킬 매대 가격(규칙서 16.3) — 평타 50 · 도사림 100 · 결투 125.</summary>
    public static int GetShopPrice(ActionType line) =>
        line == ActionType.Prestige ? 0 : SkillUpgradeService.GetCanonicalFirstUpgradeCost(line);

    /// <summary>
    /// 매대 칸 1장을 뽑는다 — 그 라인 보상 후보(++ 가진 카드 제외)에서 exclude(지금 그 칸의 카드)를 빼고 무작위.
    /// 후보가 없으면 null(빈 칸).
    /// </summary>
    public static SkillDefinition PickForLine(
        CharacterSkillLoadoutRuntime loadout,
        ActionType line,
        Random random,
        SkillDefinition exclude = null)
    {
        List<SkillDefinition> candidates = GetCandidates(loadout, line);
        if (exclude != null)
        {
            string excludeKey = SkillIdentityContract.UniqueKey(exclude);
            candidates.RemoveAll(x => SkillIdentityContract.UniqueKey(x) == excludeKey);
        }

        return candidates.Count > 0 && random != null
            ? candidates[random.Next(candidates.Count)]
            : null;
    }

    /// <summary>고른 카드를 기본 단계 사본 1장으로 보유 풀에 넣는다.</summary>
    public static bool TryGrant(
        CharacterSkillLoadoutRuntime loadout,
        SkillDefinition definition,
        out string reason)
    {
        if (loadout == null)
        {
            reason = "보유 풀이 없습니다.";
            return false;
        }

        return loadout.TryAcquire(definition, 0, out reason);
    }
}
