using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// ScriptableObject 원본을 변경하지 않고 런타임 장착 상태를 보관한다.
/// 기본 일반 3 / 결투 3 / 도사림 3 / 위세 1 제한과 아이템 기반 상한 확장을 한 곳에서 보장한다.
/// </summary>
public sealed class CharacterSkillLoadoutRuntime : ISkillEquippedLevelSource
{
    /// <summary>사본 단계 상한 — 기본 0 · + 1 · ++ 2 (규칙서 15장).</summary>
    public const int MaxSkillLevel = 2;

    /// <summary>보유 풀의 한 스킬 — 단계별 사본 수. 장착 중인 사본도 여기에 센다.</summary>
    private sealed class CopyEntry
    {
        public string SkillId;
        public string Guid;
        public readonly int[] Counts = new int[MaxSkillLevel + 1];
        public int Total => Counts[0] + Counts[1] + Counts[2];
    }

    private readonly Character owner;
    private readonly CharacterCombatLoadout source;

    private readonly Dictionary<ActionType, List<SkillDefinition>>
        equippedByType = new();
    // 보유 풀: SkillIdentityContract.UniqueKey → 단계별 사본 수 (12-01 사본 모델)
    private readonly Dictionary<string, CopyEntry> copies =
        new(StringComparer.Ordinal);
    // 장착 중인 스킬이 어느 단계 사본인지(같은 스킬은 1장만 장착되므로 키당 하나)
    private readonly Dictionary<string, int> equippedLevels =
        new(StringComparer.Ordinal);
    private bool prestigeLockedForRun;

    public event Action LoadoutChanged;

    public CharacterSkillLoadoutRuntime(
        Character owner,
        CharacterCombatLoadout source)
    {
        this.owner = owner;
        this.source = source;

        Initialize(ActionType.NormalAttack);
        Initialize(ActionType.Duel);
        Initialize(ActionType.Preparation);
        Initialize(ActionType.Prestige);

        foreach (ActionType type in new[] { ActionType.NormalAttack, ActionType.Duel, ActionType.Preparation, ActionType.Prestige })
        {
            foreach (SkillDefinition definition in GetEquipped(type))
            {
                if (definition == null)
                    continue;
                string key = KeyOf(definition);
                if (!string.IsNullOrEmpty(key))
                    equippedLevels[key] = 0;
                if (type != ActionType.Prestige)
                    EnsureCopy(definition, 0);
            }
        }
        prestigeLockedForRun = GetEquipped(ActionType.Prestige).Count > 0;
    }

    public bool HasSource => source != null;

    /// <summary>고정 스킬(장착 칸 밖, 항상 사용 가능 — 규칙서 13.1 · 18.5 환형).</summary>
    public bool IsFixedSkill(SkillDefinition definition) =>
        source != null && source.IsFixedSkill(definition);

    /// <summary>이번 전투에서 쓸 수 있는 스킬 — 장착한 스킬 또는 고정 스킬.</summary>
    public bool IsAvailable(SkillDefinition definition) =>
        IsEquipped(definition) || IsFixedSkill(definition);
    public SkillCatalog Catalog => source?.Catalog;

    public IReadOnlyList<SkillDefinition> GetEquipped(
        ActionType actionType)
    {
        return equippedByType.TryGetValue(
                actionType,
                out List<SkillDefinition> values)
            ? values
            : Array.Empty<SkillDefinition>();
    }

    public bool IsEquipped(SkillDefinition definition)
    {
        if (definition == null)
            return false;

        return FindEquippedIndex(
            GetMutableList(definition.ActionType), definition) >= 0;
    }

    public bool Owns(SkillDefinition definition)
    {
        return definition != null &&
               copies.TryGetValue(KeyOf(definition), out CopyEntry entry) &&
               entry.Total > 0;
    }

    /// <summary>그 스킬의 해당 단계 사본 수(장착 중인 사본 포함).</summary>
    public int GetCopyCount(SkillDefinition definition, int level)
    {
        if (definition == null || level < 0 || level > MaxSkillLevel ||
            !copies.TryGetValue(KeyOf(definition), out CopyEntry entry))
            return 0;
        return entry.Counts[level];
    }

    /// <summary>그 스킬의 전 단계 사본 수 합.</summary>
    public int GetTotalCopyCount(SkillDefinition definition)
    {
        return definition != null &&
               copies.TryGetValue(KeyOf(definition), out CopyEntry entry)
            ? entry.Total
            : 0;
    }

    /// <summary>장착 중이면 그 사본의 단계, 장착 중이 아니면 0.</summary>
    public int GetEquippedLevel(SkillDefinition definition)
    {
        return definition != null && IsEquipped(definition) &&
               equippedLevels.TryGetValue(KeyOf(definition), out int level)
            ? level
            : 0;
    }

    /// <summary>ISkillEquippedLevelSource — 장착 중인 스킬 키만 답한다.</summary>
    public bool TryGetEquippedLevel(string uniqueKey, out int level)
    {
        level = 0;
        return !string.IsNullOrEmpty(uniqueKey) &&
               equippedLevels.TryGetValue(uniqueKey, out level);
    }

    public bool TryAcquire(SkillDefinition definition, out string reason)
    {
        return TryAcquire(definition, 0, out reason);
    }

    /// <summary>사본 1장을 보유 풀에 더한다. level = 받는 사본의 단계(보상 · 매대는 기본 0).</summary>
    public bool TryAcquire(SkillDefinition definition, int level, out string reason)
    {
        reason = string.Empty;
        if (level < 0 || level > MaxSkillLevel)
        {
            reason = "사본 단계가 범위를 벗어났습니다.";
            return false;
        }
        if (definition == null)
        {
            reason = "획득할 스킬 정의가 없습니다.";
            return false;
        }
        if (definition.ActionType == ActionType.Prestige)
        {
            reason = "위세는 수집 대상이 아닙니다. 런 시작 3형 선택으로만 지정합니다.";
            return false;
        }
        if (!ValidateCandidate(definition, out reason))
            return false;
        if(string.IsNullOrEmpty(KeyOf(definition)))
        {
            reason="등록되지 않은 중복 SkillId GUID입니다.";
            return false;
        }
        EnsureCopy(definition, level, add: true);
        return true;
    }

    /// <summary>
    /// 같은 스킬 · 같은 단계 사본 2장을 한 단계 위 사본 1장으로 합친다(규칙서 15장).
    /// 골드는 받지 않는다(<see cref="SkillUpgradeService.TryMergeSkill"/>가 계산한다).
    /// 장착 중인 사본도 재료이고, 합쳐진 사본이 그 칸에 그대로 들어간다(칸은 비지 않는다).
    /// </summary>
    public bool TryMerge(SkillDefinition definition, int level, out string reason)
    {
        reason = string.Empty;
        if (definition == null || !copies.TryGetValue(KeyOf(definition), out CopyEntry entry))
        {
            reason = "보유하지 않은 스킬은 합칠 수 없습니다.";
            return false;
        }
        if (definition.ActionType == ActionType.Prestige)
        {
            reason = "위세는 사본을 합치는 대상이 아닙니다.";
            return false;
        }
        if (level < 0 || level >= MaxSkillLevel)
        {
            reason = "이미 최대 단계(++)라 더 합칠 수 없습니다.";
            return false;
        }
        if (entry.Counts[level] < 2)
        {
            reason = "같은 단계 사본이 2장 필요합니다.";
            return false;
        }

        entry.Counts[level] -= 2;
        entry.Counts[level + 1]++;

        string key = KeyOf(definition);
        if (equippedLevels.TryGetValue(key, out int equippedLevel) &&
            equippedLevel == level)
        {
            equippedLevels[key] = level + 1;
        }

        LoadoutChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 제련소 스킬 교환(규칙서 16.3) — 같은 라인의 <b>기본 단계</b> 사본 2장(같은 스킬 2장도 된다)을
    /// 그 라인에서 원하는 스킬의 기본 사본 1장으로 바꾼다(12-16 사용자: 기본 사본만 재료).
    /// 장착 중인 사본도 재료다 — 그 칸의 마지막 사본을 쓰면 교환 결과가 그 칸에 들어간다(12-16 사용자).
    /// 결과 스킬이 이미 다른 칸에 장착돼 있거나 비는 칸이 둘이면, 결과를 못 받은 칸은 빈다.
    /// 실패하면 아무것도 바뀌지 않는다.
    /// </summary>
    public bool TryExchange(
        SkillDefinition first,
        SkillDefinition second,
        SkillDefinition result,
        out string reason)
    {
        reason = string.Empty;
        if (first == null || second == null || result == null)
        {
            reason = "교환 재료 2장과 받을 스킬을 고르세요.";
            return false;
        }

        ActionType line = first.ActionType;
        if (line == ActionType.Prestige ||
            second.ActionType != line ||
            result.ActionType != line)
        {
            reason = "스킬 교환은 같은 라인(평타 · 결투 · 도사림)끼리만 됩니다.";
            return false;
        }

        if (IsFixedSkill(result) || !ValidateCandidate(result, out reason))
        {
            if (string.IsNullOrEmpty(reason))
                reason = "고정 스킬은 교환으로 받을 수 없습니다.";
            return false;
        }

        string firstKey = KeyOf(first);
        string secondKey = KeyOf(second);
        string resultKey = KeyOf(result);
        if (string.IsNullOrEmpty(firstKey) || string.IsNullOrEmpty(secondKey) ||
            string.IsNullOrEmpty(resultKey))
        {
            reason = "스킬 식별자를 확인할 수 없습니다.";
            return false;
        }

        int needFirst = firstKey == secondKey ? 2 : 1;
        if (GetCopyCount(first, 0) < needFirst ||
            (firstKey != secondKey && GetCopyCount(second, 0) < 1))
        {
            reason = "기본 단계 사본이 모자랍니다(교환 재료는 기본 사본만).";
            return false;
        }

        // 재료를 쓴다
        copies[firstKey].Counts[0]--;
        copies[secondKey].Counts[0]--;

        // 마지막 장착 사본을 잃은 칸 — 장착 단계가 기본이고 기본 사본이 0이 된 스킬
        List<SkillDefinition> values = GetMutableList(line);
        List<int> vacated = new();
        foreach (string key in new[] { firstKey, secondKey }.Distinct())
        {
            if (equippedLevels.TryGetValue(key, out int level) && level == 0 &&
                copies[key].Counts[0] <= 0)
            {
                int index = values.FindIndex(x => x != null && KeyOf(x) == key);
                if (index >= 0)
                    vacated.Add(index);
            }
        }

        // 결과를 받는다
        EnsureCopy(result, 0, add: true);

        if (vacated.Count > 0)
        {
            vacated.Sort();
            foreach (int index in vacated)
                equippedLevels.Remove(KeyOf(values[index]));

            // 결과가 이미 (비지 않는) 다른 칸에 있으면 칸에 넣지 않는다 — 같은 스킬은 1장만 장착
            bool resultAlreadyEquipped = values
                .Where((x, i) => x != null && !vacated.Contains(i))
                .Any(x => KeyOf(x) == resultKey);

            int fillIndex = resultAlreadyEquipped ? -1 : vacated[0];
            if (fillIndex >= 0)
            {
                values[fillIndex] = result;
                equippedLevels[resultKey] = 0;
            }

            // 결과를 못 받은 칸은 뒤에서부터 지운다(인덱스가 밀리지 않게)
            for (int i = vacated.Count - 1; i >= 0; i--)
            {
                if (vacated[i] != fillIndex)
                    values.RemoveAt(vacated[i]);
            }
        }

        LoadoutChanged?.Invoke();
        return true;
    }

    public bool TryChoosePrestigeForRun(SkillDefinition definition, out string reason)
    {
        reason = string.Empty;
        if (definition == null || definition.ActionType != ActionType.Prestige)
        {
            reason = "위세 정의가 올바르지 않습니다.";
            return false;
        }
        if (prestigeLockedForRun)
        {
            IReadOnlyList<SkillDefinition> current = GetEquipped(ActionType.Prestige);
            if (current.Count == 1 && ReferenceEquals(current[0], definition))
                return true;
            reason = "위세는 런 시작 선택 후 해당 런에서 교체할 수 없습니다.";
            return false;
        }
        if (!ValidateCandidate(definition, out reason))
            return false;
        List<SkillDefinition> values = GetMutableList(ActionType.Prestige);
        foreach (SkillDefinition old in values)
            equippedLevels.Remove(KeyOf(old));
        values.Clear();
        values.Add(definition);
        equippedLevels[KeyOf(definition)] = 0;
        prestigeLockedForRun = true;
        LoadoutChanged?.Invoke();
        return true;
    }

    public bool TryReplaceInMaintenance(
        SkillDefinition equipped,
        SkillDefinition replacement,
        out string reason)
    {
        return TryReplaceInMaintenance(
            equipped, replacement, DefaultLevelFor(replacement), out reason);
    }

    public bool TryReplaceInMaintenance(
        SkillDefinition equipped,
        SkillDefinition replacement,
        int level,
        out string reason)
    {
        if (equipped?.ActionType == ActionType.Prestige || replacement?.ActionType == ActionType.Prestige)
        {
            reason = "위세는 정비 교체 대상이 아닙니다.";
            return false;
        }
        if (!Owns(replacement))
        {
            reason = "보유하지 않은 스킬은 장착할 수 없습니다.";
            return false;
        }
        return TryReplace(equipped, replacement, level, out reason);
    }

    public bool TryEquip(
        SkillDefinition definition,
        out string reason)
    {
        return TryEquip(definition, DefaultLevelFor(definition), out reason);
    }

    /// <summary>level 단계 사본을 장착한다. 이미 장착 중이면 끼운 사본을 그 단계로 바꾼다.</summary>
    public bool TryEquip(
        SkillDefinition definition,
        int level,
        out string reason)
    {
        reason = string.Empty;

        if (!ValidateCandidate(definition, out reason))
            return false;

        if (definition.ActionType == ActionType.Prestige)
        {
            reason = "위세는 TryChoosePrestigeForRun으로만 선택할 수 있습니다.";
            return false;
        }

        if (!Owns(definition))
        {
            reason = "보유하지 않은 스킬은 장착할 수 없습니다.";
            return false;
        }

        if (GetCopyCount(definition, level) <= 0)
        {
            reason = "해당 단계의 사본을 보유하고 있지 않습니다.";
            return false;
        }

        string key = KeyOf(definition);
        List<SkillDefinition> values =
            GetMutableList(definition.ActionType);

        // 같은 스킬은 한 번에 1장만 장착한다(규칙서 13.1)
        if (FindEquippedIndex(values, definition) >= 0)
        {
            if (equippedLevels.TryGetValue(key, out int current) && current == level)
                return true;
            equippedLevels[key] = level;
            LoadoutChanged?.Invoke();
            return true;
        }

        int limit = GetEquipLimit(
            definition.ActionType);

        if (values.Count >= limit)
        {
            reason =
                $"{GetCategoryName(definition.ActionType)} 장착 한도 " +
                $"{limit}개를 초과합니다.";
            return false;
        }

        values.Add(definition);
        equippedLevels[key] = level;
        LoadoutChanged?.Invoke();
        return true;
    }

    public bool TryUnequip(SkillDefinition definition)
    {
        if (definition == null)
            return false;

        List<SkillDefinition> values =
            GetMutableList(definition.ActionType);

        int index = FindEquippedIndex(values, definition);
        if (index < 0)
            return false;

        values.RemoveAt(index);
        equippedLevels.Remove(KeyOf(definition));
        LoadoutChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 기존 스킬을 먼저 제거하지 않고 같은 슬롯에서 원자적으로 교체한다.
    /// 실패하면 기존 장착 상태는 유지된다.
    /// </summary>
    public bool TryReplace(
        SkillDefinition equipped,
        SkillDefinition replacement,
        out string reason)
    {
        return TryReplace(
            equipped, replacement, DefaultLevelFor(replacement), out reason);
    }

    public bool TryReplace(
        SkillDefinition equipped,
        SkillDefinition replacement,
        int level,
        out string reason)
    {
        reason = string.Empty;

        if (equipped == null)
        {
            reason = "교체할 기존 스킬이 없습니다.";
            return false;
        }

        if (!ValidateCandidate(replacement, out reason))
            return false;

        if (equipped.ActionType == ActionType.Prestige || replacement.ActionType == ActionType.Prestige)
        {
            reason = "위세는 런 내 교체 대상이 아닙니다.";
            return false;
        }

        if (!Owns(replacement))
        {
            reason = "보유하지 않은 스킬은 장착할 수 없습니다.";
            return false;
        }

        if (equipped.ActionType != replacement.ActionType)
        {
            reason = "서로 다른 스킬 카테고리끼리는 교체할 수 없습니다.";
            return false;
        }

        if (GetCopyCount(replacement, level) <= 0)
        {
            reason = "해당 단계의 사본을 보유하고 있지 않습니다.";
            return false;
        }

        List<SkillDefinition> values =
            GetMutableList(equipped.ActionType);
        int index = FindEquippedIndex(values, equipped);

        if (index < 0)
        {
            reason = "기존 스킬이 현재 장착되어 있지 않습니다.";
            return false;
        }

        int duplicateIndex = FindEquippedIndex(values, replacement);
        if (duplicateIndex >= 0 && duplicateIndex != index)
        {
            reason = "교체 대상 스킬이 이미 다른 슬롯에 장착되어 있습니다.";
            return false;
        }

        string oldKey = KeyOf(equipped);
        string newKey = KeyOf(replacement);
        if (oldKey == newKey)
        {
            // 같은 스킬이면 끼운 사본 단계만 바꾼다.
            if (equippedLevels.TryGetValue(newKey, out int current) && current == level &&
                ReferenceEquals(values[index], replacement))
                return true;
            values[index] = replacement;
            equippedLevels[newKey] = level;
            LoadoutChanged?.Invoke();
            return true;
        }

        values[index] = replacement;
        equippedLevels.Remove(oldKey);
        equippedLevels[newKey] = level;
        LoadoutChanged?.Invoke();
        return true;
    }

    public IEnumerable<SkillDefinition> EnumerateCandidates(
        ActionType actionType)
    {
        if (source == null)
            yield break;

        foreach (SkillDefinition definition
                 in source.EnumeratePool(actionType))
        {
            if (definition != null)
                yield return definition;
        }
    }

    public CharacterSkillLoadoutState CaptureState()
    {
        CharacterSkillLoadoutState state = new();
        CaptureIds(ActionType.NormalAttack,state.NormalSkillIds,state.NormalSkillGuids,state.NormalSkillLevels);
        CaptureIds(ActionType.Duel,state.DuelSkillIds,state.DuelSkillGuids,state.DuelSkillLevels);
        CaptureIds(ActionType.Preparation,state.PreparationSkillIds,state.PreparationSkillGuids,state.PreparationSkillLevels);
        CaptureIds(ActionType.Prestige,state.PrestigeSkillIds,state.PrestigeSkillGuids,state.PrestigeSkillLevels);

        // 옛 읽기 경로(ID 목록)도 같이 쓴다 — 사본 목록이 정본이다.
        state.OwnedSkillIds.Clear();
        state.OwnedSkillGuids.Clear();
        state.Copies.Clear();
        var owned=copies.Values.Where(e=>e.Total>0).ToList();
        foreach(string id in owned.Select(e=>e.SkillId).Distinct()
                    .OrderBy(x=>x,StringComparer.Ordinal))
            state.OwnedSkillIds.Add(id);
        foreach(string guid in owned.Select(e=>e.Guid)
                    .Where(g=>!string.IsNullOrEmpty(g))
                    .OrderBy(x=>x,StringComparer.OrdinalIgnoreCase))
            state.OwnedSkillGuids.Add(guid);
        foreach(CopyEntry e in owned.OrderBy(x=>x.SkillId,StringComparer.Ordinal)
                    .ThenBy(x=>x.Guid??string.Empty,StringComparer.OrdinalIgnoreCase))
        {
            for(int level=0;level<=MaxSkillLevel;level++)
            {
                if(e.Counts[level]<=0)continue;
                state.Copies.Add(new SkillCopyRecord
                {
                    SkillId=e.SkillId,Guid=e.Guid??string.Empty,
                    Level=level,Count=e.Counts[level]
                });
            }
        }
        return state;
    }

    /// <summary>
    /// 모든 카테고리를 먼저 검증한 뒤 한 번에 적용한다.
    /// 일부만 복원되는 중간 상태를 만들지 않는다.
    /// </summary>
    public bool TryRestoreState(CharacterSkillLoadoutState state,out string reason)
    {
        reason=string.Empty;
        if(state==null){reason="복원할 장착 상태가 없습니다.";return false;}
        var staged=new Dictionary<ActionType,List<SkillDefinition>>();
        var stagedLevels=new Dictionary<ActionType,List<int>>();
        var types=new[]{ActionType.NormalAttack,ActionType.Duel,
            ActionType.Preparation,ActionType.Prestige};
        foreach(var type in types)
        {
            if(!TryResolveStateList(type,state.GetIds(type),state.GetGuids(type),
                state.GetLevels(type),out var values,out var levels,out reason))
                return false;
            staged[type]=values;
            stagedLevels[type]=levels;
        }

        var available=GetResolutionCandidates();
        var ownedIds=new HashSet<string>(StringComparer.Ordinal);
        if(state.OwnedSkillIds!=null)
            foreach(var id in state.OwnedSkillIds)
                if(!string.IsNullOrWhiteSpace(id))ownedIds.Add(id);
        var ownedGuids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(state.OwnedSkillGuids!=null)
        {
            foreach(var guid in state.OwnedSkillGuids)
            {
                if(string.IsNullOrWhiteSpace(guid))continue;
                var matches=available.Where(x=>x!=null &&
                    ownedIds.Contains(x.SkillId) &&
                    SkillIdentityContract.IsDuplicateId(x.SkillId) &&
                    string.Equals(SkillIdentityContract.GuidFor(x),
                        guid,StringComparison.OrdinalIgnoreCase)).ToArray();
                if(matches.Length!=1)
                {reason="저장된 소유 스킬 GUID를 후보에서 찾을 수 없습니다: "+guid;return false;}
                ownedGuids.Add(guid);
            }
        }
        foreach(var id in ownedIds)
        {
            if(!SkillIdentityContract.IsDuplicateId(id) ||
               available.Any(x=>x!=null&&x.SkillId==id &&
                   ownedGuids.Contains(SkillIdentityContract.GuidFor(x))))
                continue;
            // Old save: ID-only. Select the unique local candidate or the
            // explicitly recorded PhaseE default, never collection order.
            if(!SkillIdentityContract.TryResolve(id,"",available,
                out var selected,out reason))
                return false;
            ownedGuids.Add(SkillIdentityContract.GuidFor(selected));
        }
        foreach(var pair in staged)
        {
            if(pair.Key==ActionType.Prestige)continue;
            foreach(var d in pair.Value)
            {
                ownedIds.Add(d.SkillId);
                var guid=SkillIdentityContract.GuidFor(d);
                if(SkillIdentityContract.IsDuplicateId(d.SkillId) &&
                   string.IsNullOrEmpty(guid))
                {reason="장착 스킬 GUID 레지스트리가 누락됐습니다: "+d.name;return false;}
                if(!string.IsNullOrEmpty(guid))ownedGuids.Add(guid);
            }
        }

        // 보유 풀(사본 수) 구성 — 사본 목록이 있으면 그대로, 없으면(옛 저장) 보유 스킬마다 기본 단계 1장
        var stagedCopies=new Dictionary<string,CopyEntry>(StringComparer.Ordinal);
        bool hasCopyList=state.Copies!=null&&state.Copies.Count>0;
        if(hasCopyList)
        {
            foreach(var rec in state.Copies)
            {
                if(rec==null||string.IsNullOrWhiteSpace(rec.SkillId)||rec.Count<=0)continue;
                if(rec.Level<0||rec.Level>MaxSkillLevel)
                {reason="저장된 사본 단계가 범위를 벗어났습니다: "+rec.SkillId;return false;}
                bool dup=SkillIdentityContract.IsDuplicateId(rec.SkillId);
                if(dup&&string.IsNullOrWhiteSpace(rec.Guid))
                {reason="중복 SkillId 사본에 GUID가 없습니다: "+rec.SkillId;return false;}
                string recKey=dup?"guid:"+rec.Guid.ToLowerInvariant():rec.SkillId;
                if(!stagedCopies.TryGetValue(recKey,out var recEntry))
                    stagedCopies[recKey]=recEntry=new CopyEntry
                        {SkillId=rec.SkillId,Guid=dup?rec.Guid:string.Empty};
                recEntry.Counts[rec.Level]+=rec.Count;
            }
        }
        else
        {
            foreach(var id in ownedIds)
            {
                if(SkillIdentityContract.IsDuplicateId(id))continue;
                var legacyEntry=new CopyEntry{SkillId=id,Guid=string.Empty};
                legacyEntry.Counts[0]=1;
                stagedCopies[id]=legacyEntry;
            }
            foreach(var guid in ownedGuids)
            {
                var match=available.FirstOrDefault(x=>x!=null&&
                    SkillIdentityContract.IsDuplicateId(x.SkillId)&&
                    string.Equals(SkillIdentityContract.GuidFor(x),guid,
                        StringComparison.OrdinalIgnoreCase));
                if(match==null)continue;
                var legacyEntry=new CopyEntry{SkillId=match.SkillId,Guid=guid};
                legacyEntry.Counts[0]=1;
                stagedCopies["guid:"+guid.ToLowerInvariant()]=legacyEntry;
            }
        }
        // 장착한 사본은 보유 풀에 있어야 한다(위세는 풀에 넣지 않는다)
        foreach(var pair in staged)
        {
            if(pair.Key==ActionType.Prestige)continue;
            for(int i=0;i<pair.Value.Count;i++)
            {
                var d=pair.Value[i];
                int level=stagedLevels[pair.Key][i];
                string dKey=KeyOf(d);
                if(!stagedCopies.TryGetValue(dKey,out var dEntry))
                    stagedCopies[dKey]=dEntry=new CopyEntry
                        {SkillId=d.SkillId,Guid=SkillIdentityContract.GuidFor(d)};
                if(dEntry.Counts[level]<=0)
                {
                    if(hasCopyList)
                    {reason="장착한 사본이 보유 풀에 없습니다: "+d.name;return false;}
                    dEntry.Counts[level]=1;
                }
            }
        }

        // Transactional commit. No partially restored loadout on failures.
        foreach(var pair in staged)
        {
            var dest=GetMutableList(pair.Key);
            dest.Clear();
            dest.AddRange(pair.Value);
        }
        copies.Clear();
        foreach(var pair in stagedCopies)copies[pair.Key]=pair.Value;
        equippedLevels.Clear();
        foreach(var pair in staged)
            for(int i=0;i<pair.Value.Count;i++)
                equippedLevels[KeyOf(pair.Value[i])]=stagedLevels[pair.Key][i];
        prestigeLockedForRun=GetEquipped(ActionType.Prestige).Count>0;
        LoadoutChanged?.Invoke();
        return true;
    }

    private bool TryResolveStateList(ActionType actionType,
        IReadOnlyList<string> ids,IReadOnlyList<string> guids,
        IReadOnlyList<int> levels,
        out List<SkillDefinition> result,out List<int> resultLevels,
        out string reason)
    {
        result=new List<SkillDefinition>();
        resultLevels=new List<int>();
        reason=string.Empty;
        int count=ids?.Count??0;
        if(levels!=null&&levels.Count!=0&&levels.Count!=count)
        {reason="SkillId/사본 단계 배열 길이가 서로 다릅니다.";return false;}
        if(count>GetEquipLimit(actionType))
        {reason="저장된 장착 수가 허용 한도를 초과했습니다.";return false;}
        if(guids!=null&&guids.Count!=0&&guids.Count!=count)
        {reason="SkillId/GUID 배열 길이가 서로 다릅니다.";return false;}
        var candidates=GetResolutionCandidates();
        for(int i=0;i<count;i++)
        {
            var guid=guids!=null&&guids.Count==count?guids[i]:null;
            if(!SkillIdentityContract.TryResolve(ids[i],guid,
                candidates,out var definition,out reason))
                return false;
            if(definition.ActionType!=actionType)
            {reason="저장 슬롯과 스킬 종류가 다릅니다: "+definition.name;return false;}
            if(!ValidateCandidate(definition,out reason))return false;
            int level=levels!=null&&levels.Count==count?levels[i]:0;
            if(level<0||level>MaxSkillLevel)
            {reason="저장된 장착 사본 단계가 범위를 벗어났습니다: "+definition.name;return false;}
            if(!result.Contains(definition))
            {
                result.Add(definition);
                resultLevels.Add(level);
            }
        }
        return true;
    }

    private SkillDefinition[] GetResolutionCandidates()
    {
        // Preserve the legacy catalog lookup even when catalog pool expansion
        // is disabled. ValidateCandidate still enforces loadout restrictions.
        var local=source?.EnumerateAllDefinitions() ??
            System.Linq.Enumerable.Empty<SkillDefinition>();
        var global=source?.Catalog?.Skills ??
            (IReadOnlyList<SkillDefinition>)Array.Empty<SkillDefinition>();
        return local.Concat(global).Where(x=>x!=null).Distinct().ToArray();
    }

    private bool ValidateCandidate(
        SkillDefinition definition,
        out string reason)
    {
        reason = string.Empty;

        if (definition == null)
        {
            reason = "스킬 정의가 없습니다.";
            return false;
        }

        int limit = GetEquipLimit(
            definition.ActionType);
        if (limit <= 0)
        {
            reason = "지원하지 않는 스킬 카테고리입니다.";
            return false;
        }

        if (source != null && !source.IsCandidate(definition))
        {
            reason =
                definition.ActionType == ActionType.Preparation
                    ? "공용/캐릭터 도사림 풀에 없는 스킬입니다."
                    : "해당 캐릭터의 스킬 풀 또는 카탈로그에 없는 스킬입니다.";
            return false;
        }

        return true;
    }

    private void CaptureIds(ActionType actionType,List<string> ids,List<string> guids,List<int> levels)
    {
        ids.Clear();
        guids.Clear();
        levels.Clear();
        foreach(SkillDefinition definition in GetEquipped(actionType))
        {
            if(definition==null)continue;
            ids.Add(definition.SkillId);
            guids.Add(SkillIdentityContract.GuidFor(definition));
            levels.Add(GetEquippedLevel(definition));
        }
    }

    private void Initialize(ActionType actionType)
    {
        List<SkillDefinition> destination =
            GetMutableList(actionType);

        if (source == null)
            return;

        IReadOnlyList<SkillDefinition> values =
            source.GetEquipped(actionType);
        int limit = GetEquipLimit(actionType);

        for (int i = 0; i < values.Count; i++)
        {
            SkillDefinition definition = values[i];
            if (definition == null ||
                definition.ActionType != actionType ||
                destination.Contains(definition))
            {
                continue;
            }

            if (destination.Count >= limit)
                break;

            destination.Add(definition);
        }
    }

    public int GetEquipLimit(ActionType actionType)
    {
        int limit = CharacterCombatLoadout.GetEquipLimit(actionType);

        if (owner?.EquippedItems != null)
        {
            foreach (CharacterItem item in owner.EquippedItems)
            {
                if (item == null)
                    continue;

                limit = item.ModifySkillEquipLimit(owner, actionType, limit);
            }
        }

        return System.Math.Max(0, limit);
    }

    private static string KeyOf(SkillDefinition definition) =>
        SkillIdentityContract.UniqueKey(definition);

    /// <summary>같은 스킬(UniqueKey)이 이 칸 목록 어디에 끼워져 있는지. 없으면 −1.</summary>
    private static int FindEquippedIndex(
        List<SkillDefinition> values,SkillDefinition definition)
    {
        if(definition==null)return -1;
        int index=values.IndexOf(definition);
        if(index>=0)return index;
        string key=KeyOf(definition);
        if(string.IsNullOrEmpty(key))return -1;
        return values.FindIndex(x=>x!=null&&KeyOf(x)==key);
    }

    /// <summary>단계를 따로 말하지 않을 때 끼울 사본 — 가진 사본 중 가장 높은 단계.</summary>
    private int DefaultLevelFor(SkillDefinition definition)
    {
        for(int level=MaxSkillLevel;level>=0;level--)
            if(GetCopyCount(definition,level)>0)return level;
        return 0;
    }

    /// <summary>보유 풀에 사본을 더한다. add=false면 그 단계 사본이 없을 때만 1장 채운다.</summary>
    private void EnsureCopy(SkillDefinition definition,int level,bool add=false)
    {
        string key=KeyOf(definition);
        if(string.IsNullOrEmpty(key))return;
        if(!copies.TryGetValue(key,out CopyEntry entry))
        {
            entry=new CopyEntry
            {
                SkillId=definition.SkillId,
                Guid=SkillIdentityContract.GuidFor(definition)
            };
            copies[key]=entry;
        }
        if(add)entry.Counts[level]++;
        else if(entry.Counts[level]<=0)entry.Counts[level]=1;
    }

    private List<SkillDefinition> GetMutableList(ActionType actionType)
    {
        if (!equippedByType.TryGetValue(
                actionType,
                out List<SkillDefinition> values))
        {
            values = new List<SkillDefinition>();
            equippedByType.Add(actionType, values);
        }

        return values;
    }

    private static string GetCategoryName(ActionType actionType)
    {
        return actionType switch
        {
            ActionType.NormalAttack => "일반 공격",
            ActionType.Duel => "결투",
            ActionType.Preparation => "도사림",
            ActionType.Prestige => "위세",
            _ => actionType.ToString()
        };
    }
}
