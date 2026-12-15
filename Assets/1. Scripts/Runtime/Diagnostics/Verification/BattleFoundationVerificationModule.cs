using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Phase B — Damage / Resource Requirement gate.
/// Requirement ID는 기존 traceability를 보존하지만, 0922에서 재정의된 상태 규칙은
/// 현재 canonical 기대값으로 검증한다. 각 IsolatedRuntime case는 새 Fixture로 실행된다.
/// </summary>
public sealed class BattleFoundationVerificationModule : IGameSystemVerificationModule
{
    public string ModuleId => "phase_b.damage_resource";
    public int Order => 300;

    public IEnumerable<GameSystemVerificationCase> BuildCases()
    {
        yield return Runtime("phaseb.c09.continuation", "C-09", "파괴·처치 후 남은 굴림 소멸", GameSystemVerificationCategory.Pairing,
            "이번 Action이 primary target을 파괴/처치하면 남은 굴림=0; 시작부터 파괴된 부위 조준은 허용", VerifyContinuation);
        yield return Runtime("phaseb.c12.whole_hp_full_request", "C-12", "부위 clamp와 Whole HP 분리", GameSystemVerificationCategory.Damage,
            "Part 적용량과 무관하게 Whole HP에는 요청 피해 전량", VerifyWholeHpFullRequest);
        yield return Runtime("phaseb.c13.weakened_rehit", "C-13", "약화 부위 재타격 Whole HP", GameSystemVerificationCategory.Damage,
            "Weakened PartHP=1 유지 + Whole HP 감소", VerifyWeakenedRehit);
        yield return Runtime("phaseb.c15.status_anchor", "C-15", "Single HP 상태 Anchor", GameSystemVerificationCategory.Status,
            "부위 없는 대상은 Character anchor / weaken·break=false", VerifyStatusAnchor);
        yield return Runtime("phaseb.c17.broken_head_energy", "C-17", "머리 파괴 최대 빛 -1", GameSystemVerificationCategory.Resource,
            "BrokenHead 적용 -1 / 제거 +1 복원", VerifyBrokenHeadEnergy);
        yield return Runtime("phaseb.c18.kill_weaken_energy_reward", "C-18", "약화·처치 빛 보상", GameSystemVerificationCategory.Resource,
            "플레이어가 적 부위 약화 +1, 적 처치 +1", VerifyEnergyRewards);
        yield return Runtime("phaseb.c19.turn_end_reward", "C-19", "짓누름/짓눌림 다음 턴 보상", GameSystemVerificationCategory.Momentum,
            "Overwhelm→next Light+1 / LastStand→next Judgment+1", VerifyMomentumTurnRewards);
        yield return Runtime("phaseb.c20.no_laststand_multiplier", "C-20", "구 발악 배수·히후미 반감 제거", GameSystemVerificationCategory.Momentum,
            "LastStand에서도 HitShift=20 / Hifumi damage·bone=1:1", VerifyNoLegacyLastStandMultiplier);
        yield return Static("phaseb.c21.hifumi_fervor", "C-21", "히후미 열세·짓눌림 고조 +3", GameSystemVerificationCategory.Fervor,
            "Disadvantage/LastStand gain=3", VerifyHifumiFervor);
        yield return Runtime("phaseb.c22.prestige_events", "C-22", "위세 사건별 +1/+1/+0/+5", GameSystemVerificationCategory.Prestige,
            "ClashStart1 + Exchange1 + ClashWin0 + Kill5", VerifyPrestigeEvents);
        yield return Runtime("phaseb.c23.armor_lifetime", "C-23", "방어도 전투 지속 누적", GameSystemVerificationCategory.Resource,
            "TurnEnd 유지 / BattleEnd 0", VerifyArmorLifetime);
        yield return Runtime("phaseb.c24.crouch_additive", "C-24", "웅크리기 방어도 12 / 15 / 18", GameSystemVerificationCategory.Resource,
            "12 / 15 / 18", VerifyCrouchAdditive);
        yield return Runtime("phaseb.c25.damage_min_before_armor", "C-25", "최종 피해 min1 후 armor", GameSystemVerificationCategory.Damage,
            "flat으로 0 이하가 되어도 armor 전 1, armor가 그 1을 흡수 가능", VerifyDamageMinimumBeforeArmor);
        // [0922_PHASE12_CANONICALIZED_REGRESSION]
        // Phase B의 Requirement ID는 과거 traceability를 위해 유지하되,
        // 기대값은 현재 0922 canonical 상태 모델로 교체한다.
        yield return Static("phaseb.c27.common_status_syntax", "C-27", "0922 공용 상태 N/T 문법", GameSystemVerificationCategory.Status,
            "Strength/Weakness/Sturdy/Disarm = NumericTimed N/T, canonical factory duration 보존", VerifyCommonStatusSyntax);
        yield return Runtime("phaseb.c49.opposite_status_algebra", "C-49", "0922 반대 상태 저장 보존", GameSystemVerificationCategory.Status,
            "Strength3·3 + Weakness2·1은 둘 다 저장되고 계산 축에서만 +1", VerifyOppositeStatusAlgebra);
        yield return Runtime("phaseb.c49.stagnation_overflow", "C-49", "침체 — 못 깎은 위세는 전체 체력 피해", GameSystemVerificationCategory.Status,
            "턴 종료 게이지 −(침체 − 열기), 0 아래로 못 깎은 만큼 전체 체력 피해 · 부위 체력 그대로 (§11.2)", VerifyStagnationOverflow);
        yield return Static("phaseb.c48.regeneration_dimensions", "C-48", "0922 재생 aggregate", GameSystemVerificationCategory.Status,
            "Regeneration Entry N을 합산해 하나의 RegenTotal로 사용; legacy channel은 gameplay 축이 아님", VerifyRegenerationDimensions);
        yield return Static("phaseb.c41.elite_stagger_unset", "C-41", "Elite Stagger 미정=Unset", GameSystemVerificationCategory.Data,
            "Elite default maximum=0(Unset), 임의 100 금지", VerifyEliteStaggerUnset);
        yield return Static("phaseb.c43.normal_enemy_d8", "C-43", "일반 몹 D8 fallback", GameSystemVerificationCategory.Data,
            "미지정 dice=1..8", VerifyNormalEnemyD8);
    }

    private static GameSystemVerificationCase Runtime(string id, string req, string name,
        GameSystemVerificationCategory category, string expected,
        Func<GameSystemVerificationContext, GameSystemVerificationProbeResult> probe,
        bool required = true) =>
        new(id, req, name, category, GameSystemVerificationExecutionMode.IsolatedRuntime, expected, probe, required);

    private static GameSystemVerificationCase Static(string id, string req, string name,
        GameSystemVerificationCategory category, string expected,
        Func<GameSystemVerificationContext, GameSystemVerificationProbeResult> probe,
        bool required = true) =>
        new(id, req, name, category, GameSystemVerificationExecutionMode.StaticContract, expected, probe, required);

    private static bool Fixture(GameSystemVerificationContext context,
        out GameSystemVerificationFixture fixture, out GameSystemVerificationProbeResult failure)
    {
        if (context.TryGetFixture(out fixture, out string reason))
        {
            failure = null;
            return true;
        }
        failure = GameSystemVerificationProbeResult.Fail(reason);
        return false;
    }

    private static GameSystemVerificationProbeResult VerifyStagnationOverflow(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out GameSystemVerificationFixture f, out var fail))
            return fail;

        Character p = f.Player;
        string Parts() => string.Join("/", p.BodyParts?.Select(part => part.PartHP.ToString("0")) ?? Enumerable.Empty<string>());

        // ① 게이지 10 · 침체 30 → 게이지 0, 전체 −20, 부위 그대로
        p.RuntimeStatus.currentPrestige = 10;
        p.AddStatus(new StagnationStatus(30, 1), p);
        int hp1 = p.CurrentHP; string parts1 = Parts();
        p.TurnEnd();
        bool overflow = p.RuntimeStatus.currentPrestige == 0 && hp1 - p.CurrentHP == 20 && Parts() == parts1;

        // ② 게이지 50 · 침체 30 → 게이지 20, 피해 없음
        p.RuntimeStatus.currentPrestige = 50;
        p.AddStatus(new StagnationStatus(30, 1), p);
        int hp2 = p.CurrentHP;
        p.TurnEnd();
        bool absorbed = p.RuntimeStatus.currentPrestige == 20 && p.CurrentHP == hp2;

        // ③ 게이지 5 · 열기 10 · 침체 30 → 순 −20, 게이지 0, 전체 −15
        p.RuntimeStatus.currentPrestige = 5;
        p.AddStatus(new StagnationStatus(30, 1), p);
        p.AddStatus(new HeatStatus(10, 1), p);
        int hp3 = p.CurrentHP;
        p.TurnEnd();
        bool net = p.RuntimeStatus.currentPrestige == 0 && hp3 - p.CurrentHP == 15;

        string actual = $"Overflow={overflow}(Δ{hp1 - p.CurrentHP}), Absorbed={absorbed}, Net={net}";
        return overflow && absorbed && net
            ? GameSystemVerificationProbeResult.Pass(actual)
            : GameSystemVerificationProbeResult.Fail(actual);
    }

    private static BodyPart FirstPart(Character character) =>
        character?.BodyParts?.FirstOrDefault(part => part != null);

    private static Skill FirstSkill(Character character) =>
        character?.RuntimeSkills?.FirstOrDefault(skill => skill != null);

    private static GameSystemVerificationProbeResult VerifyContinuation(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        BodyPart targetPart = FirstPart(f.Player);
        Skill sourceSkill = FirstSkill(f.Enemy) ?? FirstSkill(f.Player);
        if (targetPart == null || sourceSkill == null)
            return GameSystemVerificationProbeResult.Fail("fixture part/skill missing");

        // 1.5 계약: 이미 파괴된 부위를 새 Action이 조준하는 것은 허용한다.
        targetPart.SetDebugState(0, Mathf.Max(1, targetPart.MaxPartHP), false, true);
        BattleAction action = new()
        {
            Slot = new ActionSlot
            {
                Owner = f.Enemy,
                Skill = sourceSkill,
                TargetCharacter = f.Player,
                TargetPart = targetPart
            }
        };
        action.BeginResolutionSequence();
        bool preBrokenCanStart = ClashContinuationPolicy.CanContinue(action);

        // C-09: 이 Action의 앞선 타격이 같은 primary target/part를 방금 파괴한 경우만 latch한다.
        DamageContext breakContext = new()
        {
            Target = f.Player,
            TargetPart = targetPart,
            WasBroken = true
        };
        action.SetDamageContext(breakContext);
        bool afterOwnBreak = ClashContinuationPolicy.CanContinue(action);

        bool ok = preBrokenCanStart && !afterOwnBreak;
        return ok
            ? GameSystemVerificationProbeResult.Pass($"PreBrokenStart={preBrokenCanStart}, AfterOwnBreak={afterOwnBreak}")
            : GameSystemVerificationProbeResult.Fail($"PreBrokenStart={preBrokenCanStart}, AfterOwnBreak={afterOwnBreak}");
    }

    private static GameSystemVerificationProbeResult VerifyWholeHpFullRequest(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        BodyPart part = FirstPart(f.Player);
        if (part == null) return GameSystemVerificationProbeResult.Fail("Player part missing");
        f.Player.RuntimeStatus.currentHP = f.Player.MaxCombatHP;
        part.SetDebugState(2, Mathf.Max(2, part.MaxPartHP), false, false);
        int beforeHp = f.Player.CurrentHP;
        f.Player.TakeDamage(part, 5, false);
        int whole = beforeHp - f.Player.CurrentHP;
        int partAfter = Mathf.RoundToInt(part.PartHP);
        return whole == 5 && partAfter == 1
            ? GameSystemVerificationProbeResult.Pass($"Whole=-{whole}, Part=2->{partAfter}")
            : GameSystemVerificationProbeResult.Fail($"Whole=-{whole}, PartAfter={partAfter}");
    }

    private static GameSystemVerificationProbeResult VerifyWeakenedRehit(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        BodyPart part = FirstPart(f.Player);
        if (part == null) return GameSystemVerificationProbeResult.Fail("Player part missing");
        f.Player.RuntimeStatus.currentHP = f.Player.MaxCombatHP;
        part.SetDebugState(1, Mathf.Max(2, part.MaxPartHP), true, false);
        int before = f.Player.CurrentHP;
        f.Player.TakeDamage(part, 5, false);
        int delta = before - f.Player.CurrentHP;
        return delta == 5 && part.IsWeakened && Mathf.RoundToInt(part.PartHP) == 1
            ? GameSystemVerificationProbeResult.Pass($"Whole=-{delta}, Part={part.PartHP}")
            : GameSystemVerificationProbeResult.Fail($"Whole=-{delta}, Part={part.PartHP}, State={part.State}");
    }

    private static GameSystemVerificationProbeResult VerifyStatusAnchor(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;

        CombatStatusAnchor anchor =
            CombatStatusAnchor.Resolve(f.Enemy, null);

        // Fixture source가 이미 상태를 갖고 있어도 C-15 probe가 외부 상태에
        // 영향을 받지 않도록 동일 상태를 먼저 정리한다.
        Bleeding existing = f.Enemy.GetStatus<Bleeding>();
        if (existing != null)
            f.Enemy.RemoveStatus(existing);

        int beforeHp = f.Enemy.CurrentHP;

        f.Enemy.AddStatus(
            new Bleeding(2, damagePerStack: 1),
            f.Player);

        Bleeding bleeding =
            f.Enemy.GetStatus<Bleeding>();

        bool applied =
            bleeding != null;

        int stackBeforeTick =
            bleeding?.Stack ?? -1;

        f.Enemy.TurnEnd();

        Bleeding bleedingAfter =
            f.Enemy.GetStatus<Bleeding>();

        int stackAfterTick =
            bleedingAfter?.Stack ?? 0;

        int hpDamage =
            beforeHp - f.Enemy.CurrentHP;

        bool ok =
            anchor.Character == f.Enemy &&
            !anchor.IsPartAnchor &&
            !anchor.IsWeakened &&
            !anchor.IsBroken &&
            anchor.StatusDamageType == DamageType.Direct &&
            applied &&
            stackBeforeTick == 2 &&
            hpDamage == 2 &&
            stackAfterTick == 1;

        string actual =
            $"Anchor={(anchor.IsPartAnchor ? "Part" : "Character")}, " +
            $"Route={anchor.StatusDamageType}, " +
            $"Applied={applied}, " +
            $"Stack={stackBeforeTick}->{stackAfterTick}, " +
            $"Tick={hpDamage}";

        return ok
            ? GameSystemVerificationProbeResult.Pass(actual)
            : GameSystemVerificationProbeResult.Fail(actual);
    }

    private static GameSystemVerificationProbeResult VerifyBrokenHeadEnergy(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        BodyPart head = f.Player.GetBodyPart(PartType.HEAD);
        if (head == null) return GameSystemVerificationProbeResult.Fail("HEAD missing");
        int before = f.Player.MaxEnergy;
        BrokenHead status = new();
        f.Player.AddStatus(status, f.Player, head);
        int broken = f.Player.MaxEnergy;
        f.TurnManager.EndBattle();
        int restored = f.Player.MaxEnergy;
        return broken == Mathf.Max(0, before - 1) && restored == before
            ? GameSystemVerificationProbeResult.Pass($"MaxEnergy={before}->{broken}->{restored}")
            : GameSystemVerificationProbeResult.Fail($"MaxEnergy={before}->{broken}->{restored}");
    }

    private static GameSystemVerificationProbeResult VerifyEnergyRewards(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        f.Player.TryConsumeEnergy(Mathf.Min(2, f.Player.CurrentEnergy));
        int before = f.Player.CurrentEnergy;

        // NormalEnemy처럼 실제 BodyPart가 없는 적도 event contract 자체는 동일하다.
        BodyPart eventPart = new(PartType.HEAD, 10);
        eventPart.Initialize(f.Enemy);
        eventPart.Weaken();

        f.Context._battleEvent.RaiseBodyPartWeakened(
            BodyPartWeakenEventContext.External(
                f.Player,
                f.Enemy,
                eventPart));

        int afterWeaken = f.Player.CurrentEnergy;

        f.Context._battleEvent.RaiseKill(
            KillEventContext.External(
                f.Player,
                f.Enemy));

        int afterKill = f.Player.CurrentEnergy;
        bool ok =
            afterWeaken == Mathf.Min(f.Player.MaxEnergy, before + 1) &&
            afterKill == Mathf.Min(f.Player.MaxEnergy, afterWeaken + 1);

        return ok
            ? GameSystemVerificationProbeResult.Pass($"Energy={before}->{afterWeaken}->{afterKill}")
            : GameSystemVerificationProbeResult.Fail($"Energy={before}->{afterWeaken}->{afterKill}");
    }

    private static GameSystemVerificationProbeResult VerifyMomentumTurnRewards(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        MomentumManager m = f.MomentumManager;
        m.Reset();
        f.Player.TryConsumeEnergy(Mathf.Min(1, f.Player.CurrentEnergy));
        int before = f.Player.CurrentEnergy;

        m.SetMomentumForDebug(70);
        m.FinalizeTurn();
        m.BeginTurn();
        int afterLight = f.Player.CurrentEnergy;

        // 같은 pending을 BeginTurn 두 번으로 중복 소비하면 안 된다.
        m.BeginTurn();
        int afterSecondBegin = f.Player.CurrentEnergy;

        m.SetMomentumForDebug(-70);
        m.FinalizeTurn();
        m.BeginTurn();
        bool judgment = m.HasLastStandJudgmentBonus(f.Player);

        bool ok =
            afterLight == Mathf.Min(f.Player.MaxEnergy, before + 1) &&
            afterSecondBegin == afterLight &&
            judgment;

        return ok
            ? GameSystemVerificationProbeResult.Pass(
                $"Light={before}->{afterLight}->{afterSecondBegin}, Judgment={judgment}")
            : GameSystemVerificationProbeResult.Fail(
                $"Light={before}->{afterLight}->{afterSecondBegin}, Judgment={judgment}");
    }

    private static GameSystemVerificationProbeResult VerifyNoLegacyLastStandMultiplier(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        MomentumManager m = f.MomentumManager;
        m.Reset();
        m.SetMomentumForDebug(-70);
        m.FinalizeTurn();
        m.BeginTurn();
        MomentumShiftResult shift = m.ApplyHit(f.Player);
        HifumiMechanic h = new();
        int damage = h.ResolveIncomingDamageForVerification(10, true, false);
        int bone = h.ResolveBoneGainForVerification(10, true, false, false);
        bool ok = Mathf.Abs(shift.SignedShift) == 20 && damage == 10 && bone == 10;
        return ok ? GameSystemVerificationProbeResult.Pass($"Shift={shift.SignedShift}, Damage={damage}, Bone={bone}")
                  : GameSystemVerificationProbeResult.Fail($"Shift={shift.SignedShift}, Damage={damage}, Bone={bone}");
    }

    private static GameSystemVerificationProbeResult VerifyHifumiFervor(GameSystemVerificationContext _)
    {
        IFervorTurnEndGainModifier h = new HifumiMechanic();
        int d = h.ModifyTurnEndFervorGain(MomentumState.Disadvantage, 0);
        int l = h.ModifyTurnEndFervorGain(MomentumState.LastStand, 0);
        return d == 3 && l == 3 ? GameSystemVerificationProbeResult.Pass($"Disadvantage={d}, LastStand={l}")
                                : GameSystemVerificationProbeResult.Fail($"Disadvantage={d}, LastStand={l}");
    }

    private static GameSystemVerificationProbeResult VerifyPrestigeEvents(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        PrestigeChargeService p = f.Context.Services?.PrestigeChargeService;
        if (p == null) return GameSystemVerificationProbeResult.Fail("PrestigeChargeService missing");
        f.Player.RuntimeStatus.currentPrestige = 0;
        int a = p.ChargeClashStart(f.Player, f.Enemy, null);
        int b = p.ChargeExchangeParticipant(f.Player, f.Enemy, null);
        int c = p.ChargeClashWinner(f.Player, f.Enemy, null);
        int d = p.ChargeKill(f.Player, f.Enemy, null);
        bool ok = a == 1 && b == 1 && c == 0 && d == 5 && f.Player.RuntimeStatus.currentPrestige == 7;
        return ok ? GameSystemVerificationProbeResult.Pass($"{a}+{b}+{c}+{d}={f.Player.RuntimeStatus.currentPrestige}")
                  : GameSystemVerificationProbeResult.Fail($"{a}+{b}+{c}+{d}, total={f.Player.RuntimeStatus.currentPrestige}");
    }

    private static GameSystemVerificationProbeResult VerifyArmorLifetime(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        f.Player.ClearBlock();
        f.Player.AddBlock(10);
        f.Player.TurnEnd();
        int afterTurn = f.Player.RuntimeStatus.currentBlock;
        f.TurnManager.EndBattle();
        int afterBattle = f.Player.RuntimeStatus.currentBlock;
        return afterTurn == 10 && afterBattle == 0
            ? GameSystemVerificationProbeResult.Pass($"Block=10->{afterTurn}->{afterBattle}")
            : GameSystemVerificationProbeResult.Fail($"Block=10->{afterTurn}->{afterBattle}");
    }

    private static GameSystemVerificationProbeResult VerifyCrouchAdditive(GameSystemVerificationContext context)
    {
        // 규칙서 17.4 · 18.5 · 19.7 — 공용 웅크리기 = 방어도 12(기본) / ① 15 / ② 18.
        // 공용 네이티브(common.preparation.crouch)가 유일한 출처다(빌야르도 따로 더하지 않는다).
        var def = Resources.LoadAll<ProjectAbyss.Abilities.NativeAbilityDefinition>(
                "ProjectAbyss/NativeAbilities")
            .FirstOrDefault(x => x != null && x.StableId == "common.preparation.crouch");
        if (def == null)
            return GameSystemVerificationProbeResult.Fail("공용 웅크리기 네이티브 없음");
        string detail = $"{def.AmountForLevel(0)}/{def.AmountForLevel(1)}/{def.AmountForLevel(2)}";
        return def.AmountForLevel(0) == 12 && def.AmountForLevel(1) == 15 &&
               def.AmountForLevel(2) == 18
            ? GameSystemVerificationProbeResult.Pass(detail)
            : GameSystemVerificationProbeResult.Fail(detail);
    }

    private static GameSystemVerificationProbeResult VerifyDamageMinimumBeforeArmor(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;
        f.Player.RuntimeStatus.currentHP = Mathf.Max(10, f.Player.MaxCombatHP);
        f.Player.AddStatus(new ProtectionStatus(4), f.Enemy);
        DamageContext first = f.DamageManager.ApplyDamageContext(DamageRequest.Direct(f.Enemy, f.Player, 1));
        if (first == null) return GameSystemVerificationProbeResult.Fail("DamageContext null");
        f.Player.AddBlock(1);
        DamageContext second = f.DamageManager.ApplyDamageContext(DamageRequest.Direct(f.Enemy, f.Player, 1));
        if (second == null) return GameSystemVerificationProbeResult.Fail("Second DamageContext null");
        bool ok = first.FinalDamage == 1 && second.TargetModifiedDamage == 1 && second.GuardAbsorbed == 1 && second.FinalDamage == 0;
        return ok ? GameSystemVerificationProbeResult.Pass($"NoArmor={first.FinalDamage}, PreArmor={second.TargetModifiedDamage}, Absorb={second.GuardAbsorbed}, Final={second.FinalDamage}")
                  : GameSystemVerificationProbeResult.Fail($"NoArmor={first.FinalDamage}, PreArmor={second.TargetModifiedDamage}, Absorb={second.GuardAbsorbed}, Final={second.FinalDamage}");
    }

    private static GameSystemVerificationProbeResult VerifyCommonStatusSyntax(GameSystemVerificationContext _)
    {
        StatusEffect strength =
            StatusEffectFactory.CreateCanonical0922(
                StatusEffectId.Strength,
                2,
                3);

        StatusEffect weakness =
            StatusEffectFactory.CreateCanonical0922(
                StatusEffectId.Weakness,
                2,
                2);

        StatusEffect sturdy =
            StatusEffectFactory.CreateCanonical0922(
                StatusEffectId.Sturdy,
                4,
                5);

        StatusEffect disarm =
            StatusEffectFactory.CreateCanonical0922(
                StatusEffectId.Disarm,
                3,
                4);

        bool ok =
            strength is StrengthStatus &&
            strength.StorageKind == StatusEffectStorageKind.NumericTimed &&
            strength.NumericValue == 2 &&
            strength.Duration == 3 &&
            weakness is WeaknessStatus &&
            weakness.NumericValue == 2 &&
            weakness.Duration == 2 &&
            sturdy is SturdyStatus &&
            sturdy.NumericValue == 4 &&
            sturdy.Duration == 5 &&
            disarm is DisarmStatus &&
            disarm.NumericValue == 3 &&
            disarm.Duration == 4;

        string actual =
            $"Strength={strength?.NumericValue}·{strength?.Duration}, " +
            $"Weakness={weakness?.NumericValue}·{weakness?.Duration}, " +
            $"Sturdy={sturdy?.NumericValue}·{sturdy?.Duration}, " +
            $"Disarm={disarm?.NumericValue}·{disarm?.Duration}";

        return ok
            ? GameSystemVerificationProbeResult.Pass(actual)
            : GameSystemVerificationProbeResult.Fail(actual);
    }

    private static GameSystemVerificationProbeResult VerifyOppositeStatusAlgebra(GameSystemVerificationContext context)
    {
        if (!Fixture(context, out var f, out var fail)) return fail;

        foreach (StatusEffect status in
                 f.Player.StatusEffects
                     .Where(x => x is StrengthStatus || x is WeaknessStatus)
                     .ToArray())
        {
            f.Player.RemoveStatus(status);
        }

        f.Player.AddStatus(
            new StrengthStatus(3, 3),
            f.Player);

        f.Player.AddStatus(
            new WeaknessStatus(2, 1),
            f.Enemy);

        StrengthStatus[] strengths =
            f.Player.StatusEffects
                .OfType<StrengthStatus>()
                .ToArray();

        WeaknessStatus[] weaknesses =
            f.Player.StatusEffects
                .OfType<WeaknessStatus>()
                .ToArray();

        int effective =
            strengths.Sum(x => x.NumericValue) -
            weaknesses.Sum(x => x.NumericValue);

        bool ok =
            strengths.Length == 1 &&
            weaknesses.Length == 1 &&
            strengths[0].NumericValue == 3 &&
            strengths[0].Duration == 3 &&
            weaknesses[0].NumericValue == 2 &&
            weaknesses[0].Duration == 1 &&
            effective == 1;

        string actual =
            $"Strength={strengths.Sum(x => x.NumericValue)}({strengths.Length} entry), " +
            $"Weakness={weaknesses.Sum(x => x.NumericValue)}({weaknesses.Length} entry), " +
            $"Effective={effective}";

        return ok
            ? GameSystemVerificationProbeResult.Pass(actual)
            : GameSystemVerificationProbeResult.Fail(actual);
    }

    private static GameSystemVerificationProbeResult VerifyRegenerationDimensions(GameSystemVerificationContext _)
    {
        RegenerationStatus first =
            new(
                3,
                8,
                RegenerationRecoveryChannel.HitPoints);

        RegenerationStatus second =
            new(
                2,
                5,
                RegenerationRecoveryChannel.Stagger);

        StatusEffect[] entries =
        {
            first,
            second
        };

        int total =
            CommonStatusAlgebra.GetRegenerationTotal(entries);

        bool ok =
            first.StorageKind == StatusEffectStorageKind.NumericTimed &&
            first.NumericValue == 8 &&
            first.Duration == 3 &&
            second.NumericValue == 5 &&
            second.Duration == 2 &&
            total == 13;

        string actual =
            $"EntryA={first.NumericValue}·{first.Duration}, " +
            $"EntryB={second.NumericValue}·{second.Duration}, Total={total}";

        return ok
            ? GameSystemVerificationProbeResult.Pass(actual)
            : GameSystemVerificationProbeResult.Fail(actual);
    }

    private static GameSystemVerificationProbeResult VerifyEliteStaggerUnset(GameSystemVerificationContext _)
    {
        StaggerRuleSettings settings = new();
        settings.Normalize();
        bool ok = settings.EliteEnemyMaximum == 0 && settings.GetTierMaximum(CombatantTier.EliteEnemy) == 0;
        return ok ? GameSystemVerificationProbeResult.Pass("EliteEnemyMaximum=0(Unset)")
                  : GameSystemVerificationProbeResult.Fail($"EliteEnemyMaximum={settings.EliteEnemyMaximum}");
    }

    private static GameSystemVerificationProbeResult VerifyNormalEnemyD8(GameSystemVerificationContext _)
    {
        bool ok = NormalEnemyRuntimeSkill.FallbackDiceMin == 1 && NormalEnemyRuntimeSkill.FallbackDiceMax == 8;
        return ok ? GameSystemVerificationProbeResult.Pass("Fallback=1..8")
                  : GameSystemVerificationProbeResult.Fail($"Fallback={NormalEnemyRuntimeSkill.FallbackDiceMin}..{NormalEnemyRuntimeSkill.FallbackDiceMax}");
    }
}
