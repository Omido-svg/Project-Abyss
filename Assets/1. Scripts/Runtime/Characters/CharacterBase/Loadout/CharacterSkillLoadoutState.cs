using System;
using System.Collections.Generic;

/// <summary>보유 풀의 한 칸 — 같은 스킬의 같은 단계 사본 수. 중복 ID 스킬은 Guid로 구별한다.</summary>
[Serializable]
public sealed class SkillCopyRecord
{
    public string SkillId;
    public string Guid;
    public int Level;
    public int Count;
}

/// <summary>
/// ScriptableObject 참조 대신 안정적인 SkillId를 저장하는 세이브 친화적 장착 상태다.
/// </summary>
[Serializable]
public sealed class CharacterSkillLoadoutState
{
    public List<string> NormalSkillIds = new();
    public List<string> DuelSkillIds = new();
    public List<string> PreparationSkillIds = new();
    public List<string> PrestigeSkillIds = new();

    // Additive GUID fields preserve historical SkillId-only JSON saves.
    public List<string> NormalSkillGuids = new();
    public List<string> DuelSkillGuids = new();
    public List<string> PreparationSkillGuids = new();
    public List<string> PrestigeSkillGuids = new();

    // 0915: 상점 획득(보유)과 현재 장착을 분리한다. 위세는 이 풀에 들어가지 않는다.
    public List<string> OwnedSkillIds = new();
    public List<string> OwnedSkillGuids = new();

    // 12-01: 사본 모델(규칙서 15장). 보유 풀 = (스킬, 단계) → 개수, 장착 칸 = 그 스킬의 어느 단계 사본을 끼웠는지.
    // 비어 있으면 옛 저장 — 보유한 스킬마다 기본 단계 1장으로 읽는다.
    public List<SkillCopyRecord> Copies = new();

    // 장착 목록(…SkillIds)과 같은 순서의 사본 단계. 비어 있으면 전부 기본 단계.
    public List<int> NormalSkillLevels = new();
    public List<int> DuelSkillLevels = new();
    public List<int> PreparationSkillLevels = new();
    public List<int> PrestigeSkillLevels = new();

    public List<int> GetLevels(ActionType actionType)
    {
        return actionType switch
        {
            ActionType.NormalAttack => NormalSkillLevels,
            ActionType.Duel => DuelSkillLevels,
            ActionType.Preparation => PreparationSkillLevels,
            ActionType.Prestige => PrestigeSkillLevels,
            _ => null
        };
    }

    public IReadOnlyList<string> GetGuids(ActionType actionType)
    {
        return actionType switch
        {
            ActionType.NormalAttack => NormalSkillGuids,
            ActionType.Duel => DuelSkillGuids,
            ActionType.Preparation => PreparationSkillGuids,
            ActionType.Prestige => PrestigeSkillGuids,
            _ => Array.Empty<string>()
        };
    }

    public IReadOnlyList<string> GetIds(ActionType actionType)
    {
        return actionType switch
        {
            ActionType.NormalAttack => NormalSkillIds,
            ActionType.Duel => DuelSkillIds,
            ActionType.Preparation => PreparationSkillIds,
            ActionType.Prestige => PrestigeSkillIds,
            _ => Array.Empty<string>()
        };
    }
}
