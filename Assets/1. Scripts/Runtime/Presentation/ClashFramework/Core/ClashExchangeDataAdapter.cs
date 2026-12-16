using System;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 기존 전투 결과 DTO(BattleClashVisualExchange / ClashExchangeResult / BattleVisualRequest)를
    /// 연출 시스템이 읽기 전용으로 소비할 수 있도록 변환하는 순수 Adapter.
    /// 전투 판정·피해·굴림 소비를 절대 재계산하지 않습니다.
    /// </summary>
    public sealed class ClashExchangeSnapshot
    {
        public long ActionExecutionId;
        public int ExchangeIndex;
        public int SequenceOrderIndex;

        public BattleAction FirstAction;
        public BattleAction SecondAction;
        public Character FirstCharacter;
        public Character SecondCharacter;

        public string FirstSkillId;
        public string SecondSkillId;
        public string FirstSkillName;
        public string SecondSkillName;

        public int FirstRollIndex;
        public int SecondRollIndex;
        public CombatRollType FirstRollType;
        public CombatRollType SecondRollType;

        public ClashExchangeOutcome Outcome;
        public bool IsOneSided;
        public bool IsTie;
        public bool WasCancelled;
        public bool WasDefenseResolution;
        public bool IsDuelExchange;
        public int TieRerollCount;

        public BattleAction WinnerAction;
        public BattleAction LoserAction;
        public Character WinnerCharacter;
        public Character LoserCharacter;

        public bool HasDamage;
        public int DisplayDamage;
        public int StaggerDamage;
        public bool IsCritical;
        public bool WasKilled;
        public bool BrokePart;
        public bool WeakenedPart;
        public bool TriggeredStagger;
        public BodyPart TargetPart;

        public BattleVisualRequest AttackRequest;
        public BattleClashVisualExchange SourceVisualExchange;

        public bool FirstIsWinner =>
            WinnerCharacter != null && ReferenceEquals(WinnerCharacter, FirstCharacter);

        public bool SecondIsWinner =>
            WinnerCharacter != null && ReferenceEquals(WinnerCharacter, SecondCharacter);

        public bool FirstIsLoser =>
            LoserCharacter != null && ReferenceEquals(LoserCharacter, FirstCharacter);

        public bool SecondIsLoser =>
            LoserCharacter != null && ReferenceEquals(LoserCharacter, SecondCharacter);

        public bool EvaluateCondition(PresentationEventCondition condition, bool actorIsFirst)
        {
            return condition switch
            {
                PresentationEventCondition.Always => true,
                PresentationEventCondition.OnClashWin => actorIsFirst ? FirstIsWinner : SecondIsWinner,
                PresentationEventCondition.OnClashLose => actorIsFirst ? FirstIsLoser : SecondIsLoser,
                PresentationEventCondition.OnClashTie => IsTie,
                PresentationEventCondition.OnDamageDealt => HasDamage && (actorIsFirst ? FirstIsWinner : SecondIsWinner),
                PresentationEventCondition.OnOneSided => IsOneSided,
                PresentationEventCondition.OnCritical => IsCritical && (actorIsFirst ? FirstIsWinner : SecondIsWinner),
                PresentationEventCondition.OnKill => WasKilled && (actorIsFirst ? FirstIsWinner : SecondIsWinner),
                PresentationEventCondition.OnPartBreak => BrokePart && (actorIsFirst ? FirstIsWinner : SecondIsWinner),
                PresentationEventCondition.OnStagger => TriggeredStagger && (actorIsFirst ? FirstIsWinner : SecondIsWinner),
                PresentationEventCondition.OnDefenseResolution => WasDefenseResolution,
                _ => false
            };
        }

        public static ClashExchangeSnapshot FromVisualExchange(
            BattleVisualRequest rootRequest,
            BattleClashVisualExchange exchange,
            int sequenceOrderIndex)
        {
            if (rootRequest == null || exchange == null)
                return null;

            BattleAction first = rootRequest.SourceAction;
            BattleAction second = rootRequest.OpponentAction;
            BattleVisualRequest atk = exchange.AttackRequest;

            Character firstChar = rootRequest.Attacker ?? first?.Owner;
            Character secondChar = rootRequest.Target ?? second?.Owner;

            Character winnerChar = exchange.WinnerAction?.Owner ?? atk?.Attacker;
            Character loserChar = exchange.LoserAction?.Owner ?? atk?.Target;

            ClashExchangeOutcome outcome;
            if (exchange.WasCancelled)
            {
                outcome = ClashExchangeOutcome.Cancelled;
            }
            else if (exchange.IsOneSided)
            {
                outcome = ReferenceEquals(winnerChar, secondChar) && secondChar != null
                    ? ClashExchangeOutcome.OneSidedSecond
                    : ClashExchangeOutcome.OneSidedFirst;
            }
            else if (exchange.IsTie)
            {
                outcome = ClashExchangeOutcome.Tie;
            }
            else if (ReferenceEquals(winnerChar, firstChar))
            {
                outcome = ClashExchangeOutcome.FirstWon;
            }
            else if (ReferenceEquals(winnerChar, secondChar))
            {
                outcome = ClashExchangeOutcome.SecondWon;
            }
            else
            {
                outcome = ClashExchangeOutcome.None;
            }

            int firstRollIdx = exchange.DisplayStep.AttackerRollResult != null
                ? exchange.DisplayStep.AttackerRollResult.RollIndex
                : exchange.FirstRollIndex;

            int secondRollIdx = exchange.DisplayStep.TargetRollResult != null
                ? exchange.DisplayStep.TargetRollResult.RollIndex
                : exchange.SecondRollIndex;

            bool hasDamage = atk != null && (atk.FinalHpDamage > 0 || atk.PartHpDamage > 0 || atk.FallbackDamage > 0 || atk.StaggerDamage > 0 || (atk.HitDamages != null && atk.HitDamages.Count > 0 && atk.HitDamages[0] > 0));
            bool triggeredStagger = atk != null && atk.StaggerDamage > 0 && atk.StaggerGaugeAfter <= 0;

            return new ClashExchangeSnapshot
            {
                ActionExecutionId = first != null ? first.ActionId : rootRequest.RequestId,
                ExchangeIndex = exchange.ExchangeIndex,
                SequenceOrderIndex = sequenceOrderIndex,
                FirstAction = first,
                SecondAction = second,
                FirstCharacter = firstChar,
                SecondCharacter = secondChar,
                FirstSkillId = first?.Skill?.Definition?.SkillId ?? first?.Skill?.SkillName ?? "",
                SecondSkillId = second?.Skill?.Definition?.SkillId ?? second?.Skill?.SkillName ?? "",
                FirstSkillName = first?.Skill?.SkillName ?? "",
                SecondSkillName = second?.Skill?.SkillName ?? "",
                FirstRollIndex = Mathf.Max(0, firstRollIdx),
                SecondRollIndex = Mathf.Max(0, secondRollIdx),
                FirstRollType = exchange.FirstRollType,
                SecondRollType = exchange.SecondRollType,
                Outcome = outcome,
                IsOneSided = exchange.IsOneSided,
                IsTie = exchange.IsTie,
                WasCancelled = exchange.WasCancelled,
                WasDefenseResolution = exchange.WasDefenseResolution,
                IsDuelExchange = exchange.IsDuelExchange,
                TieRerollCount = exchange.TieRerollCount,
                WinnerAction = exchange.WinnerAction,
                LoserAction = exchange.LoserAction,
                WinnerCharacter = winnerChar,
                LoserCharacter = loserChar,
                HasDamage = hasDamage,
                DisplayDamage = atk != null ? Mathf.Max(atk.FinalHpDamage, atk.FallbackDamage) : 0,
                StaggerDamage = atk?.StaggerDamage ?? 0,
                IsCritical = atk?.WasCritical == true,
                WasKilled = atk?.WasKilled == true,
                BrokePart = atk?.BrokePart == true,
                WeakenedPart = atk?.WeakenedPart == true,
                TriggeredStagger = triggeredStagger,
                TargetPart = atk?.TargetPart ?? rootRequest.TargetPart,
                AttackRequest = atk,
                SourceVisualExchange = exchange
            };
        }

        /// <summary>
        /// 에디터 미리보기 및 자동화 검증 전용 Mock 스냅샷 생성기. 실제 전투 상태를 일절 건드리지 않습니다.
        /// </summary>
        public static ClashExchangeSnapshot CreatePreviewMock(
            int exchangeIndex,
            int firstRollIndex,
            int secondRollIndex,
            ClashExchangeOutcome outcome,
            bool hasDamage = true,
            bool isCritical = false,
            bool wasKilled = false,
            bool brokePart = false,
            bool triggeredStagger = false,
            bool wasDefenseResolution = false,
            int displayDamage = 18)
        {
            return new ClashExchangeSnapshot
            {
                ActionExecutionId = 990000 + exchangeIndex,
                ExchangeIndex = exchangeIndex,
                SequenceOrderIndex = exchangeIndex,
                FirstRollIndex = Mathf.Max(0, firstRollIndex),
                SecondRollIndex = Mathf.Max(0, secondRollIndex),
                Outcome = outcome,
                IsOneSided = outcome == ClashExchangeOutcome.OneSidedFirst || outcome == ClashExchangeOutcome.OneSidedSecond,
                IsTie = outcome == ClashExchangeOutcome.Tie,
                WasCancelled = outcome == ClashExchangeOutcome.Cancelled,
                WasDefenseResolution = wasDefenseResolution,
                HasDamage = hasDamage && outcome != ClashExchangeOutcome.Tie && outcome != ClashExchangeOutcome.Cancelled && !wasDefenseResolution,
                DisplayDamage = hasDamage ? displayDamage : 0,
                IsCritical = isCritical,
                WasKilled = wasKilled,
                BrokePart = brokePart,
                TriggeredStagger = triggeredStagger
            };
        }
    }
}
