using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 0916 올라프 패시브의 단일 Source of Truth.
/// 광기 단계, 평타 기본 잔효과, 결투 패배 광기, 블로토와 기존 위세 런타임을 처리한다.
/// 카드별 추가 효과는 SkillDefinition/Effect authoring에 남긴다.
/// </summary>
public sealed class OlafMadnessMechanic :
    CombatMechanic, ICharacterUniqueGaugeProvider, IActionPlanningChoiceRule
{
    public const int MaxMadnessValue = 8;
    public const int MadnessPerStage = 4;
    public const int PartBreakMadnessGain = 1;

    private int madness;

    // 출혈 폭발 특전은 한 행동당 첫 성공 교환에서만 1회 허용한다.
    private readonly HashSet<BattleAction> bleedingExplosionActions = new();
    // R7-9: one passive application per resolved damage context and newly
    // broken body part. Nothing is stored on a shared ScriptableObject.
    private readonly HashSet<DamageContext> passiveHitContexts=new();
    private readonly HashSet<BodyPartBreakEventContext> passiveCountedBreakEvents=new();

    // 규칙서 17.3 광기 소비 결투 — 이번 턴 이 행동이 실제로 소비한 결과. 턴 종료에 비운다.
    public const int ShieldBiteMadnessCost = 2;
    private readonly HashSet<BattleAction> shieldBiteSucceeded = new();
    private readonly Dictionary<BattleAction, int> berserksgangrConsumed = new();

    public int CurrentMadness => madness;
    public int MaxMadness => MaxMadnessValue;
    public bool IsBlooming => madness >= MaxMadnessValue;

    /// <summary>0~3=0, 4~7=1, 8=2.</summary>
    public int MadnessStage => Mathf.Clamp(CurrentMadness / MadnessPerStage, 0, 2);

    public int PassivePowerBonus => MadnessStage;
    public int PassiveIncomingDamageIncrease => MadnessStage;
    public int RedNormalBleedingGain => IsBlooming ? 2 : 1;

    public string GaugeLabel => "광기";
    public float GaugeNormalized => (float)CurrentMadness / MaxMadnessValue;
    public string GaugeValueText => $"{CurrentMadness}/{MaxMadnessValue}";
    public int GaugeStateVersion => madness;

    public override string MechanicName => "Olaf Bleeding / Madness";

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnExchangeResolved += OnExchangeResolved,
            () => battleEvent.OnExchangeResolved -= OnExchangeResolved,
            "OnExchangeResolved");

        SubscribeToBattleEvent(
            () => battleEvent.OnBodyPartBreakResolved += OnBodyPartBreakResolved,
            () => battleEvent.OnBodyPartBreakResolved -= OnBodyPartBreakResolved,
            "OnBodyPartBreakResolved");

        SubscribeToBattleEvent(
            () => battleEvent.OnActionEnd += OnActionEnd,
            () => battleEvent.OnActionEnd -= OnActionEnd,
            "OnActionEnd");

        SubscribeToBattleEvent(
            () => battleEvent.OnTurnEnd += OnTurnEnd,
            () => battleEvent.OnTurnEnd -= OnTurnEnd,
            "OnTurnEnd");
    }

    public override void OnUnregister()
    {
        madness = 0;
        bleedingExplosionActions.Clear();
        passiveHitContexts.Clear();
        passiveCountedBreakEvents.Clear();
        shieldBiteSucceeded.Clear();
        berserksgangrConsumed.Clear();
    }

    private void OnTurnEnd(int turn)
    {
        shieldBiteSucceeded.Clear();
        berserksgangrConsumed.Clear();
    }

    public override int ModifyRoll(BattleAction action, int roll)
    {
        if (action?.Owner != owner)
            return roll;

        return roll + PassivePowerBonus + GetBerserksgangrPowerOffset(action);
    }

    // ---------------------------------------------------------------
    // 규칙서 17.3 광기 소비 결투
    // ---------------------------------------------------------------

    private static bool IsSkill(BattleAction action, string skillId) =>
        action?.Skill?.Definition?.SkillId == skillId;

    /// <summary>베르세르크스강그르 — 광기 소비량 구간 → 최종 굴림 수(0~1 = 2 · 2~3 = 3 · 4~5 = 4 · 6~8 = 5).</summary>
    public static int GetBerserksgangrRollCount(int consumedMadness) =>
        consumedMadness >= 6 ? 5 :
        consumedMadness >= 4 ? 4 :
        consumedMadness >= 2 ? 3 : 2;

    // 소비 전(계획 · 합 시작 시 굴림 수 읽기)에는 지금 광기로, 소비 뒤에는 기록한 소비량으로 —
    // 합 시작 때 읽은 굴림 수와 사용시 실제 소비 결과가 같은 구간이 된다.
    private int GetBerserksgangrMadness(BattleAction action) =>
        berserksgangrConsumed.TryGetValue(action, out int consumed) ? consumed : madness;

    public bool IsBerserksgangrTopTier(BattleAction action) =>
        IsSkill(action, OlafSkillIds.Berserksgangr) &&
        berserksgangrConsumed.TryGetValue(action, out int consumed) &&
        consumed >= MaxMadnessValue;

    public override int ModifyExchangeRollCount(BattleAction action, int rollCount)
    {
        if (action?.Owner != owner || !IsSkill(action, OlafSkillIds.Berserksgangr))
            return rollCount;

        // 에셋 기본 굴림 수(2)에서 구간 굴림 수로 — 앞서 빠진 굴림(팔 약화 등)은 그대로 유지.
        int sheetCount = Mathf.Max(1, action.Skill.ExchangeRollCount);
        int tierCount = GetBerserksgangrRollCount(GetBerserksgangrMadness(action));
        return Mathf.Max(1, rollCount + tierCount - sheetCount);
    }

    // 위력 = 최종 굴림 수의 곡선값. 에셋은 2굴림 값(13~20)이라 굴림 수만큼 곡선 차이를 뺀다
    // (3굴림 −1 · 4굴림 −3 · 5굴림 −4).
    private int GetBerserksgangrPowerOffset(BattleAction action)
    {
        if (!IsSkill(action, OlafSkillIds.Berserksgangr) ||
            !berserksgangrConsumed.TryGetValue(action, out int consumed))
            return 0;

        int tierCount = GetBerserksgangrRollCount(consumed);
        if (!PowerFormulaService.TryGetCurveValue(tierCount, out int tierCurve) ||
            !PowerFormulaService.TryGetCurveValue(2, out int sheetCurve))
            return 0;
        return tierCurve - sheetCurve;
    }

    /// <summary>결투 사용시(굴림 전 한 번) — OlafDuelRuntimeSkill.Execute가 부른다.</summary>
    public void ExecuteDuel(BattleAction action)
    {
        if (action?.Owner != owner)
            return;

        if (IsSkill(action, OlafSkillIds.ShieldBite))
        {
            // 1번째 사용시 광기 2 소비 시도 — 실패하면 공포 · 추가 출혈만 불발.
            if (!TryConsumeMadness(ShieldBiteMadnessCost))
                return;
            shieldBiteSucceeded.Add(action);
            Character target = action.Target;
            if (target != null && !target.IsDead)
            {
                battleContext?.EffectResolver?.ApplyCharacterStatus(
                    EffectRequest.CharacterStatus(
                        owner,
                        target,
                        new OlafFearStatus(OlafFearStatus.DefaultDuration),
                        action));
            }
            return;
        }

        if (IsSkill(action, OlafSkillIds.Berserksgangr))
        {
            // 전투 시작시 광기 전부 소비 → 소비량 기록(굴림 수 · 위력 · 최고 구간 출혈이 이 값을 읽는다).
            if (berserksgangrConsumed.ContainsKey(action))
                return;
            int consumed = madness;
            madness = 0;
            berserksgangrConsumed[action] = consumed;
        }
    }

    // 방패 깨물기 — 소비 성공한 이 스킬의 실제 교환 승리마다 상대 출혈 1(② 2).
    private void ApplyShieldBiteWinBleeding(ClashExchangeResult exchange, BattleAction myAction)
    {
        if (!shieldBiteSucceeded.Contains(myAction) ||
            exchange.IsOneSided ||
            exchange.WinnerAction != myAction)
            return;

        Character target = exchange.DamageContext?.Target ?? myAction.Target;
        BodyPart part = exchange.DamageContext?.Target != null
            ? exchange.DamageContext.TargetPart
            : myAction.TargetPart;
        if (target == null || target.IsDead)
            return;

        int level = battleContext?.SkillUpgrades?.GetLevel(myAction.Skill.Definition) ?? 0;
        ApplyBleeding(target, part, level >= 2 ? 2 : 1, myAction, exchange.ExchangeIndex);
    }

    public override int ModifyDamageTaken(DamageContext context, int damage)
    {
        if (context?.Target != owner)
            return damage;

        return Mathf.Max(0, damage + PassiveIncomingDamageIncrease);
    }

    public void AddMadness(int amount)
    {
        if (amount <= 0)
            return;

        madness = Mathf.Clamp(madness + amount, 0, MaxMadnessValue);
    }

    public bool TryConsumeMadness(int amount)
    {
        int safe = Mathf.Max(0, amount);
        if (safe <= 0 || madness < safe)
            return false;

        madness -= safe;
        return true;
    }

    public void SetMadnessToMax() => madness = MaxMadnessValue;

    public void SetMadnessForDebug(int value)
    {
        madness = Mathf.Clamp(value, 0, MaxMadnessValue);
    }

    // Legacy EffectDefinition 호환. 새 0916 Berserk 런타임은 ExecuteSkill에서 별도 처리한다.
    public int ConsumeMadnessForPrestigeDamage()
    {
        return ConsumeMadnessForPrestigeDamage(null, 5, true);
    }

    public int ConsumeMadnessForPrestigeDamage(
        BattleAction sourceAction,
        int damagePerMadness,
        bool consumeMadness)
    {
        int stack = Mathf.Max(0, madness);
        int damage = stack * Mathf.Max(0, damagePerMadness);

        if (consumeMadness && stack > 0)
            madness = 0;

        return damage;
    }

    public void ExecuteSkill(BattleAction action)
    {
        if (action?.Owner != owner || action.Skill?.Definition == null)
            return;

        // 0916 §17.1: 강한 도사림은 카드 고유 효과와 별개로 광기 +1을 준다.
        if (action.ActionType == ActionType.Preparation &&
            action.Skill.Definition.PreparationTier == PreparationTier.Strong)
        {
            int madnessBeforePreparation = madness;
            AddMadness(1);
            action.Slot?.PlanningUndo?.Record(
                () => madness = madnessBeforePreparation);
        }

        switch (action.Skill.Definition.SkillId)
        {
            // 웅크리기 방어도는 공용 네이티브(common.preparation.crouch 12 / 15 / 18)만 준다 —
            // 여기서 따로 더하면 빌야르만 이중으로 받는다(12-01 규칙서 17.4).

            case OlafSkillIds.Bloto:
                ExecuteBloto(action);
                break;

            case OlafSkillIds.BloomingWound:
                ApplyBloomingWound(action);
                break;

            case OlafSkillIds.BurstingMadness:
                ApplyBurstingMadness(action);
                break;

            case OlafSkillIds.BacksToWall:
                owner.GetMechanic<OlafImmortalFuryMechanic>()?.Activate(action);
                break;
        }
    }

    private void ExecuteBloto(BattleAction action)
    {
        // 1029 Bloto: +2 Madness total. The strong-preparation passive
        // already adds +1, this is Bloto's additional +1 with planning undo.
        int previousMadness=madness;
        AddMadness(1);
        action.Slot?.PlanningUndo?.Record(()=>madness=previousMadness);
        BodyPart weakened = WeakenLowestNormalPart(out float hpBeforeWeaken);
        List<FearRollbackSnapshot> fearSnapshots = ApplyFearToEnemies(action);

        action.Slot?.PlanningUndo?.Record(
            () =>
            {
                if (weakened?.IsWeakened == true)
                {
                    owner?.RestoreTemporaryWeakenedPart(
                        weakened,
                        hpBeforeWeaken);
                }

                RollbackFear(fearSnapshots);
            });
    }

    private void OnExchangeResolved(ClashExchangeResult exchange)
    {
        if (exchange==null||exchange.WasCancelled||
            exchange.IsTie||exchange.IsContentError||owner==null)
            return;

        BattleAction myAction =
            exchange.FirstAction?.Owner == owner
                ? exchange.FirstAction
                : exchange.SecondAction?.Owner == owner
                    ? exchange.SecondAction
                    : null;
        if (myAction == null)
            return;

        BattleAction opponentAction =
            myAction == exchange.FirstAction
                ? exchange.SecondAction
                : exchange.FirstAction;

        // R7-9: the fixed bleeding passive belongs to ACTUAL ATTACK hits,
        // not every nominally won exchange. Include independently resolved
        // secondary weight-target hits, but never manufacture hits from a
        // cancelled/defensive exchange with no applied DamageContext.
        // 베르세르크스강그르 최고 구간(광기 8 전량 소비) — 적중마다 출혈 +1(소비 뒤라 만개 값이 아니라 기본값 1에 더한다).
        int hitBleeding = (IsBlooming ? 2 : 1) +
                          (IsBerserksgangrTopTier(myAction) ? 1 : 0);
        ApplyShieldBiteWinBleeding(exchange, myAction);
        ApplyPassiveHitBleeding(exchange,myAction,
            exchange.DamageContext,hitBleeding);
        if(exchange.SecondaryDamageContexts!=null)
            foreach(var secondary in exchange.SecondaryDamageContexts)
                if(!object.ReferenceEquals(secondary,exchange.DamageContext))
                    ApplyPassiveHitBleeding(exchange,myAction,
                        secondary,hitBleeding);

        // BLUE NORMAL '승리시' is a real won exchange. A one-sided hit
        // still applies passive Bleeding above, but grants no win-only Madness.
        if(CharacterFixedPassiveContract.IsOlafBlueNormalWin(exchange,myAction))
            AddMadness(1);

        if(CharacterFixedPassiveContract.IsOlafDuelLoss(
            exchange,myAction,opponentAction))
            AddMadness(1);

        // The first winning ATTACK Duel exchange may explode Bleeding once
        // if the canonical source carries the explosion privilege.
        if(exchange.IsDuelExchange&&!exchange.IsOneSided&&
           CharacterFixedPassiveContract.IsOlafAttackHit(
               exchange,myAction,exchange.DamageContext))
            TryExplodeBleeding(myAction);
    }

    private void ApplyPassiveHitBleeding(
        ClashExchangeResult exchange,BattleAction action,
        DamageContext hit,int amount)
    {
        if(!CharacterFixedPassiveContract.IsOlafAttackHit(
            exchange,action,hit)||!passiveHitContexts.Add(hit))return;
        ApplyBleeding(hit.Target,hit.TargetPart,amount,
            action,exchange.ExchangeIndex);
    }

    private void OnActionEnd(BattleAction action)
    {
        if (action != null)
            bleedingExplosionActions.Remove(action);
    }

    private void OnBodyPartBreakResolved(BodyPartBreakEventContext context)
    {
        if(CharacterFixedPassiveContract.IsOlafRelevantPartBreak(
            context,owner,battleContext)&&
           passiveCountedBreakEvents.Add(context))
            AddMadness(PartBreakMadnessGain);
    }

    private void ApplyBleeding(
        Character target,
        BodyPart part,
        int amount,
        BattleAction sourceAction = null,
        int sourceExchangeIndex = -1)
    {
        if (target == null || amount <= 0)
            return;

        CombatStatusAnchor anchor = CombatStatusAnchor.Resolve(target, part);
        if (!anchor.IsValid)
            return;

        EffectRequest request = anchor.IsPartAnchor
            ? EffectRequest.BodyPartStatus(
                owner, target, anchor.Part, new Bleeding(amount),
                sourceAction, sourceExchangeIndex)
            : EffectRequest.CharacterStatus(
                owner, target, new Bleeding(amount),
                sourceAction, sourceExchangeIndex);

        if (anchor.IsPartAnchor)
            battleContext?.EffectResolver?.ApplyBodyPartStatus(request);
        else
            battleContext?.EffectResolver?.ApplyCharacterStatus(request);
    }

    private bool TryExplodeBleeding(BattleAction action)
    {
        SkillRulebreakerSettings rule = action?.Skill?.Definition?.Rulebreaker;
        // 1029 §17.1: explosion is a canonical x5, not the stale
        // pre-balance multiplier (currently 0 on both PhaseE duel SOs).
        const int multiplier = 5;

        // 0916 §17.6: 폭발 계수는 미정이다. SO에 값이 들어오기 전에는 실행하지 않는다.
        if (rule?.Enabled != true ||
            !rule.ExplodeBleedingOncePerAction ||
            multiplier <= 0 ||
            action == null ||
            bleedingExplosionActions.Contains(action))
        {
            return false;
        }

        CombatStatusAnchor anchor =
            CombatStatusAnchor.Resolve(action.Target, action.TargetPart);

        Bleeding bleeding = anchor.IsPartAnchor
            ? action.Target?.GetPartStatus<Bleeding>(anchor.Part)
            : action.Target?.GetStatus<Bleeding>();

        if (!anchor.IsValid || bleeding == null || bleeding.Stack <= 0)
            return false;

        bleedingExplosionActions.Add(action);
        int stack = bleeding.ConsumeAll();

        if (anchor.IsPartAnchor)
            action.Target.RemovePartStatus(anchor.Part, bleeding, StatusEffectRemoveReason.Manual);
        else
            action.Target.RemoveStatus(bleeding, StatusEffectRemoveReason.Manual);

        DamageRequest request =
            DamageRequest.Custom(
                DamageType.BleedExplosion,
                owner,
                action.Target,
                anchor.Part,
                stack * multiplier,
                1f,
                canBreakPart: false,
                applyMomentum: false,
                applyGuard: false,
                sourceAction: action);

        request.ApplyAttackerModifiers = false;
        request.ApplyTargetModifiers = false;
        battleContext?.ResolveDamageManager()?.ApplyDamageContext(request);
        return true;
    }

    private void ApplyBloomingWound(BattleAction action)
    {
        ApplyBleeding(
            action.Target,
            action.TargetPart,
            3 + MadnessStage,
            action,
            action?.CurrentRollIndex ?? -1);
    }

    private void ApplyBurstingMadness(BattleAction action)
    {
        AddMadness(2);

        CombatStatusAnchor anchor =
            CombatStatusAnchor.Resolve(action.Target, action.TargetPart);

        int bleeding = anchor.IsPartAnchor
            ? action.Target?.GetPartStatus<Bleeding>(anchor.Part)?.Stack ?? 0
            : action.Target?.GetStatus<Bleeding>()?.Stack ?? 0;

        int damage = CurrentMadness * 5 + Mathf.Max(0, bleeding);
        if (damage <= 0 || action.Target == null)
            return;

        DamageRequest request =
            DamageRequest.Custom(
                action.TargetPart == null ? DamageType.Direct : DamageType.SkillPart,
                owner,
                action.Target,
                action.TargetPart,
                damage,
                1f,
                canBreakPart: false,
                applyMomentum: false,
                applyGuard: true,
                sourceAction: action);

        battleContext?.ResolveDamageManager()?.ApplyDamageContext(request);
    }

    private BodyPart WeakenLowestNormalPart(out float hpBeforeWeaken)
    {
        BodyPart selected = null;
        hpBeforeWeaken = 0f;

        if (owner?.BodyParts == null)
            return null;

        foreach (BodyPart part in owner.BodyParts)
        {
            if (part == null || part.IsBroken || part.IsWeakened)
                continue;

            if (selected == null ||
                part.PartHP < selected.PartHP ||
                (Mathf.Approximately(part.PartHP, selected.PartHP) &&
                 GetBlotoTiePriority(part.Type) < GetBlotoTiePriority(selected.Type)))
            {
                selected = part;
            }
        }

        if (selected != null)
        {
            hpBeforeWeaken = selected.PartHP;
            owner.WeakenPart(selected, owner, null);
        }

        return selected;
    }

    private static int GetBlotoTiePriority(PartType type)
    {
        return type switch
        {
            PartType.LEFT_HAND => 0,
            PartType.RIGHT_HAND => 1,
            PartType.LEGS => 2,
            PartType.HEAD => 3,
            _ => 99
        };
    }

    public const string BlotoChoicePrefix = "olaf.bloto.target.";

    // 규칙서 17.4 — 블로토의 공포는 플레이어가 고른 적 1명에게 건다(조준 도사림).
    IReadOnlyList<ActionPlanningChoiceOption> IActionPlanningChoiceRule.GetPlanningChoices(
        ActionPlanningSkillContext context)
    {
        if (context.Owner != owner ||
            context.Skill?.Definition?.SkillId != OlafSkillIds.Bloto ||
            battleContext?.Enemies == null)
        {
            return System.Array.Empty<ActionPlanningChoiceOption>();
        }

        List<ActionPlanningChoiceOption> options = new();
        for (int i = 0; i < battleContext.Enemies.Count; i++)
        {
            Character enemy = battleContext.Enemies[i];
            if (enemy == null || enemy.IsDead)
                continue;

            options.Add(new ActionPlanningChoiceOption(
                BlotoChoicePrefix + i,
                $"{i + 1}. {enemy.Data?.CharacterName ?? enemy.name}"));
        }

        return options;
    }

    // 선택이 없으면(자동 계획 · 구 경로) 살아 있는 첫 적.
    private Character ResolveBlotoTarget(BattleAction action)
    {
        IReadOnlyList<Character> enemies = battleContext?.Enemies;
        if (enemies == null)
            return null;

        string choice = action?.Slot?.PlanningChoiceId;
        if (!string.IsNullOrEmpty(choice) &&
            choice.StartsWith(BlotoChoicePrefix, System.StringComparison.Ordinal) &&
            int.TryParse(
                choice.Substring(BlotoChoicePrefix.Length), out int index) &&
            index >= 0 && index < enemies.Count &&
            enemies[index] != null && !enemies[index].IsDead)
        {
            return enemies[index];
        }

        foreach (Character enemy in enemies)
            if (enemy != null && !enemy.IsDead)
                return enemy;

        return null;
    }

    private List<FearRollbackSnapshot> ApplyFearToEnemies(BattleAction action)
    {
        List<FearRollbackSnapshot> snapshots = new();
        Character chosen = ResolveBlotoTarget(action);
        if (chosen == null)
            return snapshots;

        foreach (Character enemy in new[] { chosen })
        {
            if (enemy == null || enemy.IsDead)
                continue;

            OlafFearStatus existing = enemy.GetStatus<OlafFearStatus>();
            snapshots.Add(
                new FearRollbackSnapshot(
                    enemy,
                    existing != null,
                    existing?.Duration ?? 0));

            battleContext.EffectResolver?.ApplyCharacterStatus(
                EffectRequest.CharacterStatus(
                    owner,
                    enemy,
                    new OlafFearStatus(
                        OlafFearStatus.DefaultDuration),
                    action));
        }

        return snapshots;
    }

    private void RollbackFear(List<FearRollbackSnapshot> snapshots)
    {
        if (snapshots == null)
            return;

        foreach (FearRollbackSnapshot snapshot in snapshots)
        {
            Character target = snapshot.Target;
            if (target == null)
                continue;

            OlafFearStatus current = target.GetStatus<OlafFearStatus>();
            if (current != null)
                target.RemoveStatus(current, StatusEffectRemoveReason.Manual);

            if (snapshot.HadFear)
            {
                target.AddStatus(
                    new OlafFearStatus(
                        snapshot.PreviousDuration),
                    owner);
            }
        }
    }

    private readonly struct FearRollbackSnapshot
    {
        public Character Target { get; }
        public bool HadFear { get; }
        public int PreviousDuration { get; }

        public FearRollbackSnapshot(
            Character target,
            bool hadFear,
            int previousDuration)
        {
            Target = target;
            HadFear = hadFear;
            PreviousDuration =
                previousDuration < 0
                    ? StatusEffect.InfiniteDuration
                    : Mathf.Max(
                        0,
                        previousDuration);
        }
    }
}