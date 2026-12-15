using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class CharacterBehaviorCoverageCatalog
{
    private static readonly HashSet<Type> SupportedMechanics =
        new HashSet<Type>
        {
            typeof(OlafMadnessMechanic),
            typeof(OlafImmortalFuryMechanic),
            typeof(OlafBloodyAxeMechanic),
            typeof(YujinMechanic),
            typeof(YujinHwanhyeongFlowPassiveMechanic),
            typeof(HifumiMechanic),
            typeof(StaggerGaugeMechanic),
            typeof(EliteEnemyMechanic),
            typeof(EnemyPostureMechanic),
            typeof(NormalEnemyBloodScentMechanic)
        };

    public static bool IsSupported(
        Type mechanicType)
    {
        if (mechanicType == null)
            return false;

        return SupportedMechanics.Any(
            supported => supported.IsAssignableFrom(mechanicType));
    }

    public static IReadOnlyList<string> GetRequiredMechanicNames(
        CharacterAuthoringBundle bundle)
    {
        List<string> required = new List<string>();

        switch (bundle?.Kind)
        {
            case CharacterAuthoringKind.Olaf:
                required.Add(nameof(OlafMadnessMechanic));
                required.Add(nameof(OlafImmortalFuryMechanic));
                break;

            case CharacterAuthoringKind.Yujin:
                required.Add(nameof(YujinMechanic));
                break;

            case CharacterAuthoringKind.Hifumi:
                required.Add(nameof(HifumiMechanic));
                break;

            case CharacterAuthoringKind.EliteEnemy:
            {
                // 0916 정본: BossPhaseData를 가진 보스는 legacy EliteEnemyMechanic을
                // 요구하지 않는다. 순수 엘리트만 해당 mechanic을 유지한다.
                bool isBossProfile =
                    bundle.CharacterData?.BossPhases != null &&
                    bundle.CharacterData.BossPhases.Count > 0;
                if (!isBossProfile)
                    required.Add(nameof(EliteEnemyMechanic));
                if (bundle.UseElitePostureRotation)
                    required.Add(nameof(EnemyPostureMechanic));
                break;
            }

            case CharacterAuthoringKind.NormalEnemy:
                required.Add(nameof(NormalEnemyBloodScentMechanic));
                break;
        }

        return required;
    }

    public static CharacterVerificationCaseResult Verify(
        CharacterVerificationContext context)
    {
        Character owner = context?.Character;
        Character target = context?.OpponentCharacter;

        if (owner == null || target == null)
        {
            return context?.Fail(
                "Owner와 Target Fixture 존재",
                "NULL");
        }

        List<string> failures = new List<string>();
        List<string> observations = new List<string>();
        IReadOnlyList<CombatMechanic> mechanics = owner.Mechanics;

        IReadOnlyList<string> required =
            GetRequiredMechanicNames(context.Bundle);

        foreach (string name in required)
        {
            bool found = mechanics.Any(
                item => item != null &&
                        item.GetType().Name == name);

            if (!found)
                failures.Add($"필수 메커닉 누락: {name}");
        }

        foreach (CombatMechanic mechanic in mechanics)
        {
            if (mechanic == null)
                continue;

            if (!IsSupported(mechanic.GetType()))
            {
                failures.Add(
                    $"행동 시나리오가 등록되지 않은 메커닉: {mechanic.GetType().FullName}");
                continue;
            }

            if (!mechanic.IsInitialized ||
                !mechanic.IsRegistered ||
                mechanic.Owner != owner)
            {
                failures.Add(
                    $"{mechanic.GetType().Name}: 초기화/등록/Owner 연결 실패");
                continue;
            }

            try
            {
                VerifyOne(
                    context,
                    mechanic,
                    failures,
                    observations);
            }
            catch (Exception exception)
            {
                failures.Add(
                    $"{mechanic.GetType().Name}: {exception.GetType().Name} - {exception.Message}");
            }
        }

        try
        {
            VerifyNamedSkillContracts(
                context,
                failures,
                observations);
        }
        catch (Exception exception)
        {
            failures.Add(
                $"고유 스킬 계약: {exception.GetType().Name} - {exception.Message}");
        }

        if (failures.Count == 0)
        {
            return context.Pass(
                "모든 필수 패시브 메커닉의 강제 이벤트 시나리오 통과",
                $"PASS / Mechanics={mechanics.Count}",
                string.Join("\n", observations));
        }

        return context.Fail(
            "모든 필수 패시브 메커닉의 강제 이벤트 시나리오 통과",
            $"FAIL {failures.Count}",
            string.Join("\n", failures) +
            "\n\nObservations\n" +
            string.Join("\n", observations));
    }

    private static void VerifyOne(
        CharacterVerificationContext context,
        CombatMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        switch (mechanic)
        {
            case OlafMadnessMechanic madness:
                VerifyOlafMadness(context, madness, failures, observations);
                break;

            case OlafImmortalFuryMechanic immortal:
                VerifyOlafImmortal(context, immortal, failures, observations);
                break;

            case OlafBloodyAxeMechanic bloodyAxe:
                VerifyBloodyAxe(context, bloodyAxe, failures, observations);
                break;

            case YujinMechanic yujin:
                VerifyYujin(context, yujin, failures, observations);
                break;

            case YujinHwanhyeongFlowPassiveMechanic hwanhyeongFlow:
                VerifyYujinHwanhyeongFlowPassive(
                    context,
                    hwanhyeongFlow,
                    failures,
                    observations);
                break;

            case EliteEnemyMechanic elite:
                VerifyElite(context, elite, failures, observations);
                break;

            case EnemyPostureMechanic posture:
                VerifyPosture(context, posture, failures, observations);
                break;

            case NormalEnemyBloodScentMechanic bloodScent:
                VerifyBloodScent(context, bloodScent, failures, observations);
                break;
        }
    }

    private static void VerifyYujinHwanhyeongFlowPassive(
        CharacterVerificationContext context,
        YujinHwanhyeongFlowPassiveMechanic passive,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Yujin owner =
            context?.Character as Yujin;

        YujinMechanic mechanic =
            owner?.GetMechanic<YujinMechanic>();

        if (owner == null ||
            mechanic == null ||
            passive == null ||
            passive.Owner != owner ||
            passive.SenseGain <= 0)
        {
            failures.Add(
                "YujinHwanhyeongFlowPassiveMechanic 등록/Owner/SenseGain 계약 불일치");
            return;
        }

        // 실제 WeaponChanged 이벤트 경로까지 강제한다.
        // 기본 TurnStart의 감 +1과 환형의 흐름 보너스 +SenseGain이 함께 들어와야 한다.
        YujinWeaponType originalWeapon =
            mechanic.CurrentWeapon;

        int originalSense =
            mechanic.Sense;

        YujinWeaponType targetWeapon =
            originalWeapon == YujinWeaponType.Baeku
                ? YujinWeaponType.Jeokseol
                : YujinWeaponType.Baeku;

        mechanic.SetWeaponForVerification(
            originalWeapon);

        bool queued =
            mechanic.QueueWeaponSwitchFromPreparation(
                targetWeapon,
                paidEnergyCost: 0);

        context.BattleContext?._battleEvent
            ?.RaiseTurnStart(990001);

        int gained =
            mechanic.Sense -
            originalSense;

        bool applied =
            mechanic.CurrentWeapon ==
            targetWeapon;

        bool valid =
            queued &&
            applied &&
            gained ==
                1 + passive.SenseGain;

        if (!valid)
        {
            failures.Add(
                $"환형의 흐름 이벤트 경로 불일치: " +
                $"Queued={queued}, Applied={applied}, " +
                $"SenseGain={gained}, " +
                $"Expected={1 + passive.SenseGain}");
        }
        else
        {
            observations.Add(
                $"환형의 흐름 WeaponChanged 이벤트 PASS / " +
                $"기본+1 + 패시브+{passive.SenseGain}");
        }

        // 같은 Fixture의 후속 검증에 영향을 주지 않도록 복구한다.
        mechanic.SetWeaponForVerification(
            originalWeapon);

        CharacterVerificationScenarioTools.TrySetPrivateField(
            mechanic,
            "sense",
            originalSense);
    }

    private static void VerifyOlafMadness(
        CharacterVerificationContext context,
        OlafMadnessMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        BattleAction probe = CharacterVerificationScenarioTools.CreateAction(
            owner,
            CharacterVerificationScenarioTools.GetUsablePart(owner),
            owner.RuntimeSkills.FirstOrDefault(),
            context.OpponentCharacter,
            CharacterVerificationScenarioTools.GetUsablePart(context.OpponentCharacter));

        DamageContext damage = new DamageContext(
            DamageRequest.Direct(
                context.OpponentCharacter,
                owner,
                10,
                probe));

        int[] values = { 0, 4, 8 };
        foreach (int value in values)
        {
            mechanic.SetMadnessForDebug(value);
            int expectedBonus = value / OlafMadnessMechanic.MadnessPerStage;
            int roll = mechanic.ModifyRoll(probe, 10);
            int taken = mechanic.ModifyDamageTaken(damage, 10);

            if (roll != 10 + expectedBonus ||
                taken != 10 + expectedBonus)
            {
                failures.Add(
                    $"OlafMadness {value}: Roll={roll}, DamageTaken={taken}, " +
                    $"Expected={10 + expectedBonus}");
            }
        }

        mechanic.SetMadnessForDebug(0);
        observations.Add("OlafMadness: 0/4/8 판정·피해 보정 PASS");

        VerifyOlafDiceContracts(
            context,
            failures,
            observations);

        VerifyOlafDuelExchange(
            context,
            mechanic,
            OlafSkillIds.Standard,
            shouldRequireWin: true,
            failures,
            observations);

        VerifyOlafDuelExchange(
            context,
            mechanic,
            OlafSkillIds.Rend,
            shouldRequireWin: false,
            failures,
            observations);

        int beforeBreak = mechanic.CurrentMadness;
        BodyPart targetPart =
            CharacterVerificationScenarioTools.GetUsablePart(
                context.OpponentCharacter);
        context.BattleContext._battleEvent.RaiseBodyPartDestroyed(
            context.OpponentCharacter,
            targetPart);

        if (mechanic.CurrentMadness !=
            Mathf.Min(OlafMadnessMechanic.MaxMadnessValue, beforeBreak + OlafMadnessMechanic.PartBreakMadnessGain))
        {
            failures.Add($"Olaf 부위 파괴 이벤트가 광기 +{OlafMadnessMechanic.PartBreakMadnessGain}을 주지 않았습니다.");
        }
        else
        {
            observations.Add($"Olaf 부위 파괴 광기 +{OlafMadnessMechanic.PartBreakMadnessGain} PASS");
        }
    }

    private static void VerifyOlafDiceContracts(
        CharacterVerificationContext context,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        (string SkillId, int BasePower, int RollCount)[] contracts =
        {
            (OlafSkillIds.EnduringSlash, 13, 3),
            (OlafSkillIds.OverheadSmash, 14, 2),
            (OlafSkillIds.WildHack, 16, 3),
            (OlafSkillIds.Standard, 16, 2),
            (OlafSkillIds.Rend, 12, 3)
        };

        bool allValid = true;

        foreach ((string skillId, int basePower, int rollCount) in contracts)
        {
            SkillDefinition definition =
                CharacterVerificationScenarioTools.FindDefinition(
                    context.Bundle,
                    skillId);

            bool valid =
                definition != null &&
                definition.BasePower == basePower &&
                definition.Rolls != null &&
                definition.Rolls.Count == rollCount &&
                definition.Rolls.All(roll =>
                    roll != null &&
                    roll.RngSource == RollRngSource.Dice &&
                    roll.DiceMode == DicePowerMode.BasePlusRoll &&
                    roll.SafeMinPower == 1 &&
                    roll.SafeMaxPower == 8 &&
                    roll.GetDiceFinalMinPower(basePower) == basePower + 1 &&
                    roll.GetDiceFinalMaxPower(basePower) == basePower + 8);

            if (!valid)
            {
                allValid = false;
                failures.Add(
                    $"Olaf Dice 계약 불일치: {skillId}, " +
                    $"Base={definition?.BasePower}, " +
                    $"Rolls={definition?.Rolls?.Count ?? 0}");
            }
        }

        if (allValid)
        {
            observations.Add(
                "Olaf Dice: 공용 BasePlusRoll·스킬별 BasePower·공통 d8 PASS");
        }
    }

    private static void VerifyOlafDuelExchange(
        CharacterVerificationContext context,
        OlafMadnessMechanic mechanic,
        string skillId,
        bool shouldRequireWin,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        SkillDefinition definition =
            CharacterVerificationScenarioTools.FindDefinition(
                context.Bundle,
                skillId);
        Skill skill =
            CharacterVerificationScenarioTools.FindRuntimeSkill(
                owner,
                definition);
        Skill opponentSkill = target.RuntimeSkills
            .FirstOrDefault(item => item?.ActionType == ActionType.Duel) ??
            target.RuntimeSkills.FirstOrDefault();

        if (skill == null || opponentSkill == null)
        {
            failures.Add($"Olaf Duel 시나리오 스킬 누락: {skillId}");
            return;
        }

        BodyPart ownerPart = CharacterVerificationScenarioTools.GetUsablePart(owner);
        BodyPart targetPart = CharacterVerificationScenarioTools.GetUsablePart(target);
        CharacterVerificationScenarioTools.ResetCombatState(target);
        mechanic.SetMadnessForDebug(0);

        BattleAction mine = CharacterVerificationScenarioTools.CreateAction(
            owner, ownerPart, skill, target, targetPart, 910001);
        BattleAction theirs = CharacterVerificationScenarioTools.CreateAction(
            target, targetPart, opponentSkill, owner, ownerPart, 910002);
        mine.CurrentRollType = CombatRollType.Attack;

        DamageContext damage = new DamageContext(
            DamageRequest.SkillPart(mine, 1, false))
        {
            AppliedDamage = 1,
            AppliedPartDamage = 1,
            WasApplied = true
        };

        ClashExchangeResult exchange = new ClashExchangeResult
        {
            FirstAction = mine,
            SecondAction = theirs,
            WinnerAction = shouldRequireWin ? mine : theirs,
            LoserAction = shouldRequireWin ? theirs : mine,
            DamageContext = shouldRequireWin ? damage : null,
            IsDuelExchange = true
        };

        context.BattleContext._battleEvent.RaiseExchangeResolved(exchange);

        if (skillId == OlafSkillIds.Standard)
        {
            // 「표준」은 승리 시 혈상, 패배 시 광기를 각각 따로 준다.
            ClashExchangeResult losingExchange =
                new ClashExchangeResult
                {
                    FirstAction = mine,
                    SecondAction = theirs,
                    WinnerAction = theirs,
                    LoserAction = mine,
                    DamageContext = null,
                    IsDuelExchange = true
                };

            context.BattleContext
                ._battleEvent
                .RaiseExchangeResolved(
                    losingExchange);
        }

        int bleeding = target.GetPartStatus<Bleeding>(targetPart)?.Stack ?? 0;
        bool valid = skillId == OlafSkillIds.Standard
            ? bleeding >= 2 && mechanic.CurrentMadness == 1
            : bleeding >= 1 && mechanic.CurrentMadness == 1;

        if (!valid)
        {
            failures.Add(
                $"Olaf {skillId} 교환 효과 불일치: Bleeding={bleeding}, " +
                $"Madness={mechanic.CurrentMadness}");
        }
        else
        {
            observations.Add(
                $"Olaf {skillId}: 최신 승패별 혈상·광기 규칙 PASS / " +
                $"Bleeding={bleeding}, Madness={mechanic.CurrentMadness}");
        }
    }

    private static void VerifyOlafImmortal(
        CharacterVerificationContext context,
        OlafImmortalFuryMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        BodyPart part = CharacterVerificationScenarioTools.GetUsablePart(owner);
        BattleAction action = CharacterVerificationScenarioTools.CreateAction(
            owner,
            part,
            owner.RuntimeSkills.FirstOrDefault(),
            context.OpponentCharacter,
            CharacterVerificationScenarioTools.GetUsablePart(context.OpponentCharacter));

        mechanic.Activate(action);
        DamageContext damage = new DamageContext(
            DamageRequest.Direct(
                context.OpponentCharacter,
                owner,
                999,
                action));
        damage.TargetPart = part;

        int limited = mechanic.ModifyDamageTaken(damage, 999);
        bool activeValid =
            mechanic.IsActive &&
            !mechanic.CanOwnerDie() &&
            !mechanic.CanBreakOwnerPart(part, action) &&
            limited <= Mathf.Max(0, owner.CurrentHP - 1);

        context.BattleContext._battleEvent.RaiseTurnEnd(1);

        if (!activeValid || mechanic.IsActive)
        {
            failures.Add(
                $"Olaf 배수진 불일치: ActiveValid={activeValid}, " +
                $"Released={!mechanic.IsActive}, Limited={limited}");
        }
        else
        {
            observations.Add("Olaf 배수진 피해 제한·파괴/사망 차단·턴 종료 해제 PASS");
        }
    }

    private static void VerifyBloodyAxe(
        CharacterVerificationContext context,
        OlafBloodyAxeMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        Skill skill = owner.RuntimeSkills
            .FirstOrDefault(item => item?.ActionType == ActionType.NormalAttack);
        BodyPart ownerPart = CharacterVerificationScenarioTools.GetUsablePart(owner);
        BodyPart targetPart = CharacterVerificationScenarioTools.GetUsablePart(target);

        if (skill == null)
        {
            failures.Add("피 묻은 도끼 검증용 일반공격이 없습니다.");
            return;
        }

        CharacterVerificationScenarioTools.ResetCombatState(target);
        BattleAction action = CharacterVerificationScenarioTools.CreateAction(
            owner, ownerPart, skill, target, targetPart, 920001);
        action.FinalPower = 3;
        action.HasRolled = true;

        DamageContext damage = new DamageContext(
            DamageRequest.SkillPart(action, 3, false))
        {
            AppliedDamage = 3,
            AppliedPartDamage = 3,
            WasApplied = true
        };

        DamageEventResult eventResult = DamageEventResult.FromContext(damage);
        context.BattleContext._battleEvent.RaiseDamageEventResolved(eventResult);
        int first = targetPart == null
            ? target.GetStatus<Bleeding>()?.Stack ?? 0
            : target.GetPartStatus<Bleeding>(targetPart)?.Stack ?? 0;

        context.BattleContext._battleEvent.RaiseDamageEventResolved(eventResult);
        int second = targetPart == null
            ? target.GetStatus<Bleeding>()?.Stack ?? 0
            : target.GetPartStatus<Bleeding>(targetPart)?.Stack ?? 0;

        context.BattleContext._battleEvent.RaiseActionEnd(action);
        context.BattleContext._battleEvent.RaiseDamageEventResolved(eventResult);
        int third = targetPart == null
            ? target.GetStatus<Bleeding>()?.Stack ?? 0
            : target.GetPartStatus<Bleeding>(targetPart)?.Stack ?? 0;

        if (first <= 0 || second != first || third <= second)
        {
            failures.Add(
                $"피 묻은 도끼 once-per-action 불일치: {first}/{second}/{third}");
        }
        else
        {
            observations.Add("피 묻은 도끼 양수 일반공격·행동당 1회·ActionEnd 해제 PASS");
        }
    }

    private static void VerifyYujin(
        CharacterVerificationContext context,
        YujinMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        int beforeSense = mechanic.Sense;
        context.BattleContext._battleEvent.RaiseTurnStart(1);
        if (mechanic.Sense != beforeSense + 1)
            failures.Add("천명 TurnStart 살수의 감 +1 실패");

        YujinWeaponType[] weapons =
        {
            YujinWeaponType.Baeku,
            YujinWeaponType.Jeokseol,
            YujinWeaponType.Nakil
        };

        foreach (YujinWeaponType weapon in weapons)
        {
            if (mechanic.CurrentWeapon != weapon)
                mechanic.SetWeaponForVerification(weapon);

            int inspectionFront = mechanic.GetSkillPower(
                YujinSkillIds.Inspection, true);
            int inspectionBack = mechanic.GetSkillPower(
                YujinSkillIds.Inspection, false);
            int duelFront = mechanic.GetSkillPower(
                YujinSkillIds.Inscription, true);
            int duelBack = mechanic.GetSkillPower(
                YujinSkillIds.Inscription, false);

            int expectedInspectionFront = weapon switch
            {
                YujinWeaponType.Baeku => 18,
                YujinWeaponType.Jeokseol => 20,
                _ => 44
            };
            int expectedDuelFront = weapon switch
            {
                YujinWeaponType.Baeku => 20,
                YujinWeaponType.Jeokseol => 22,
                _ => 46
            };

            if (inspectionFront != expectedInspectionFront ||
                inspectionBack != 13 ||
                duelFront != expectedDuelFront ||
                duelBack != 15)
            {
                failures.Add(
                    $"천명 {weapon} 위력표 불일치: " +
                    $"I={inspectionFront}/{inspectionBack}, " +
                    $"D={duelFront}/{duelBack}");
            }
        }

        VerifyYujinMarkIgnitions(
            context,
            mechanic,
            failures,
            observations);

        // 11-21: 「추격」은 규칙서에 없는 옛 메커닉 — 검증하지 않는다.
        observations.Add("천명 추격 — 규칙서 밖 옛 메커닉, 건너뜀");

        observations.Add("천명 0916 무기 프로필 기반 앞/뒷면 위력 및 TurnStart 감 PASS");
    }

    private static void VerifyYujinMarkIgnitions(
        CharacterVerificationContext context,
        YujinMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        List<BodyPart> parts = target.BodyParts?
            .Where(item => item != null)
            .Take(3)
            .ToList() ?? new List<BodyPart>();

        if (parts.Count < 3)
        {
            failures.Add("천명 3무기 표식 발화 검증에 대상 부위 3개가 필요합니다.");
            return;
        }

        SkillDefinition definition =
            CharacterVerificationScenarioTools.FindDefinition(
                context.Bundle,
                YujinSkillIds.Inspection);
        Skill skill = CharacterVerificationScenarioTools.FindRuntimeSkill(
            owner,
            definition);
        if (skill == null)
        {
            failures.Add("천명 표식 발화용 검분 RuntimeSkill이 없습니다.");
            return;
        }

        YujinWeaponType[] weapons =
        {
            YujinWeaponType.Baeku,
            YujinWeaponType.Jeokseol,
            YujinWeaponType.Nakil
        };

        for (int index = 0; index < weapons.Length; index++)
        {
            YujinWeaponType weapon = weapons[index];
            BodyPart part = parts[index];
            part.Recover();
            target.RemoveAllPartStatuses(
                part,
                StatusEffectRemoveReason.Manual);

            if (mechanic.CurrentWeapon != weapon)
                mechanic.SetWeaponForVerification(weapon);

            // 18.2 발화 — 백우 = 큰 흐트러짐 피해 (미정) · 적설 = 봉인 1턴 · 낙일 = 확정 체력 피해 (미정).
            // (구 「백우 기세 바 +50」은 10-01 폐기.) 수치가 0이면 그 효과 없음이 정상.
            StaggerGaugeMechanic stagger = target.GetMechanic<StaggerGaugeMechanic>();
            int staggerBefore = stagger?.CurrentGauge ?? 0;
            float partHpBefore = part.PartHP;
            int baekuStagger = mechanic.MarkRules?.BaekuIgnitionStagger ?? 0;
            int nakilDamage = mechanic.MarkRules?.NakilIgnitionDamage ?? 0;

            BattleAction action = CharacterVerificationScenarioTools.CreateAction(
                owner,
                CharacterVerificationScenarioTools.GetUsablePart(owner),
                skill,
                target,
                part,
                930000 + index);
            action.CurrentRollType = CombatRollType.Attack;
            action.LastRollResult = new RollResult
            {
                FinalPower = 10,
                IsCritical = true
            };
            action.HasRolled = true;

            DamageContext damage = new DamageContext(
                DamageRequest.SkillPart(action, 1, false))
            {
                AppliedDamage = 1,
                AppliedPartDamage = 1,
                WasApplied = true
            };

            int amount = Mathf.Max(1, mechanic.CurrentWeaponProfile.BaseMarkAmount);
            int repeats = Mathf.CeilToInt(
                YujinMechanic.MarkIgnitionThreshold / (float)amount);

            for (int i = 0; i < repeats; i++)
            {
                context.BattleContext._battleEvent.RaiseExchangeResolved(
                    new ClashExchangeResult
                    {
                        FirstAction = action,
                        SecondAction = CharacterVerificationScenarioTools.CreateAction(
                            target,
                            part,
                            target.RuntimeSkills.FirstOrDefault(),
                            owner,
                            action.OwnerPart,
                            939000 + i),
                        WinnerAction = action,
                        DamageContext = damage
                    });
            }

            bool valid = weapon switch
            {
                YujinWeaponType.Baeku =>
                    baekuStagger <= 0 || (stagger?.CurrentGauge ?? 0) < staggerBefore,
                YujinWeaponType.Jeokseol =>
                    target.GetPartStatus<SealedPartStatus>(part) != null,
                _ => nakilDamage <= 0 || part.PartHP < partHpBefore
            };
            bool pending = (weapon == YujinWeaponType.Baeku && baekuStagger <= 0) ||
                           (weapon == YujinWeaponType.Nakil && nakilDamage <= 0);

            if (!valid)
                failures.Add($"천명 {weapon} 표식 44 발화 효과 실패");
            else
                observations.Add($"천명 {weapon} 표식 44 발화 PASS" +
                    (pending ? " (발화 수치 (미정) 0 — 효과 없음 정상)" : ""));
        }
    }

    private static void VerifyYujinPursuit(
        CharacterVerificationContext context,
        YujinMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        SkillDefinition definition =
            CharacterVerificationScenarioTools.FindDefinition(
                context.Bundle,
                YujinSkillIds.Pursuit);
        Skill skill = CharacterVerificationScenarioTools.FindRuntimeSkill(
            owner,
            definition);

        if (skill == null)
        {
            failures.Add("천명 추격 RuntimeSkill이 없습니다.");
            return;
        }

        YujinWeaponType[] weapons =
        {
            YujinWeaponType.Baeku,
            YujinWeaponType.Jeokseol,
            YujinWeaponType.Nakil
        };

        int[] expectedHitCaps =
        {
            1,
            2,
            5
        };

        for (int index = 0;
             index < weapons.Length;
             index++)
        {
            YujinWeaponType weapon = weapons[index];
            int expectedHits = expectedHitCaps[index];

            if (mechanic.CurrentWeapon != weapon)
                mechanic.SetWeaponForVerification(weapon);

            CharacterVerificationScenarioTools.ResetCombatState(target);

            // 추격은 추가 코인을 굴릴 때마다 살수의 감을 1 소비한다.
            // 각 무기의 상한(백우1/적설2/낙일5)을 전부 실행할 수 있도록
            // 독립 시나리오마다 충분한 감을 공급한다.
            for (int senseIndex = 0;
                 senseIndex < expectedHits + 1;
                 senseIndex++)
            {
                context.BattleContext._battleEvent.RaiseTurnStart(
                    100 + index * 10 + senseIndex);
            }

            BodyPart targetPart =
                CharacterVerificationScenarioTools.GetUsablePart(target);

            // 낙일 추격은 최대 5회의 고위력 추가타를 연속 적용한다.
            // 기본 180 HP 부위를 그대로 사용하면 마지막 추가타 도중 대상이
            // 사망하면서 YujinMechanic.OnKillResolved가 살수의 감을 1 되돌려준다.
            // 그러면 실제로는 코인마다 1씩 정상 소비했어도 순감소량만 보고
            // 5 소비가 아닌 4 소비로 오판할 수 있다. 이 검증은 추격 자체의
            // 코인 상한과 소비 계약을 격리하는 테스트이므로, 대상 부위만
            // 현재 전체 HP 이상으로 확장해 처치/부위 약화 보상을 차단한다.
            if (targetPart != null)
            {
                targetPart.PartHP = Mathf.Max(
                    targetPart.PartHP,
                    target.CurrentHP);
            }

            BattleAction action =
                CharacterVerificationScenarioTools.CreateAction(
                    owner,
                    CharacterVerificationScenarioTools.GetUsablePart(owner),
                    skill,
                    target,
                    targetPart,
                    935001 + index);

            int before = targetPart == null
                ? target.CurrentHP
                : Mathf.CeilToInt(targetPart.PartHP);

            int senseBefore = mechanic.Sense;

            bool[] allFrontSequence =
                Enumerable.Repeat(
                        true,
                        expectedHits)
                    .Concat(new[] { false })
                    .ToArray();

            int hits =
                mechanic.ResolvePursuitExtraCoinsForVerification(
                    action,
                    allFrontSequence);

            int senseAfter = mechanic.Sense;

            int after = targetPart == null
                ? target.CurrentHP
                : Mathf.CeilToInt(targetPart.PartHP);

            int consumedSense =
                senseBefore - senseAfter;

            if (hits != expectedHits ||
                consumedSense != expectedHits ||
                after >= before)
            {
                failures.Add(
                    $"천명 추격 {weapon} 상한 불일치: " +
                    $"ExpectedHits={expectedHits}, Hits={hits}, " +
                    $"Sense={senseBefore}->{senseAfter}, " +
                    $"HP={before}->{after}");
                continue;
            }

            observations.Add(
                $"천명 추격 {weapon} 상한 {expectedHits}Hit PASS " +
                $"/ Sense {senseBefore}->{senseAfter} " +
                $"/ HP {before}->{after}");
        }
    }

    private static void VerifyNamedSkillContracts(
        CharacterVerificationContext context,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        switch (context?.Bundle?.Kind)
        {
            case CharacterAuthoringKind.Olaf:
                VerifyOlafNamedSkills(
                    context,
                    failures,
                    observations);
                break;

            case CharacterAuthoringKind.Yujin:
                VerifyYujinNamedSkills(
                    context,
                    failures,
                    observations);
                break;
        }
    }

    private static void VerifyOlafNamedSkills(
        CharacterVerificationContext context,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Olaf owner = context.Character as Olaf;
        Character target = context.OpponentCharacter;
        OlafMadnessMechanic madness = owner?.MadnessMechanic;

        if (owner == null || target == null || madness == null)
        {
            failures.Add("빌야르 고유 스킬 검증 Fixture가 없습니다.");
            return;
        }

        BodyPart targetPart =
            CharacterVerificationScenarioTools.GetUsablePart(target);

        BattleAction crouch = CreateNamedAction(
            context,
            OlafSkillIds.Crouch,
            936001);
        if (crouch == null)
        {
            failures.Add("빌야르 웅크리기 RuntimeSkill이 없습니다.");
        }
        else
        {
            CharacterVerificationScenarioTools.ResetCombatState(owner);
            crouch.Skill.Execute(crouch);

            if ((owner.RuntimeStatus?.currentBlock ?? 0) != 12)
                failures.Add("빌야르 웅크리기 방어도는 정확히 12여야 합니다.");
            else
                observations.Add("빌야르 웅크리기 방어도 12 PASS");
        }

        // 11-17 노려보기 삭제(8장) — 공용 도사림은 웅크리기만.

        BattleAction bloto = CreateNamedAction(
            context,
            OlafSkillIds.Bloto,
            936003);
        if (bloto == null)
        {
            failures.Add("빌야르 블로토 RuntimeSkill이 없습니다.");
        }
        else
        {
            CharacterVerificationScenarioTools.ResetCombatState(owner);
            madness.SetMadnessForDebug(0);
            int beforeWeak = CountWeakenedParts(owner);
            bloto.Skill.Execute(bloto);
            int afterWeak = CountWeakenedParts(owner);

            // 17장: 블로토 = 자기 최저 체력 부위 약화 + 광기 2 + 적 공포 3턴(구 기대값 광기 1).
            if (madness.CurrentMadness != 2 ||
                afterWeak != beforeWeak + 1)
            {
                failures.Add(
                    $"빌야르 블로토 불일치: Madness={madness.CurrentMadness}, " +
                    $"Weakened={beforeWeak}->{afterWeak}");
            }
            else
            {
                observations.Add("빌야르 블로토 자가 부위 약화 1개·광기 +2 PASS");
            }
        }

        // 11-21: 만개하는 상처 · 터뜨리는 광기는 규칙서 밖 카드(11-20 풀에서 뺀 더미)라 검증하지 않는다.
        observations.Add("만개하는 상처 · 터뜨리는 광기 — 규칙서 밖 더미 카드, 건너뜀");
        BattleAction blooming = null;
        if (blooming == null || targetPart == null)
        {
            // 건너뜀(규칙서 밖 더미)
        }
        else
        {
            CharacterVerificationScenarioTools.ResetCombatState(target);
            madness.SetMadnessForDebug(0);
            blooming.Skill.Execute(blooming);
            int atZero =
                target.GetPartStatus<Bleeding>(targetPart)?.Stack ?? 0;

            CharacterVerificationScenarioTools.ResetCombatState(target);
            madness.SetMadnessForDebug(8);
            blooming.Skill.Execute(blooming);
            int atEight =
                target.GetPartStatus<Bleeding>(targetPart)?.Stack ?? 0;

            if (atZero != 3 || atEight != 5)
                failures.Add($"빌야르 만개하는 상처 출혈 불일치: {atZero}/{atEight}");
            else
                observations.Add("빌야르 만개하는 상처 광기 0=출혈3, 광기8=출혈5 PASS");
        }

        BattleAction bursting = null;
        if (bursting == null || targetPart == null)
        {
            // 건너뜀(규칙서 밖 더미)
        }
        else
        {
            CharacterVerificationScenarioTools.ResetCombatState(target);
            target.GetMechanic<OlafMadnessMechanic>()
                ?.SetMadnessForDebug(0);
            madness.SetMadnessForDebug(4);
            target.AddPartStatus(
                targetPart,
                new Bleeding(3),
                owner);

            int before = Mathf.CeilToInt(targetPart.PartHP);
            bursting.Skill.Execute(bursting);
            int after = Mathf.CeilToInt(targetPart.PartHP);
            int expectedRaw = 6 * 5 + 3;

            if (madness.CurrentMadness != 6 ||
                before - after != expectedRaw)
            {
                failures.Add(
                    $"빌야르 터뜨리는 광기 불일치: Madness={madness.CurrentMadness}, " +
                    $"Damage={before - after}, Expected={expectedRaw}");
            }
            else
            {
                observations.Add("빌야르 터뜨리는 광기 광기+2·(광기×5+혈상) 피해 PASS");
            }
        }

        BattleAction backsToWall = CreateNamedAction(
            context,
            OlafSkillIds.BacksToWall,
            936006);
        OlafImmortalFuryMechanic immortal = owner.ImmortalFuryMechanic;
        if (backsToWall == null || immortal == null)
        {
            failures.Add("빌야르 배수진 RuntimeSkill/Mechanic이 없습니다.");
        }
        else
        {
            context.BattleContext._battleEvent.RaiseTurnEnd(900);
            backsToWall.Skill.Execute(backsToWall);

            if (!immortal.IsActive)
                failures.Add("빌야르 배수진 Execute가 불사 상태를 활성화하지 않았습니다.");
            else
                observations.Add("빌야르 배수진 Execute 활성화 PASS");

            context.BattleContext._battleEvent.RaiseTurnEnd(901);
        }
    }

    private static void VerifyYujinNamedSkills(
        CharacterVerificationContext context,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Yujin owner = context.Character as Yujin;
        Character target = context.OpponentCharacter;
        YujinMechanic mechanic = owner?.YujinMechanic;
        BodyPart targetPart =
            CharacterVerificationScenarioTools.GetUsablePart(target);

        if (owner == null ||
            target == null ||
            mechanic == null ||
            targetPart == null)
        {
            failures.Add("천명 고유 스킬 검증 Fixture가 없습니다.");
            return;
        }

        if (mechanic.CurrentWeapon != YujinWeaponType.Baeku)
            mechanic.SetWeaponForVerification(YujinWeaponType.Baeku);

        // 11-21: 「포착」은 규칙서에 없는 카드 — 검증하지 않는다.
        BattleAction capture = null;
        if (capture == null)
        {
            observations.Add("천명 포착 — 규칙서 밖 카드, 건너뜀");
        }
        else
        {
            context.BattleContext._battleEvent.RaiseTurnEnd(910);
            float before = mechanic.CurrentFrontChance;
            capture.Skill.Execute(capture);
            float active = mechanic.CurrentFrontChance;
            context.BattleContext._battleEvent.RaiseTurnEnd(911);
            float reset = mechanic.CurrentFrontChance;

            if (Mathf.Abs(active - (before + 0.10f)) > 0.0001f ||
                Mathf.Abs(reset - before) > 0.0001f)
            {
                failures.Add(
                    $"천명 포착 앞면 확률 불일치: {before:0.00}->{active:0.00}->{reset:0.00}");
            }
            else
            {
                observations.Add("천명 포착 앞면 확률 +10%·TurnEnd 초기화 PASS");
            }
        }

        BattleAction sentencing = CreateNamedAction(
            context,
            YujinSkillIds.Sentencing,
            937002);
        if (sentencing == null)
        {
            failures.Add("천명 양형 RuntimeSkill이 없습니다.");
        }
        else
        {
            context.BattleContext._battleEvent.RaiseTurnEnd(912);
            int before = mechanic.GetSkillPower(
                YujinSkillIds.Inscription,
                false);
            sentencing.Skill.Execute(sentencing);
            int active = mechanic.GetSkillPower(
                YujinSkillIds.Inscription,
                false);
            context.BattleContext._battleEvent.RaiseTurnEnd(913);
            int reset = mechanic.GetSkillPower(
                YujinSkillIds.Inscription,
                false);

            if (active != before + 2 || reset != before)
            {
                failures.Add(
                    $"천명 양형 뒷면 위력 불일치: {before}->{active}->{reset}");
            }
            else
            {
                observations.Add("천명 양형 뒷면 위력 +2·TurnEnd 초기화 PASS");
            }
        }

        VerifyYujinHitSkillContracts(
            context,
            mechanic,
            failures,
            observations);

        VerifyYujinPrestigeContracts(
            context,
            mechanic,
            failures,
            observations);
    }

    private static void VerifyYujinHitSkillContracts(
        CharacterVerificationContext context,
        YujinMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        BodyPart targetPart =
            CharacterVerificationScenarioTools.GetUsablePart(target);

        if (targetPart == null)
            return;

        CharacterVerificationScenarioTools.TryClearPrivateCollection(
            mechanic,
            "marks");
        CharacterVerificationScenarioTools.TrySetPrivateField(
            mechanic,
            "sense",
            0);

        RaiseYujinWinningExchange(
            context,
            YujinSkillIds.Inspection,
            ActionType.NormalAttack,
            938001);
        int inspection = mechanic.GetMark(targetPart);
        int expectedInspection = mechanic.CurrentWeaponProfile.BaseMarkAmount;

        if (inspection != expectedInspection)
        {
            failures.Add(
                $"천명 검분 표식 불일치: {inspection}, Expected={expectedInspection}");
        }
        else
        {
            observations.Add("천명 검분 적중 표식 기본량 PASS");
        }

        int senseBefore = mechanic.Sense;
        RaiseYujinWinningExchange(
            context,
            YujinSkillIds.Breakfast,
            ActionType.NormalAttack,
            938002);
        if (mechanic.Sense != senseBefore + 1)
            failures.Add("천명 조식 적중 살수의 감 +1 실패");
        else
            observations.Add("천명 조식 적중 살수의 감 +1 PASS");

        CharacterVerificationScenarioTools.TryClearPrivateCollection(
            mechanic,
            "marks");
        RaiseYujinWinningExchange(
            context,
            YujinSkillIds.Inscription,
            ActionType.Duel,
            938003);
        int inscription = mechanic.GetMark(targetPart);
        int expectedInscription =
            mechanic.CurrentWeaponProfile.BaseMarkAmount * 2;

        if (inscription != expectedInscription)
        {
            failures.Add(
                $"천명 각인 결투 승리 표식 불일치: {inscription}, " +
                $"Expected={expectedInscription}");
        }
        else
        {
            observations.Add("천명 각인 결투 승리 표식 2배 PASS");
        }
    }

    private static void VerifyYujinPrestigeContracts(
        CharacterVerificationContext context,
        YujinMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        BodyPart targetPart =
            CharacterVerificationScenarioTools.GetUsablePart(target);

        CharacterVerificationScenarioTools.TryClearPrivateCollection(
            mechanic,
            "marks");

        BattleAction brand = CreateNamedAction(
            context,
            YujinSkillIds.Brand,
            939101);
        if (brand == null || targetPart == null)
        {
            failures.Add("천명 낙인 RuntimeSkill/대상 부위가 없습니다.");
        }
        else
        {
            brand.Skill.Execute(brand);
            int immediate = mechanic.GetMark(targetPart);
            int expected = mechanic.CurrentWeaponProfile.CriticalValue;

            RaiseYujinWinningExchange(
                context,
                YujinSkillIds.Inspection,
                ActionType.NormalAttack,
                939102);
            int afterHit = mechanic.GetMark(targetPart);

            int expectedAfterHit =
                expected +
                mechanic.CurrentWeaponProfile.BaseMarkAmount +
                3;

            if (immediate != expected || afterHit != expectedAfterHit)
            {
                failures.Add(
                    $"천명 낙인 표식 불일치: Immediate={immediate}, " +
                    $"AfterHit={afterHit}, Expected={expected}/{expectedAfterHit}");
            }
            else
            {
                observations.Add("천명 낙인 즉시 치명 수치 표식·후속 적중 +3 PASS");
            }

            context.BattleContext._battleEvent.RaiseTurnEnd(920);
        }

        // 12-16 일사천리(18.6) — 확정 크리 한 방 + 처치 · 파괴 · 발화면 다음 순번 · 죽은 대상 / 파괴 부위 순번은 건너뜀 · 상한 4(② 5)
        {
            Character enemyA = target;
            BodyPart partA = targetPart;
            var seq = new System.Collections.Generic.List<TargetPoint>
            {
                new TargetPoint(enemyA, partA),
                new TargetPoint(enemyA, partA),
                new TargetPoint(enemyA, partA),
                new TargetPoint(enemyA, partA),
                new TargetPoint(enemyA, partA)
            };
            int calls = 0;
            int stopAtSecond = YujinMechanic.ResolveCertainExecutionCore(
                seq, 0, (point, first) => { calls++; return calls < 2; });
            int allTrigger = YujinMechanic.ResolveCertainExecutionCore(
                seq, 0, (point, first) => true);
            int allTriggerUpgraded = YujinMechanic.ResolveCertainExecutionCore(
                seq, 2, (point, first) => true);
            int firstFlags = 0;
            YujinMechanic.ResolveCertainExecutionCore(
                seq, 0, (point, first) => { if (first) firstFlags++; return true; });
            var deadSeq = new System.Collections.Generic.List<TargetPoint>
            {
                new TargetPoint(null, null),
                new TargetPoint(enemyA, partA)
            };
            int skipped = YujinMechanic.ResolveCertainExecutionCore(
                deadSeq, 0, (point, first) => false);

            if (stopAtSecond != 2 || allTrigger != 4 || allTriggerUpgraded != 5 ||
                firstFlags != 1 || skipped != 1)
                failures.Add($"천명 일사천리 연쇄 불일치: 중단 {stopAtSecond}/2 · 상한 {allTrigger}/4 · ② {allTriggerUpgraded}/5 · 첫 타 {firstFlags}/1 · 건너뜀 {skipped}/1");
            else
                observations.Add("천명 일사천리 순번 연쇄 · 건너뜀 · 상한 4(② 5) PASS");
        }

        // 12-16 천부(18.4) 묶음 환산 — 백우 2(② 3) / 적설 20%(② 25%) 상한 60% / 낙일 10%(② 12%) 상한 40%
        {
            bool ok =
                YujinCheonbu.BaekuPower(2, 0) == 4 &&
                YujinCheonbu.BaekuPower(2, 2) == 6 &&
                Mathf.Approximately(YujinCheonbu.ChainRate(2, 0), 0.40f) &&
                Mathf.Approximately(YujinCheonbu.ChainRate(4, 0), 0.60f) &&
                Mathf.Approximately(YujinCheonbu.ChainRate(2, 2), 0.50f) &&
                Mathf.Approximately(YujinCheonbu.SentenceThreshold(3, 0), 0.30f) &&
                Mathf.Approximately(YujinCheonbu.SentenceThreshold(5, 0), 0.40f) &&
                Mathf.Approximately(YujinCheonbu.SentenceThreshold(3, 2), 0.36f) &&
                YujinJeokseolAim.SecondaryDamageRate == 0.5f;
            if (!ok)
                failures.Add("천명 천부 묶음 환산 · 적설 두 번째 조준 비율 불일치");
            else
                observations.Add("천명 천부 백우 위력 · 적설 사슬 비율 · 낙일 사형 문턱 환산 PASS");
        }

        BattleAction retrial = CreateNamedAction(
            context,
            YujinSkillIds.Retrial,
            939301);
        Skill duelSkill = CharacterVerificationScenarioTools.FindRuntimeSkill(
            owner,
            CharacterVerificationScenarioTools.FindDefinition(
                context.Bundle,
                YujinSkillIds.Inscription));

        if (retrial == null || duelSkill == null)
        {
            failures.Add("천명 재심/각인 RuntimeSkill이 없습니다.");
        }
        else
        {
            context.BattleContext._battleEvent.RaiseTurnEnd(923);
            CharacterVerificationScenarioTools.TrySetPrivateField(
                mechanic,
                "sense",
                0);
            mechanic.AutoUseSense = false;
            retrial.Skill.Execute(retrial);

            BattleAction mine = CharacterVerificationScenarioTools.CreateAction(
                owner,
                CharacterVerificationScenarioTools.GetUsablePart(owner),
                duelSkill,
                target,
                targetPart,
                939302);
            mine.ClashPower = 5;
            mine.LastRollResult = new RollResult
            {
                FinalPower = 5,
                ClashPower = 5,
                IsCritical = false
            };

            BattleAction opponent = CharacterVerificationScenarioTools.CreateAction(
                target,
                targetPart,
                target.RuntimeSkills.FirstOrDefault(),
                owner,
                mine.OwnerPart,
                939303);
            opponent.ClashPower = 10;

            bool first = mechanic.TryRequestExchangeReroll(
                new ExchangeRerollContext(mine, opponent, 0, 0));
            bool sameExchange = mechanic.TryRequestExchangeReroll(
                new ExchangeRerollContext(mine, opponent, 0, 1));
            bool nextExchange = mechanic.TryRequestExchangeReroll(
                new ExchangeRerollContext(mine, opponent, 1, 0));
            int senseAfter = mechanic.Sense;

            context.BattleContext._battleEvent.RaiseTurnEnd(924);
            bool afterTurn = mechanic.TryRequestExchangeReroll(
                new ExchangeRerollContext(mine, opponent, 2, 0));

            if (!first || sameExchange || !nextExchange ||
                senseAfter != 0 || afterTurn)
            {
                failures.Add(
                    $"천명 재심 재굴림 불일치: First={first}, Same={sameExchange}, " +
                    $"Next={nextExchange}, Sense={senseAfter}, AfterTurn={afterTurn}");
            }
            else
            {
                observations.Add("천명 재심 교환당 무료 1회·감 미소모·TurnEnd 해제 PASS");
            }
        }
    }

    private static void RaiseYujinWinningExchange(
        CharacterVerificationContext context,
        string skillId,
        ActionType opponentType,
        long actionId)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        BodyPart ownerPart =
            CharacterVerificationScenarioTools.GetUsablePart(owner);
        BodyPart targetPart =
            CharacterVerificationScenarioTools.GetUsablePart(target);
        Skill skill = CharacterVerificationScenarioTools.FindRuntimeSkill(
            owner,
            CharacterVerificationScenarioTools.FindDefinition(
                context.Bundle,
                skillId));
        Skill opponentSkill = target.RuntimeSkills.FirstOrDefault(
            item => item?.ActionType == opponentType) ??
            target.RuntimeSkills.FirstOrDefault();

        if (skill == null || opponentSkill == null)
            return;

        BattleAction mine = CharacterVerificationScenarioTools.CreateAction(
            owner,
            ownerPart,
            skill,
            target,
            targetPart,
            actionId);
        BattleAction theirs = CharacterVerificationScenarioTools.CreateAction(
            target,
            targetPart,
            opponentSkill,
            owner,
            ownerPart,
            actionId + 100000);
        mine.CurrentRollType = CombatRollType.Attack;
        mine.LastRollResult = new RollResult
        {
            FinalPower = 10,
            ClashPower = 10,
            IsCritical = false
        };
        mine.HasRolled = true;

        DamageContext damage = new DamageContext(
            DamageRequest.SkillPart(mine, 1, false))
        {
            AppliedDamage = 1,
            AppliedPartDamage = 1,
            WasApplied = true
        };

        context.BattleContext._battleEvent.RaiseExchangeResolved(
            new ClashExchangeResult
            {
                FirstAction = mine,
                SecondAction = theirs,
                WinnerAction = mine,
                LoserAction = theirs,
                DamageContext = damage,
                IsDuelExchange = opponentType == ActionType.Duel
            });
    }

    private static BattleAction CreateNamedAction(
        CharacterVerificationContext context,
        string skillId,
        long actionId)
    {
        SkillDefinition definition =
            CharacterVerificationScenarioTools.FindDefinition(
                context.Bundle,
                skillId);
        Skill skill = CharacterVerificationScenarioTools.FindRuntimeSkill(
            context.Character,
            definition);

        if (skill == null)
            return null;

        return CharacterVerificationScenarioTools.CreateAction(
            context.Character,
            CharacterVerificationScenarioTools.GetUsablePart(context.Character),
            skill,
            context.OpponentCharacter,
            CharacterVerificationScenarioTools.GetUsablePart(context.OpponentCharacter),
            actionId);
    }

    private static int CountWeakenedParts(
        Character character)
    {
        return character?.BodyParts?.Count(
            item => item?.IsWeakened == true) ?? 0;
    }

    private static void VerifyElite(
        CharacterVerificationContext context,
        EliteEnemyMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        BodyPart ownerPart = CharacterVerificationScenarioTools.GetUsablePart(owner);
        BodyPart targetPart = CharacterVerificationScenarioTools.GetUsablePart(target);
        Skill skill = owner.RuntimeSkills.FirstOrDefault();

        if (owner.RuntimeStatus != null)
            owner.RuntimeStatus.currentPrestige = 0;
        CharacterVerificationScenarioTools.ResetCombatState(target);

        BattleAction winner = CharacterVerificationScenarioTools.CreateAction(
            owner, ownerPart, skill, target, targetPart, 940001);
        BattleAction loser = CharacterVerificationScenarioTools.CreateAction(
            target, targetPart, target.RuntimeSkills.FirstOrDefault(), owner, ownerPart, 940002);
        context.BattleContext._battleEvent.RaiseClashWin(winner, loser);

        int prestigeAfterWin = owner.RuntimeStatus?.currentPrestige ?? 0;
        int bleeding = targetPart == null
            ? target.GetStatus<Bleeding>()?.Stack ?? 0
            : target.GetPartStatus<Bleeding>(targetPart)?.Stack ?? 0;

        if (prestigeAfterWin != 10 || bleeding != 1)
        {
            failures.Add(
                $"Elite 합 승리 효과 불일치: Prestige={prestigeAfterWin}, Bleeding={bleeding}");
        }

        context.BattleContext._battleEvent.RaiseBodyPartWeakened(owner, ownerPart);
        int afterWeaken = owner.RuntimeStatus?.currentPrestige ?? 0;
        context.BattleContext._battleEvent.RaiseBodyPartDestroyed(owner, ownerPart);
        int afterBreak = owner.RuntimeStatus?.currentPrestige ?? 0;

        if (afterWeaken != prestigeAfterWin + 15 ||
            afterBreak != afterWeaken + 25)
        {
            failures.Add(
                $"Elite 자가 부위 이벤트 위세 불일치: " +
                $"Win={prestigeAfterWin}, Weaken={afterWeaken}, Break={afterBreak}");
        }
        else
        {
            observations.Add("Elite 합 승리 +10/혈상1, 자가 약화 +15, 파괴 +25 PASS");
        }
    }

    private static void VerifyPosture(
        CharacterVerificationContext context,
        EnemyPostureMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        EnemyPosture[] expected =
        {
            EnemyPosture.Crouching,
            EnemyPosture.Offensive,
            EnemyPosture.Normal
        };

        for (int i = 0; i < expected.Length; i++)
        {
            CharacterVerificationScenarioTools.TrySetPrivateField(
                mechanic,
                "turnsRemaining",
                1);
            context.BattleContext._battleEvent.RaiseTurnStart(i + 1);

            if (mechanic.Current != expected[i])
            {
                failures.Add(
                    $"EnemyPosture 회전 실패[{i}]: {mechanic.Current}, Expected={expected[i]}");
            }

            int drift = mechanic.ExpectedPlayerMomentumDrift;
            bool driftValid = mechanic.Current switch
            {
                EnemyPosture.Crouching => drift > 0,
                EnemyPosture.Offensive => drift < 0,
                _ => drift == 0
            };

            if (!driftValid || mechanic.CurrentAttackSlotLimit < 0)
                failures.Add($"EnemyPosture 수치 계약 실패: {mechanic.Current}");
        }

        observations.Add("EnemyPosture Normal→Crouching→Offensive→Normal PASS");
    }

    private static void VerifyBloodScent(
        CharacterVerificationContext context,
        NormalEnemyBloodScentMechanic mechanic,
        ICollection<string> failures,
        ICollection<string> observations)
    {
        Character owner = context.Character;
        Character target = context.OpponentCharacter;
        BodyPart ownerPart = CharacterVerificationScenarioTools.GetUsablePart(owner);
        BodyPart targetPart = CharacterVerificationScenarioTools.GetUsablePart(target);
        CharacterVerificationScenarioTools.ResetCombatState(target);

        BattleAction winner = CharacterVerificationScenarioTools.CreateAction(
            owner,
            ownerPart,
            owner.RuntimeSkills.FirstOrDefault(),
            target,
            targetPart,
            950001);
        BattleAction loser = CharacterVerificationScenarioTools.CreateAction(
            target,
            targetPart,
            target.RuntimeSkills.FirstOrDefault(),
            owner,
            ownerPart,
            950002);

        context.BattleContext._battleEvent.RaiseClashWin(winner, loser);

        int bleeding = targetPart == null
            ? target.GetStatus<Bleeding>()?.Stack ?? 0
            : target.GetPartStatus<Bleeding>(targetPart)?.Stack ?? 0;

        if (bleeding != 1)
            failures.Add($"피 냄새 합 승리 혈상 불일치: {bleeding}");
        else
            observations.Add("NormalEnemy 피 냄새 합 승리 혈상 1 PASS");
    }
}
