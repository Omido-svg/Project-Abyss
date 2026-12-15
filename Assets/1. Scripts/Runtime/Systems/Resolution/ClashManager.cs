using System.Collections.Generic;
using UnityEngine;

public partial class ClashManager
{
    private readonly DamageManager damageManager;
    private readonly MomentumManager momentumManager;
    private readonly BattleContext battleContext;
    private readonly PrestigeChargeService prestigeChargeService;
    private readonly AttackWeightTargetResolver
        attackWeightTargetResolver;
    private readonly ClashRuleSettings clashRules;
    private readonly ClashPowerPipeline clashPowerPipeline;
    private readonly RequiredExchangeReactionPipeline
        requiredExchangeReactionPipeline;

    public ClashManager(
        BattleContext battleContext,
        DamageManager damageManager,
        MomentumManager momentumManager)
    {
        this.battleContext = battleContext;
        this.damageManager = damageManager;
        this.momentumManager = momentumManager;

        prestigeChargeService =
            battleContext?.Services?.PrestigeChargeService ??
            new PrestigeChargeService(battleContext);

        attackWeightTargetResolver =
            new AttackWeightTargetResolver(
                battleContext);

        clashRules = battleContext?.Rules?.Clash ??
                     new ClashRuleSettings();
        clashRules.Normalize();

        clashPowerPipeline =
            new ClashPowerPipeline(
                clashRules);

        requiredExchangeReactionPipeline =
            new RequiredExchangeReactionPipeline(
                battleContext);
    }

    public List<ClashResultContext> Resolve(
        Queue<ClashPair> clashQueue)
    {
        List<ClashResultContext> results = new();

        if (clashQueue == null)
            return results;

        while (clashQueue.Count > 0)
        {
            ClashResultContext context =
                ResolvePair(clashQueue.Dequeue());

            if (context != null)
                results.Add(context);
        }

        return results;
    }

    public ClashResultContext ResolvePair(
        ClashPair pair)
    {
        if (pair == null)
            return null;

        BattleAction firstAction =
            CreateValidBattleAction(pair.First);

        BattleAction secondAction =
            CreateValidBattleAction(pair.Second);

        // 합에 들어온 행동은 계획 당시 다른 대상을 보고 있었더라도
        // 실제 효과·피해·연출의 주 대상을 서로의 행동 원천으로 고정한다.
        //
        // 예:
        // 올라프 HEAD 행동이 일반 적을 공격하도록 계획되어 있어도,
        // 정예 적이 올라프 HEAD를 공격해 합이 만들어졌다면
        // 올라프가 합에서 승리했을 때 피해 대상은 정예 적이어야 한다.
        if (pair.IsClash)
        {
            BindClashResolutionTargets(
                firstAction,
                secondAction);
        }

        // Fix the original Duel-vs-Duel card-effect gate at pairing time.
        // Subsequent hit/damage events may have no opponentAction argument.
        bool duelEffectsEligible =
            pair.IsClash &&
            firstAction?.ActionType == ActionType.Duel &&
            secondAction?.ActionType == ActionType.Duel;
        firstAction?.SetDuelEffectsEligible(duelEffectsEligible);
        secondAction?.SetDuelEffectsEligible(duelEffectsEligible);

        bool firstStarted = false;
        bool secondStarted = false;
        bool firstReady = false;
        bool secondReady = false;

        try
        {
            if (CanExecuteAction(firstAction))
            {
                firstAction.BeginResolutionSequence();
                battleContext._battleEvent
                    .RaiseActionStart(firstAction);
                firstStarted = true;

                firstReady =
                    firstAction.Slot?.ResourceCostCommitted == true ||
                    !clashRules.ConsumeResourceOnActionStart ||
                    TryConsumeResource(firstAction);
            }

            if (CanExecuteAction(secondAction))
            {
                secondAction.BeginResolutionSequence();
                battleContext._battleEvent
                    .RaiseActionStart(secondAction);
                secondStarted = true;

                secondReady =
                    secondAction.Slot?.ResourceCostCommitted == true ||
                    !clashRules.ConsumeResourceOnActionStart ||
                    TryConsumeResource(secondAction);
            }

            BattleAction resolvedFirst =
                firstReady ? firstAction : null;

            BattleAction resolvedSecond =
                secondReady ? secondAction : null;

            if (pair.IsClash)
            {
                return ResolveClash(
                    resolvedFirst,
                    resolvedSecond);
            }

            return ResolveOneSide(resolvedFirst);
        }
        finally
        {
            if (secondStarted)
            {
                battleContext._battleEvent
                    .RaiseActionEnd(secondAction);
            }

            if (firstStarted)
            {
                battleContext._battleEvent
                    .RaiseActionEnd(firstAction);
            }
        }
    }

    private BattleAction CreateValidBattleAction(
        ActionSlot slot)
    {
        if (!IsValidSlot(slot))
            return null;

        return new BattleAction { Slot = slot };
    }

    private static void BindClashResolutionTargets(
        BattleAction first,
        BattleAction second)
    {
        if (first == null ||
            second == null)
        {
            return;
        }

        long clashId=System.Math.Min(first.ActionId,second.ActionId);
        first.ClashExecutionId=clashId;second.ClashExecutionId=clashId;
        first.BindClashOpponent(second);
        second.BindClashOpponent(first);
    }

    private bool IsValidSlot(ActionSlot slot)
    {
        if (slot == null ||
            slot.Owner == null ||
            slot.Skill == null)
        {
            return false;
        }

        if (slot.Owner.IsDead)
            return false;

        if (slot.TargetCharacter != null &&
            slot.TargetCharacter.IsDead)
        {
            return false;
        }

        if (slot.Part != null &&
            slot.Part.IsBroken)
        {
            return false;
        }

        return true;
    }

    private ClashResultContext ResolveClash(
        BattleAction first,
        BattleAction second)
    {
        bool canFirst = CanContinueRoll(first);
        bool canSecond = CanContinueRoll(second);

        if (!canFirst && !canSecond)
            return null;

        if (canFirst && !canSecond)
            return ResolveOneSide(first);

        if (!canFirst && canSecond)
            return ResolveOneSide(second);

        battleContext._battleEvent.RaiseClashStart(
            first.Owner,
            second.Owner);

        ClashResultContext result =
            new ClashResultContext
            {
                IsClash = true,
                FirstAction = first,
                SecondAction = second,
                MomentumAtStart =
                    momentumManager.CurrentMomentum
            };

        // 0915 C-22: 합 시작 시 양 참가자 +1.
        result.PrestigeGain += prestigeChargeService.ChargeClashStart(first.Owner, second.Owner, first);
        result.PrestigeGain += prestigeChargeService.ChargeClashStart(second.Owner, first.Owner, second);

        int firstRemaining =
            first.GetEffectiveExchangeRollCount();
        int secondRemaining =
            second.GetEffectiveExchangeRollCount();

        int exchangeIndex = 0;
        bool firstSkillExecuted = false;
        bool secondSkillExecuted = false;
        bool firstOneSidedStarted = false;
        bool secondOneSidedStarted = false;

        // -----------------------------------------------------------------
        // 1) 실제로 맞붙는 교환을 먼저 모두 해결한다.
        // 정본의 합 승자는 이 구간의 승수만 세며 일방타격은 포함하지 않는다.
        // -----------------------------------------------------------------
        while (firstRemaining > 0 &&
               secondRemaining > 0)
        {
            bool firstCanRoll =
                CanContinueRoll(first);
            bool secondCanRoll =
                CanContinueRoll(second);

            if (!firstCanRoll || !secondCanRoll)
                break;

            ClashExchangeResult exchange =
                ResolvePairedExchange(
                    first,
                    second,
                    exchangeIndex,
                    ref firstSkillExecuted,
                    ref secondSkillExecuted);

            firstRemaining--;
            secondRemaining--;
            result.PairedExchangeCount++;

            AddExchangeResult(result, exchange);

            if (exchange?.WinnerAction == first)
                result.FirstExchangeWins++;
            else if (exchange?.WinnerAction == second)
                result.SecondExchangeWins++;

            ApplyExchangeContinuationRules(
                exchange,
                ref firstRemaining,
                ref secondRemaining);

            ApplyExchangeRepeatRules(
                exchange,
                ref firstRemaining,
                ref secondRemaining);

            exchangeIndex++;
        }

        // -----------------------------------------------------------------
        // 2) 맞붙는 교환이 끝난 즉시 합 다수결을 확정한다.
        // 합 다수결 전용 continuation은 일방타격보다 먼저 처리한다. 낙일은 개별 교환 continuation에서 이미 처리된다.
        // -----------------------------------------------------------------
        FinalizeClashSummary(result);

        first.Skill?.NotifyClashResolved(result);
        second.Skill?.NotifyClashResolved(result);

        if (!result.IsDraw &&
            result.WinnerAction != null &&
            result.LoserAction != null)
        {
            battleContext._battleEvent.RaiseClashWin(
                result.WinnerAction,
                result.LoserAction);
            battleContext._battleEvent.RaiseClashLose(
                result.LoserAction,
                result.WinnerAction);

            // 0915 C-22: paired exchange 다수결 합 승리 보너스 +2.
            result.PrestigeGain += prestigeChargeService.ChargeClashWinner(
                result.WinnerAction.Owner,
                result.LoserAction.Owner,
                result.WinnerAction);

            ApplyClashWinnerContinuationRules(
                result,
                ref firstRemaining,
                ref secondRemaining);
        }

        // -----------------------------------------------------------------
        // 3) 남은 굴림을 일방타격으로 처리한다.
        // 이 구간은 위에서 확정한 합 다수결에 절대 포함되지 않는다.
        // -----------------------------------------------------------------
        while (firstRemaining > 0 ||
               secondRemaining > 0)
        {
            bool firstCanRoll =
                firstRemaining > 0 &&
                CanContinueRoll(first);

            bool secondCanRoll =
                secondRemaining > 0 &&
                CanContinueRoll(second);

            if (!firstCanRoll && !secondCanRoll)
                break;

            // 정상적인 합에서는 맞붙는 교환 구간 종료 뒤 한쪽만 남는다.
            // 둘 다 남아 있다면 타깃 파괴/외부 continuation 같은 비정상 전환이므로
            // 다시 paired exchange를 만들지 않고 안전하게 종료한다.
            if (firstCanRoll && secondCanRoll)
            {
                Debug.LogWarning(
                    "[ClashManager] 합 다수결 확정 뒤 양쪽 굴림이 모두 남았습니다. " +
                    "Rules 2026-09에서는 일방타격 구간에서 새 paired exchange를 만들지 않습니다.");
                break;
            }

            BattleAction oneSideAction =
                firstCanRoll ? first : second;

            BattleAction exhaustedOpponent =
                firstCanRoll ? second : first;

            ref bool oneSideSkillExecuted = ref
                (firstCanRoll
                    ? ref firstSkillExecuted
                    : ref secondSkillExecuted);

            if (oneSideAction == first &&
                !firstOneSidedStarted)
            {
                firstOneSidedStarted = true;
                if (firstSkillExecuted)
                    first.Skill?.NotifyOneSidedStart(first);
            }
            else if (oneSideAction == second &&
                     !secondOneSidedStarted)
            {
                secondOneSidedStarted = true;
                if (secondSkillExecuted)
                    second.Skill?.NotifyOneSidedStart(second);
            }

            ClashExchangeResult oneSideExchange =
                ResolveOneSideExchange(
                    oneSideAction,
                    exhaustedOpponent,
                    exchangeIndex,
                    ref oneSideSkillExecuted,
                    cameFromClash: true);

            if (firstCanRoll)
                firstRemaining--;
            else
                secondRemaining--;

            if (oneSideExchange != null &&
                !oneSideExchange.WasCancelled &&
                oneSideExchange.WinnerAction != null)
            {
                result.OneSidedHitCount++;
            }

            AddExchangeResult(
                result,
                oneSideExchange);

            exchangeIndex++;
        }

        result.MomentumAfterResolution =
            momentumManager.CurrentMomentum;

        // -----------------------------------------------------------------
        // 4) 정본의 "합 종료시".
        // 합 다수결 승/패 효과와 낙일 continuation, 남은 굴림의
        // 일방타격까지 모두 끝난 뒤 양쪽 스킬에 1회 발행한다.
        // 합이 붙지 않은 ResolveOneSide 경로에는 발행하지 않는다.
        // -----------------------------------------------------------------
        if (firstSkillExecuted)
            first.Skill?.NotifyClashEnded(result);
        if (secondSkillExecuted)
            second.Skill?.NotifyClashEnded(result);

        first.Skill?.NotifyAttackEnd(
            first,
            second,
            isClash: true,
            isOneSided: false);
        second.Skill?.NotifyAttackEnd(
            second,
            first,
            isClash: true,
            isOneSided: false);

        battleContext._battleEvent
            .RaiseClashResolved(result);

        return result;
    }

    private static void ApplyExchangeRepeatRules(
        ClashExchangeResult exchange,
        ref int firstRemaining,
        ref int secondRemaining)
    {
        if (exchange == null || exchange.WasCancelled)
            return;

        BattleAction[] actions =
        {
            exchange.FirstAction,
            exchange.SecondAction
        };

        HashSet<IExchangeRepeatRule> visited = new();

        foreach (BattleAction action in actions)
        {
            IReadOnlyList<CombatMechanic> mechanics =
                action?.Owner?.Mechanics;

            if (mechanics == null)
                continue;

            foreach (CombatMechanic mechanic in mechanics)
            {
                if (mechanic is not IExchangeRepeatRule rule ||
                    !visited.Add(rule))
                {
                    continue;
                }

                rule.ModifyRemainingRollCountsAfterExchange(
                    exchange,
                    ref firstRemaining,
                    ref secondRemaining);
            }
        }

        firstRemaining = Mathf.Max(0, firstRemaining);
        secondRemaining = Mathf.Max(0, secondRemaining);
    }

    private static void ApplyExchangeContinuationRules(
        ClashExchangeResult exchange,
        ref int firstRemaining,
        ref int secondRemaining)
    {
        if (exchange == null ||
            exchange.WasCancelled ||
            exchange.IsTie ||
            exchange.WinnerAction == null ||
            exchange.LoserAction == null)
        {
            return;
        }

        BattleAction winner = exchange.WinnerAction;
        BattleAction loser = exchange.LoserAction;

        int before;
        if (loser == exchange.FirstAction)
            before = Mathf.Max(0, firstRemaining);
        else if (loser == exchange.SecondAction)
            before = Mathf.Max(0, secondRemaining);
        else
            return;

        int remaining = before;
        IReadOnlyList<CombatMechanic> mechanics = winner.Owner?.Mechanics;

        if (mechanics != null)
        {
            foreach (CombatMechanic mechanic in mechanics)
            {
                if (mechanic is not IExchangeContinuationRule rule)
                    continue;

                remaining = Mathf.Max(
                    0,
                    rule.ModifyOpponentRemainingRollCount(
                        winner,
                        loser,
                        remaining));
            }
        }

        if (loser == exchange.FirstAction)
            firstRemaining = remaining;
        else
            secondRemaining = remaining;

        int removed = Mathf.Max(0, before - remaining);
        if (removed > 0)
        {
            Debug.Log(
                $"[ExchangeContinuation] {winner.Owner.name} 교환 승리 / " +
                $"상대 남은 굴림 {removed}개 제거");
        }
    }

    private static void ApplyClashWinnerContinuationRules(
        ClashResultContext result,
        ref int firstRemaining,
        ref int secondRemaining)
    {
        if (result == null ||
            result.IsDraw ||
            result.WinnerAction == null ||
            result.LoserAction == null)
        {
            return;
        }

        BattleAction winner =
            result.WinnerAction;
        BattleAction loser =
            result.LoserAction;

        int before;
        if (loser == result.FirstAction)
            before = Mathf.Max(0, firstRemaining);
        else if (loser == result.SecondAction)
            before = Mathf.Max(0, secondRemaining);
        else
            return;

        int remaining = before;
        IReadOnlyList<CombatMechanic> mechanics =
            winner?.Owner?.Mechanics;

        if (mechanics != null)
        {
            foreach (CombatMechanic mechanic in mechanics)
            {
                if (mechanic is not IClashWinnerContinuationRule rule)
                    continue;

                remaining = Mathf.Max(
                    0,
                    rule.ModifyLoserRemainingRollCountAfterClash(
                        winner,
                        loser,
                        result,
                        remaining));
            }
        }

        if (loser == result.FirstAction)
            firstRemaining = remaining;
        else
            secondRemaining = remaining;

        int removed =
            Mathf.Max(0, before - remaining);

        if (removed > 0)
        {
            Debug.Log(
                $"[ClashContinuation] {winner.Owner.name} 합 승리 / " +
                $"패자 남은 굴림 {removed}개 제거");
        }
    }

    private ClashExchangeResult ResolvePairedExchange(
        BattleAction first,
        BattleAction second,
        int exchangeIndex,
        ref bool firstSkillExecuted,
        ref bool secondSkillExecuted)
    {
        int momentumBefore = momentumManager.CurrentMomentum;
        int rerolls = 0;
        bool firstExecuted = true;
        bool secondExecuted = true;

        // 사용 전/사용시 효과는 첫 굴림보다 먼저 실행되어야
        // 해당 행동의 굴림 보정에도 정상적으로 영향을 줄 수 있다.
        firstExecuted =
            ExecuteSkillOnce(
                first,
                second,
                ref firstSkillExecuted,
                isClash: true,
                isOneSided: false);
        secondExecuted =
            ExecuteSkillOnce(
                second,
                first,
                ref secondSkillExecuted,
                isClash: true,
                isOneSided: false);

        if (!firstExecuted || !secondExecuted ||
            !CanContinueRoll(first) || !CanContinueRoll(second))
        {
            return new ClashExchangeResult
            {
                ExchangeIndex = exchangeIndex,
                FirstAction = first,
                SecondAction = second,
                WasCancelled = true,
                FirstClashPower = first?.ClashPower ?? 0,
                SecondClashPower = second?.ClashPower ?? 0,
                FirstRollResult = first?.LastRollResult?.Clone(),
                SecondRollResult = second?.LastRollResult?.Clone(),
                FirstRollType = first?.CurrentRollType ?? CombatRollType.Attack,
                SecondRollType = second?.CurrentRollType ?? CombatRollType.Attack,
                TieRerollCount = rerolls,
                MomentumBefore = momentumBefore,
                MomentumAfter = momentumBefore
            };
        }

        // 구형 OnDuelMatched 직렬화 호환: 신규 카드 트리거가 아니며 굴림별 기존 데이터만 처리한다.
        first.Skill?.NotifyDuelMatched(
            first, second, exchangeIndex, isOneSided: false);
        second.Skill?.NotifyDuelMatched(
            second, first, exchangeIndex, isOneSided: false);

        // R1: a roll is used exactly once, before its RNG judgment.
        first.Skill?.NotifyRollUsing(
            first, second, exchangeIndex, isClash: true, isOneSided: false);
        second.Skill?.NotifyRollUsing(
            second, first, exchangeIndex, isClash: true, isOneSided: false);

        // 아래 RollStart는 구 Gameplay v5 데이터 호환용 phase다.
        first.Skill?.NotifyRollStart(
            first, second, exchangeIndex,
            isClash: true, isOneSided: false);
        second.Skill?.NotifyRollStart(
            second, first, exchangeIndex,
            isClash: true, isOneSided: false);

        bool hasForcedJudgment = false;
        ClashJudgmentResult forcedJudgment = default;

        // 1029 DMG-07: 고정 동률 감지용. 게임 규칙이 아니라 콘텐츠 오류 감지 상태다.
        int repeatedTiePairCount = 0;
        int previousTieFirstPower = int.MinValue;
        int previousTieSecondPower = int.MinValue;

        while (true)
        {
            clashPowerPipeline.RollForClash(first, second, exchangeIndex);
            clashPowerPipeline.RollForClash(second, first, exchangeIndex);

            if (!CanContinueRoll(first) || !CanContinueRoll(second))
            {
                ClashExchangeResult cancelled = new ClashExchangeResult
                {
                    ExchangeIndex = exchangeIndex,
                    FirstAction = first,
                    SecondAction = second,
                    WasCancelled = true,
                    FirstClashPower = first.ClashPower,
                    SecondClashPower = second.ClashPower,
                    FirstRollResult = first.LastRollResult?.Clone(),
                    SecondRollResult = second.LastRollResult?.Clone(),
                    FirstRollType = first.CurrentRollType,
                    SecondRollType = second.CurrentRollType,
                    TieRerollCount = rerolls,
                    MomentumBefore = momentumBefore,
                    MomentumAfter = momentumBefore
                };

                first.Skill?.NotifyRollEnd(
                    first, second, exchangeIndex, false, cancelled,
                    isClash: true, isOneSided: false);
                second.Skill?.NotifyRollEnd(
                    second, first, exchangeIndex, false, cancelled,
                    isClash: true, isOneSided: false);

                return cancelled;
            }

            ApplyCharacterRerolls(
                first,
                second,
                exchangeIndex);

            if (TryResolveForcedRollJudgment(
                    first,
                    second,
                    out forcedJudgment))
            {
                hasForcedJudgment = true;
                break;
            }

            ClashJudgmentResult judgment =
                clashPowerPipeline.Judge(
                    first,
                    second);

            if (!judgment.IsTie)
                break;

            rerolls++;

            // 동률 재굴림은 현재 굴림만 새로 뽑는다.
            // OncePerAction/ReuseValueAcrossAction 캐시도 이 교환에서는 무효화한다.
            first.InvalidateCachedRoll(exchangeIndex);
            second.InvalidateCachedRoll(exchangeIndex);

            // 1029 DMG-07: 동률은 승부가 날 때까지 재굴림한다.
            // 값이 절대 변하지 않는 고정 굴림은 게임 규칙(무승부)이 아니라
            // '콘텐츠 오류'로 판정해 무한 루프 없이 중단한다.
            string contentErrorReason =
                ResolveTieContentErrorReason(
                    first,
                    second,
                    exchangeIndex,
                    rerolls,
                    ref repeatedTiePairCount,
                    ref previousTieFirstPower,
                    ref previousTieSecondPower);

            if (!string.IsNullOrEmpty(contentErrorReason))
            {
                return BuildTieContentErrorExchange(
                    first,
                    second,
                    exchangeIndex,
                    rerolls,
                    momentumBefore,
                    contentErrorReason);
            }
        }

        if (rerolls > 0)
        {
            if (first.LastRollResult != null) first.LastRollResult.WasRerolled = true;
            if (second.LastRollResult != null) second.LastRollResult.WasRerolled = true;
        }

        ClashJudgmentResult finalJudgment =
            hasForcedJudgment
                ? forcedJudgment
                : clashPowerPipeline.Judge(
                    first,
                    second);

        BattleAction winner =
            finalJudgment.Winner;

        BattleAction loser =
            finalJudgment.Loser;

        if (TryCancelPairedExchangeByRule(
                first,
                second,
                exchangeIndex,
                momentumBefore,
                rerolls,
                out ClashExchangeResult folded))
        {
            first.Skill?.NotifyRollEnd(
                first, second, exchangeIndex, false, folded,
                isClash: true, isOneSided: false);
            second.Skill?.NotifyRollEnd(
                second, first, exchangeIndex, false, folded,
                isClash: true, isOneSided: false);
            return folded;
        }

        // 개별 교환 승패는 실제 피해 적용보다 먼저 확정된다.
        // 굴림 성공/실패 효과가 이후 피해 계산에 영향을 줄 수 있도록 이 지점에서 발행한다.
        winner.Skill?.NotifyRollOutcome(
            winner, loser, exchangeIndex, true,
            isClash: true, isOneSided: false);
        loser.Skill?.NotifyRollOutcome(
            loser, winner, exchangeIndex, false,
            isClash: true, isOneSided: false);

        DamagePowerResolution damagePower =
            DamagePowerResolver.ResolvePaired(
                winner,
                loser);

        DamageContext damageContext = null;

        List<DamageContext>
            secondaryDamageContexts =
                new List<DamageContext>();

        if (damagePower.HasDamage)
        {
            if (!IsBoundToExchangeOpponent(
                    winner,
                    loser))
            {
                Debug.LogError(
                    "[ClashManager] 합 승자의 해석 타깃이 패자와 일치하지 않습니다. " +
                    $"Winner={GetActionLabel(winner)}, " +
                    $"Loser={GetActionLabel(loser)}, " +
                    $"ResolvedTarget={GetCharacterName(winner.Target)}/" +
                    $"{GetPartName(winner.TargetPart)}");

                winner.BindClashOpponent(loser);
            }

            attackWeightTargetResolver
                .ResolveTargets(
                    winner);

            damageContext =
                damageManager.ApplyDamageContext(
                    winner,
                    damagePower.PrimaryPower,
                    isClashDamage: true,
                    targetLostClash: true,
                    applyMomentum:
                        damagePower.ApplyPrimaryMomentum);

            winner.SetDamageContext(
                damageContext);

            secondaryDamageContexts =
                ApplyAttackWeightDamage(
                    winner,
                    damagePower.SecondaryPower,
                    exchangeIndex,
                    applyMomentum:
                        damagePower.ApplySecondaryMomentum);

        }

        int firstPrestigeGain =
            prestigeChargeService.ChargeExchangeParticipant(
                first.Owner,
                second.Owner,
                first);

        int secondPrestigeGain =
            prestigeChargeService.ChargeExchangeParticipant(
                second.Owner,
                first.Owner,
                second);

        bool duelVsDuel =
            first.ActionType == ActionType.Duel &&
            second.ActionType == ActionType.Duel;

        // Gameplay v5: Duel 40은 Hit 20에 추가되는 값이 아니라 교환 총 이동량이다.
        MomentumShiftResult hitMomentum =
            duelVsDuel
                ? new MomentumShiftResult(
                    momentumManager.CurrentMomentum,
                    momentumManager.CurrentMomentum,
                    0,
                    MomentumShiftReason.Hit)
                : momentumManager.ApplyHit(winner.Owner);

        MomentumShiftResult duelMomentum =
            duelVsDuel
                ? momentumManager.ApplyDuelExchangeVictory(
                    winner.Owner,
                    winner.Skill?.GetMomentumPushBonus(winner) ?? 0)
                : new MomentumShiftResult(
                    hitMomentum.After,
                    hitMomentum.After,
                    0,
                    MomentumShiftReason.DuelVictory);

        ClashExchangeResult exchange = new ClashExchangeResult
        {
            ExchangeIndex = exchangeIndex,
            FirstAction = first,
            SecondAction = second,
            FirstClashPower = first.ClashPower,
            SecondClashPower = second.ClashPower,
            FirstRollResult = first.LastRollResult?.Clone(),
            SecondRollResult = second.LastRollResult?.Clone(),
            FirstRollType = first.CurrentRollType,
            SecondRollType = second.CurrentRollType,
            TieRerollCount = rerolls,
            WasDefenseResolution =
                damagePower.WasDefenseResolution,
            WinnerAction = winner,
            LoserAction = loser,
            DamageContext = damageContext,
            IsDuelExchange = duelVsDuel,
            MomentumBefore = hitMomentum.Before,
            MomentumAfter = duelMomentum.After,
            MomentumShift =
                hitMomentum.SignedShift +
                duelMomentum.SignedShift,
            HitMomentumShift = hitMomentum.SignedShift,
            DuelMomentumShift = duelMomentum.SignedShift,
            FirstPrestigeGain = firstPrestigeGain,
            SecondPrestigeGain = secondPrestigeGain
        };

        exchange.SecondaryDamageContexts.AddRange(
            secondaryDamageContexts);

        // 기존 RollWin/RollLose 및 신규 RollSuccess/RollFailure는
        // ExchangeResolved보다 먼저 발행해 기존 효과 순서를 보존한다.
        winner.Skill?.NotifyRollResolved(
            winner, loser, exchangeIndex, true, damageContext,
            isClash: true, isOneSided: false);
        loser.Skill?.NotifyRollResolved(
            loser, winner, exchangeIndex, false, damageContext,
            isClash: true, isOneSided: false);

        // 굴림 성공/실패 효과까지 처리된 뒤, 필수 교환 규칙을 먼저 확정한다.
        // StaggerGaugeMechanic의 감소량/Before/After도 여기서 완성되므로
        // OnExchangeResolved의 모든 observer는 동일한 최종 결과를 본다.
        requiredExchangeReactionPipeline.Apply(exchange);

        LogExchange(exchange, isClash: true);
        battleContext._battleEvent
            .RaiseExchangeResolved(exchange);

        winner.Skill?.NotifyHit(
            winner, loser, exchangeIndex, exchange,
            isClash: true, isOneSided: false);

        winner.Skill?.NotifyRollEnd(
            winner, loser, exchangeIndex, true, exchange,
            isClash: true, isOneSided: false);
        loser.Skill?.NotifyRollEnd(
            loser, winner, exchangeIndex, false, exchange,
            isClash: true, isOneSided: false);

        ResolveOlafExploitGapChain(exchange);
        return exchange;
    }

    //--------------------------------------------------------------------
    // 1029 DMG-07: 동률 콘텐츠 오류 처리
    //--------------------------------------------------------------------

    private const string TieContentErrorTag =
        "[1029 DMG-07][CONTENT_ERROR]";

    // 1029 R7(리뷰 B): 반복 동률은 '콘텐츠 오류'가 아니라 진단 경고다.
    private const string TieRepeatedTag =
        "[1029 DMG-07][REPEATED_TIE]";

    /// <summary>
    /// 동률이 정본 계약(승부가 날 때까지 재굴림)으로 해소될 수 있는지 판정한다.
    /// null이면 계속 재굴림, 문자열이면 콘텐츠 오류 사유다.
    /// </summary>
    private string ResolveTieContentErrorReason(
        BattleAction first,
        BattleAction second,
        int exchangeIndex,
        int rerolls,
        ref int repeatedTiePairCount,
        ref int previousTieFirstPower,
        ref int previousTieSecondPower)
    {
        // (1) 양쪽 굴림이 값 고정 + 현재 동률 → 재굴림으로 승부가 날 수 없다.
        if (ClashTiePolicy.IsGuaranteedTie(
                first, second, exchangeIndex))
        {
            return
                "고정 굴림이 항상 동률입니다 " +
                $"(first={first.ClashPower}, second={second.ClashPower})";
        }

        // (2) 1029 R7(리뷰 B): 고정 굴림이 아닌데 같은 동률 쌍이 반복되는 것은
        // 좁은 굴림 범위에서 충분히 발생할 수 있는 '확률적 사건'이다.
        // 정본은 '승부가 날 때까지 재굴림'이므로 여기서 교환을 취소하지 않는다.
        // 데이터/디버그 고정 의심은 경고로만 남기고, 실제 중단은 (3) 안전 상한이 담당한다.
        int firstPower = first.ClashPower;
        int secondPower = second.ClashPower;

        if (firstPower == previousTieFirstPower &&
            secondPower == previousTieSecondPower)
        {
            repeatedTiePairCount++;
        }
        else
        {
            repeatedTiePairCount = 1;
            previousTieFirstPower = firstPower;
            previousTieSecondPower = secondPower;
        }

        if (repeatedTiePairCount == ClashTiePolicy.RepeatedTiePairLimit)
        {
            Debug.LogWarning(
                $"{TieRepeatedTag} 같은 동률 쌍이 {repeatedTiePairCount}회 " +
                "반복되었습니다. 확률적 반복일 수 있으므로 교환을 취소하지 않고 " +
                $"재굴림을 계속합니다. (first={firstPower}, second={secondPower})");
        }

        // (3) 기술적 안전 상한. 정본의 '무승부'가 아니라 콘텐츠 오류다.
        if (rerolls >= clashRules.MaxTieRerolls)
        {
            return
                $"동률 재굴림 안전 상한 {clashRules.MaxTieRerolls}회에 " +
                "도달했습니다. 굴림 범위/보정 데이터를 확인하세요.";
        }

        return null;
    }

    private ClashExchangeResult BuildTieContentErrorExchange(
        BattleAction first,
        BattleAction second,
        int exchangeIndex,
        int rerolls,
        int momentumBefore,
        string reason)
    {
        ClashExchangeResult error = new ClashExchangeResult
        {
            ExchangeIndex = exchangeIndex,
            FirstAction = first,
            SecondAction = second,
            IsContentError = true,
            ContentErrorReason = reason,
            WasCancelled = true,
            FirstClashPower = first.ClashPower,
            SecondClashPower = second.ClashPower,
            FirstRollResult = first.LastRollResult?.Clone(),
            SecondRollResult = second.LastRollResult?.Clone(),
            FirstRollType = first.CurrentRollType,
            SecondRollType = second.CurrentRollType,
            TieRerollCount = rerolls,
            MomentumBefore = momentumBefore,
            MomentumAfter = momentumBefore
        };

        Debug.LogError(
            $"{TieContentErrorTag} {reason} / " +
            $"first={GetCharacterName(first?.Owner)}, " +
            $"second={GetCharacterName(second?.Owner)}, " +
            $"exchange={exchangeIndex}, rerolls={rerolls}");

        first.Skill?.NotifyRollEnd(
            first, second, exchangeIndex, false, error,
            isClash: true, isOneSided: false);
        second.Skill?.NotifyRollEnd(
            second, first, exchangeIndex, false, error,
            isClash: true, isOneSided: false);

        return error;
    }

    private static bool TryCancelPairedExchangeByRule(
        BattleAction first,
        BattleAction second,
        int exchangeIndex,
        int momentumBefore,
        int rerolls,
        out ClashExchangeResult cancelled)
    {
        cancelled = null;

        if (TryCancelByOwnerRule(
                first,
                second,
                exchangeIndex,
                out string firstReason))
        {
            cancelled = BuildCancelledPairedExchange(
                first,
                second,
                exchangeIndex,
                momentumBefore,
                rerolls);

            Debug.Log(
                $"[ExchangeCancel] {first.Owner.name} / {firstReason}");
            return true;
        }

        if (TryCancelByOwnerRule(
                second,
                first,
                exchangeIndex,
                out string secondReason))
        {
            cancelled = BuildCancelledPairedExchange(
                first,
                second,
                exchangeIndex,
                momentumBefore,
                rerolls);

            Debug.Log(
                $"[ExchangeCancel] {second.Owner.name} / {secondReason}");
            return true;
        }

        return false;
    }

    private static bool TryCancelByOwnerRule(
        BattleAction own,
        BattleAction opponent,
        int exchangeIndex,
        out string reason)
    {
        reason = string.Empty;
        IReadOnlyList<CombatMechanic> mechanics = own?.Owner?.Mechanics;
        if (mechanics == null)
            return false;

        foreach (CombatMechanic mechanic in mechanics)
        {
            if (mechanic is IExchangePreResolutionRule rule &&
                rule.TryCancelPairedExchange(
                    own,
                    opponent,
                    exchangeIndex,
                    opponent?.LastRollResult,
                    out reason))
            {
                return true;
            }
        }

        return false;
    }

    private static ClashExchangeResult BuildCancelledPairedExchange(
        BattleAction first,
        BattleAction second,
        int exchangeIndex,
        int momentumBefore,
        int rerolls)
    {
        return new ClashExchangeResult
        {
            ExchangeIndex = exchangeIndex,
            FirstAction = first,
            SecondAction = second,
            WasCancelled = true,
            IsDuelExchange =
                first?.ActionType == ActionType.Duel &&
                second?.ActionType == ActionType.Duel,
            FirstClashPower = first?.ClashPower ?? 0,
            SecondClashPower = second?.ClashPower ?? 0,
            FirstRollResult = first?.LastRollResult?.Clone(),
            SecondRollResult = second?.LastRollResult?.Clone(),
            FirstRollType = first?.CurrentRollType ?? CombatRollType.Attack,
            SecondRollType = second?.CurrentRollType ?? CombatRollType.Attack,
            TieRerollCount = rerolls,
            MomentumBefore = momentumBefore,
            MomentumAfter = momentumBefore
        };
    }

    private ClashResultContext ResolveOneSide(
        BattleAction action)
    {
        if (!CanContinueRoll(action))
            return null;

        ClashResultContext result =
            new ClashResultContext
            {
                IsClash = false,
                FirstAction = action,
                WinnerAction = action,
                MomentumAtStart =
                    momentumManager.CurrentMomentum
            };

        int rollCount =
            action.GetEffectiveExchangeRollCount();

        bool skillExecuted = false;

        for (int i = 0; i < rollCount; i++)
        {
            if (!CanContinueRoll(action))
                break;

            ClashExchangeResult exchange =
                ResolveOneSideExchange(
                    action,
                    null,
                    i,
                    ref skillExecuted,
                    cameFromClash: false);

            if (exchange != null &&
                !exchange.WasCancelled &&
                exchange.WinnerAction != null)
            {
                result.OneSidedHitCount++;
            }

            AddExchangeResult(result, exchange);
        }

        if (result.OneSidedHitCount <= 0)
            result.WinnerAction = null;

        result.MomentumAfterResolution =
            momentumManager.CurrentMomentum;

        action.Skill?.NotifyAttackEnd(
            action,
            null,
            isClash: false,
            isOneSided: true);

        return result;
    }

    private ClashExchangeResult ResolveOneSideExchange(
        BattleAction action,
        BattleAction exhaustedOpponent,
        int exchangeIndex,
        ref bool skillExecuted,
        bool cameFromClash)
    {
        int momentumBefore = momentumManager.CurrentMomentum;

        // O-05 「일기토」: 같은 상대 슬롯을 향한 다른 아군 행동은
        // 합을 빼앗긴 뒤 생기는 일방타격만 포기한다. 비용은 Planning에서 이미 지불됐다.
        if (action?.Slot?.SuppressOneSidedResolution == true)
        {
            return new ClashExchangeResult
            {
                ExchangeIndex = exchangeIndex,
                FirstAction = action,
                SecondAction = exhaustedOpponent,
                IsOneSided = true,
                WasCancelled = true,
                MomentumBefore = momentumBefore,
                MomentumAfter = momentumBefore
            };
        }

        // 굴림 없는 스킬(동귀어진 등): 굴림 · 교환 · 히트 · 기세 · 위세 충전 없이 효과만 한 번 처리한다.
        if (action?.Skill is IRollessResolutionSkill rolless)
        {
            if (!skillExecuted)
            {
                skillExecuted = true;
                rolless.ResolveWithoutRolls(action, battleContext);
            }

            return new ClashExchangeResult
            {
                ExchangeIndex = exchangeIndex,
                FirstAction = action,
                SecondAction = exhaustedOpponent,
                IsOneSided = true,
                WasCancelled = true,
                MomentumBefore = momentumBefore,
                MomentumAfter = momentumManager.CurrentMomentum
            };
        }

        bool executed = ExecuteSkillOnce(
            action,
            exhaustedOpponent,
            ref skillExecuted,
            isClash: cameFromClash,
            isOneSided: true);

        if (!executed || !CanContinueRoll(action))
        {
            return new ClashExchangeResult
            {
                ExchangeIndex = exchangeIndex,
                FirstAction = action,
                SecondAction = exhaustedOpponent,
                IsOneSided = true,
                WasCancelled = true,
                FirstClashPower = action.RolledPower,
                FirstRollResult = action.LastRollResult?.Clone(),
                FirstRollType = action.CurrentRollType,
                MomentumBefore = momentumBefore,
                MomentumAfter = momentumBefore
            };
        }

        if (cameFromClash)
        {
            action.Skill?.NotifyDuelMatched(
                action,
                exhaustedOpponent,
                exchangeIndex,
                isOneSided: true);
        }

        // R1: one-sided rolls count as a use, not as an exchange victory.
        action.Skill?.NotifyRollUsing(
            action,
            exhaustedOpponent,
            exchangeIndex,
            isClash: cameFromClash,
            isOneSided: true);

        // 구 Gameplay v5 데이터 호환용 phase.
        action.Skill?.NotifyRollStart(
            action,
            exhaustedOpponent,
            exchangeIndex,
            isClash: cameFromClash,
            isOneSided: true);

        clashPowerPipeline.RollOneSided(
            action,
            exchangeIndex);

        if (IsForcedRollFailure(action, oneSided: true))
        {
            action.Skill?.NotifyRollOutcome(
                action,
                exhaustedOpponent,
                exchangeIndex,
                false,
                isClash: cameFromClash,
                isOneSided: true);

            ClashExchangeResult forcedFailure =
                new ClashExchangeResult
                {
                    ExchangeIndex = exchangeIndex,
                    FirstAction = action,
                    SecondAction = exhaustedOpponent,
                    IsOneSided = true,
                    FirstClashPower = action.RolledPower,
                    FirstRollResult = action.LastRollResult?.Clone(),
                    FirstRollType = action.CurrentRollType,
                    MomentumBefore = momentumBefore,
                    MomentumAfter = momentumBefore
                };

            action.Skill?.NotifyRollResolved(
                action, exhaustedOpponent, exchangeIndex, false, null,
                isClash: cameFromClash, isOneSided: true);

            LogExchange(forcedFailure, isClash: cameFromClash);
            battleContext._battleEvent
                .RaiseExchangeResolved(forcedFailure);

            action.Skill?.NotifyRollEnd(
                action, exhaustedOpponent, exchangeIndex, false, forcedFailure,
                isClash: cameFromClash, isOneSided: true);

            return forcedFailure;
        }

        // [0922_PHASE9_ONE_SIDED_COVER_REDIRECT]
        // Tank cover only intercepts a direct one-sided attack. Leftover rolls
        // from an already-established clash keep their original clash target.
        if (!cameFromClash)
        {
            EnemyCoverResolver.TryRedirectOneSided(
                action,
                battleContext);
        }

        DamagePowerResolution damagePower =
            DamagePowerResolver.ResolveOneSided(
                action);

        bool oneSidedSucceeded =
            damagePower.HasDamage ||
            action.Skill?.IsBlue == true;

        action.Skill?.NotifyRollOutcome(
            action,
            exhaustedOpponent,
            exchangeIndex,
            oneSidedSucceeded,
            isClash: cameFromClash,
            isOneSided: true);

        // Gameplay v5: 일방 Stagger 굴림도 실제 흐트러짐 공격으로 성립한다.
        // HP DamageContext는 만들지 않지만 교환 이벤트와 기세 이동은 반드시 발행한다.
        if (!damagePower.HasDamage &&
            action.Skill?.IsBlue == true)
        {
            Character blueTarget = action.Target;
            int blueDealtGain = prestigeChargeService.ChargeOneSidedParticipant(
                action.Owner, blueTarget, action);
            int blueTakenGain = prestigeChargeService.ChargeOneSidedParticipant(
                blueTarget, action.Owner, action);

            // 1029 DMG-05: 색과 무관하게 성공한 일방타격은 기세를 20 움직인다.
            // BLUE는 HP 피해만 만들지 않으며, 기세 이동은 RED 일방타격과 동일하다.
            MomentumShiftResult blueMomentum =
                momentumManager.ApplyHit(
                    action.Owner);

            ClashExchangeResult staggerExchange = new ClashExchangeResult
            {
                ExchangeIndex = exchangeIndex,
                FirstAction = action,
                SecondAction = exhaustedOpponent,
                IsOneSided = true,
                WasDefenseResolution = true,
                FirstClashPower = action.RolledPower,
                FirstRollResult = action.LastRollResult?.Clone(),
                FirstRollType = action.CurrentRollType,
                WinnerAction = action,
                LoserAction = exhaustedOpponent,
                MomentumBefore = blueMomentum.Before,
                MomentumAfter = blueMomentum.After,
                MomentumShift = blueMomentum.SignedShift,
                HitMomentumShift = blueMomentum.SignedShift,
                DuelMomentumShift = 0,
                FirstPrestigeGain = blueDealtGain,
                SecondPrestigeGain = blueTakenGain
            };

            action.Skill?.NotifyRollResolved(
                action, exhaustedOpponent, exchangeIndex, true, null,
                isClash: cameFromClash, isOneSided: true);

            requiredExchangeReactionPipeline.Apply(
                staggerExchange);

            LogExchange(staggerExchange, isClash: cameFromClash);
            battleContext._battleEvent.RaiseExchangeResolved(staggerExchange);

            action.Skill?.NotifyHit(
                action, exhaustedOpponent, exchangeIndex, staggerExchange,
                isClash: cameFromClash, isOneSided: true);
            action.Skill?.NotifyRollEnd(
                action, exhaustedOpponent, exchangeIndex, true, staggerExchange,
                isClash: cameFromClash, isOneSided: true);

            return staggerExchange;
        }

        if (!damagePower.HasDamage)
        {
            ClashExchangeResult failedExchange = new ClashExchangeResult
            {
                ExchangeIndex = exchangeIndex,
                FirstAction = action,
                SecondAction = exhaustedOpponent,
                IsOneSided = true,
                WasDefenseResolution = damagePower.WasDefenseResolution,
                FirstClashPower = action.RolledPower,
                FirstRollResult = action.LastRollResult?.Clone(),
                FirstRollType = action.CurrentRollType,
                MomentumBefore = momentumBefore,
                MomentumAfter = momentumBefore
            };

            action.Skill?.NotifyRollResolved(
                action, exhaustedOpponent, exchangeIndex, false, null,
                isClash: cameFromClash, isOneSided: true);
            action.Skill?.NotifyRollEnd(
                action, exhaustedOpponent, exchangeIndex, false, failedExchange,
                isClash: cameFromClash, isOneSided: true);

            return failedExchange;
        }

        attackWeightTargetResolver
            .ResolveTargets(
                action);

        DamageContext damageContext = damageManager.ApplyDamageContext(
            action,
            damagePower.PrimaryPower,
            isClashDamage: false,
            targetLostClash: false,
            applyMomentum:
                damagePower.ApplyPrimaryMomentum);

        action.SetDamageContext(damageContext);

        List<DamageContext>
            secondaryDamageContexts =
                ApplyAttackWeightDamage(
                    action,
                    damagePower.SecondaryPower,
                    exchangeIndex,
                    applyMomentum:
                        damagePower.ApplySecondaryMomentum);

        Character target = action.Target;

        int dealtGain =
            prestigeChargeService.ChargeOneSidedParticipant(
                action.Owner,
                target,
                action);

        int takenGain =
            prestigeChargeService.ChargeOneSidedParticipant(
                target,
                action.Owner,
                action);

        // Gameplay v5: 성공한 Attack 굴림은 합/일방 여부와 관계없이
        // 일반 HitShift를 기세에 반영한다.
        // Duel vs Duel만 paired exchange에서 총 40 이동을 사용하고,
        // 일방 Duel은 상대 Duel 교환이 아니므로 일반 적중으로 처리한다.
        MomentumShiftResult momentum =
            momentumManager.ApplyHit(
                action.Owner);

        if (action.ActionType != ActionType.Duel)
            action.Skill?.NotifyOneSideHit(action, damageContext);

        ClashExchangeResult exchange = new ClashExchangeResult
        {
            ExchangeIndex = exchangeIndex,
            FirstAction = action,
            SecondAction = exhaustedOpponent,
            IsOneSided = true,
            FirstClashPower = action.RolledPower,
            FirstRollResult = action.LastRollResult?.Clone(),
            FirstRollType = action.CurrentRollType,
            WinnerAction = action,
            LoserAction = exhaustedOpponent,
            DamageContext = damageContext,
            MomentumBefore = momentum.Before,
            MomentumAfter = momentum.After,
            MomentumShift = momentum.SignedShift,
            HitMomentumShift = momentum.SignedShift,
            DuelMomentumShift = 0,
            FirstPrestigeGain = dealtGain,
            SecondPrestigeGain = takenGain
        };

        exchange.SecondaryDamageContexts.AddRange(
            secondaryDamageContexts);

        action.Skill?.NotifyRollResolved(
            action, exhaustedOpponent, exchangeIndex, true, damageContext,
            isClash: cameFromClash, isOneSided: true);

        requiredExchangeReactionPipeline.Apply(exchange);

        LogExchange(exchange, isClash: cameFromClash);
        battleContext._battleEvent
            .RaiseExchangeResolved(exchange);

        action.Skill?.NotifyHit(
            action, exhaustedOpponent, exchangeIndex, exchange,
            isClash: cameFromClash, isOneSided: true);
        action.Skill?.NotifyRollEnd(
            action, exhaustedOpponent, exchangeIndex, true, exchange,
            isClash: cameFromClash, isOneSided: true);

        ResolveOlafExploitGapChain(exchange);
        return exchange;
    }

    private static bool TryResolveForcedRollJudgment(
        BattleAction first,
        BattleAction second,
        out ClashJudgmentResult result)
    {
        ForcedRollJudgmentDirective firstDirective =
            GetForcedRollJudgment(first);
        ForcedRollJudgmentDirective secondDirective =
            GetForcedRollJudgment(second);

        bool firstForcedWin =
            firstDirective == ForcedRollJudgmentDirective.ForceWin ||
            secondDirective == ForcedRollJudgmentDirective.ForceLoss;

        bool secondForcedWin =
            secondDirective == ForcedRollJudgmentDirective.ForceWin ||
            firstDirective == ForcedRollJudgmentDirective.ForceLoss;

        // Exactly one side owns a forced judgment. Conflicting directives fall
        // through to the ordinary judgment instead of inventing precedence.
        if (firstForcedWin != secondForcedWin)
        {
            bool firstWins = firstForcedWin;
            result = new ClashJudgmentResult(
                firstWins
                    ? ClashJudgmentOutcome.FirstWins
                    : ClashJudgmentOutcome.SecondWins,
                firstWins ? first : second,
                firstWins ? second : first);
            return true;
        }

        bool firstFailed = IsForcedRollFailure(first);
        bool secondFailed = IsForcedRollFailure(second);

        // If both sides somehow force-fail on the same exchange, fall back to
        // the normal judgment contract instead of inventing a new draw rule.
        if (firstFailed == secondFailed)
        {
            result = default;
            return false;
        }

        bool failureFirstWins = !firstFailed;
        result = new ClashJudgmentResult(
            failureFirstWins
                ? ClashJudgmentOutcome.FirstWins
                : ClashJudgmentOutcome.SecondWins,
            failureFirstWins ? first : second,
            failureFirstWins ? second : first);

        return true;
    }

    private static ForcedRollJudgmentDirective GetForcedRollJudgment(
        BattleAction action)
    {
        if (action?.Owner?.Mechanics == null ||
            action.LastRollResult == null)
        {
            return ForcedRollJudgmentDirective.None;
        }

        foreach (CombatMechanic mechanic in action.Owner.Mechanics)
        {
            if (mechanic is IForcedRollJudgmentRule rule &&
                rule.TryGetForcedRollJudgment(
                    action,
                    action.LastRollResult,
                    out ForcedRollJudgmentDirective directive,
                    out _) &&
                directive != ForcedRollJudgmentDirective.None)
            {
                return directive;
            }
        }

        return ForcedRollJudgmentDirective.None;
    }

    private static bool IsForcedRollFailure(
        BattleAction action,
        bool oneSided = false)
    {
        if (action?.Owner?.Mechanics == null ||
            action.LastRollResult == null)
        {
            return false;
        }

        foreach (CombatMechanic mechanic in action.Owner.Mechanics)
        {
            if (mechanic is IForcedRollFailureRule rule &&
                (!oneSided || rule.AppliesToOneSidedRoll(action)) &&
                rule.IsForcedRollFailure(
                    action,
                    action.LastRollResult,
                    out _))
            {
                return true;
            }
        }

        return false;
    }

    private List<DamageContext>
        ApplyAttackWeightDamage(
            BattleAction action,
            int rawPower,
            int exchangeIndex,
            bool applyMomentum)
    {
        List<DamageContext> results =
            new List<DamageContext>();

        if (action == null ||
            action.Skill == null ||
            action.CurrentRollType !=
                CombatRollType.Attack ||
            (action.Skill.AttackWeight <= 1 &&
             YujinJeokseolAim.ResolveSecondary(action) == null))
        {
            return results;
        }

        IReadOnlyList<AttackWeightTarget> targets =
            attackWeightTargetResolver
                .ResolveTargets(
                    action);

        if (targets == null ||
            targets.Count <= 1)
        {
            return results;
        }

        for (int index = 1;
             index < targets.Count;
             index++)
        {
            AttackWeightTarget target =
                targets[index];

            if (target == null ||
                target.IsPrimary ||
                !target.IsValid)
            {
                continue;
            }

            DamageContext context =
                damageManager
                    .ApplyAttackWeightDamageContext(
                        action,
                        target,
                        rawPower,
                        target.TargetPart != null &&
                        target.TargetPart == YujinJeokseolAim.ResolveSecondary(action)
                            ? YujinJeokseolAim.SecondaryDamageRate
                            : action.Skill
                                .SecondaryTargetDamageMultiplier,
                        applyMomentum);

            if (context == null)
                continue;

            action.AddAttackWeightHitResult(
                new AttackWeightHitResult(
                    exchangeIndex,
                    target,
                    context));

            results.Add(
                context);
        }

        return results;
    }

    private static void FinalizeClashSummary(
        ClashResultContext result)
    {
        if (result == null)
            return;

        result.Gap =
            Mathf.Abs(
                result.FirstExchangeWins -
                result.SecondExchangeWins);

        result.IsDraw =
            result.FirstExchangeWins ==
            result.SecondExchangeWins;

        if (result.IsDraw)
        {
            result.WinnerAction = null;
            result.LoserAction = null;
            return;
        }

        bool firstWon =
            result.FirstExchangeWins >
            result.SecondExchangeWins;

        result.WinnerAction =
            firstWon
                ? result.FirstAction
                : result.SecondAction;

        result.LoserAction =
            firstWon
                ? result.SecondAction
                : result.FirstAction;
    }

    private void AddExchangeResult(
        ClashResultContext result,
        ClashExchangeResult exchange)
    {
        if (result == null || exchange == null)
            return;

        result.Exchanges.Add(exchange);

        result.MomentumShift +=
            exchange.MomentumShift;

        result.PrestigeGain +=
            exchange.FirstPrestigeGain +
            exchange.SecondPrestigeGain;

        if (exchange.DamageContext == null)
            return;

        result.DamageContexts.Add(
            exchange.DamageContext);

        int damage = exchange.Damage;

        if (damage > 0)
            result.HitDamages.Add(damage);

        ApplyDamageAggregate(
            result,
            exchange.DamageContext,
            isPrimaryTarget: true);

        if (exchange.SecondaryDamageContexts == null)
            return;

        foreach (DamageContext secondaryContext
                 in exchange.SecondaryDamageContexts)
        {
            if (secondaryContext == null)
                continue;

            result.DamageContexts.Add(
                secondaryContext);

            result.SecondaryDamageContexts.Add(
                secondaryContext);

            ApplyDamageAggregate(
                result,
                secondaryContext,
                isPrimaryTarget: false);
        }
    }

    private void ApplyDamageAggregate(
        ClashResultContext result,
        DamageContext context,
        bool isPrimaryTarget)
    {
        if (result == null || context == null)
            return;

        if (isPrimaryTarget)
        {
            result.DamageContext = context;
            result.DamageResult = context.Result;
            result.DamageEventResult = context.EventResult;
        }

        result.FinalHpDamage += context.FinalHpDamage;
        result.PartHpDamage += context.PartHpDamage;
        result.DirectHpDamage += context.DirectHpDamage;

        result.WasCritical |= context.WasCritical;
        result.WasKilled |= context.WasKilled;
        result.BrokePart |= context.BrokePart;
        result.WeakenedPart |= context.WeakenedPart;

        if (!isPrimaryTarget)
            return;

        if (!result.HasTargetCharacterHpSnapshot)
        {
            result.TargetCharacterHpBefore =
                context.TargetHpBefore;
        }

        result.HasTargetCharacterHpSnapshot =
            true;

        result.TargetCharacterHpAfter =
            context.TargetHpAfter;

        if (!context.HasTargetPartSnapshot)
            return;

        if (!result.HasTargetPartHpSnapshot)
        {
            result.TargetPartHpBefore =
                context.TargetPartHpBefore;
        }

        result.HasTargetPartHpSnapshot = true;
        result.TargetPartHpAfter =
            context.TargetPartHpAfter;
    }

    private void ApplyCharacterRerolls(
        BattleAction first,
        BattleAction second,
        int exchangeIndex)
    {
        int maximum =
            Mathf.Max(
                1,
                clashRules.MaxCharacterRerollsPerExchange);

        for (int rerollIndex = 0;
             rerollIndex < maximum;
             rerollIndex++)
        {
            bool rerolled = false;

            if (TryCharacterReroll(
                    first,
                    second,
                    exchangeIndex,
                    rerollIndex))
            {
                rerolled = true;
            }

            if (TryCharacterReroll(
                    second,
                    first,
                    exchangeIndex,
                    rerollIndex))
            {
                rerolled = true;
            }

            if (!rerolled)
                break;
        }
    }

    private bool TryCharacterReroll(
        BattleAction action,
        BattleAction opponent,
        int exchangeIndex,
        int rerollIndex)
    {
        if (action?.Owner == null ||
            opponent == null)
        {
            return false;
        }

        ExchangeRerollContext context =
            new ExchangeRerollContext(
                action,
                opponent,
                exchangeIndex,
                rerollIndex);

        if (!action.Owner.TryRequestExchangeReroll(context))
            return false;

        action.InvalidateCachedRoll(exchangeIndex);
        clashPowerPipeline.RollForClash(
            action,
            opponent,
            exchangeIndex);

        if (action.LastRollResult != null)
            action.LastRollResult.WasRerolled = true;

        return true;
    }

    private bool ExecuteSkillOnce(
        BattleAction action,
        BattleAction opponentAction,
        ref bool executed,
        bool isClash,
        bool isOneSided)
    {
        if (executed)
            return true;

        if (action?.Skill == null)
            return false;

        if (action.Slot?.ResourceCostCommitted != true &&
            !clashRules.ConsumeResourceOnActionStart &&
            !TryConsumeResource(action))
        {
            return false;
        }

        // Detailed phase order:
        // 사용 전 -> 사용시(Execute) -> 합/일방 시작 -> 공격 시작 전 -> 굴림 시작.
        action.Skill.NotifyBeforeUse(
            action,
            opponentAction,
            isClash,
            isOneSided);

        action.Skill.Execute(action);
        executed = true;

        action.Skill.NotifyAttackResolutionStarting(
            action,
            opponentAction,
            isClash,
            isOneSided);

        if (!CanContinueRoll(action))
            return true;

        if (isOneSided)
        {
            action.Skill.NotifyOneSidedStart(
                action);
        }
        else if (isClash)
        {
            action.Skill.NotifyClashStart(
                action,
                opponentAction);
        }

        action.Skill.NotifyBeforeAttack(
            action,
            opponentAction,
            isClash,
            isOneSided);

        return true;
    }

    private static bool IsBoundToExchangeOpponent(
        BattleAction action,
        BattleAction opponent)
    {
        if (action == null ||
            opponent?.Owner == null)
        {
            return false;
        }

        if (action.Target != opponent.Owner)
            return false;

        BodyPart targetPart =
            action.TargetPart;

        // TargetSlot은 어떤 행동과 합하는지를 결정하고, TargetPart는
        // 그 캐릭터의 어느 부위가 피해를 받는지를 결정한다.
        // 따라서 targetPart가 상대 행동의 OwnerPart와 같을 필요는 없다.
        return targetPart == null ||
               targetPart.Owner == null ||
               targetPart.Owner == opponent.Owner;
    }

    private static string GetActionLabel(
        BattleAction action)
    {
        if (action == null)
            return "NULL";

        return
            $"{GetCharacterName(action.Owner)}/" +
            $"{GetPartName(action.OwnerPart)}/" +
            $"{action.Skill?.SkillName ?? "NULL"}";
    }

    private static string GetCharacterName(
        Character character)
    {
        return character?.Data?.CharacterName ??
               character?.name ??
               "NULL";
    }

    private static string GetPartName(
        BodyPart part)
    {
        return part == null
            ? "CHARACTER"
            : part.Type.ToString();
    }

    private bool TryConsumeResource(
        BattleAction action)
    {
        if (action?.Skill == null || action.Owner == null)
            return false;

        bool consumed =
            action.Skill.TryConsumeResource(
                action.Owner,
                action);

        if (!consumed)
        {
            Debug.LogWarning(
                $"[ClashManager] 행동 비용 부족으로 실행 취소 / " +
                $"Owner={action.Owner.Data?.CharacterName ?? action.Owner.name}, " +
                $"Skill={action.Skill.SkillName}, " +
                $"Energy={action.Owner.CurrentEnergy}/" +
                $"{action.Owner.MaxEnergy}, Cost={action.Skill.EnergyCost}");
        }

        return consumed;
    }

    private bool CanExecuteAction(
        BattleAction action)
    {
        return CanContinueRoll(action);
    }

    private bool CanContinueRoll(
        BattleAction action)
    {
        return ClashContinuationPolicy.CanContinue(action);
    }

    private void LogExchange(
        ClashExchangeResult exchange,
        bool isClash)
    {
        if (exchange?.WinnerAction == null)
            return;

        DamageContext context =
            exchange.DamageContext;

        int before =
            context?.GetPrimaryHpBefore() ?? 0;
        int after =
            context?.GetPrimaryHpAfter() ?? 0;
        int damage =
            context?.GetDisplayDamage() ?? 0;

        bool wasBroken =
            context?.BrokePart == true;

        BattleLogger logger =
            battleContext?.Services?.BattleLogger;

        if (logger == null)
            return;

        if (!isClash || exchange.IsOneSided)
        {
            logger.LogOneSideResult(
                exchange.WinnerAction,
                damage,
                before,
                after,
                wasBroken);
            return;
        }

        logger.LogClashResult(
            exchange.WinnerAction,
            true,
            exchange.WinnerAction == exchange.FirstAction
                ? exchange.FirstClashPower
                : exchange.SecondClashPower,
            exchange.WinnerAction == exchange.FirstAction
                ? exchange.SecondClashPower
                : exchange.FirstClashPower,
            damage,
            exchange.WinnerAction == exchange.FirstAction
                ? exchange.FirstPrestigeGain
                : exchange.SecondPrestigeGain,
            before,
            after,
            wasBroken);

        if (exchange.LoserAction != null)
        {
            logger.LogClashResult(
                exchange.LoserAction,
                false,
                exchange.LoserAction == exchange.FirstAction
                    ? exchange.FirstClashPower
                    : exchange.SecondClashPower,
                exchange.LoserAction == exchange.FirstAction
                    ? exchange.SecondClashPower
                    : exchange.FirstClashPower);
        }
    }

    private string GetActionName(
        BattleAction action)
    {
        if (action == null)
            return "NULL";

        return
            $"Id={action.ActionId}, " +
            $"Index={action.ActionIndex}, " +
            $"{action.Owner?.Data?.CharacterName} " +
            $"{action.OwnerPart?.Type.ToString() ?? "NONE"} / " +
            $"{action.Skill?.SkillName}";
    }
}