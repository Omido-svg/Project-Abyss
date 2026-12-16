using System.Collections;
using System.Collections.Generic;

/// <summary>
/// ActionResolver가 Presentation concrete type을 직접 알지 않도록 하는 최소 계약.
/// </summary>
public interface IBattleActionPresentation
{
    IEnumerator PlayStandalone(BattleAction action);
    IEnumerator PlayClash(ClashResultContext result);
}

/// <summary>
/// R6-Ic optional presentation for ALREADY committed combat exchanges.
/// Existing production presenters still support their original PlayClash.
/// </summary>
public interface IBattleActionStepPresentation
{
    IEnumerator PlayCommittedExchange(
        ClashResultContext root, ClashExchangeResult exchange);
}

public sealed class BattleActionPresentationService :
    IBattleActionPresentation, IBattleActionStepPresentation
{
    private readonly BattleAnimationDirector director;
    private readonly BattleVisualRequestBuilder requestBuilder;

    public BattleActionPresentationService(
        BattleAnimationDirector director)
    {
        this.director = director;
        requestBuilder = new BattleVisualRequestBuilder();
    }

    public IEnumerator PlayStandalone(BattleAction action)
    {
        if (BattleSimulationRuntime.IsBatchSimulation ||
            action == null ||
            director == null)
        {
            yield break;
        }

        List<int> hitDamages =
            CreateHitDamagesFromAction(action);

        BattleVisualRequest request =
            requestBuilder.Build(
                action,
                clashSteps: null,
                hitDamages: hitDamages,
                opponentAction: null,
                targetPartHpBefore: null,
                targetPartHpAfter: null,
                damageContext: null);

        if (request == null)
            yield break;

        yield return director.Play(request);
    }

    public IEnumerator PlayClash(ClashResultContext result)
    {
        if (result == null ||
            BattleSimulationRuntime.IsBatchSimulation ||
            director == null)
        {
            yield break;
        }

        BattleVisualRequest request =
            requestBuilder.BuildClashSequence(result);

        if (request == null)
            yield break;

        yield return director.Play(request);
    }

    /// <summary>
    /// Build an isolated one-exchange visual request. Never re-run any
    /// roll, damage, status or BattleEvent. Original ExchangeIndex survives.
    /// Each request uses the existing Timeline pipeline and is awaited
    /// before the next reaction or original exchange.
    /// </summary>
    public IEnumerator PlayCommittedExchange(
        ClashResultContext root, ClashExchangeResult exchange)
    {
        if (root == null || exchange == null ||
            BattleSimulationRuntime.IsBatchSimulation || director == null)
            yield break;
        if (root.Exchanges == null || !root.Exchanges.Contains(exchange))
            throw new System.InvalidOperationException(
                "Cannot present an exchange absent from the committed domain result.");

        var slice = new ClashResultContext
        {
            FirstAction = root.FirstAction,
            SecondAction = root.SecondAction,
            IsClash = root.IsClash,
            MomentumAtStart = exchange.MomentumBefore,
            MomentumAfterResolution = exchange.MomentumAfter
        };
        slice.Exchanges.Add(exchange);
        var request = requestBuilder.BuildClashSequence(slice);
        if (request == null)
            yield break;

        int orderIdx = root.Exchanges.IndexOf(exchange);
        request.IsStepwiseExchange = true;
        request.StepwiseRootContext = root;
        request.StepwiseExchangeOrderIndex = orderIdx >= 0 ? orderIdx : exchange.ExchangeIndex;
        request.StepwiseExpectMoreExchanges = HasMoreStepwiseExchangesExpected(root, exchange);

        yield return director.Play(request);
    }

    /// <summary>
    /// 현재 교환 이후 동일 ClashResultContext 내에서 후속 굴림이 이어질지 읽기 전용으로 판별합니다.
    /// (전투 로직/난수/판정을 일절 변경하지 않으며, 진입 1회 → 연속 타격 → 마지막 1회 후퇴 연출을 유지하기 위한 용도입니다.)
    /// </summary>
    private static bool HasMoreStepwiseExchangesExpected(
        ClashResultContext root,
        ClashExchangeResult currentExchange)
    {
        if (root == null || currentExchange == null)
            return false;
        if (currentExchange.WasCancelled || currentExchange.IsContentError)
            return false;

        BattleAction first = root.FirstAction;
        BattleAction second = root.SecondAction;
        Character firstOwner = first?.Owner;
        Character secondOwner = second?.Owner ?? first?.Target;

        // 누군가 사망했으면 이 교환이 마지막
        if (firstOwner == null || firstOwner.IsDead)
            return false;
        if (secondOwner != null && secondOwner.IsDead)
            return false;
        if (currentExchange.DamageContext != null && currentExchange.DamageContext.WasKilled)
            return false;

        int firstTotal = first != null ? first.GetEffectiveExchangeRollCount() : 0;
        int secondTotal = second != null ? second.GetEffectiveExchangeRollCount() : 0;

        int firstConsumed = 0;
        int secondConsumed = 0;
        if (root.Exchanges != null)
        {
            for (int i = 0; i < root.Exchanges.Count; i++)
            {
                var ex = root.Exchanges[i];
                if (ex == null || ex.WasCancelled) continue;

                if (!ex.IsOneSided)
                {
                    firstConsumed++;
                    secondConsumed++;
                }
                else
                {
                    if (ex.WinnerAction == second || (second != null && ex.FirstAction == second))
                        secondConsumed++;
                    else
                        firstConsumed++;
                }
            }
        }

        bool firstAliveAndReady = first != null && ClashContinuationPolicy.CanContinue(first);
        bool secondAliveAndReady = second != null && ClashContinuationPolicy.CanContinue(second);

        // 동률(Tie)인 경우 양측이 행동 가능하면 재굴림/후속 교환 지속
        if (currentExchange.IsTie && firstAliveAndReady && (second == null || secondAliveAndReady))
            return true;

        bool firstCanContinue = firstAliveAndReady && firstConsumed < firstTotal;
        bool secondCanContinue = secondAliveAndReady && secondConsumed < secondTotal;
        return firstCanContinue || secondCanContinue;
    }

    private static List<int> CreateHitDamagesFromAction(
        BattleAction action)
    {
        List<int> result = new();

        int resolvedDamage =
            action?.PrimaryDamageContext
                ?.GetDisplayDamage() ?? 0;

        if (resolvedDamage > 0)
        {
            result.Add(resolvedDamage);
            return result;
        }

        if (action?.HasDamageLog == true &&
            action.LoggedDamage > 0)
        {
            result.Add(action.LoggedDamage);
        }

        return result;
    }
}