#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// R7-8: creates ONLY 18 stage1 skills whose dice/cost are explicitly fixed
/// in 1029 §12.3. Does not invent missing normal/basic strong rolls.
/// Native effects are bound to exact stable ids and owner species.
/// </summary>
public static class EnemySkillAssetVerification
{
    private const string Root="Assets/2. Data/Resources/ProjectAbyss/Stage1Enemy1029";

    private readonly struct Entry
    {
        public readonly EnemySpecies Species;
        public readonly EnemyActionPattern Action;
        public readonly int Rolls;
        public readonly string Display;
        public readonly bool Break;
        public Entry(EnemySpecies species,EnemyActionPattern action,
            int rolls,string display,bool canBreak=false)
        {
            Species=species;Action=action;Rolls=rolls;
            Display=display;Break=canBreak;
        }
    }
    private static readonly Entry[] Confirmed =
    {
        new(EnemySpecies.Charge,EnemyActionPattern.StrongDuel,3,"돌격병 강한 결투"),
        new(EnemySpecies.HeavyHit,EnemyActionPattern.StrongDuel,2,"강타병 강한 결투"),
        new(EnemySpecies.Flurry,EnemyActionPattern.StrongDuel,4,"난타병 강한 결투"),
        new(EnemySpecies.Gladiator,EnemyActionPattern.BasicDuel,3,"검투병 기본 결투"),
        new(EnemySpecies.Gladiator,EnemyActionPattern.StrongDuel,3,"검투병 강한 결투"),
        new(EnemySpecies.Pressure,EnemyActionPattern.StrongDuel,3,"압박병 강한 압박 결투"),
        new(EnemySpecies.Shatter,EnemyActionPattern.BasicDuel,2,"파쇄병 기본 결투"),
        new(EnemySpecies.Shatter,EnemyActionPattern.StrongDuel,2,"파쇄병 파쇄 결투",true),
        new(EnemySpecies.Healer,EnemyActionPattern.Normal,2,"회복병 일반 공격"),
        new(EnemySpecies.Healer,EnemyActionPattern.BasicDuel,2,"회복병 기본 결투"),
        new(EnemySpecies.Healer,EnemyActionPattern.HealPreparation,0,"회복병 회복 도사림"),
        new(EnemySpecies.Commander,EnemyActionPattern.SupplyPreparation,0,"지휘관 보급 지시"),
        new(EnemySpecies.Bind,EnemyActionPattern.Normal,3,"구속병 일반 공격"),
        new(EnemySpecies.Bind,EnemyActionPattern.BasicDuel,3,"구속병 기본 결투"),
        new(EnemySpecies.Bind,EnemyActionPattern.StrongDuel,2,"구속병 강한 결투"),
        new(EnemySpecies.Corrosion,EnemyActionPattern.Normal,3,"침식병 일반 공격"),
        new(EnemySpecies.Corrosion,EnemyActionPattern.BasicDuel,3,"침식병 기본 결투"),
        new(EnemySpecies.Corrosion,EnemyActionPattern.StrongDuel,2,"침식병 강한 결투"),
        // 12-16 — 탱커 굴림 수(11-24 확정): 중장병 전 행동 2 · 반격병 전 행동 3
        new(EnemySpecies.HeavyGuard,EnemyActionPattern.Normal,2,"중장병 일반 공격"),
        new(EnemySpecies.HeavyGuard,EnemyActionPattern.CoverDuel,2,"중장병 엄호 결투"),
        new(EnemySpecies.HeavyGuard,EnemyActionPattern.StrongDuel,2,"중장병 공격 결투"),
        new(EnemySpecies.CounterGuard,EnemyActionPattern.Normal,3,"반격병 일반 공격"),
        new(EnemySpecies.CounterGuard,EnemyActionPattern.CoverDuel,3,"반격병 엄호 결투"),
        new(EnemySpecies.CounterGuard,EnemyActionPattern.StrongDuel,3,"반격병 공격 결투")
    };

    // 11-23 — 규칙서 12.3이 굴림 수를 적지 않은 칸의 임시 카드(사용자 — 3굴림 · 표준 곡선 + 역할 보정).
    // 기획에서 굴림 수가 정해지면 Confirmed로 옮기고 값을 고친다(작업/잡몹.md).
    private static readonly Entry[] TemporaryUntilDesign =
    {
        new(EnemySpecies.Charge,EnemyActionPattern.Normal,3,"돌격병 일반 공격"),
        new(EnemySpecies.Charge,EnemyActionPattern.BasicDuel,3,"돌격병 기본 결투"),
        new(EnemySpecies.HeavyHit,EnemyActionPattern.Normal,3,"강타병 일반 공격"),
        new(EnemySpecies.HeavyHit,EnemyActionPattern.BasicDuel,3,"강타병 기본 결투"),
        new(EnemySpecies.Flurry,EnemyActionPattern.Normal,3,"난타병 일반 공격"),
        new(EnemySpecies.Flurry,EnemyActionPattern.BasicDuel,3,"난타병 기본 결투"),
        new(EnemySpecies.Gladiator,EnemyActionPattern.Normal,3,"검투병 일반 공격"),
        new(EnemySpecies.Pressure,EnemyActionPattern.Normal,3,"압박병 일반 공격"),
        new(EnemySpecies.Pressure,EnemyActionPattern.BasicDuel,3,"압박병 기본 결투"),
        new(EnemySpecies.Shatter,EnemyActionPattern.Normal,3,"파쇄병 일반 공격"),
        new(EnemySpecies.Commander,EnemyActionPattern.Normal,3,"지휘관 일반 공격"),
        new(EnemySpecies.Commander,EnemyActionPattern.BasicDuel,3,"지휘관 기본 결투")
    };
    private static Entry[] All=>Confirmed.Concat(TemporaryUntilDesign).ToArray();

    public static int ConfirmedCardCount=>Confirmed.Length;


    public static void Verify()
    {
        var available=Resources.LoadAll<SkillDefinition>(
            EnemyStageOneSkillCatalog.ResourcePath)
            .Where(x=>x!=null&&x.SkillId!=
                EnemyCounterReaction.CounterSkillId).ToArray();
        if(available.Length!=All.Length)
            throw new InvalidOperationException("Expected "+All.Length+" ("+Confirmed.Length+
                " confirmed + "+TemporaryUntilDesign.Length+" temporary), found "+available.Length);
        foreach(var entry in All)
        {
            var d=EnemyStageOneSkillCatalog.Get(entry.Species,entry.Action);
            if(d==null||d.SkillId!=EnemyStageOneSkillCatalog.StableId(
                 entry.Species,entry.Action)||d.EffectEntries.Count!=0||
               d.Effects.Count!=0||
               d.EnergyCost!=EnemySpeciesPolicy.ActionEnergyCost(entry.Action)||
               !d.OverrideEnergyCost||
               d.EffectiveRollCount!=(entry.Rolls>0?entry.Rolls:1)||
               d.BreakMode!=(entry.Break?PartBreakMode.WeakenedOnly:PartBreakMode.None)||
               (EnemySpeciesPolicy.TryGet(entry.Species,out var spec)&&
                entry.Rolls>0&&spec.PowerAdjustment!=0&&
                (d.BasePowerRule!=SkillBasePowerRule.CanonicalPlusFlat||
                 PowerFormulaService.ResolveBasePower(d)!=
                    PowerFormulaService.GetEnergyPowerBonus(d)+   // 잡몹 결투 = +3 고정(12-16)
                    (PowerFormulaService.TryGetCurveValue(d.EffectiveRollCount,
                         out var curve)?curve:0)+spec.PowerAdjustment)))
                throw new InvalidOperationException("Invalid stage1 skill "+entry.Display);
            string path=AssetDatabase.GetAssetPath(d);
            if(string.IsNullOrWhiteSpace(AssetDatabase.AssetPathToGUID(path))||
               EditorUtility.IsDirty(d))
                throw new InvalidOperationException("Dirty/invalid GUID "+entry.Display);
        }
        // 12-16 잡몹 결투 위력 = 같은 굴림 일반 + 3(빛 무관) — 탱커 확정값 중장병 11 · 14 · 14 / 반격병 10 · 13 · 13
        int Power(EnemySpecies s,EnemyActionPattern a)=>
            PowerFormulaService.ResolveBasePower(EnemyStageOneSkillCatalog.Get(s,a));
        if(Power(EnemySpecies.HeavyGuard,EnemyActionPattern.Normal)!=11||
           Power(EnemySpecies.HeavyGuard,EnemyActionPattern.CoverDuel)!=14||
           Power(EnemySpecies.HeavyGuard,EnemyActionPattern.StrongDuel)!=14||
           Power(EnemySpecies.CounterGuard,EnemyActionPattern.Normal)!=10||
           Power(EnemySpecies.CounterGuard,EnemyActionPattern.CoverDuel)!=13||
           Power(EnemySpecies.CounterGuard,EnemyActionPattern.StrongDuel)!=13||
           Power(EnemySpecies.Bind,EnemyActionPattern.BasicDuel)!=13||      // 3굴림 11 + 3 − 1
           Power(EnemySpecies.Bind,EnemyActionPattern.StrongDuel)!=14||     // 2굴림 12 + 3 − 1
           Power(EnemySpecies.HeavyHit,EnemyActionPattern.StrongDuel)!=15)  // 2굴림 12 + 3
            throw new InvalidOperationException("Stage1 mob duel power != same-roll normal + 3 + role");
        Debug.Log("[R7-8 Stage1 Assets] PASS="+All.Length+"/"+All.Length+" native fixed-roll skills ("+TemporaryUntilDesign.Length+" temporary); EditOnly.");
    }
}
#endif