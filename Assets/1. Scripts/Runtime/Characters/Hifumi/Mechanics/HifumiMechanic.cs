using ProjectAbyss.Abilities;
using System.Collections.Generic;
using UnityEngine;

public readonly struct HifumiCounterPreview
{
    public HifumiCounterPreview(
        bool enabled,
        int counterCount,
        int counterPower,
        int boneGain,
        int heal,
        bool consumeAllBone,
        bool weaken,
        bool breakPart,
        int momentumPush)
    {
        Enabled = enabled;
        CounterCount = counterCount;
        CounterPower = counterPower;
        BoneGain = boneGain;
        Heal = heal;
        ConsumeAllBone = consumeAllBone;
        Weaken = weaken;
        BreakPart = breakPart;
        MomentumPush = momentumPush;
    }

    public bool Enabled { get; }
    public int CounterCount { get; }
    public int CounterPower { get; }
    public int BoneGain { get; }
    public int Heal { get; }
    public bool ConsumeAllBone { get; }
    public bool Weaken { get; }
    public bool BreakPart { get; }
    public int MomentumPush { get; }
}

/// <summary>
/// Phase D-3 Hifumi core runtime.
/// 0916 Source of Truth:
/// - Bone 0..500 / tier 0..5 / bloom=500
/// - FinalHpDamage 1:1 bone gain
/// - Duel/Normal counter gates split
/// - Canonical counter Chinchiro resolver
/// - 1·2·3 catastrophe = forced loss + self 60 + counter +1
/// - Bold Judgment OnUse + OnClashEnd
/// - Next-turn non-stacking Duel governor (amount is data/Unset)
/// </summary>
public sealed class HifumiMechanic :
    CombatMechanic,
    ICharacterUniqueGaugeProvider,
    IChinchiroOutcomeOverride,
    IFervorTurnEndGainModifier,
    IForcedRollFailureRule,
    IForcedRollJudgmentRule,
    IActionPlanningChoiceRule,
    IExchangeContinuationRule, IAbilityExecutionScopeProvider
{
    public HifumiCounterExecutionContext CurrentCounterExecution { get; private set; }
    public string WeaponInstanceId=>string.Empty;
    public void CaptureAbilityFacts(BattleAction action,IDictionary<FactKey,int> facts)
    {
        long id=LiveSlotQuery.ActorRuntimeId(owner);
        facts[new FactKey(id,ConditionScope.Actor,ConditionFact.ResourceAmount,"hifumi.bone")]=bone;
        facts[new FactKey(id,ConditionScope.Actor,ConditionFact.ResourceAmount,"hifumi.advance")]=advanceBone;
        if(CurrentCounterExecution!=null)foreach(var fact in CurrentCounterExecution.StartFacts)
            facts[new FactKey(id,ConditionScope.Actor,ConditionFact.ResourceAmount,"counter.start/"+fact.Key)]=(int)fact.Value;
    }
    public const int MaxBone = 500;
    public const int BonePerTier = 100;
    public const int MaxBoneTier = 5;
    public const int BloomThreshold = 500;
    public const int HifumiSelfDamage = 60;
    public const int CleanseAllBoneCost = 100;     // 19.5 물에 흘려보내기
    public const int RecklessBetThreshold = 70;    // 19.5 모 아니면 도 문턱
    public const int RecklessBetBoneCost = 70;
    public const int RecklessBetAdvanceGain = 40;
    public const int RecklessBetFractureAmount = 3;
    public const int RaiseStakePowerCap = 4;       // 19.5 웃돈 위력 누적 상한
    public const int RaiseStakeBonePayment = 30;

    private const int DuelCounterBasePower = 8;
    public const int NormalCounterBasePower = 4;
    public const int HifumiBasePowerBonus = 1;
    private const int CounterSafetyLimit = 64;

    private int bone;
    // 0922 §19.1: 가불은 실제 뼈와 완전히 분리된 턴 한정 자원이다.
    // BoneBand에는 들어가지 않고, 비용/보유 조건에는 먼저 사용하며, 만개 조건에는 합산한다.
    private int advanceBone;
    // Hifumi-exclusive Blood Price N/T: a hit-accrual modifier, NOT actual Bone.
    // Never changes BoneBand and never multiplies direct grants.
    private int bloodPriceThisTurn;
    private int bloodPriceNextTurn;
    private int catastropheSelfDamageDepth;
    // Hifumi-exclusive provocation, intentionally not a generic StatusEffect.
    // Each entry counts hostile attack ACTIONS, never individual dice rolls.
    private readonly System.Collections.Generic.Dictionary<BodyPart,int>
        provocationActive=new();
    private readonly System.Collections.Generic.Dictionary<BodyPart,int>
        provocationNextTurn=new();

    public void QueueProvocationNextTurn(BodyPart part,int actions)
    {
        if(actions<=0||part==null||owner==null||part.Owner!=owner||
            part.IsBroken||owner.IsDead)return;
        provocationNextTurn.TryGetValue(part,out int prior);
        provocationNextTurn[part]=Mathf.Min(9999,prior+actions);
    }
    public System.Collections.Generic.IReadOnlyDictionary<BodyPart,int>
        GetActiveProvocationSnapshot()
    {
        var copy=new System.Collections.Generic.Dictionary<BodyPart,int>();
        if(owner==null||owner.IsDead)return copy;
        foreach(var kv in provocationActive)
            if(kv.Key!=null&&kv.Key.Owner==owner&&!kv.Key.IsBroken&&
               owner.IsValidTargetPart(kv.Key)&&kv.Value>0)
                copy[kv.Key]=kv.Value;
        return copy;
    }
    private void ActivateQueuedProvocation()
    {
        provocationActive.Clear();
        if(owner!=null&&!owner.IsDead)
            foreach(var kv in provocationNextTurn)
                if(kv.Key!=null&&kv.Key.Owner==owner&&!kv.Key.IsBroken&&
                   owner.IsValidTargetPart(kv.Key)&&kv.Value>0)
                    provocationActive[kv.Key]=kv.Value;
        provocationNextTurn.Clear();
    }

    private readonly HifumiEngraveRunProgression localEngraveProgress = new();

    // E 판돈을 올리다 — 전투 동안 영구 누적, 전투 종료 시 Mechanic 수명과 함께 초기화.
    private int raiseStakePowerBonus;
    private int raiseStakeEnergyIncrease;

    private bool pokerFaceActive;
    private bool engraveBoneActive;
    private bool? lastBoldJudgmentPaid;
    private bool boldJudgmentTracking;
    private int boldJudgmentHpDamageTaken;
    private int boldJudgmentStaggerDamageTaken;
    private bool engraveCompleteBlockTracking;
    private int engraveHpDamageTaken;
    private int engraveStaggerDamageTaken;

    // [0917_CONFIRMED_GAP:HIFUMI_C_FIELDS]
    // 무모한 베팅(C): 뼈<70 사용 1회당 다음 턴 받는 HP 피해 +3.
    // 같은 턴 여러 번 발동하면 공통 상태 문법처럼 합산한다.
    private int recklessBetIncomingDamagePenaltyQueued;
    private int recklessBetIncomingDamagePenaltyActive;

    private bool trickActive;
    private bool forceTrickFailure;

    private bool governorQueued;
    private int governorActivePenalty;
    private int governorVerificationPenalty = -1;

    // §19.3(11-19): 합(맞붙은 교환)에서 나온 대실패의 교환 번호 — 그 교환의 반격 굴림이 강화 반격이 된다.
    private readonly Dictionary<long, HashSet<int>>
        catastropheCounterBonusByAction = new();

    // J 굴림 도감: 같은 합에서 나온 대실패 하나당 그 합의 모든 반격 굴림 위력 +1.
    private readonly Dictionary<long, int>
        counterPowerBonusByAction = new();

    private readonly HashSet<string>
        processedCatastrophes = new();

    // R6 experiment: default stays legacy synchronous counter.
    private bool deferCountersToR6;

    public bool TryEnableR6DeferredCounters()
    {
        if(!IsRegistered || battleContext?.Services?.ReactionScheduler==null ||
            battleContext.Services.SpecialistReactionRegistry==null)
            return false;
        deferCountersToR6=true;
        return true;
    }

    public void DisableR6DeferredCounters() => deferCountersToR6=false;

    private bool TryQueueR6Counter(BattleAction source,Character target,
        BodyPart part,IReadOnlyList<bool> rolls,bool reward,int bonus,
        ProjectAbyss.Abilities.ReactionTimingCheckpoint checkpoint)
    {
        var service=battleContext?.Services;
        var scheduler=service?.ReactionScheduler;
        var registry=service?.SpecialistReactionRegistry;
        if(!deferCountersToR6 || scheduler==null || registry==null ||
           source==null || source.ActionId<=0 || target==null ||
           rolls==null || rolls.Count<=0 || owner==null)
            return false;
        long id=scheduler.AllocateRequestId();
        var skillId=source.Skill?.Definition?.SkillId ??
            source.Skill?.SkillName ?? "HifumiCounterSequence";
        var request=new ProjectAbyss.Abilities.ReactionRequest(
            id,source.ActionId,source.ActionId,id,source.ActionId,
            ProjectAbyss.Abilities.LiveSlotQuery.ActorRuntimeId(owner),
            skillId,checkpoint,0,id);
        bool registered=registry.TryRegister(request,
            () => IsRegistered && owner!=null && !owner.IsDead &&
                source.OwnerPart!=null && !source.OwnerPart.IsBroken &&
                target!=null && !target.IsDead &&
                (part==null || part.Owner==target && !part.IsBroken),
            () => ResolveCounterSequence(source,target,part,rolls,reward,bonus),
            out var reason);
        if(!registered)
        {
            Debug.LogWarning("[R6-Hifumi] Registry refused "+reason);
            return false;
        }
        if(!scheduler.TrySchedule(request))
        {
            registry.CancelUnscheduled(id);
            Debug.LogWarning("[R6-Hifumi] Queue refused; use original immediate path.");
            return false;
        }
        return true;
    }

    public int Bone => bone;
    public int AdvanceBone => advanceBone;
    public int BloodPriceThisTurn => bloodPriceThisTurn;

    public void GrantBloodPriceForTurn(int amount)
    {
        if(amount>0)bloodPriceThisTurn+=amount;
    }
    public void QueueBloodPriceNextTurn(int amount)
    {
        if(amount>0)bloodPriceNextTurn+=amount;
    }
    public int SpendableBone => Mathf.Max(0, bone) + Mathf.Max(0, advanceBone);
    public int BoneBand => Mathf.Clamp(bone / BonePerTier, 0, MaxBoneTier);
    public int BoneTier => BoneBand;
    public bool IsBloom => SpendableBone >= BloomThreshold;

    private HifumiEngraveRunProgression EngraveProgress =>
        battleContext?.RunProgression?.HifumiEngrave ??
        localEngraveProgress;

    public int EngraveStage => EngraveProgress?.Stage ?? 1;
    public HifumiEngraveBranch EngraveBranch =>
        EngraveProgress?.Branch ?? HifumiEngraveBranch.None;
    public int EngraveRollCount => Mathf.Clamp(EngraveStage, 1, 4);
    public int EngraveEnergyCost => EngraveStage >= 3 ? 1 : 0;
    public bool EngraveCounterEnabled =>
        EngraveStage <= 1 || EngraveBranch != HifumiEngraveBranch.Victory;

    // ── 12-21 일자상전 성장 · 단계 보상(규칙서 19.5) ──
    // 굴림별 기본위력 15 / 12 / 13 / 11(1굴림 15는 곡선 예외) — 카드 BasePower(15) 대비 차이로 적용한다.
    private static readonly int[] EngraveRollBasePower = { 15, 12, 13, 11 };
    public static int EngraveRollBaseDelta(int exchangeIndex) =>
        exchangeIndex <= 0 || exchangeIndex >= EngraveRollBasePower.Length
            ? 0
            : EngraveRollBasePower[exchangeIndex] - EngraveRollBasePower[0];

    /// <summary>다음 단계로 가는 임계치 — 2굴림 8 · 3굴림 12 · 4굴림 18 / 강화 ① 6 · 9 · 14 / ② 5 · 8 · 12. 4단계 = 0(더 없음).</summary>
    public static int EngraveThreshold(int stage, int upgradeLevel) => stage switch
    {
        1 => upgradeLevel >= 2 ? 5 : upgradeLevel == 1 ? 6 : 8,
        2 => upgradeLevel >= 2 ? 8 : upgradeLevel == 1 ? 9 : 12,
        3 => upgradeLevel >= 2 ? 12 : upgradeLevel == 1 ? 14 : 18,
        _ => 0
    };

    private int EngraveUpgradeLevel =>
        battleContext?.SkillUpgrades?.GetLevel(HifumiSkillIds.EngraveBody) ?? 0;
    public int CurrentEngraveThreshold => EngraveThreshold(EngraveStage, EngraveUpgradeLevel);

    // 이번 합에서 일자상전이 이긴 · 진 교환 수(행동별) · 4단계 패배 축 1패 핏값(이번 합 동안)
    private readonly Dictionary<long, (int wins, int losses)> engraveClashTally = new();
    private readonly Dictionary<long, int> engraveClashBloodPrice = new();
    public const int EngraveVictoryStage2AllWinAdvance = 40;
    public const int EngraveVictoryStage3WinAdvance = 20;
    public const int EngraveVictoryStage4WinAdvance = 25;
    public const int EngraveDefeatStage2LossBone = 20;
    public const int EngraveDefeatStage3LossBone = 25;
    public const int EngraveDefeatStage4FirstLossBloodPrice = 10;
    public const int EngraveDefeatStage4LossBone = 30;

    public int RaiseStakePowerBonus => raiseStakePowerBonus;
    public int RaiseStakeEnergyIncrease => raiseStakeEnergyIncrease;
    public bool RaiseStakeLocked => raiseStakeEnergyIncrease >= 4;

    public bool GovernorQueued => governorQueued;
    public int ActiveGovernorPenalty => governorActivePenalty;
    /// <summary>마지막 과감한 판단의 사용시 뼈 지불 결과. null = 이번 전투에 아직 안 씀.</summary>
    public bool? LastBoldJudgmentPaid => lastBoldJudgmentPaid;

    public HifumiCardRuleSettings CardRules => owner?.Data?.HifumiCardRules ?? unconfiguredCardRules;
    private readonly HifumiCardRuleSettings unconfiguredCardRules = new();

    public string GaugeLabel => "뼈";
    public float GaugeNormalized => (float)bone / MaxBone;
    public string GaugeValueText =>
        $"{bone}/{MaxBone}" +
        (advanceBone > 0 ? $" · 가불 {advanceBone}" : string.Empty) +
        (IsBloom ? " · 만개" : string.Empty);
    public int GaugeStateVersion =>
        bone ^ (advanceBone << 10) ^ (EngraveStage << 24);

    public override string MechanicName =>
        "Hifumi Bone / Chinchiro / Counter";

    public override void OnRegister()
    {
        SubscribeToBattleEvent(
            () => battleEvent.OnTurnStart += OnTurnStart,
            () => battleEvent.OnTurnStart -= OnTurnStart,
            "OnTurnStart");

        SubscribeToBattleEvent(
            () => battleEvent.OnTurnEnd += OnTurnEnd,
            () => battleEvent.OnTurnEnd -= OnTurnEnd,
            "OnTurnEnd");

        SubscribeToBattleEvent(
            () => battleEvent.OnBattleEnded += OnBattleEndedEngraveGrowth,
            () => battleEvent.OnBattleEnded -= OnBattleEndedEngraveGrowth,
            "OnBattleEnded");

        SubscribeToBattleEvent(
            () => battleEvent.OnActionStart += OnActionStart,
            () => battleEvent.OnActionStart -= OnActionStart,
            "OnActionStart");

        SubscribeToBattleEvent(
            () => battleEvent.OnExchangeResolved += OnExchangeResolved,
            () => battleEvent.OnExchangeResolved -= OnExchangeResolved,
            "OnExchangeResolved");

        SubscribeToBattleEvent(
            () => battleEvent.OnClashResolved += OnClashResolved,
            () => battleEvent.OnClashResolved -= OnClashResolved,
            "OnClashResolved");

        SubscribeToBattleEvent(
            () => battleEvent.OnDamageEventResolved += OnDamageResolved,
            () => battleEvent.OnDamageEventResolved -= OnDamageResolved,
            "OnDamageEventResolved");
    }

    public override void OnUnregister()
    {
        bone = 0;
        advanceBone = 0;
        bloodPriceThisTurn = 0;
        bloodPriceNextTurn = 0;
        catastropheSelfDamageDepth = 0;
        provocationActive.Clear();
        provocationNextTurn.Clear();
        raiseStakePowerBonus = 0;
        raiseStakeEnergyIncrease = 0;
        localEngraveProgress.Reset();
        pokerFaceActive = false;
        engraveBoneActive = false;
        lastBoldJudgmentPaid = null;
        boldJudgmentTracking = false;
        boldJudgmentHpDamageTaken = 0;
        boldJudgmentStaggerDamageTaken = 0;
        engraveCompleteBlockTracking = false;
        engraveHpDamageTaken = 0;
        engraveStaggerDamageTaken = 0;
        engraveStaggerDamageTaken = 0;
        recklessBetIncomingDamagePenaltyQueued = 0;
        recklessBetIncomingDamagePenaltyActive = 0;
        trickActive = false; // [0917_CONFIRMED_GAP:HIFUMI_C_RESET]
        forceTrickFailure = false;
        governorQueued = false;
        governorActivePenalty = 0;
        governorVerificationPenalty = -1;
        catastropheCounterBonusByAction.Clear();
        counterPowerBonusByAction.Clear();
        processedCatastrophes.Clear();
        deferCountersToR6=false;
    }

    /// <summary>
    /// Hifumi pure power is resolved in HifumiRuntimeSkills so it affects both
    /// judgment and damage. This hook intentionally does not add the old +1 or
    /// Goldan +tier*4 judgment-only modifier.
    /// </summary>
    public override int ModifyRoll(
        BattleAction action,
        int roll) => roll;

    public int ResolveDuelBasePowerAdjustment(
        string skillId)
    {
        int adjustment = -Mathf.Max(0, governorActivePenalty);

        if (skillId == HifumiSkillIds.Goldan)
            adjustment -= BoneBand * 4;

        if (skillId == HifumiSkillIds.RaiseStake)
            adjustment += Mathf.Max(0, raiseStakePowerBonus);

        return adjustment;
    }

    public override int ModifyDamageTaken(
        DamageContext context,
        int damage)
    {
        if (context == null ||
            context.Target != owner ||
            damage <= 0)
        {
            return damage;
        }

        // [0917_CONFIRMED_GAP:HIFUMI_C_DAMAGE]
        // 두 효과는 같은 flat HP damage 축이므로 먼저 대수합한 뒤 한 번만 clamp한다.
        // 무모한 베팅의 +3은 '교환당' 규칙이므로 Action 기반 피해에만 적용한다.
        int flatModifier = 0;
        // 1029 Poker Face reduces every hit (not just action-based damage).
        if(pokerFaceActive)
            flatModifier-=4;
        // The old Reckless Bet penalty is exchange-scoped.
        if(context.Action!=null)
            flatModifier+=Mathf.Max(0,recklessBetIncomingDamagePenaltyActive);

        return Mathf.Max(0, damage + flatModifier);
    }

    public int ModifyTurnEndFervorGain(
        MomentumState finalState,
        int currentGain)
    {
        if (finalState == MomentumState.Disadvantage ||
            finalState == MomentumState.LastStand)
        {
            return Mathf.Max(currentGain, 3);
        }

        return currentGain;
    }

    bool IForcedRollFailureRule.IsForcedRollFailure(
        BattleAction action,
        RollResult rollResult,
        out string reason)
    {
        reason = string.Empty;

        if (action?.Owner != owner ||
            rollResult == null ||
            rollResult.ResolverType != SkillResolverType.Chinchiro ||
            rollResult.ChinchiroCombination != ChinchiroCombination.Hifumi)
        {
            return false;
        }

        // §19.3(11-19): 대실패는 더 이상 강제 패배 / 실패가 아니다 — 친치로 값 −18로 정상 판정한다.
        // 그래서 상대의 승리시 · 히후미의 패배시가 일반 교환과 같은 경로로 돈다.
        // (0922 H 운명을 흔들다도 원래부터 강제 실패 대상이 아니었다.)
        return false;
    }

    // §19.3(11-19): 대실패는 일방 굴림에서도 값 −18로 때린다(강제 실패 없음).
    bool IForcedRollFailureRule.AppliesToOneSidedRoll(BattleAction action) => false;

    bool IForcedRollJudgmentRule.TryGetForcedRollJudgment(
        BattleAction action,
        RollResult rollResult,
        out ForcedRollJudgmentDirective directive,
        out string reason)
    {
        directive = ForcedRollJudgmentDirective.None;
        reason = string.Empty;

        if (action?.Owner != owner ||
            action.Skill?.Definition?.SkillId != HifumiSkillIds.ShakeFate ||
            rollResult?.ResolverType != SkillResolverType.Chinchiro)
        {
            return false;
        }

        if (rollResult.ChinchiroCombination == ChinchiroCombination.Arashi ||
            rollResult.ChinchiroCombination == ChinchiroCombination.Shigoro)
        {
            directive = ForcedRollJudgmentDirective.ForceWin;
            reason = "0922 H 운명을 흔들다: Arashi/Shigoro auto-win";
            return true;
        }

        // Moku/Blank/1·2·3은 정상 비교.
        return false;
    }

    int IExchangeContinuationRule.ModifyOpponentRemainingRollCount(
        BattleAction winnerAction,
        BattleAction opponentAction,
        int currentRemainingRollCount)
    {
        if (winnerAction?.Owner != owner ||
            winnerAction.Skill?.Definition?.SkillId != HifumiSkillIds.ShakeFate ||
            winnerAction.LastRollResult?.ChinchiroCombination != ChinchiroCombination.Arashi)
        {
            return currentRemainingRollCount;
        }

        // 0922 H: Arashi 자동 승리 뒤 상대의 다음 굴림 하나를 무효화.
        return Mathf.Max(0, currentRemainingRollCount - 1);
    }

    public override bool CanUseSkill(BodyPart part, Skill skill)
    {
        if (skill == null)
            return false;

        string id = skill.Definition?.SkillId;

        // 0922 K/L/M은 슬롯 구조는 확정됐지만 수치 핵심이 아직 (미정).
        // default Duel cost/base로 조용히 플레이되는 것을 막는다.
        if (HifumiSkillIds.HasPendingCanonicalRuntimeNumbers(id))
            return false;

        if (id == HifumiSkillIds.RaiseStake && RaiseStakeLocked)
            return false;

        return true;
    }

    public void ExecuteSkill(BattleAction action)
    {
        if (action?.Owner != owner)
            return;

        ExecuteSkillId(
            action.Skill?.Definition?.SkillId,
            action);
    }

    public void ExecuteSkillForVerification(string skillId)
    {
        ExecuteSkillId(skillId, null);
    }

    private void ExecuteSkillId(
        string id,
        BattleAction action)
    {
        if (id == HifumiSkillIds.PokerFace)
        {
            bool before = pokerFaceActive;
            int priceBefore = bloodPriceThisTurn;
            pokerFaceActive = true;
            // Current PhaseE provisional +4; 1029 canon explicitly says
            // Poker Face Blood Price amount is still undecided.
            GrantBloodPriceForTurn(4);
            action?.Slot?.PlanningUndo?.Record(() =>
            {
                pokerFaceActive = before;
                bloodPriceThisTurn = priceBefore;
            });
        }
        else if (id == HifumiSkillIds.EngraveBone)
        {
            bool before = engraveBoneActive;
            engraveBoneActive = true;

            action?.Slot?.PlanningUndo?.Record(
                () => engraveBoneActive = before);
        }
        else if (id == HifumiSkillIds.GiveFlesh)
        {
            int boneBefore = bone;

            DeferredStatusEffect deferredBefore =
                FindDeferredStatus(StatusEffectId.Rupture);

            int deferredStackBefore =
                deferredBefore?.Stack ?? 0;

            int deferredDurationBefore =
                deferredBefore?.PendingDuration ?? 0;

            AddBone(100);
            QueueNextTurnRupture();

            action?.Slot?.PlanningUndo?.Record(
                () =>
                {
                    bone = boneBefore;

                    DeferredStatusEffect current =
                        FindDeferredStatus(StatusEffectId.Rupture);

                    if (deferredStackBefore <= 0)
                    {
                        if (current != null)
                            owner?.RemoveStatus(current);
                    }
                    else if (current != null)
                    {
                        current.RestorePendingStateForPlanning(
                            deferredStackBefore,
                            deferredDurationBefore);
                    }
                });
        }
        else if (id == HifumiSkillIds.FoldHand)
        {
            if (SpendableBone >= 100)
            {
                int boneBefore = bone;
                int advanceBefore = advanceBone;
                int hpBefore = owner?.CurrentHP ?? 0;

                List<BodyPart> parts = new();
                List<float> partHp = new();
                List<float> partMaxHp = new();
                List<BodyPartState> partStates = new();

                if (owner?.BodyParts != null)
                {
                    foreach (BodyPart part in owner.BodyParts)
                    {
                        if (part == null)
                            continue;

                        parts.Add(part);
                        partHp.Add(part.PartHP);
                        partMaxHp.Add(part.MaxPartHP);
                        partStates.Add(part.State);
                    }
                }

                ConsumeBone(100);
                owner?.RestoreCurrentHP(70,action?.OwnerPart);

                action?.Slot?.PlanningUndo?.Record(
                    () =>
                    {
                        bone = boneBefore;
                        advanceBone = advanceBefore;

                        if (owner?.RuntimeStatus != null)
                        {
                            owner.RuntimeStatus.currentHP =
                                Mathf.Clamp(
                                    hpBefore,
                                    0,
                                    owner.MaxCombatHP);
                        }

                        for (int i = 0; i < parts.Count; i++)
                        {
                            owner?.SetBodyPartStateForDebug(
                                parts[i],
                                partHp[i],
                                partMaxHp[i],
                                partStates[i],
                                clearNonStructuralStatuses: false);
                        }
                    });
            }
        }
        else if (id == HifumiSkillIds.GamblerMove)
        {
            int burned = SpendableBone;
            ConsumeAllBonePaymentResources();
            owner?.AddTurnClashPowerBonus(
                HifumiNativeRules.GamblingPowerFromBoneBurned(burned));
        }
        else if (id == HifumiSkillIds.AllIn)
        {
            ResolveAllIn();
        }
        else if (id == HifumiSkillIds.Trick)
        {
            // §19.8 속임수 — 발동할 때 고른 결과(시고로 / 대실패)로 그 턴 모든 친치로를 고정.
            // 선택이 없으면(자동 계획 · 구 경로) 시고로(11-19 사용자 — 자동 선택 기준은 추후).
            trickActive = true;
            forceTrickFailure =
                action?.Slot?.PlanningChoiceId == TrickChoiceCatastrophe;
        }
        else if (id == HifumiSkillIds.CleanseAll)
        {
            // 규칙서 19.5 물에 흘려보내기 — 뼈 100을 크게 치르고(가불 우선) 자신에게 걸린
            // 부정적 효과를 전부 제거한다. 긍정 효과는 유지, 부위 상태는 대상이 아니다.
            if (!ConsumeBone(CleanseAllBoneCost))
                return;

            if (owner?.StatusEffects != null)
            {
                List<StatusEffect> remove = new();
                foreach (StatusEffect status in owner.StatusEffects)
                {
                    if (status != null && SkillEffectCondition.IsNegative(status))
                        remove.Add(status);
                }

                foreach (StatusEffect status in remove)
                {
                    owner.RemoveStatus(
                        status,
                        StatusEffectRemoveReason.Cleared);
                }
            }
        }
    }

    public void ResolveCounterSequenceForVerification(
        BattleAction sourceAction,
        Character target,
        BodyPart targetPart,
        IReadOnlyList<bool> counterPool) =>
        ResolveCounterSequence(sourceAction, target, targetPart, counterPool, false);

    public void ClearTrickForVerification()
    {
        trickActive = false;
        forceTrickFailure = false;
    }

    public const string TrickChoiceShigoro = "hifumi.trick.shigoro";
    public const string TrickChoiceCatastrophe = "hifumi.trick.catastrophe";

    // §19.8 속임수 선택지 — 위세 발동 UI · TryExecutePrestige(planningChoiceId)가 쓴다.
    IReadOnlyList<ActionPlanningChoiceOption> IActionPlanningChoiceRule.GetPlanningChoices(
        ActionPlanningSkillContext context)
    {
        if (context.Owner != owner ||
            context.Skill?.Definition?.SkillId != HifumiSkillIds.Trick)
        {
            return System.Array.Empty<ActionPlanningChoiceOption>();
        }

        return new[]
        {
            new ActionPlanningChoiceOption(TrickChoiceShigoro, "시고로 (4·5·6) — 이번 턴 친치로 +18"),
            new ActionPlanningChoiceOption(TrickChoiceCatastrophe, "대실패 (1·2·3) — 이번 턴 친치로 −18 · 자해 60 · 뼈 60")
        };
    }

    public void SetTrickOutcomeForTurn(bool forceFailure)
    {
        if (!trickActive)
            return;

        forceTrickFailure = forceFailure;
    }

    public bool TryGetForcedChinchiro(
        out ChinchiroCombination combination)
    {
        if (!trickActive)
        {
            combination = ChinchiroCombination.None;
            return false;
        }

        combination = forceTrickFailure
            ? ChinchiroCombination.Hifumi
            : ChinchiroCombination.Shigoro;
        return true;
    }

    public BoneGrantResult LastBoneGrant { get; private set; }
    public void AddBone(int amount) => GrantBone(amount,BoneGrantReason.DirectCard);
    public BoneGrantResult GrantBone(int amount,BoneGrantReason reason,
        ProjectAbyss.Abilities.EffectCause cause=default)
    {
        int before=bone;
        int requested=Mathf.Max(0,amount);
        bone=(int)System.Math.Min(MaxBone,(long)bone+requested);
        if(CurrentCounterExecution!=null)CurrentCounterExecution.NewlyGrantedResources+=bone-before;
        return LastBoneGrant=new BoneGrantResult(requested,before,bone,reason,cause);
    }

    /// <summary>
    /// 동귀어진 자기 피해가 체력 1 문턱에 막혀 0이 됐을 때 — 맞은 것으로 보고 핏값만 피격 적립으로 받는다(11-18 사용자).
    /// </summary>
    public void GrantBloodPriceOnlyReceivedHit(ProjectAbyss.Abilities.EffectCause cause = default)
    {
        if (bloodPriceThisTurn > 0)
            GrantBone(bloodPriceThisTurn, BoneGrantReason.ReceivedHit, cause);
    }

    public void AddAdvanceBone(int amount)
    {
        if (amount <= 0)
            return;

        // 0922: 가불 자체에는 상한이 없다.
        advanceBone = Mathf.Max(0, advanceBone + amount);
    }

    /// <summary>
    /// 모든 뼈 비용은 가불을 먼저 지불하고 부족분만 실제 뼈에서 낸다.
    /// </summary>
    public bool ConsumeBone(int amount)
    {
        int value = Mathf.Max(0, amount);
        if (SpendableBone < value)
            return false;

        int advancePaid = Mathf.Min(advanceBone, value);
        advanceBone -= advancePaid;
        value -= advancePaid;

        if (value > 0)
            bone = Mathf.Max(0, bone - value);

        return true;
    }

    public int ConvertAllAdvanceToBone()
    {
        int converted = advanceBone;
        advanceBone = 0;
        if (converted > 0)
            bone = Mathf.Clamp(bone + converted, 0, MaxBone);
        return converted;
    }

    private void ClearAdvanceBone()
    {
        advanceBone = 0;
    }

    private void ConsumeAllBonePaymentResources()
    {
        bone = 0;
        advanceBone = 0;
    }

    public void SetBoneForVerification(int value)
    {
        bone = Mathf.Clamp(value, 0, MaxBone);
    }

    public void SetAdvanceBoneForVerification(int value)
    {
        advanceBone = Mathf.Max(0, value);
    }

    public void ClearAdvanceForVerification() => ClearAdvanceBone();

    public void SetEngraveProgressForVerification(
        int stage,
        HifumiEngraveBranch branch,
        int victoryProgress = 0,
        int defeatProgress = 0)
    {
        EngraveProgress?.SetForVerification(
            stage, branch, victoryProgress, defeatProgress);
    }

    public int GetEngraveRollCountForVerification() => EngraveRollCount;
    public int GetEngraveEnergyCostForVerification() => EngraveEnergyCost;

    public bool IsCompleteBlockForVerification(int hpDamageTaken, int staggerDamageTaken) =>
        hpDamageTaken <= 0 && staggerDamageTaken <= 0;

    public bool ResolveEngraveStage4CompleteBlockForVerification(
        int hpDamageTaken,
        int staggerDamageTaken)
    {
        if (EngraveStage < 4 ||
            EngraveBranch != HifumiEngraveBranch.Victory ||
            hpDamageTaken > 0 ||
            staggerDamageTaken > 0)
        {
            return false;
        }

        ConvertAllAdvanceToBone();
        return true;
    }

    public int ResolveRaiseStakeEnergyCost(int baseCost) =>
        Mathf.Max(0, baseCost) + Mathf.Max(0, raiseStakeEnergyIncrease);

    public int ResolveIncomingDamageForVerification(
        int damage,
        bool lastStand,
        bool pokerFace)
    {
        int result = Mathf.Max(0, damage);

        // LastStand never changes Hifumi damage in 0916.
        if (pokerFace)
            result = Mathf.Max(0, result - 4);

        return result;
    }

    public int ResolveBoneGainForVerification(
        int finalHpDamage,
        bool lastStand,
        bool selfCost,
        bool pokerFaceHit)
    {
        int gain = Mathf.Max(0, finalHpDamage);
        if (pokerFaceHit)
            gain += 4;
        return gain;
    }

    public void ApplyActionStartCostForVerification(string skillId)
    {
        ApplyActionStartCost(skillId);
    }

    public bool ApplyBoldJudgmentClashEndForVerification(
        int lostExchanges)
    {
        // Legacy oracle helper only. 0922 runtime no longer uses exchange loss count.
        return lostExchanges == 0;
    }

    public int EngraveVictoryProgressForVerification => EngraveProgress?.VictoryProgress ?? 0;
    public int EngraveDefeatProgressForVerification => EngraveProgress?.DefeatProgress ?? 0;
    public bool EngraveCompleteBlockTrackingForVerification => engraveCompleteBlockTracking;
    public int EngraveTrackedHpDamageForVerification => engraveHpDamageTaken;
    public int EngraveTrackedStaggerDamageForVerification => engraveStaggerDamageTaken;

    public void ResetEngraveTrackingForVerification()
    {
        engraveCompleteBlockTracking = false;
        engraveHpDamageTaken = 0;
        engraveStaggerDamageTaken = 0;
    }

    public void SetBloodPriceForVerification(int value) => bloodPriceThisTurn = Mathf.Max(0, value);
    public void ApplyCatastropheSelfDamageForVerification() => ApplyCatastropheSelfDamage();

    public bool BoldJudgmentTrackingForVerification => boldJudgmentTracking;
    public int BoldJudgmentTrackedHpDamageForVerification => boldJudgmentHpDamageTaken;
    public int BoldJudgmentTrackedStaggerDamageForVerification => boldJudgmentStaggerDamageTaken;

    public void ResetBoldJudgmentTrackingForVerification()
    {
        boldJudgmentTracking = false;
        boldJudgmentHpDamageTaken = 0;
        boldJudgmentStaggerDamageTaken = 0;
    }

    public bool ApplyBoldJudgmentCompleteBlockForVerification(
        int hpDamageTaken,
        int staggerDamageTaken)
    {
        return TryApplyBoldJudgmentCompleteBlockReward(
            Mathf.Max(0, hpDamageTaken),
            Mathf.Max(0, staggerDamageTaken));
    }

    public void QueueGovernorForVerification(int penalty)
    {
        governorVerificationPenalty = Mathf.Max(0, penalty);
        governorQueued = true;
    }

    public void ActivateGovernorForVerification()
    {
        ActivateQueuedGovernor();
    }

    public HifumiCounterPreview BuildCounterPreviewForVerification(
        string skillId,
        int lostExchanges,
        int boneValue,
        bool sourcePartBroken,
        bool targetAlreadyWeakened)
    {
        bool enabled =
            IsCounterSkillForCurrentRun(skillId) &&
            !sourcePartBroken &&
            lostExchanges > 0;

        if (!enabled)
        {
            return new HifumiCounterPreview(
                false, 0, 0, 0, 0,
                false, false, false, 0);
        }

        int snapshot = Mathf.Clamp(boneValue, 0, MaxBone);
        int tier = Mathf.Clamp(snapshot / BonePerTier, 0, MaxBoneTier);
        bool bloom = snapshot + advanceBone >= BloomThreshold;
        bool normal = HifumiSkillIds.IsNormalCounterSkill(skillId);
        bool yukcham = skillId == HifumiSkillIds.Yukcham;
        bool goldan = skillId == HifumiSkillIds.Goldan;

        int baseCounterPower = normal
            ? NormalCounterBasePower + HifumiBasePowerBonus
            : DuelCounterBasePower + tier + HifumiBasePowerBonus;

        int previewCounterCount =
            goldan && bloom
                ? lostExchanges * 2
                : lostExchanges;

        return new HifumiCounterPreview(
            true,
            previewCounterCount,
            baseCounterPower,
            yukcham ? (tier + 1) * 20 : 0,
            goldan && bloom ? 350 : 0,
            goldan,
            false, // execution authority is not a free Weaken status
            goldan && bloom,
            goldan && bloom ? 25 : 0);
    }

    public void ResolveAllInForVerification(
        ChinchiroCombination first,
        ChinchiroCombination second,
        ChinchiroCombination third)
    {
        ResolveAllIn(new[] { first, second, third });
    }

    public int GetCounterPoolForVerification(
        string skillId,
        int taggedLosses,
        int catastropheCount)
    {
        int tagged = IsCounterSkillForCurrentRun(skillId)
            ? Mathf.Max(0, taggedLosses)
            : 0;
        return tagged + Mathf.Max(0, catastropheCount);
    }

    public int GetCounterAttemptsAfterCatastrophesForVerification(
        int initialCounterCount,
        int catastropheCount)
    {
        return Mathf.Max(0, initialCounterCount) +
               Mathf.Max(0, catastropheCount);
    }

    public bool IsShakeFateCommonCatastropheSuppressedForVerification() => true;

    private void OnTurnStart(int turn)
    {
        pokerFaceActive = false;
        engraveBoneActive = false;
        trickActive = false;
        forceTrickFailure = false;
        bloodPriceThisTurn = bloodPriceNextTurn;
        bloodPriceNextTurn = 0;
        ActivateQueuedProvocation();
        catastropheCounterBonusByAction.Clear();
        counterPowerBonusByAction.Clear();
        processedCatastrophes.Clear();

        // [0917_CONFIRMED_GAP:HIFUMI_C_TURN_START]
        recklessBetIncomingDamagePenaltyActive =
            Mathf.Max(0, recklessBetIncomingDamagePenaltyQueued);
        recklessBetIncomingDamagePenaltyQueued = 0;

        ActivateQueuedGovernor();
    }

    private void ActivateQueuedGovernor()
    {
        governorActivePenalty =
            governorQueued
                ? ResolveConfiguredGovernorPenalty()
                : 0;
        governorQueued = false;
    }

    private void OnTurnEnd(int turn)
    {
        pokerFaceActive = false;
        engraveBoneActive = false;
        trickActive = false;
        forceTrickFailure = false;
        bloodPriceThisTurn = 0;
        provocationActive.Clear();
        recklessBetIncomingDamagePenaltyActive = 0; // [0917_CONFIRMED_GAP:HIFUMI_C_TURN_END]
        governorActivePenalty = 0;
        boldJudgmentTracking = false;
        boldJudgmentHpDamageTaken = 0;
        engraveCompleteBlockTracking = false;
        engraveHpDamageTaken = 0;
        ClearAdvanceBone();
        catastropheCounterBonusByAction.Clear();
        counterPowerBonusByAction.Clear();
        processedCatastrophes.Clear();
    }

    private void OnActionStart(BattleAction action)
    {
        if (action?.Owner != owner)
            return;

        string skillId = action.Skill?.Definition?.SkillId;

        if (skillId == HifumiSkillIds.BoldJudgment)
        {
            boldJudgmentTracking = true;
            boldJudgmentHpDamageTaken = 0;
            boldJudgmentStaggerDamageTaken = 0;
        }

        if (skillId == HifumiSkillIds.EngraveBody &&
            EngraveStage >= 4 &&
            EngraveBranch == HifumiEngraveBranch.Victory)
        {
            engraveCompleteBlockTracking = true;
            engraveHpDamageTaken = 0;
            engraveStaggerDamageTaken = 0;
        }

        ApplyActionStartCost(skillId);
    }

    private void ApplyActionStartCost(string id)
    {
        if (id == HifumiSkillIds.BoldJudgment)
        {
            // §19.6 사용시 — 뼈 지불 시도(가불 우선). 성공 = 페널티 없음 /
            // 실패 = 아무것도 내지 않고 다음 턴 속박 N 1턴 예약. 카드 사용은 그대로 진행한다.
            HifumiCardRuleSettings rules = CardRules;
            bool paid = ConsumeBone(rules.BoldJudgmentBoneCost);
            lastBoldJudgmentPaid = paid;

            if (!paid && rules.BoldJudgmentBindOnFail > 0 && owner != null)
            {
                owner.AddStatus(
                    new DeferredStatusEffect(
                        StatusEffectId.Bind,
                        rules.BoldJudgmentBindOnFail,
                        1),
                    owner);
            }
        }
        else if (id == HifumiSkillIds.RecklessBet)
        {
            // 규칙서 19.5 모 아니면 도 — 실제 뼈 + 가불이 문턱 70 이상이면 뼈 70 지불(가불 우선),
            // 미만이면 가불 40 획득 + 다음 턴 균열 3만큼 1턴. 추가 페널티 없음.
            if (SpendableBone >= RecklessBetThreshold)
            {
                ConsumeBone(RecklessBetBoneCost);
            }
            else
            {
                AddAdvanceBone(RecklessBetAdvanceGain);
                owner?.AddStatus(
                    new DeferredStatusEffect(
                        StatusEffectId.Rupture,
                        RecklessBetFractureAmount,
                        1),
                    owner);
            }
        }
    }

    private void OnDamageResolved(DamageEventResult result)
    {
        DamageContext context = result?.Context;
        if (context == null || context.Target != owner)
            return;

        int finalHpDamage =
            result?.DamageResult?.FinalHpDamage ??
            context.FinalHpDamage;

        // §19.1 완전 차단(과감한 판단 · 몸에 새기다 체득) — 자해(대실패 자해 등 자기 자신이
        // 출처인 피해)는 판정에 넣지 않는다(11-18 사용자). 진 교환 · 상대의 남은 일방타격 피해는
        // 그대로 차단을 깬다.
        bool selfInflicted =
            context.DamageType == DamageType.SelfCost ||
            context.Attacker == owner;

        // A fully blocked exchange must also reject stagger-only damage.
        // Track effective StaggerDamage even when final HP loss is zero.
        int staggerDamage = Mathf.Max(0,context.StaggerDamageApplied);
        if (!selfInflicted)
        {
            if (boldJudgmentTracking)
                boldJudgmentStaggerDamageTaken += staggerDamage;
            if (engraveCompleteBlockTracking)
                engraveStaggerDamageTaken += staggerDamage;
        }
        if (finalHpDamage <= 0)
            return;

        if (!selfInflicted)
        {
            if (boldJudgmentTracking)
                boldJudgmentHpDamageTaken += finalHpDamage;
            if (engraveCompleteBlockTracking)
                engraveHpDamageTaken += finalHpDamage;
        }

        // The 1029 common catastrophe gives direct +60 Bone separately,
        // and its own SelfCost must not ALSO accrue received-hit Bone.
        if(catastropheSelfDamageDepth>0 && context.DamageType==DamageType.SelfCost)
            return;

        // Hifumi-only Blood Price N/T applies solely to genuine received
        // HP injury, after shields and damage reduction.
        GrantBone(HifumiNativeRules.BoneFromReceivedHit(
            finalHpDamage,bloodPriceThisTurn),BoneGrantReason.ReceivedHit,context.Request.SourceCause);
    }

    private void OnExchangeResolved(ClashExchangeResult exchange)
    {
        if (exchange == null || exchange.WasCancelled)
            return;

        BattleAction myAction;
        RollResult myRoll;

        if (exchange.FirstAction?.Owner == owner)
        {
            myAction = exchange.FirstAction;
            myRoll = exchange.FirstRollResult;
        }
        else if (exchange.SecondAction?.Owner == owner)
        {
            myAction = exchange.SecondAction;
            myRoll = exchange.SecondRollResult;
        }
        else
        {
            return;
        }

        if (myAction == null)
            return;

        string skillId = myAction.Skill?.Definition?.SkillId;
        bool isCatastrophe =
            myRoll?.ResolverType == SkillResolverType.Chinchiro &&
            myRoll.ChinchiroCombination == ChinchiroCombination.Hifumi;

        if (isCatastrophe && skillId != HifumiSkillIds.ShakeFate)
        {
            ResolveCatastrophe(
                myAction,
                exchange);

            if (skillId == HifumiSkillIds.RollCompendium &&
                !exchange.IsOneSided &&
                exchange.IsDuelExchange)
            {
                counterPowerBonusByAction.TryGetValue(
                    myAction.ActionId,
                    out int currentBonus);
                counterPowerBonusByAction[myAction.ActionId] =
                    currentBonus + 1;
            }
        }

        if (engraveBoneActive &&
            exchange.LoserAction == myAction)
        {
            AddBone(30);
        }

        if (!exchange.IsOneSided &&
            !exchange.IsTie &&
            skillId == HifumiSkillIds.EngraveBody)
        {
            bool engraveWon = exchange.WinnerAction == myAction;
            EngraveProgress?.RecordExchangeOutcome(
                engraveWon,
                CurrentEngraveThreshold);
            ApplyEngraveExchangeReward(myAction, engraveWon);
        }

        if (!exchange.IsOneSided &&
            !exchange.IsTie &&
            skillId == HifumiSkillIds.RaiseStake)
        {
            if (exchange.WinnerAction == myAction)
            {
                raiseStakePowerBonus =
                    Mathf.Min(RaiseStakePowerCap, raiseStakePowerBonus + 1);
            }
            else if (exchange.LoserAction == myAction)
            {
                // 규칙서 19.5 웃돈 — 패배시 뼈 30 지불 시도(가불 우선 · 부분 지불 없음).
                // 지불에 성공하면 그걸로 끝, 실패하면 이 카드의 빛 비용 +1.
                if (!ConsumeBone(RaiseStakeBonePayment))
                    raiseStakeEnergyIncrease++;
            }
        }

        if (!exchange.IsOneSided &&
            !exchange.IsTie &&
            exchange.WinnerAction == myAction &&
            myAction.ActionType == ActionType.Duel)
        {
            // 0922 자기 제약은 이번 턴 여러 번 이겨도 다음 턴 상태 1개만 예약.
            governorQueued = true;
        }
    }

    private void ResolveCatastrophe(
        BattleAction action,
        ClashExchangeResult exchange)
    {
        if (action == null || exchange == null)
            return;

        string key =
            $"{action.ActionId}:{exchange.ExchangeIndex}:" +
            (exchange.IsOneSided ? "O" : "P");

        if (!processedCatastrophes.Add(key))
            return;

        ApplyCatastropheSelfDamage();

        if (owner == null || owner.IsDead)
            return;

        // §19.3(11-19): 일방 굴림의 대실패는 값 −18로 때린다. 합이 아니므로 강화 반격은 없다 — 자해 D · 뼈 D만.
        if (exchange.IsOneSided)
            return;

        // 합의 대실패 — 그 교환을 지면 반격 굴림 하나가 강화 반격이 된다(OnClashResolved에서 풀을 만든다).
        // 강화 반격 트리거 = 대실패 + 합 패배. −18이어도 이긴 교환이면 강화 반격은 없다.
        if (!catastropheCounterBonusByAction.TryGetValue(
                action.ActionId,
                out HashSet<int> indices))
        {
            indices = new HashSet<int>();
            catastropheCounterBonusByAction[action.ActionId] = indices;
        }

        indices.Add(exchange.ExchangeIndex);
    }

    private void ApplyCatastropheSelfDamage()
    {
        if (owner == null || owner.IsDead)
            return;

        GrantBone(HifumiNativeRules.CatastropheDirectBone,BoneGrantReason.Catastrophe);
        catastropheSelfDamageDepth++;
        try
        {
            // 자해 D는 전체 체력 1 아래로 내리지 않는다. 뼈 D(직접 지급)는 위에서 그대로 받는다.
            int selfDamage=HifumiNativeRules.SelfDamageAboveFloor(owner,HifumiSelfDamage);
            if(selfDamage>0)
                battleContext?.Services?.DamageManager?.ApplyDamageContext(
                    DamageRequest.SelfCost(owner,selfDamage));
        }
        finally
        {
            catastropheSelfDamageDepth--;
        }
    }

    private void OnClashResolved(ClashResultContext clash)
    {
        if (clash?.Exchanges == null || owner == null)
            return;

        BattleAction myAction =
            clash.FirstAction?.Owner == owner
                ? clash.FirstAction
                : clash.SecondAction?.Owner == owner
                    ? clash.SecondAction
                    : null;

        if (myAction == null)
            return;

        ApplyBoldJudgmentClashEndReward(
            clash,
            myAction);

        ApplyEngraveStage4CompleteBlock(
            clash,
            myAction);

        int engraveExtraCounters =
            ResolveEngraveClashEnd(myAction);

        catastropheCounterBonusByAction.TryGetValue(
            myAction.ActionId,
            out HashSet<int> catastropheExchanges);
        catastropheCounterBonusByAction.Remove(
            myAction.ActionId);

        counterPowerBonusByAction.TryGetValue(
            myAction.ActionId,
            out int counterPowerBonus);
        counterPowerBonusByAction.Remove(
            myAction.ActionId);

        if (owner.IsDead ||
            myAction.OwnerPart == null ||
            myAction.OwnerPart.IsBroken)
        {
            return;
        }

        int taggedLosses =
            CountTaggedCounterLosses(
                clash,
                myAction);

        // §19.3(11-19): 반격 풀 = 진 교환 순서대로 일반 / 강화(true).
        // 합에서 대실패로 진 교환은 그 반격 굴림이 강화 반격(따로 +1 없음), 태그 없는 스킬의 합 대실패도 강화 1.
        List<bool> counterPool =
            BuildCounterPool(
                clash,
                myAction,
                catastropheExchanges);

        // 0917 §19 Goldan: Bloom(뼈 500) 상태의 골단 반격 풀은 x2.
        if (myAction.Skill?.Definition?.SkillId == HifumiSkillIds.Goldan &&
            IsBloom)
        {
            counterPool.AddRange(counterPool.ToArray());
        }

        // 12-21 §19.5 일자상전 패배 축 전패 — 반격 굴림 +1(일반 반격)
        for (int i = 0; i < engraveExtraCounters; i++)
            counterPool.Add(false);

        if (counterPool.Count <= 0)
            return;

        BattleAction opponentAction =
            myAction == clash.FirstAction
                ? clash.SecondAction
                : clash.FirstAction;

        Character target =
            opponentAction?.Owner ??
            myAction.Target;

        BodyPart targetPart =
            opponentAction?.OwnerPart ??
            myAction.TargetPart;

        if(deferCountersToR6)
        {
            // Do not violate the post-commit checkpoint if the queue is full
            // or rejected. Old synchronous behavior stays only in legacy mode.
            TryQueueR6Counter(myAction,target,targetPart,counterPool,
                taggedLosses>0,counterPowerBonus,
                ProjectAbyss.Abilities.ReactionTimingCheckpoint.AfterClashCompleted);
        }
        else
            ResolveCounterSequence(myAction,target,targetPart,counterPool,
                applyTaggedSkillReward:taggedLosses>0,
                counterPowerBonus:counterPowerBonus);
    }

    /// <summary>12-21 §19.5 일자상전 단계 보상 — 교환 하나가 끝날 때(합 · 무승부 · 일방 제외).</summary>
    private void ApplyEngraveExchangeReward(BattleAction myAction, bool won)
    {
        if (myAction == null || EngraveStage < 2)
            return;

        engraveClashTally.TryGetValue(myAction.ActionId, out var tally);
        tally = won ? (tally.wins + 1, tally.losses) : (tally.wins, tally.losses + 1);
        engraveClashTally[myAction.ActionId] = tally;

        if (EngraveBranch == HifumiEngraveBranch.Victory)
        {
            if (!won) return;
            if (EngraveStage == 3) AddAdvanceBone(EngraveVictoryStage3WinAdvance);
            else if (EngraveStage >= 4) AddAdvanceBone(EngraveVictoryStage4WinAdvance);
            return;
        }

        if (EngraveBranch != HifumiEngraveBranch.Defeat || won)
            return;

        int loss = tally.losses;
        switch (EngraveStage)
        {
            case 2:
                AddBone(EngraveDefeatStage2LossBone);
                break;
            case 3:
                if (loss <= 2) AddBone(EngraveDefeatStage3LossBone);
                break;
            default:
                if (loss == 1)
                {
                    // 이번 합 동안만 — 합 종료시 되돌린다
                    GrantBloodPriceForTurn(EngraveDefeatStage4FirstLossBloodPrice);
                    engraveClashBloodPrice[myAction.ActionId] = EngraveDefeatStage4FirstLossBloodPrice;
                }
                else if (loss <= 3)
                {
                    AddBone(EngraveDefeatStage4LossBone);
                }
                break;
        }
    }

    /// <summary>
    /// 12-21 §19.5 일자상전 합 종료 — 승리 축 2단계 전승 가불 40 · 4단계 1패 핏값 회수 ·
    /// 패배 축 전패(3단계 3패 · 4단계 4패)면 반격 굴림 +1(반환값).
    /// </summary>
    private int ResolveEngraveClashEnd(BattleAction myAction)
    {
        if (myAction == null)
            return 0;

        engraveClashTally.TryGetValue(myAction.ActionId, out var tally);
        engraveClashTally.Remove(myAction.ActionId);
        if (engraveClashBloodPrice.TryGetValue(myAction.ActionId, out int price))
        {
            bloodPriceThisTurn = Mathf.Max(0, bloodPriceThisTurn - price);
            engraveClashBloodPrice.Remove(myAction.ActionId);
        }

        if (myAction.Skill?.Definition?.SkillId != HifumiSkillIds.EngraveBody || EngraveStage < 2)
            return 0;

        int rolls = EngraveRollCount;
        if (EngraveBranch == HifumiEngraveBranch.Victory)
        {
            if (EngraveStage == 2 && tally.wins >= rolls)
                AddAdvanceBone(EngraveVictoryStage2AllWinAdvance);
            return 0;
        }

        if (EngraveBranch == HifumiEngraveBranch.Defeat &&
            EngraveStage >= 3 &&
            tally.losses >= rolls)
            return 1;

        return 0;
    }

    /// <summary>12-21 §19.5 — 성장은 전투 밖에서. 전투가 끝나면 확정 축이 임계치에 닿았는지 보고 한 단계 오른다.</summary>
    private void OnBattleEndedEngraveGrowth()
    {
        int threshold = CurrentEngraveThreshold;
        if (threshold > 0)
            EngraveProgress?.TryAdvance(threshold, threshold);
        engraveClashTally.Clear();
        engraveClashBloodPrice.Clear();
    }

    private void ApplyEngraveStage4CompleteBlock(
        ClashResultContext clash,
        BattleAction myAction)
    {
        if (!engraveCompleteBlockTracking ||
            myAction?.Skill?.Definition?.SkillId != HifumiSkillIds.EngraveBody ||
            EngraveStage < 4 ||
            EngraveBranch != HifumiEngraveBranch.Victory ||
            clash?.IsClash != true)
        {
            return;
        }

        int staggerDamageTaken = 0;
        foreach (ClashExchangeResult exchange in clash.Exchanges)
        {
            if (exchange == null || exchange.WasCancelled)
                continue;
            if (exchange.LoserAction == myAction)
                staggerDamageTaken += Mathf.Max(0, exchange.StaggerDamage);
        }

        if (IsCompleteBlockForVerification(engraveHpDamageTaken,
                Mathf.Max(staggerDamageTaken,engraveStaggerDamageTaken)))
            ConvertAllAdvanceToBone();

        engraveCompleteBlockTracking = false;
        engraveHpDamageTaken = 0;
    }

    private void ApplyBoldJudgmentClashEndReward(
        ClashResultContext clash,
        BattleAction myAction)
    {
        if (myAction?.Skill?.Definition?.SkillId !=
                HifumiSkillIds.BoldJudgment ||
            clash?.IsClash != true ||
            clash.PairedExchangeCount <= 0)
        {
            return;
        }

        int hpDamageTaken = Mathf.Max(0, boldJudgmentHpDamageTaken);
        int staggerDamageTaken = 0;

        foreach (ClashExchangeResult exchange in clash.Exchanges)
        {
            if (exchange == null || exchange.WasCancelled)
                continue;

            // StaggerDamage는 해당 교환 패자에게 적용되는 최종 감소량이다.
            if (exchange.LoserAction == myAction)
                staggerDamageTaken += Mathf.Max(0, exchange.StaggerDamage);
        }

        TryApplyBoldJudgmentCompleteBlockReward(
            hpDamageTaken,
            Mathf.Max(staggerDamageTaken,boldJudgmentStaggerDamageTaken));

        boldJudgmentTracking = false;
        boldJudgmentHpDamageTaken = 0;
        boldJudgmentStaggerDamageTaken = 0;
    }

    private bool TryApplyBoldJudgmentCompleteBlockReward(
        int hpDamageTaken,
        int staggerDamageTaken)
    {
        if (hpDamageTaken > 0 || staggerDamageTaken > 0)
            return false;

        // §19.6 합 종료시 — 완전 차단이면 지불 성공 · 실패와 무관하게 가불 획득.
        AddAdvanceBone(CardRules.BoldJudgmentCompleteBlockAdvance);
        return true;
    }

    private List<bool> BuildCounterPool(
        ClashResultContext clash,
        BattleAction myAction,
        HashSet<int> catastropheExchanges)
    {
        var pool = new List<bool>();
        string skillId = myAction?.Skill?.Definition?.SkillId;
        bool normalCounter = HifumiSkillIds.IsNormalCounterSkill(skillId);
        bool duelCounter = IsDuelCounterSkillForCurrentRun(skillId);

        foreach (ClashExchangeResult exchange in clash.Exchanges)
        {
            if (exchange == null ||
                exchange.WasCancelled ||
                exchange.IsOneSided ||
                exchange.IsTie)
            {
                continue;
            }

            if (exchange.LoserAction != myAction)
                continue;

            // 강화 반격 = 대실패 + 합 패배(태그 없는 스킬도 1). 태그 스킬은 그 교환의 +1이 강화로 바뀐다.
            if (catastropheExchanges != null &&
                catastropheExchanges.Contains(exchange.ExchangeIndex))
            {
                pool.Add(true);
                continue;
            }

            if (normalCounter ||
                (duelCounter && exchange.IsDuelExchange))
            {
                pool.Add(false);
            }
        }

        return pool;
    }

    public List<bool> BuildCounterPoolForVerification(
        ClashResultContext clash,
        BattleAction myAction,
        IEnumerable<int> catastropheExchangeIndices) =>
        BuildCounterPool(
            clash,
            myAction,
            catastropheExchangeIndices == null
                ? null
                : new HashSet<int>(catastropheExchangeIndices));

    private int CountTaggedCounterLosses(
        ClashResultContext clash,
        BattleAction myAction)
    {
        string skillId =
            myAction?.Skill?.Definition?.SkillId;

        bool normalCounter =
            HifumiSkillIds.IsNormalCounterSkill(skillId);

        bool duelCounter =
            IsDuelCounterSkillForCurrentRun(skillId);

        if (!normalCounter && !duelCounter)
            return 0;

        int lost = 0;

        foreach (ClashExchangeResult exchange in clash.Exchanges)
        {
            if (exchange == null ||
                exchange.WasCancelled ||
                exchange.IsOneSided ||
                exchange.IsTie ||
                exchange.LoserAction != myAction)
            {
                continue;
            }

            if (normalCounter)
            {
                // Small Change has no Duel×Duel gate.
                lost++;
            }
            else if (duelCounter && exchange.IsDuelExchange)
            {
                // Yukcham/Goldan counter loss merit is inside the Duel gate.
                lost++;
            }
        }

        return lost;
    }

    private void ResolveCounterSequence(
        BattleAction sourceAction,
        Character target,
        BodyPart targetPart,
        IReadOnlyList<bool> counterPool,
        bool applyTaggedSkillReward,
        int counterPowerBonus = 0)
    {
        int initialCounterCount = counterPool?.Count ?? 0;
        if (sourceAction == null ||
            owner == null ||
            owner.IsDead ||
            target == null ||
            target.IsDead ||
            initialCounterCount <= 0)
        {
            return;
        }

        // §19.3(11-19) 반격 풀 — false 일반(친치로) / true 강화(아라시 확정).
        // 반격 굴림은 합이 아니라서 대실패가 나도 −18로 때릴 뿐 강화 반격을 만들지 않는다 → 연쇄 없음.
        var queue = new List<bool>(counterPool);
        int queueIndex = 0;

        var parent=sourceAction.GetEffectCause(AbilityEventKind.ClashCompleted,-1);
        var cause=new EffectCause(parent.RootActionId,parent.EventId,battleContext.EventSequence.Next(),
            sourceAction.Skill?.Definition?.SkillId??"hifumi.counter",LiveSlotQuery.ActorRuntimeId(owner),-1,EffectOriginKind.Reaction);
        var counter=new HifumiCounterExecutionContext(battleContext.EventSequence.Next(),initialCounterCount,cause,bone,advanceBone);
        var previous=sourceAction.CounterExecution;var previousMechanic=CurrentCounterExecution;
        sourceAction.CounterExecution=counter;CurrentCounterExecution=counter;bool completed=false;
        try
        {
        battleContext.Abilities.CaptureBoundary(sourceAction,AbilitySnapshotPolicy.LockAtReactionStart,true);
        string skillId =
            sourceAction.Skill?.Definition?.SkillId;

        bool isNormalCounter =
            sourceAction.ActionType == ActionType.NormalAttack;

        // 1029 skill-specific counter rewards apply whenever the skill's
        // counter actually resolves, including a catastrophe-only counter.
        bool isYukcham=skillId==HifumiSkillIds.Yukcham;
        bool isGoldan=skillId==HifumiSkillIds.Goldan;

        int tierSnapshot=counter.BoneTier;
        bool bloomSnapshot=counter.Bloom;
        // Snapshot first, then spend once. Bone earned during this sequence belongs to the next action.
        if(isGoldan)ConsumeAllBonePaymentResources();
        battleContext.Abilities.PublishCommitted(AbilityEventKind.CounterStarting,sourceAction,counter.Cause,parent,BattleAbilityRuntime.Reference(target,targetPart));
        battleContext.Abilities.DrainEffects();

        int baseCounterPower =
            (isNormalCounter
                ? NormalCounterBasePower + HifumiBasePowerBonus
                : DuelCounterBasePower +
                  tierSnapshot +
                  HifumiBasePowerBonus) +
            Mathf.Max(0, counterPowerBonus);





        int counterJackpot =
            isNormalCounter
                ? HifumiChinchiroRuntime.NormalCounterJackpot
                : HifumiChinchiroRuntime.DuelCounterJackpot;

        while (queueIndex < queue.Count &&
               counter.AttemptedRolls < CounterSafetyLimit)
        {
            bool enhanced = queue[queueIndex++];
            counter.PendingRolls--;
            counter.AttemptedRolls++;

            if (owner.IsDead ||
                sourceAction.OwnerPart == null ||
                sourceAction.OwnerPart.IsBroken ||
                target.IsDead)
            {
                break;
            }

            RollResult roll =
                enhanced
                    ? HifumiChinchiroRuntime.RollEnhancedCounter(
                        baseCounterPower,
                        counterJackpot)
                    : HifumiChinchiroRuntime.RollStandalone(
                        owner,
                        baseCounterPower,
                        counterJackpot);

            bool catastrophe =
                !enhanced &&
                roll?.ChinchiroCombination ==
                ChinchiroCombination.Hifumi;

            BattleReactiveRollEvent reactiveRoll =
                new BattleReactiveRollEvent
                {
                    SourceKind = BattleReactiveRollSourceKind.Counter,
                    DisplayName = enhanced
                        ? "강화 반격"
                        : catastrophe
                            ? "뼈 반격 · 대실패"
                            : "뼈 반격",
                    SourceAction = sourceAction,
                    Owner = owner,
                    OwnerPart = sourceAction.OwnerPart,
                    Target = target,
                    TargetPart = targetPart,
                    RollType = CombatRollType.Attack,
                    PhysicalType =
                        PhysicalDamageResolver.Resolve(sourceAction),
                    SequenceIndex = counter.ProcessedRolls,
                    SequenceCount = initialCounterCount,
                    Power = Mathf.Max(1, roll?.FinalPower ?? 1)
                };

            battleEvent?.RaiseReactiveRollStarted(
                reactiveRoll);

            if (catastrophe)
            {
                // §19.3(11-19): 반격 굴림의 대실패 — 자해 D · 뼈 D, 그 굴림은 −18로 그대로 때린다.
                ApplyCatastropheSelfDamage();
                if (owner == null || owner.IsDead)
                {
                    reactiveRoll.Complete(null);
                    battleEvent?.RaiseReactiveRollResolved(reactiveRoll);
                    counter.ProcessedRolls++;
                    break;
                }
            }

            int counterPower =
                Mathf.Max(1, roll?.FinalPower ?? 1);

            bool canGoldanBreak = isGoldan;

            DamageRequest request =
                DamageRequest.Custom(
                    DamageType.Counter,
                    owner,
                    target,
                    targetPart,
                    counterPower,
                    1f,
                    canBreakPart: canGoldanBreak,
                    applyMomentum: false,
                    applyGuard: true,
                    sourceAction: sourceAction);

            var counterParent=counter.Cause;
            if(counterParent.IsKnown)request.SourceCause=counterParent.Derive(battleContext.EventSequence.Next(),ProjectAbyss.Abilities.EffectOriginKind.Reaction);
            if(canGoldanBreak)
                request.BreakMode =
                    HifumiNativeRules.GoldanBreakMode(bloomSnapshot);

            DamageContext counterDamage =
                battleContext?.Services?.DamageManager
                    ?.ApplyDamageContext(request);

            reactiveRoll.Complete(counterDamage);
            battleEvent?.RaiseReactiveRollResolved(
                reactiveRoll);

            counter.ProcessedRolls++;
        }

        if(counter.PendingRolls>0 && counter.AttemptedRolls>=CounterSafetyLimit)
            throw new System.InvalidOperationException("Counter processing budget exceeded after partial commit: action="+
                sourceAction.ActionId+",counter.PendingRolls="+counter.PendingRolls+",seed="+battleContext?.RunProgression?.Seed);
        if (counter.ProcessedRolls <= 0)
            return;

        if (isYukcham)
        {
            AddBone((tierSnapshot + 1) * 20);
        }

        if (isGoldan)
        {
            if (bloomSnapshot)
            {
                owner.RestoreCurrentHP(350,sourceAction.OwnerPart);

                battleContext?.Services?.MomentumManager
                    ?.ApplySkillShift(
                        owner,
                        25);
            }

            // The starting pool was paid before the first counter roll; preserve newly earned Bone.
        }
        completed=true;
        }
        finally
        {
            try
            {
            if(completed)
            {
                var result=counter.Cause.Derive(battleContext.EventSequence.Next(),EffectOriginKind.Reaction);
                battleContext.Abilities.PublishCommitted(AbilityEventKind.CounterCompleted,sourceAction,result,counter.Cause,BattleAbilityRuntime.Reference(target,targetPart));
                battleContext.Abilities.DrainEffects();
            }
            }
            finally
            {
            battleContext.Abilities.State.Release(new AbilityScopeKey(AbilityOwnerScope.CounterExecution,LiveSlotQuery.ActorRuntimeId(owner),executionId:counter.ExecutionId));
            battleContext.Abilities.Modifiers.ReleaseExecution(counter.ExecutionId,AbilityOwnerScope.CounterExecution);
            sourceAction.CounterExecution=previous;CurrentCounterExecution=previousMechanic;
            }
        }
    }

    public bool IsDuelCounterSkillForCurrentRun(string skillId)
    {
        if (HifumiSkillIds.IsDuelCounterSkill(skillId))
            return true;

        // 0922 §19.5: 몸에 새기다(I)는 공통 시작/패배 축에서는 (반격),
        // 승리 축 2굴림 이상에서는 (반격) 태그가 제거된다.
        return skillId == HifumiSkillIds.EngraveBody &&
               EngraveCounterEnabled;
    }

    public bool IsCounterSkillForCurrentRun(string skillId)
    {
        return HifumiSkillIds.IsNormalCounterSkill(skillId) ||
               IsDuelCounterSkillForCurrentRun(skillId);
    }

    public bool TryAdvanceEngraveProgress(
        int victoryThreshold,
        int defeatThreshold)
    {
        return EngraveProgress?.TryAdvance(
            victoryThreshold,
            defeatThreshold) == true;
    }

    private int ResolveConfiguredGovernorPenalty()
    {
        if (governorVerificationPenalty >= 0)
            return governorVerificationPenalty;

        return owner is Hifumi hifumi
            ? hifumi.DuelGovernorPowerPenalty
            : 0;
    }

    private DeferredStatusEffect FindDeferredStatus(
        StatusEffectId id)
    {
        if (owner?.StatusEffects == null)
            return null;

        foreach (StatusEffect effect in owner.StatusEffects)
        {
            if (effect is DeferredStatusEffect deferred &&
                deferred.DeferredStatusId == id)
            {
                return deferred;
            }
        }

        return null;
    }

    private void QueueNextTurnRupture()
    {
        // 0916: exact incoming-damage increase is still Unset.
        // Keep the legacy runtime slot for Phase E data migration, but do not
        // invent a new Phase D value here.
    }

    private void ResolveAllIn()
    {
        ResolveAllIn(
            new[]
            {
                RollCombination(),
                RollCombination(),
                RollCombination()
            });
    }

    private void ResolveAllIn(
        IReadOnlyList<ChinchiroCombination> rolls)
    {
        // 1029: wager consumes both temporary Advance first and actual Bone.
        int wageredBone = SpendableBone;
        ConsumeAllBonePaymentResources();

        ChinchiroCombination best = ChinchiroCombination.None;

        if (rolls != null)
        {
            for (int i = 0; i < rolls.Count; i++)
            {
                ChinchiroCombination rolled = rolls[i];

                // 대실패 하나라도 있으면 최고 결과보다 우선하여 Bone=0.
                if (rolled == ChinchiroCombination.Hifumi)
                    return;

                if (Rank(rolled) > Rank(best))
                    best = rolled;
            }
        }

        switch (best)
        {
            case ChinchiroCombination.Arashi:
            case ChinchiroCombination.Shigoro:
                bone = MaxBone;
                break;

            case ChinchiroCombination.Moku:
                bone = Mathf.Clamp(wageredBone + 100, 0, MaxBone);
                break;

            case ChinchiroCombination.Blank:
            case ChinchiroCombination.None:
            default:
                bone = 0;
                break;
        }
    }

    private static ChinchiroCombination RollCombination()
    {
        int a = Random.Range(1, 7);
        int b = Random.Range(1, 7);
        int c = Random.Range(1, 7);

        int[] values = { a, b, c };
        System.Array.Sort(values);

        if (a == b && b == c)
            return ChinchiroCombination.Arashi;
        if (values[0] == 4 && values[1] == 5 && values[2] == 6)
            return ChinchiroCombination.Shigoro;
        if (values[0] == 1 && values[1] == 2 && values[2] == 3)
            return ChinchiroCombination.Hifumi;
        if (a == b || a == c || b == c)
            return ChinchiroCombination.Moku;
        return ChinchiroCombination.Blank;
    }

    private static int Rank(
        ChinchiroCombination combination) =>
        combination switch
        {
            ChinchiroCombination.Arashi => 4,
            ChinchiroCombination.Shigoro => 3,
            ChinchiroCombination.Moku => 2,
            ChinchiroCombination.Blank => 1,
            _ => 0
        };
}
