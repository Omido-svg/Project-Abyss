using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Player-facing presentation for the three playable characters.
/// Technical asset notes remain in SkillDefinition.Description for authoring
/// and migration audits; they must not leak into runtime tooltips.
/// No skill effects, costs, rolls, IDs or ScriptableObjects are mutated.
/// </summary>
public static class BattleSkillDescriptionFormatter
{
    private static readonly Dictionary<string, string> Overview =
        new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // ── 빌야르 (legacy code name: Olaf) ──
        ["olaf.duel.absorb_blood"] = "대상 부위의 출혈이 5 이상이면 출혈 5를 제거하고 빛 2를 회복합니다.",
        ["olaf.duel.all_in"] = "1굴림: 출혈 2 부여.\n2굴림: 쇠약 1을 1턴 부여.\n3굴림이 합에 참여하면 상대 방어도를 모두 제거합니다.",
        ["olaf.duel.blood_charge"] = "합 승리 시 출혈 1을 부여하고 다음 턴 골절 1을 1턴 예약합니다.\n합 패배 시 광기 2를 얻습니다.",
        ["olaf.duel.blood_oath"] = "1굴림 사용시 자기 출혈을 전부 제거하고 제거량 구간에 따라 보상을 받습니다.\n0~4: 없음 / 5~9: 위력 +2 · 재생 2(3턴) · 1번째 승리시 상대 출혈 2 / 10 이상: 위력 +4 · 빛 +1 · 각 굴림 승리시 상대 출혈 2 · 처형 권한.",
        ["olaf.duel.blood_price"] = "1굴림 사용시 자신에게 출혈 4를 더한 뒤, 자기 출혈 구간에 따라 힘 1~3을 즉시 1턴 얻습니다(0~4 = 1 · 5~9 = 2 · 10 이상 = 3). 자기 출혈은 소비하지 않습니다.",
        ["olaf.duel.fortify"] = "1번째 사용시 상대 출혈 2를 소비해 힘 1(1턴) · 2번째 사용시 상대 출혈 2를 소비해 신속 1(2턴).\n3번째 사용시 힘과 신속이 모두 있으면 위세 게이지 +10.",
        ["olaf.duel.head_on"] = "부위를 파괴할 수 있는 정면 결투입니다.\n굴림 승리 시 그 굴림이 실제로 준 피해의 35%만큼 자신도 피해를 받습니다.",
        ["olaf.duel.hold_on"] = "교환 승리 시 다음 턴 대상에게 균열 2를 2턴 부여합니다.",
        ["olaf.duel.honorable_fight"] = "서로 한 번씩 굴리는 결투를 반복해 한쪽 부위를 약화시키는 기술입니다.",
        ["olaf.duel.payback_all"] = "사용할 때 기세가 -30 이하라면 이 스킬의 모든 굴림 위력이 4 증가합니다.",
        ["olaf.duel.protect_self"] = "다음 턴 자신에게 보호 1을 1턴 부여합니다.",
        ["olaf.duel.rend"] = "상대 결투와 맞붙은 모든 교환에서 승패와 관계없이 출혈 1을 부여합니다.\n교환 패배 시 광기 1을 얻습니다. 일방 공격에는 적용되지 않습니다.",
        ["olaf.duel.shield_bite"] = "1굴림 사용시 광기 2를 소비해 상대에게 공포를 3턴 부여합니다.\n소비에 성공하면 이 결투의 교환에서 이길 때마다 상대 출혈 1(++ 2)을 더합니다. 광기가 부족하면 공포 · 추가 출혈만 불발합니다.",
        ["olaf.duel.berserksgangr"] = "전투 시작시 광기를 전부 소비하고 소비량으로 굴림 수가 정해집니다(0~1 = 2 · 2~3 = 3 · 4~5 = 4 · 6~8 = 5).\n굴림이 많을수록 굴림 위력이 낮아집니다. 광기 8을 전부 소비하면 적중마다 출혈 +1. 파괴 권한이 있습니다.",
        ["olaf.duel.single_combat"] = "같은 적 슬롯을 노린 다른 아군 슬롯의 일방 공격을 포기합니다.\n이 결투에서 이기면 대상에게 출혈 1을 부여합니다.",
        ["olaf.duel.single_cut"] = "1굴림 승리 시 대상 부위의 출혈을 폭발시켜 스택 × 5 피해를 주고 스택을 전부 소비합니다(합당 1회).\n파괴 권한이 있습니다.",
        ["olaf.duel.standard"] = "교환 승리 시 대상 부위의 출혈을 폭발시켜 스택 × 5 피해를 주고 스택을 전부 소비합니다(합당 1회).\n파괴 권한이 있습니다.",
        ["olaf.duel.tenacious"] = "1·2굴림에서 출혈을 각각 1씩 부여합니다.\n3굴림에서는 자신에게 재생 2를 3턴 부여합니다.",
        ["olaf.duel.whatever_comes"] = "사용할 때마다 이 전투에서의 빛 비용이 1씩 감소합니다(최소 1).\n사용 시 광기 1을 얻으며 부위를 파괴할 수 있습니다.",
        ["olaf.normal.aim_weakness"] = "1굴림: 쇠약 1을 3턴 부여합니다.\n2굴림: 대상 출혈이 5 이상이면 균열 1을 1턴 부여합니다.\n마지막 굴림은 대상의 상태이상에 영향을 받습니다.",
        ["olaf.normal.bite"] = "공격 교환 승리 시 균열·골절·쇠약 중 한 종류를 골라 다음 턴 1을 1턴 부여합니다.",
        ["olaf.normal.block_way"] = "사용 시 방어도를 10 얻습니다.",
        ["olaf.normal.choke"] = "공격 교환 승리 시 다음 턴 대상에게 고통을 3턴 부여합니다.",
        ["olaf.normal.enduring_slash"] = "공격·수비·공격 순서로 굴립니다.\n공격 굴림 승리 시 대상 부위에 출혈을 부여합니다.",
        ["olaf.normal.exploit_gap"] = "이 공격이 대상을 새로 약화·파괴·흐트러짐 상태로 만들면 살아 있는 적에게 추가타를 1회 가합니다(합 없는 일방타격, 같은 적도 가능).\n추가타도 조건을 만족하면 연쇄가 이어집니다. 파괴 권한이 있습니다.",
        ["olaf.normal.overhead_smash"] = "최저 위력이 높은 두 번의 공격으로 상대를 압박합니다.\n상대 결투 효과를 제한하면서 피해를 가합니다.",
        ["olaf.normal.slice_thin"] = "2굴림 승리 시 대상 출혈을 2 추가하고 자신에게도 출혈 1을 부여합니다.",
        ["olaf.normal.wild_hack"] = "빛을 소비하지 않고 세 번 공격해 출혈을 쌓습니다.",
        ["olaf.preparation.blood_oath"] = "현재 체력이 최대 체력의 70% 미만이고 이 카드의 재생이 없으면 자신에게 출혈 2 + 재생 5(3턴).",
        ["olaf.preparation.bloto"] = "체력이 가장 낮은 자신의 부위를 약화시키고 광기 2를 얻습니다.\n고른 적 1명에게 공포를 3턴 부여해 그 굴림 위력을 1 낮춥니다.",
        ["olaf.preparation.crouch"] = "방어도 12를 얻습니다(강화 15 · 18).",
        ["olaf.preparation.stoke_prestige"] = "이번 턴 교환에서 이길 때마다 상대 출혈 구간을 이용해 위세를 모으는 도사림입니다.",
        ["olaf.prestige.backs_to_wall"] = "이번 턴 전신·부위 체력이 1 미만으로 떨어지지 않으며 부위가 파괴되지 않습니다.\n결투 교환에서 피해를 받을 때마다 광기 1을 얻습니다.",
        ["olaf.prestige.blooming_wound"] = "조준 부위에 출혈을 3~5 부여합니다.\n광기 5당 출혈 부여량이 1 증가하며 즉시 폭발하지 않습니다.",
        ["olaf.prestige.bursting_madness"] = "광기 2를 얻고, 현재 광기×5와 대상 출혈량을 합친 만큼 피해를 줍니다.\n출혈을 소비하지 않으며 부위 파괴는 불가능합니다.",

        // ── 천명 (legacy code name: Yujin) ──
        ["yujin.duel.contract_target"] = "결투 교환 승리로 대상의 표식을 누적합니다. 현재 무기에 따라 표식 부여량이 달라집니다.",
        ["yujin.duel.brutal_finish"] = "결투 교환 승리 후 살수의 감을 소비해 추가 공격을 노립니다. 추가 코인은 앞면이면 공격하고 뒷면이면 종료합니다.",
        ["yujin.normal.background_check"] = "현재 무기에 따라 코인을 굴리고, 공격 교환 승리로 대상의 표식을 쌓습니다.",
        ["yujin.normal.catch_breath"] = "살수의 감을 보충하는 일반 공격입니다. 추가 획득량의 별도 명세는 아직 없습니다.",
        ["yujin.normal.confirm_kill"] = "지정된 적을 마무리하는 공격입니다. 지정과 연계되는 추가 기세 수치는 아직 확정되지 않았습니다.",
        ["yujin.preparation.read"] = "이번 턴 코인이 앞면으로 나올 확률을 높이는 도사림입니다(포착 계열).",
        ["yujin.preparation.advance_pay"] = "이번 턴 코인의 뒷면 판정값을 높이는 도사림입니다(양형 계열).",
        ["yujin.prestige.prep_work"] = "표식을 먼저 부여해 이후 공격을 준비합니다. 현재 무기의 표식 규칙이 적용됩니다.",
        ["yujin.prestige.certain_execution"] = "발동할 때 1~4곳을 순서대로 조준합니다. 확정 크리 한 방을 첫 순번에 치고, 처치·부위 파괴·표식 발화가 일어나면 다음 순번을 칩니다.",
        ["yujin.prestige.flexible_response"] = "이번 턴 코인의 뒷면을 다시 굴리는 효과입니다. 같은 코인의 재굴림은 한 번만 적용됩니다.",
        
["yujin.duel.all_targets"] = "사용 시 모든 적에게 지정 2를 3턴 부여합니다.",
        ["yujin.duel.designate_target"] = "사용 시 목표 부위에 지정 2를 3턴 부여합니다.",
        ["yujin.duel.inscription"] = "결투 교환 승리 시 대상에게 표식을 부여합니다.\n백우 8 / 적설 12 / 낙일 16.\n살수의 감을 사용하도록 선택하면 이길 때까지 또는 감이 소진될 때까지 재굴림합니다.",
        ["yujin.duel.o.advance_timing"] = "각 굴림 사용시 살수의 감 1을 소비해 대상 부위 표식 +10.\n표식이 44에 닿으면 즉시 발화합니다. 감이 모자라면 그 굴림의 추가 표식만 실패합니다.",
        ["yujin.duel.p.finish_it"] = "전투 중 사용할 때마다 빛 비용이 4→3→2→1로 감소합니다.\n사용 시 살수의 감을 모두 소비하고, 1개당 위력이 2 증가합니다.",
        ["yujin.duel.probe_weakness"] = "교환 승리 시 다음 턴 상대에게 무기에 따른 약화 효과를 부여합니다.\n백우: 쇠약 / 적설: 골절 / 낙일: 균열 (각 1, 1턴).",
        ["yujin.duel.pursuit"] = "결투 교환 승리 후 살수의 감 1을 소비해 추가 코인을 굴립니다.\n앞면이면 추가 공격, 뒷면이면 종료합니다.\n교환당 최대 추가 코인: 백우 1 / 적설 2 / 낙일 5.",
        ["yujin.normal.breakfast"] = "공격 교환 승리마다 살수의 감 1을 얻습니다. 이 스킬 자체에는 기본 표식 부여가 없습니다.",
        ["yujin.normal.inspection"] = "현재 무기에 따라 코인을 굴립니다: 백우 3회 / 적설 2회 / 낙일 1회.\n공격 승리 시 대상에게 표식을 4 / 6 / 8 부여합니다.",
        ["yujin.normal.wanted"] = "각 굴림 승리시 그 굴림의 효과만 발동합니다(모두 다음 턴).\n백우: 1 모든 적 표식 +6 / 2 모든 적 지정 1(1턴) / 3 자신 신속 1(1턴)\n적설: 1 모든 적 쇠약 1 / 2 모든 적 속박 1 (1턴)\n낙일: 1 모든 적 균열 1 (1턴)",
        ["yujin.preparation.capture"] = "이번 턴 자신의 모든 코인이 앞면으로 나올 확률이 10%p 증가합니다.",
        ["yujin.preparation.hwanhyeong.attack"] = "지금 들지 않은 무기 2개 중 하나를 골라 즉시 바꿉니다.\n빼면 무기가 원래대로 돌아옵니다. 교체 말고 다른 효과는 없습니다.",
        ["yujin.preparation.hwanhyeong.defense"] = "다음 턴 사용할 다른 무기를 선택합니다.\n교체하는 턴에는 방어도 30을 즉시 얻습니다.",
        ["yujin.preparation.hwanhyeong.baeku"] = "다음 턴부터 무기를 백우로 교체합니다. 이번 턴에는 기존 무기를 사용합니다.",
        ["yujin.preparation.hwanhyeong.jeokseol"] = "다음 턴부터 무기를 적설로 교체합니다. 이번 턴에는 기존 무기를 사용합니다.",
        ["yujin.preparation.hwanhyeong.nakil"] = "다음 턴부터 무기를 낙일로 교체합니다. 이번 턴에는 기존 무기를 사용합니다.",
        ["yujin.preparation.sentencing"] = "이번 턴 자신의 코인이 뒷면일 때 판정값이 2 증가합니다.",
        ["yujin.preparation.sharpen"] = "다음 턴 신속 3을 1턴 얻습니다. 조건 · 살수의 감 소비 없음.",
        ["yujin.preparation.wait_chance"] = "살수의 감 +(현재 열광 레벨). 열광 0이면 0, 3이면 3.",
        ["yujin.preparation.hold_breath"] = "살수의 감 1을 소비해 방어도 +12. 감이 모자라면 실패합니다.",
        ["yujin.normal.aim"] = "각 굴림이 교환에서 이기고 앞면(크리)이면:\n백우: 대상 표식 +6 / 적설: 다음 턴 쇠약 1(1턴) / 낙일: 확정 추가 피해 8.",
        ["yujin.normal.familiar_hand"] = "이번 턴에 환형으로 무기를 바꿨을 때만 쓸 수 있습니다.\n시작시 살수의 감 +1. 각 굴림 승리시 백우: 흐트러짐 피해 20 / 적설: 표식 +6 / 낙일: 확정 피해 6.",
        ["yujin.duel.period"] = "각 굴림의 피해 처리 뒤 조건을 이루면 살수의 감 +2.\n백우: 적 처치 / 적설: 적을 흐트러뜨림 / 낙일: 처형 성공.",
        ["yujin.duel.block_retreat"] = "지난 턴을 짓누름(+70 이상)으로 끝냈을 때만 쓸 수 있습니다.\n1 승리: 상대 다음 턴 빛 최대치 −1 / 2 승리: 표식 10 소비 → 빛 +1 / 3 승리: 기세 바 +10.\n낙일은 1굴림 · 적설은 2굴림까지.",
        ["yujin.prestige.brand"] = "현재 무기의 크리값만큼 조준 부위에 표식을 부여합니다.\n이번 턴 공격 교환 승리마다 표식 3을 추가합니다. 적설은 두 부위에 적용합니다.",
        ["yujin.prestige.joint_liability"] = "다음 코인 한 개를 확정 앞면으로 만듭니다.\n이번 턴 처치·부위 파괴·표식 발화가 발생하면 추가로 확정 앞면을 얻습니다(최대 4회).",
        ["yujin.prestige.retrial"] = "이번 턴 각 코인의 뒷면을 한 번 자동 재굴림합니다.\n한 교환에서 같은 코인에는 한 번만 적용되며 살수의 감을 소비하지 않습니다.",

        // ── 히후미 ──
        ["hifumi.prestige.gambler_move"] = "위세를 사용하는 히후미 전용 기술입니다. 고유 효과의 구체적인 규칙은 아직 기재되지 않았습니다.",
        ["hifumi.preparation.engrave_bone"] = "뼈와 연관된 도사림 기술입니다. 획득·소비 수치 및 실제 효과는 아직 기재되지 않았습니다.",
        ["hifumi.preparation.give_flesh"] = "방어·피격을 주제로 하는 도사림 기술입니다. 실제 적용되는 수치와 효과는 아직 기재되지 않았습니다.",
        ["hifumi.preparation.fold_hand"] = "판을 접는 도사림 기술입니다. 실제 비용과 고유 효과는 아직 기재되지 않았습니다.",
        
["hifumi.duel.e.raise_stake"] = "교환 승리마다 이 전투에서의 위력이 1 증가합니다(상한 +4).\n패배할 때마다 뼈 30을 지불해 보고(가불 우선), 지불하지 못하면 빛 비용이 1 증가합니다. 비용이 4가 되면 더 이상 사용할 수 없습니다.",
        ["hifumi.duel.g.double_or_nothing"] = "각 굴림 전에 뼈를 걸고 친치로로 승부합니다.\n이기면 베팅한 양의 3배를 얻고, 지면 베팅한 양을 잃습니다.",
        ["hifumi.duel.goldan"] = "뼈 구간이 높을수록 기본 위력이 4씩 감소합니다.\n반격이 성공하면 보유 뼈를 모두 소비해 추가 반격·회복·약화 효과를 발동합니다. 상황에 따라 부위 파괴와 기세 증가도 가능합니다.\n반격 굴림 대박(아라시·시고로) +18.",
        ["hifumi.duel.h.shake_fate"] = "친치로 결과에 따라 승패가 달라집니다.\n시고로·아라시는 자동 승리하며 아라시는 상대의 다음 굴림도 무효화합니다.\n1·2·3은 판정값 0으로 정상 비교합니다.",
        ["hifumi.duel.i.engrave_body"] = "런 전체에 걸쳐 1굴림에서 4굴림까지 성장하는 결투입니다.\n교환에서 이기면 승리 축, 지면 패배 축에 쌓이고 먼저 임계치(8 · 12 · 18)에 닿은 축으로 고정됩니다. 성장은 전투가 끝날 때.\n승리 축 = 가불 · 4단계 완전 차단이면 가불을 뼈로 / 패배 축 = 뼈 · 전패하면 반격 +1. 4단계는 파괴 권한.",
        ["hifumi.duel.j.roll_compendium"] = "합에서 친치로 1·2·3이 나올 때마다 해당 합의 반격 위력이 1씩 증가합니다.\n반격 굴림 대박(아라시·시고로) +18.",
        ["hifumi.duel.k.flip_table"] = "현재 유리한 기세를 소비해 강력한 공격을 시도합니다.\n각 굴림의 추가 효과와 뼈 비용은 확정되지 않았습니다.",
        ["hifumi.duel.l.provoke"] = "자신의 부위로 적의 공격을 유도하는 결투입니다.\n승리 시 다음 턴 견고와 핏값을 얻도록 설계되어 있습니다.",
        ["hifumi.duel.m.cleanse_all"] = "뼈 100을 치르고(가불 우선) 자신에게 걸린 부정적 효과를 전부 제거합니다.\n긍정 효과는 유지하고, 부위에 적용된 상태는 제거하지 않습니다.",
        ["hifumi.duel.reckless_bet"] = "사용시 실제 뼈 + 가불이 70 이상이면 뼈 70을 지불합니다(가불 우선).\n70 미만이면 가불 40을 얻고 다음 턴 균열 3을 1턴 받습니다.",
        ["hifumi.duel.yukcham"] = "반격이 성공하면 뼈를 (현재 뼈 구간+1)×20 얻습니다.\n반격 굴림 대박(아라시·시고로) +18.\n대실패(1·2·3)는 친치로 값 −18 · 자해 60 · 뼈 60 — 합에서 지면 그 반격이 강화 반격(아라시 확정)이 됩니다.",
        ["hifumi.normal.bold_judgment"] = "사용 시 뼈 40을 지불합니다(가불 우선). 지불하지 못하면 다음 턴 속박 1.\n합에서 체력·흐트러짐 피해를 한 번도 받지 않으면(자해 제외) 가불 40을 얻습니다.",
        ["hifumi.normal.mutual_destruction"] = "굴림 없이, 합 없이 확정으로 서로 맞바꿉니다.\n조준한 상대 부위에 고정 피해 15, 이어서 이 카드를 낸 자기 부위에 고정 피해 15(전체 체력 1 아래로는 내려가지 않음). 부위는 약화까지만.",
        ["hifumi.normal.small_change"] = "빛 없이 친치로로 공격하고 반격을 노리는 기술입니다.\n반격 굴림 대박(아라시·시고로) +10.\n대실패(1·2·3)는 친치로 값 −18 · 자해 60 · 뼈 60 — 합에서 지면 그 반격이 강화 반격(아라시 확정)이 됩니다.",
        ["hifumi.preparation.poker_face"] = "매 교환 받는 피해가 4 감소하고, 피격할 때마다 뼈 4를 얻습니다.",
        ["hifumi.prestige.all_in"] = "실제 뼈를 모두 걸고 친치로를 3회 굴립니다.\n대실패가 하나라도 나오면 뼈 0, 아라시·시고로는 500, 모쿠는 베팅한 뼈+100을 얻습니다.",
        ["hifumi.prestige.trick"] = "발동할 때 시고로(4·5·6) 또는 대실패(1·2·3)를 골라, 이번 턴 히후미의 모든 친치로(반격 포함)를 그 결과로 고정합니다.\n강화 반격은 그대로 아라시입니다."
    };

    private static readonly Dictionary<string, string> DisplayNames =
        new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // 표시 이름은 SkillDefinition.SkillName(규칙서 이름)을 그대로 쓴다. 환형만 한 장짜리 고정 스킬이라 이름을 고정한다.
        ["yujin.preparation.hwanhyeong.attack"] = "환형"
    };

    public static string GetDisplayName(Skill skill)
    {
        if (skill == null) return "스킬";
        string id = skill.Definition?.SkillId;
        if (!string.IsNullOrEmpty(id) &&
            DisplayNames.TryGetValue(id, out string label))
            return label;

        string name = skill.SkillName;
        if (string.IsNullOrWhiteSpace(name))
            name = skill.Definition?.SkillName;

        if (string.IsNullOrWhiteSpace(name))
            return "이름 없는 스킬";

        name = name.Trim();
        foreach (string suffix in new[]{
            "(일반공격)", "(결투)", "(도사림)", "(위세)"})
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal))
                return name.Substring(0, name.Length - suffix.Length).TrimEnd();
        }
        return name;
    }

    public static bool HasUnconfirmedDetails(Skill skill)
    {
        string raw = skill?.Definition?.Description ?? string.Empty;
        return raw.Contains("PENDING_CANONICAL") ||
               raw.Contains("(미정)") ||
               raw.Contains("미정이라");
    }

    public static string GetOverview(Skill skill)
    {
        if (skill == null) return "스킬을 선택하세요.";
        SkillDefinition definition = skill.Definition;
        string id = definition?.SkillId ?? string.Empty;
        string raw = definition?.Description ?? string.Empty;

        if (Overview.TryGetValue(id, out string defined))
        {
            // An older provisional card shares the same SkillId with a
            // confirmed runtime definition. Its pending note wins on scope:
            // never show an unconfirmed explosion coefficient as fixed.
            if (id == "olaf.duel.standard" &&
                HasUnconfirmedDetails(skill))
                return "교환 승리 시 출혈을 부여하고 패배 시 광기를 얻습니다.\n출혈 폭발의 피해 계수는 아직 확정되지 않았습니다.";
            return defined;
        }

        if (!LooksLikeTechnicalNote(raw))
            return raw.Trim();

        List<string> effects = ExtractAppliedEffects(definition);
        if (effects.Count > 0)
            return "현재 적용되는 효과:\n• " +
                   string.Join("\n• ", effects.Take(4));

        return "전투 계획에 따라 사용하는 " +
               BattleSkillUiText.GetActionTypeName(skill.ActionType) +
               " 스킬입니다.\n추가 효과의 상세 설명은 아직 정리되지 않았습니다.";
    }

    private static bool LooksLikeTechnicalNote(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return true;
        foreach (string flag in new[]{
            "[CANONICAL_", "[TEMP_", "[PENDING_", "[0917_",
            "[0922_", "Phase D", "proxy", "metadata synced",
            "runtime hook", "TEMP rider"})
            if (raw.IndexOf(flag, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        return false;
    }

    private static List<string> ExtractAppliedEffects(SkillDefinition definition)
    {
        var list = new List<string>();
        if (definition == null) return list;
        foreach (SkillEffectEntry entry in definition.EnumerateEffectEntries())
        {
            if (entry?.Definition == null) continue;
            string label = DescribeEffect(entry);
            if (string.IsNullOrWhiteSpace(label) || list.Contains(label))
                continue;
            list.Add(label);
        }
        return list;
    }

    private static string DescribeEffect(SkillEffectEntry entry)
    {
        SkillEffectDefinition effect = entry.Definition;
        if (effect is TempBalanceSkillProxyEffectDefinition proxy)
        {
            int amount = entry.Overrides?.ResolveAmount(proxy.BaseAmount) ??
                         proxy.BaseAmount;
            switch (proxy.Operation)
            {
                case ProvisionalBalanceSkillProxyOperation.GainBlock:
                    return "자신에게 방어도 " + amount + " 부여";
                case ProvisionalBalanceSkillProxyOperation.GainEnergy:
                    return "빛 " + amount + " 회복";
                case ProvisionalBalanceSkillProxyOperation.GainPrestige:
                    return "위세 " + amount + " 획득";
                case ProvisionalBalanceSkillProxyOperation.OlafMadness:
                    return "광기 " + amount + " 획득";
                case ProvisionalBalanceSkillProxyOperation.TargetBleeding:
                    return "대상 부위에 출혈 " + amount + " 부여";
                case ProvisionalBalanceSkillProxyOperation.YujinSense:
                    return "살수의 감 " + amount + " 획득";
                case ProvisionalBalanceSkillProxyOperation.YujinMark:
                    return "대상에게 표식 " + amount + " 부여";
                case ProvisionalBalanceSkillProxyOperation.YujinMarkTrap:
                    return "대상 표식에 함정 효과 적용";
                case ProvisionalBalanceSkillProxyOperation.YujinMarkDeadline:
                    return "표식에 발동 기한 설정";
                case ProvisionalBalanceSkillProxyOperation.TurnClashPowerBonus:
                    return "이번 턴 합 위력 " + amount + " 증가";
            }
        }
        if (effect is YujinRiderEffectDefinition yujin)
        {
            switch (yujin.Operation)
            {
                case YujinRiderOperation.LedgerCleanup:
                    return "대상 표식 20을 소비해 빛 1 회복";
                case YujinRiderOperation.StepBackBlock:
                    return "방어도 10 획득";
                case YujinRiderOperation.AimCriticalRider:
                    return "치명타 시 현재 무기에 따른 추가 효과";
                case YujinRiderOperation.ConfirmKillMomentum:
                    return null; // Old operation is disabled in runtime.
                case YujinRiderOperation.FamiliarHand:
                    return "이번 턴 무기를 교체했다면 살수의 감 1 획득";
                case YujinRiderOperation.AceInTheHole:
                    return "살수의 감을 소비해 다음 코인을 확정 앞면으로 변경";
                case YujinRiderOperation.Wanted:
                    return "모든 적에게 무기별 약화 효과 예약";
                case YujinRiderOperation.DesignateCurrent:
                    return "대상에게 지정 2를 3턴 부여";
                case YujinRiderOperation.IntoShadowsBlock:
                    return "방어도 15 획득";
                case YujinRiderOperation.GainSense:
                    return "살수의 감 " + Math.Max(1,yujin.Amount) + " 획득";
                case YujinRiderOperation.CutThroatMark:
                    return "대상 부위에 표식 20 부여";
                case YujinRiderOperation.SpreadRumorMark:
                    return "모든 적에게 표식 8 부여";
                case YujinRiderOperation.ProbeWeakness:
                    return "대상에게 무기별 약화 효과 예약";
                case YujinRiderOperation.Trap:
                    return "대상 표식에 함정 20 설정";
                case YujinRiderOperation.Deadline:
                    return "대상 표식에 발동 기한 설정";
                case YujinRiderOperation.DesignateAll:
                    return "모든 적에게 지정 2를 3턴 부여";
                case YujinRiderOperation.Period:
                    return "표식을 이용해 추가 효과 발동";
                case YujinRiderOperation.HoldBreath:
                    return "표식 10을 소비해 방어도 20 획득";
                case YujinRiderOperation.Sharpen:
                    return "표식 10을 소비해 다음 턴 신속 1 획득";
            }
        }
        if (effect is OlafMadnessEffectDefinition olaf)
        {
            string statusName = BattleKeywordGlossary.GetStatusEffectDisplayName(
                olaf.StatusId);
            switch (olaf.Operation)
            {
                case OlafMadnessOperation.RandomTargetDebuffNextTurn:
                    return "교환 승리 시 다음 턴 무작위 약화 효과 예약";
                case OlafMadnessOperation.TargetStatusNextTurn:
                    return "다음 턴 대상에게 " + statusName +
                           " " + olaf.Amount + " 부여";
                case OlafMadnessOperation.OwnerStatusNextTurn:
                    return "다음 턴 자신에게 " + statusName +
                           " " + olaf.Amount + " 부여";
                case OlafMadnessOperation.OwnerStatusImmediate:
                    return "자신에게 " + statusName + " " + olaf.Amount + " 부여";
                case OlafMadnessOperation.TargetBleeding:
                    return "대상에게 출혈 " + olaf.Amount + " 부여";
                case OlafMadnessOperation.OwnerBleeding:
                    return "자신에게 출혈 " + olaf.Amount + " 부여";
                case OlafMadnessOperation.OwnerBlock:
                    return "방어도 " + olaf.Amount + " 획득";
                case OlafMadnessOperation.ClearTargetBlock:
                    return "대상의 방어도 제거";
                case OlafMadnessOperation.BloodPriceStrengthByOwnerBleeding:
                    return "자신의 출혈에 따라 힘 획득";
                case OlafMadnessOperation.ConsumeTargetBleedingForEnergy:
                    return "대상 출혈을 소비해 빛 회복";
                case OlafMadnessOperation.PrepareBloodOathDuel:
                case OlafMadnessOperation.ResolveBloodOathDuelWin:
                    return "출혈 구간에 따른 결투 추가 효과";
                case OlafMadnessOperation.AddMadness:
                    return "광기 " + olaf.Amount + " 획득";
                case OlafMadnessOperation.StrengthByTargetBleedingBandNextTurn:
                    return "대상 출혈 구간에 따라 다음 턴 힘 획득";
                case OlafMadnessOperation.TargetStatusNextTurnIfBleedingAtLeast:
                    return "출혈 조건을 만족하면 다음 턴 " + statusName + " 부여";
            }
        }
        if (effect is AddBodyPartStatusEffect add)
            return BattleKeywordGlossary.GetStatusEffectDisplayName(
                add.StatusEffectId) + " 부여";
        if (effect is GainPrestigeEffect)
            return "위세 획득";
        if (effect is GainCustomResourceEffect gain)
            return "전용 자원 " + (gain.ResourceKey??"") + " 획득";
        return null;
    }

    public static bool IsTechnicalLeak(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        return Regex.IsMatch(text,
            @"\[PENDING_CANONICAL\]|\[CANONICAL_\w+\]|\[TEMP_BALANCE|Phase\s*[A-Z]\s*(?:rider|proxy)|SkillEffectDefinition|(?:\bLegacy|\bTODO\b)|metadata synced",
            RegexOptions.IgnoreCase);
    }
}