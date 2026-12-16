using System;
using System.Collections.Generic;
using UnityEngine;

// 규칙서 16장 아이템 160종(공용 100 · 직업 20 × 3) — 이름 · 티어 · 효과 문장은 기획 노트 「아이템 · 경제」 표 그대로(12-16 옮김).
// 효과 값 N은 규칙서 (미정) — 묶음을 구현할 때 사용자에게 물어 RunItemEffects에 넣는다.
// 매대 · 보상 · 합성 풀에는 효과가 구현된 아이템만 나온다(12-16 사용자).
public sealed class CanonicalRunItem
{
    public readonly string Id;
    public readonly string Number;      // 기획 노트 번호(직업 각인은 「—」)
    public readonly string Name;
    public readonly RunItemTier Tier;
    public readonly string CharacterKey; // 공용은 빈 문자열
    public readonly string Description;

    public CanonicalRunItem(string id, string number, string name, RunItemTier tier, string characterKey, string description)
    {
        Id = id; Number = number; Name = name; Tier = tier; CharacterKey = characterKey; Description = description;
    }
}

public static class CanonicalRunItemCatalog
{
    public const int CommonCount = 100;
    public const int ClassCountPerCharacter = 20;

    private static Dictionary<string, CanonicalRunItem> byId;

    public static IReadOnlyList<CanonicalRunItem> All => Entries;

    public static bool TryGet(string id, out CanonicalRunItem item)
    {
        if (byId == null)
        {
            byId = new Dictionary<string, CanonicalRunItem>(StringComparer.Ordinal);
            foreach (CanonicalRunItem entry in Entries)
                byId.Add(entry.Id, entry);
        }
        item = null;
        return !string.IsNullOrEmpty(id) && byId.TryGetValue(id, out item);
    }

    /// <summary>런에서 쓸 RunItemDefinition 인스턴스를 만든다(에셋 아님 — 호출자가 Destroy).</summary>
    public static RunItemDefinition CreateDefinition(CanonicalRunItem entry)
    {
        RunItemDefinition definition = ScriptableObject.CreateInstance<RunItemDefinition>();
        definition.name = entry.Id;
        definition.hideFlags = HideFlags.DontSave;
        definition.ItemId = entry.Id;
        definition.DisplayName = entry.Name;
        definition.Tier = entry.Tier;
        definition.CharacterKey = entry.CharacterKey;
        definition.Description = entry.Description;
        return definition;
    }

    /// <summary>런 카탈로그 — implementedOnly면 효과가 구현된 아이템만(매대 · 보상 · 합성 풀).</summary>
    public static RunItemCatalog CreateRuntimeCatalog(bool implementedOnly, List<RunItemDefinition> createdDefinitions)
    {
        RunItemCatalog catalog = ScriptableObject.CreateInstance<RunItemCatalog>();
        catalog.name = "CanonicalRunItemCatalog";
        catalog.hideFlags = HideFlags.DontSave;
        foreach (CanonicalRunItem entry in Entries)
        {
            if (implementedOnly && !RunItemEffects.IsImplemented(entry.Id))
                continue;
            RunItemDefinition definition = CreateDefinition(entry);
            catalog.Items.Add(definition);
            createdDefinitions?.Add(definition);
        }
        return catalog;
    }

    private static readonly CanonicalRunItem[] Entries =
    {
        new("item.olaf.03", "3", "터지는 피", RunItemTier.Class, "Olaf", "출혈 폭발 스택당 5 → 7"),
        new("item.olaf.04", "4", "흐트러진 상처", RunItemTier.Class, "Olaf", "출혈 도트가 같은 양만큼 흐트러짐도 깎는다"),
        new("item.olaf.05", "5", "피 냄새", RunItemTier.Class, "Olaf", "출혈 5 이상 부위를 노리는 굴림 위력 +1"),
        new("item.olaf.06", "6", "번지는 피", RunItemTier.Class, "Olaf", "적 부위가 파괴되면 그 부위 출혈의 절반(버림)이 무작위 다른 부위로"),
        new("item.olaf.08", "8", "피의 값어치", RunItemTier.Class, "Olaf", "적중 출혈을 포기하는 대신 결투 대 결투 승리 시 광기 +1"),
        new("item.olaf.09", "9", "깊은 잔", RunItemTier.Class, "Olaf", "광기 상한 8 → 12(만개도 12로 늦어진다)"),
        new("item.olaf.11", "11", "광기 방출", RunItemTier.Class, "Olaf", "광기 소비 효과가 성공할 때마다 빛 +1"),
        new("item.olaf.12", "12", "차가운 광기", RunItemTier.Class, "Olaf", "광기의 위력 증가 · 받는 피해 증가가 둘 다 없어진다(만개 · 소비 카드용 자원으로만)"),
        new("item.olaf.13", "13", "만개하는 재생", RunItemTier.Class, "Olaf", "전투당 1회, 처음 만개에 닿으면 체력 회복 N"),
        new("item.olaf.14", "14", "피를 마시다", RunItemTier.Class, "Olaf", "자기 출혈 도트를 받을 때 광기 +1(턴당 1)"),
        new("item.olaf.27", "27", "마른 상처", RunItemTier.Class, "Olaf", "자기 출혈은 피해를 주지 않는다 — 스택 · 턴 종료 −1 감쇠 · 도트 처리는 그대로(피해만 0), 소비 카드 자원으로 그대로 쓴다"),
        new("item.olaf.16", "16", "상처 입은 짐승", RunItemTier.Class, "Olaf", "자기 약화 부위 1개당 모든 굴림 위력 +1(블로토 자가 약화 포함 — 디버프가 대가)"),
        new("item.olaf.17", "17", "마지막 전사", RunItemTier.Class, "Olaf", "살아 있는 부위가 1개가 되는 순간(전투당 1회) → 다음 턴부터 3턴 광란: 남은 슬롯 턴당 2회 행동(빛 정상) · 광기 8 고정 · 적중 출혈 +1. 광란 중 적을 처치하면 파괴 부위 2곳이 약화(체력 1)로 돌아오고 광란 종료 · 전투 승리 시 사망 없음. 3턴이 다 지나면 사망. 기존 사망 조건은 그대로"),
        new("item.olaf.18", "18", "피의 제물", RunItemTier.Class, "Olaf", "블로토의 공포가 모든 적에게 걸린다"),
        new("item.olaf.19", "19", "사냥꾼의 눈", RunItemTier.Class, "Olaf", "적 부위를 약화할 때 받는 빛 +1에 +1"),
        new("item.olaf.20", "20", "처형자", RunItemTier.Class, "Olaf", "파괴형 결투로 부위를 파괴하면 그 부위 남은 출혈만큼 전체 체력 추가 피해(6과 함께면 추가 피해 → 절반 이동 순)"),
        new("item.olaf.21", "21", "룬 각인", RunItemTier.Class, "Olaf", "형1 룬 새기기 출혈 +2"),
        new("item.olaf.26", "26", "끓는 피", RunItemTier.Class, "Olaf", "형2 베르세르크 광기 +2 → +4"),
        new("item.olaf.23", "23", "발할라", RunItemTier.Class, "Olaf", "라그나로크가 끝난 다음 턴 체력 회복 N"),
        new("item.olaf.25", "25", "무거운 주사위", RunItemTier.Class, "Olaf", "모든 굴림 위력 최솟값 +1(최댓값 그대로, 최솟값이 최댓값을 넘지 않음)"),
        new("item.yujin.01", "1", "낙점의 손", RunItemTier.Class, "Yujin", "발화 문턱 44 → 40"),
        new("item.yujin.02", "2", "두 번째 표적", RunItemTier.Class, "Yujin", "발화하면 그 부위 표식의 1/4(버림)을 같은 적의 다른 부위로. 덫 · 발화 연계 허용 — 세면 전투당 횟수 제한"),
        new("item.yujin.03", "3", "표식 읽기", RunItemTier.Class, "Yujin", "표식 22 이상 부위를 노리는 굴림 앞면 확률 백우 +10 · 적설 +10 · 낙일 +5%p"),
        new("item.yujin.04", "4", "(가칭 없음 #4)", RunItemTier.Class, "Yujin", "체력 50% 이하 부위를 노리는 굴림 앞면 확률 +10 / +10 / +5%p(3과 같은 부위면 합산 — 세면 큰 쪽만)"),
        new("item.yujin.05", "5", "뒷면의 무게", RunItemTier.Class, "Yujin", "뒷면 값 2 → 4(뒷면 판정 13 → 15)"),
        new("item.yujin.06", "6", "운명을 거스르다", RunItemTier.Class, "Yujin", "적 슬롯마다, 그 슬롯과 처음 합하는 내 스킬은 전투 시작시 모든 굴림을 앞면(크리)으로 취급(감 소비 없음 · 확정 크리 ≠ 자동 승리 — 믿는 구석 문법)"),
        new("item.yujin.07", "7", "칼끝을 세우다", RunItemTier.Class, "Yujin", "크리값 백우 +2 · 적설 +3 · 낙일 +15(스킬당 평균 이득 3으로 맞춤)"),
        new("item.yujin.08", "8", "노련함", RunItemTier.Class, "Yujin", "유비무환 매 턴 감 +1 → +2"),
        new("item.yujin.09", "9", "확인 사살", RunItemTier.Class, "Yujin", "처치 · 부위 파괴마다 감 +3"),
        new("item.yujin.13", "13", "교체의 리듬", RunItemTier.Class, "Yujin", "환형할 때마다 감 +2(전투당 3회)"),
        new("item.yujin.14", "14", "한 우물", RunItemTier.Class, "Yujin", "무기를 안 바꾼 턴 수만큼 위력 +1(최대 +3), 환형하면 0 · 전투가 끝나면 리셋"),
        new("item.yujin.15", "15", "그림자 밟기", RunItemTier.Class, "Yujin", "은신 인스턴스가 1행동 더 간다"),
        new("item.yujin.16", "16", "덫 장인", RunItemTier.Class, "Yujin", "폭발 덫 · 공명 덫 기본 지속 +1턴"),
        new("item.yujin.18", "18", "철갑탄(백우)", RunItemTier.Class, "Yujin", "적중 흐트러짐 피해 +N"),
        new("item.yujin.19", "19", "탄막(백우)", RunItemTier.Class, "Yujin", "백우 발화로 연 창이 열려 있는 동안 표식 부여량 +N"),
        new("item.yujin.21", "21", "납빛 곤(적설)", RunItemTier.Class, "Yujin", "적설이 거는 쇠약 · 속박 지속 +1턴"),
        new("item.yujin.24", "24", "베어 넘기다(낙일)", RunItemTier.Class, "Yujin", "낙일 교환 승리로 상대 남은 굴림을 삭제하면 삭제 1개당 그 부위 표식 +N"),
        new("item.yujin.engrave_baeku", "—", "백우 각인", RunItemTier.Class, "Yujin", "이 무기만 사용 가능 · 코인 3 → 4(굴림 +1)"),
        new("item.yujin.engrave_jeokseol", "—", "적설 각인", RunItemTier.Class, "Yujin", "이 무기만 사용 가능 · 발화 봉인 1 → 2턴"),
        new("item.yujin.engrave_nakil", "—", "낙일 각인", RunItemTier.Class, "Yujin", "이 무기만 사용 가능 · 앞면 확률 20% → 30%"),
        new("item.hifumi.02", "2", "가운데 눈", RunItemTier.Class, "Hifumi", "꽝 값 = 가장 작은 눈 → 가운데 눈(꽝 2~5, 평균 3.5 = 목 평균과 같음 — 「꽝 = 안정, 목 = 도박」)"),
        new("item.hifumi.05", "5", "벼랑 끝", RunItemTier.Class, "Hifumi", "체력 50% 이하에서 대실패는 자해 없이 뼈 D만 얻는다(구 5 액땜 + 19 벼랑 끝 통합)"),
        new("item.hifumi.06", "6", "피의 대가", RunItemTier.Class, "Hifumi", "대실패 자해량 D 60 → 90(뼈도 90)"),
        new("item.hifumi.27", "27", "핀조로", RunItemTier.Class, "Hifumi", "1·1·1 아라시는 +18에 더해 그 굴림 처형 권한"),
        new("item.hifumi.33", "33", "떨어진 패", RunItemTier.Class, "Hifumi", "시고로를 대실패로 판정"),
        new("item.hifumi.34", "34", "(가칭 없음 #34)", RunItemTier.Class, "Hifumi", "전투당 2회, 계획 단계에서 슬롯을 예약하면 그 스킬의 첫 굴림을 시고로로 확정. 위세 · 반격 굴림 제외"),
        new("item.hifumi.08", "8", "묵은 뼈", RunItemTier.Class, "Hifumi", "전투 시작 시 실제 뼈 100(대가 — 골단 본체 위력 첫 턴부터 16)"),
        new("item.hifumi.11", "11", "넘친 잔", RunItemTier.Class, "Hifumi", "뼈 상한 500 → 600. 구간은 최대 5 그대로(500 이상 = 5구간) · 만개 조건 500 그대로 — 넘친 100은 만개를 유지한 채 비용을 내는 여유분 · 도박수 / 올인이 태우는 양 · 가불 → 실제 뼈 전환 때 덜 버려짐. 구간 6은 만들지 않는다(골단 20 − 구간 × 4가 음수)"),
        new("item.hifumi.36", "36", "큰손", RunItemTier.Class, "Hifumi", "가불을 얻을 때마다 +N — 들어오는 한 번 한 번이 1회(「이긴 굴림마다」 카드는 굴림 하나 = 1회). 가불 카드가 없으면 0이라 N을 크게"),
        new("item.hifumi.38", "38", "떠넘기기", RunItemTier.Class, "Hifumi", "뼈 지불에 실패하면 그 대가를 자신 대신 상대에게(전투당 2회) — 평타② 속박 1 → 상대 속박 1 · 평타⑧ 이 슬롯 봉인 → 합한 적 슬롯 봉인 · 평타⑪ 최대 빛 −1 → 상대 최대 빛 −1 · 결투 K 침체 → 상대 침체 · 결투 E 비용 +1 → 대가만 무효"),
        new("item.hifumi.12", "12", "되갚을 몫", RunItemTier.Class, "Hifumi", "턴당 1회 — 그 턴 처음 터진 반격의 반격 굴림 +1"),
        new("item.hifumi.14", "14", "이 갈기", RunItemTier.Class, "Hifumi", "강화 반격 굴림에 파괴 권한(대실패를 강화하는 아이템)"),
        new("item.hifumi.41", "41", "앙갚음 장부", RunItemTier.Class, "Hifumi", "반격 굴림이 적중할 때마다 실제 뼈 +N(직접 지급, N (미정) 5~10)"),
        new("item.hifumi.42", "42", "되받아치기", RunItemTier.Class, "Hifumi", "얻을 때 스킬 1장을 골라 (반격) 태그를 영구히(런 끝까지, 스킬 강화와 같은 성격) — 대상 = 가진 스킬 전체(장착 무관) · 결투와 평타 모두 · 평타에 붙이면 평타 반격 규칙. 제외 = 이미 태그 있는 스킬 · 결투 I 몸에 새기다(승리 축이 태그를 지우는 설계) · 결투 E 판돈을 올리다(패배 대가를 반격이 상쇄). 장착에서 빼도 태그 유지"),
        new("item.hifumi.16", "16", "꽃이 지면", RunItemTier.Class, "Hifumi", "만개 반격 뒤 기세 바 +25 → +50 · 위세 게이지 +20"),
        new("item.hifumi.24", "24", "이른 꽃", RunItemTier.Class, "Hifumi", "만개 문턱 500 → 450"),
        new("item.hifumi.18", "18", "받아내기", RunItemTier.Class, "Hifumi", "피격 적립을 감소 전 피해로 계산한다(방어도 · 뎀감 · 보호 적용 전) — 방어형 히후미 빌드"),
        new("item.hifumi.25", "25", "시선 끌기", RunItemTier.Class, "Hifumi", "전투 시작 시 고른 부위에 도발 2 / 3턴(첫 턴 조준부터 적용)"),
        new("item.hifumi.20", "20", "밑천", RunItemTier.Class, "Hifumi", "올인이 굴리는 주사위가 4 · 5 · 6 눈만 나온다(꽝 · 대실패 없음)"),
        new("item.hifumi.21", "21", "손기술", RunItemTier.Class, "Hifumi", "속임수의 고정 결과(시고로 / 대실패)를 슬롯마다 고른다"),
        new("item.common.001", "1", "첫 수", RunItemTier.Tier1, "", "전투 시작 시 기세 바 +10"),
        new("item.common.002", "2", "이를 악물다", RunItemTier.Tier1, "", "짓눌림 구간에서 턴을 끝내면 다음 턴 보호 2 / 1턴"),
        new("item.common.003", "3", "버팀", RunItemTier.Tier1, "", "열세 · 짓눌림 구간에서 받는 바 푸시 −N"),
        new("item.common.081", "81", "발 디딤", RunItemTier.Tier1, "", "중립 구간에서 턴을 끝내면 고조 칸 2 → 4(우세 5보다 아래 — 같아지면 우세로 밀 이유가 줄어든다)"),
        new("item.common.011", "11", "무거운 손", RunItemTier.Tier1, "", "모든 타격 흐트러짐 피해 +N"),
        new("item.common.012", "12", "굳은 심지", RunItemTier.Tier1, "", "자신의 최대 흐트러짐 +20"),
        new("item.common.014", "14", "기선 제압", RunItemTier.Tier1, "", "전투 시작 시 모든 적 흐트러짐 −20"),
        new("item.common.019", "19", "숫돌", RunItemTier.Tier1, "", "얻을 때 타입 하나(절단 · 관통 · 타격)를 골라 그 타입 굴림 흐트러짐 피해 +N(19 · 20 · 21 통합) — 천명 = 그 무기를 들 때만(각인이면 상시) · 히후미 = 주력 트리 · 빌야르 = 굴림마다 섞여 희석"),
        new("item.common.025", "25", "전리", RunItemTier.Tier1, "", "적 부위를 파괴하면 체력 15 회복"),
        new("item.common.027", "27", "덧댄 갑옷", RunItemTier.Tier1, "", "얻을 때 자기 부위 하나(머리 · 팔 · 다리)를 골라 그 부위 최대 체력 +N"),
        new("item.common.026", "26", "응급 붕대", RunItemTier.Tier1, "", "전투 시작 시 체력 20 회복(대상 부위는 1.7 — 출처 없음 → 최저 생존 부위)"),
        new("item.common.037", "37", "재생의 부적", RunItemTier.Tier1, "", "전투 시작 시 재생 2 / 3턴"),
        new("item.common.049", "49", "처치의 함성", RunItemTier.Tier1, "", "적 처치 위세 충전 +5 → +10"),
        new("item.common.094", "94", "선제의 날", RunItemTier.Tier1, "", "전투 첫 턴 모든 굴림 위력 +1"),
        new("item.common.095", "95", "맞선 자리", RunItemTier.Tier1, "", "바가 중립 구간일 때 결투 위력 +1"),
        new("item.common.062", "62", "두꺼운 가죽", RunItemTier.Tier1, "", "최대 체력 +60"),
        new("item.common.063", "63", "숨 고르기", RunItemTier.Tier1, "", "전투 승리 시 체력 30 회복"),
        new("item.common.064", "64", "첫 방패", RunItemTier.Tier1, "", "전투 첫 턴 방어도 +12"),
        new("item.common.065", "65", "마지막 숨", RunItemTier.Tier1, "", "적을 처치하면 체력 10 회복"),
        new("item.common.110", "110", "여분의 손", RunItemTier.Tier1, "", "평타 칸 +1"),
        new("item.common.111", "111", "수선공", RunItemTier.Tier1, "", "정비 노드에서 부위 상태 회복(약화 · 파괴 해제) 1곳 → 2곳"),
        new("item.common.069", "69", "단골", RunItemTier.Tier1, "", "상점마다 첫 리롤 무료"),
        new("item.common.070", "70", "보상 확장(가칭)", RunItemTier.Tier1, "", "전투 보상 스킬 3택 1 → 4택 1(라인 무작위 1장 추가) — 11-28 교체(구 「정비공」 정비 비용 −25 · 정비 무료로 죽음)"),
        new("item.common.071", "71", "전리품 주머니", RunItemTier.Tier1, "", "일반전투 골드 +25"),
        new("item.common.099", "99", "현상금", RunItemTier.Tier1, "", "엘리트 · 보스를 잡으면 골드 +50"),
        new("item.common.101", "101", "고물상", RunItemTier.Tier1, "", "판매가 33% → 40%(평균 약 233 < 골드 노드 250)"),
        new("item.common.108", "108", "다시 보기", RunItemTier.Tier1, "", "보스의 직업 아이템 3종 선택지를 다시 뽑는다(보스마다 1회) — 구 증강 층 존속과 무관하게 바꿈"),
        new("item.common.150", "150", "고른 바닥", RunItemTier.Tier1, "", "얻을 때 유형 하나를 골라 그 유형 굴림의 최솟값 +1"),
        new("item.common.152", "152", "깊은 상처", RunItemTier.Tier1, "", "적 부위를 약화하면 그 적 흐트러짐 −N(3티어 31 파괴 −120의 작은 판)"),
        new("item.common.153", "153", "노련한 손", RunItemTier.Tier1, "", "정비 노드에서 스킬 강화를 하면 체력 N 회복"),
        new("item.common.013", "13", "고른 숨", RunItemTier.Tier1, "", "턴 종료 시 흐트러짐 N 회복"),
        new("item.common.087", "87", "첫 피", RunItemTier.Tier1, "", "전투에서 처음 적 부위를 약화하면 체력 15 회복"),
        new("item.common.158", "158", "첫 맞대결", RunItemTier.Tier1, "", "전투에서 처음으로 결투 대 결투 교환을 이기면 바 +N(전투당 1회)"),
        new("item.common.005", "5", "몰아치기", RunItemTier.Tier2, "", "결투 대 결투 교환 승리 푸시 +5"),
        new("item.common.006", "6", "기세의 값", RunItemTier.Tier2, "", "짓누름으로 턴을 끝낼 때마다 방어도 +20"),
        new("item.common.007", "7", "뒤집힌 판", RunItemTier.Tier2, "", "바가 음수에서 양수로 넘어간 턴 고조 +5(우세 한 턴치)"),
        new("item.common.016", "16", "다시 선 자세", RunItemTier.Tier2, "", "내 창이 닫힐 때 방어도 +50"),
        new("item.common.089", "89", "깨진 틈", RunItemTier.Tier2, "", "적 흐트러짐을 0으로 만들면 그 적에게 균열 N / 다음 턴까지(창 기간과 겹침)"),
        new("item.common.082", "82", "맞바꾸기", RunItemTier.Tier2, "", "자기 부위가 약화될 때마다 보호 4 / 2턴"),
        new("item.common.090", "90", "부위 사냥", RunItemTier.Tier2, "", "적 부위를 약화하면 그 적에게 다음 턴 쇠약 1"),
        new("item.common.050", "50", "전사의 함성", RunItemTier.Tier2, "", "위세를 발동하면 전투 끝까지 모든 굴림 위력 +1(빌야르에서 이관)"),
        new("item.common.051", "51", "여운", RunItemTier.Tier2, "", "위세 발동 시 보호 4 / 3턴"),
        new("item.common.056", "56", "가벼운 발", RunItemTier.Tier2, "", "모든 슬롯 속도 최솟값 +1"),
        new("item.common.057", "57", "빈틈 노리기", RunItemTier.Tier2, "", "일방타격 위력 +1"),
        new("item.common.096", "96", "발악의 칼날", RunItemTier.Tier2, "", "발악 상태인 턴(짓눌림으로 끝낸 다음 턴) 모든 굴림 위력 +2(반격 굴림 포함)"),
        new("item.common.066", "66", "위기의 방패", RunItemTier.Tier2, "", "체력이 30% 이하로 처음 떨어질 때 방어도 +30 · 체력 30 회복(전투당 1회)"),
        new("item.common.067", "67", "아픔의 대가", RunItemTier.Tier2, "", "한 턴에 체력 N 이상 잃으면 다음 턴 보호 N"),
        new("item.common.078", "78", "네 번째 결투", RunItemTier.Tier2, "", "결투 칸 +1(3 · 4 · 3 · 1)"),
        new("item.common.048", "48", "다섯 번째 손", RunItemTier.Tier2, "", "도사림 칸 +1"),
        new("item.common.073", "73", "연습 상대", RunItemTier.Tier2, "", "전투 보상 스킬 3택 1의 카드가 각각 15%(임시) 확률로 + 단계로 나온다 — 11-28 교체(구 강화 비용 −25% · 골드 강화 폐지로 죽음)"),
        new("item.common.085", "85", "상인의 덤", RunItemTier.Tier2, "", "상점에서 아이템을 사면 골드 50 돌려받음"),
        new("item.common.103", "103", "이자", RunItemTier.Tier2, "", "상점에 들어갈 때 보유 골드의 10%를 더 받음(최대 50)"),
        new("item.common.104", "104", "매대 확장", RunItemTier.Tier2, "", "상점 매대 +1칸"),
        new("item.common.106", "106", "주운 물건", RunItemTier.Tier2, "", "일반전투에서 이기면 N% 확률로 1티어 아이템"),
        new("item.common.149", "149", "첫 결", RunItemTier.Tier2, "", "얻을 때 유형 하나를 골라 전투 첫 턴 그 유형 굴림 위력 +2(1티어로는 세서 2티어로)"),
        new("item.common.140", "140", "저항 뚫기", RunItemTier.Tier2, "", "저항 타입으로 때리는 굴림마다 위력 +1(합 첫 굴림부터 · 판정값에도 들어감 · 피해에는 그 뒤 ×0.5) — 저항 사다리 2 140 → 3 22 → 4 24"),
        new("item.common.143", "143", "손에 익은 결", RunItemTier.Tier2, "", "같은 유형 굴림이 이번 전투에서 5번 적중할 때마다 그 유형 위력 +1(최대 +2) — 잡몹전 +1 · 보스전 +2"),
        new("item.common.092", "92", "결투의 맛", RunItemTier.Tier2, "", "결투 대 결투 합에서 이길 때마다 다음 턴 신속 1 / 1턴(합마다 따로 쌓인다 — 두 합을 이기면 다음 턴 신속 2)"),
        new("item.common.091", "91", "역습", RunItemTier.Tier2, "", "자기 부위가 약화되면 다음 턴 모든 굴림 위력 +2(82 맞바꾸기 = 같은 사건의 방어판)"),
        new("item.common.171", "171", "첫 수의 무게", RunItemTier.Tier2, "", "매 턴 해결 단계에서 가장 먼저 처리되는 내 공격 슬롯의 모든 굴림 위력 +1"),
        new("item.common.009", "9", "달아오른 피", RunItemTier.Tier3, "", "턴 종료 시 모든 구간에서 고조 +2(열세 · 짓눌림도)"),
        new("item.common.010", "10", "마지막 발악", RunItemTier.Tier3, "", "발악 상태로 결투에 이기면 바 +40 → +80"),
        new("item.common.015", "15", "틈새 공략", RunItemTier.Tier3, "", "창이 열린 적을 노리는 굴림 위력 +2"),
        new("item.common.022", "22", "돌아가는 길", RunItemTier.Tier3, "", "체력 저항 타입으로 때리면 흐트러짐 피해 +N(6.2 「우회로 — 창을 열고 때린다」를 아이템으로 · 저항이 있는 2 · 3스테이지에서 강해진다 · 24 결을 거스르다는 불리를 지우고 22는 불리를 창으로 바꾼다)"),
        new("item.common.088", "88", "열광의 숨결", RunItemTier.Tier3, "", "열광 레벨업 시 흐트러짐 전부 회복 — 내 창이 열려 있으면 바로 닫는다(위기 탈출, 9 · 81과 한 빌드)"),
        new("item.common.028", "28", "약점 간파", RunItemTier.Tier3, "", "약화된 적 부위를 노리는 굴림 위력 +2"),
        new("item.common.031", "31", "부서진 것의 무게", RunItemTier.Tier3, "", "적 부위를 파괴하면 그 적 흐트러짐 −120(엘리트 240의 절반 · 보스 360의 1/3)"),
        new("item.common.097", "97", "피 맛", RunItemTier.Tier3, "", "적을 처치하거나 적 부위를 약화 · 파괴할 때마다 그 전투 끝까지 위력 +1(최대 +3)"),
        new("item.common.039", "39", "정화의 부적", RunItemTier.Tier3, "", "매 턴 시작, 예약된 디버프가 부여될 때 그중 무작위 1종을 지운다 — 1층 적 디버프가 전부 「다음 턴 1턴」이라 사실상 매 턴 하나 무효"),
        new("item.common.040", "40", "깊은 독", RunItemTier.Tier3, "", "내가 적에게 거는 디버프 수치 +1"),
        new("item.common.041", "41", "끈질긴 축복", RunItemTier.Tier3, "", "자신의 긍정 효과 지속 +1턴"),
        new("item.common.042", "42", "되갚는 저주", RunItemTier.Tier3, "", "내게 디버프가 걸릴 때마다 건 적에게도 같은 것(횟수 제한 없음)"),
        new("item.common.045", "45", "남은 빛의 쓸모", RunItemTier.Tier3, "", "턴 종료 시 남은 빛 1당 방어도 +N"),
        new("item.common.100", "100", "흥정", RunItemTier.Tier3, "", "상점 아이템 가격 −10%"),
        new("item.common.109", "109", "사냥 기록", RunItemTier.Tier3, "", "엘리트 · 보스를 잡은 수 6회마다 4티어 이상 아이템 3종 중 택 1(런당 1~2회)"),
        new("item.common.076", "76", "엘리트 사냥꾼", RunItemTier.Tier3, "", "엘리트 보상이 무작위 1개 → 3중 1"),
        new("item.common.139", "139", "결의 주문", RunItemTier.Tier3, "", "턴 시작 시 절단 · 관통 · 타격 중 무작위 하나를 「이번 턴의 결」로 보여 준다(다음 턴 결은 미리 공개하지 않음). 계획 단계 4번 배치를 마친 순간 그 턴 배치한 평타 · 결투 굴림 중 그 유형이 절반 이상(동률 포함)이면 충족 → 연속 +1. 연속만큼 모든 굴림 위력 +1(최대 +3). 실패 한 번은 연속 유지(증가 없음) · 2턴 연속 실패하면 0으로 초기화. 해결 단계에서 굴림이 줄어도 판정은 그대로"),
        new("item.common.145", "145", "처음 내는 패", RunItemTier.Tier3, "", "이번 전투에서 처음 내는 카드는 그 카드의 모든 굴림 위력 +2(카드마다 따로 판정) — 초반형"),
        new("item.common.146", "146", "한 바퀴", RunItemTier.Tier3, "", "장착한 평타 · 결투 · 도사림 전부(9장, 위세 제외)를 한 번씩 낸 순간 그 전투 끝까지 모든 굴림 위력 +1(바퀴마다 누적, 최대 +3) · 바퀴를 다시 센다 — 후반형. 한 바퀴 최소 3턴(4 + 4 + 1), 보통 4~5턴 · 칸 아이템을 들면 길어진다"),
        new("item.common.166", "166", "바닥 다지기", RunItemTier.Tier3, "", "약화된 적 부위를 노리는 굴림의 최솟값 +2(28 약점 간파의 바닥판)"),
        new("item.common.018", "18", "벌어진 틈", RunItemTier.Tier4, "", "적의 창이 1턴 더 열려 있다"),
        new("item.common.024", "24", "결을 거스르다", RunItemTier.Tier4, "", "저항 타입으로 때려도 중립으로 계산"),
        new("item.common.023", "23", "맞춤 갑주", RunItemTier.Tier4, "", "얻을 때 타입 하나를 골라 그 타입에 자신의 체력 내성 저항(×0.5)"),
        new("item.common.032", "32", "버팀목", RunItemTier.Tier4, "", "자기 부위가 파괴될 때 전투당 1회 체력 1로 약화 상태에 남는다"),
        new("item.common.093", "93", "한계선", RunItemTier.Tier4, "", "한 턴에 체력 피해를 최대 체력의 25% 이상 받으면 그 턴 남은 체력 피해를 받지 않는다 — 합 처리 중 피해만(턴 종료 정산 제외) · 막힌 피해에는 약화 · 파괴 · 처형 없음 · 히후미는 막힌 만큼 피격 적립도 없다"),
        new("item.common.115", "115", "두 번째 숨", RunItemTier.Tier4, "", "전투당 1회, 내 흐트러짐이 0이 될 때 창이 열리지 않는다(게이지는 0)"),
        new("item.common.119", "119", "끝나지 않는 열광", RunItemTier.Tier4, "", "열광 3 이후에도 고조가 쌓여 10칸마다 빛 최대치 +1 · 빛 전량 회복(감정 증강 없음) — 전투당 최대 2회"),
        new("item.common.121", "121", "파괴의 손", RunItemTier.Tier4, "", "결투 굴림에 파괴 권한(약화된 부위를 끊는다)"),
        new("item.common.129", "129", "넓어진 그릇", RunItemTier.Tier4, "", "빛 최대치 +1 · 턴 시작 빛 회복 1 → 2 · 대가 최대 체력 −N(시작 가안 −15%)(7장 「빛 무비용 금지」의 취지 — 빛 수입 두 배라 대가를 붙임)"),
        new("item.common.133", "133", "물러서지 않음", RunItemTier.Tier4, "", "판정값이 동률이면 다시 굴리지 않고 내가 이긴다(3.1)"),
        new("item.common.138", "138", "외길", RunItemTier.Tier4, "", "얻을 때 타격 유형 하나를 고른다 — 그 유형 굴림 위력 +2 · 다른 유형 굴림 위력 −1 · 천명 = 무기 단위(각인과 함께면 늘 +2 — 드문 조합의 보상으로 둔다, 사용자) · 빌야르 = 풀 타입 배정(6.5) 뒤에 값이 나온다"),
        new("item.common.164", "164", "VIP 카드", RunItemTier.Tier4, "", "상점 · 리롤 · 정비 · 스킬 강화 등 모든 골드 비용 절반"),
        new("item.common.168", "168", "두 번 치는 손", RunItemTier.Tier4, "", "빛 0 스킬이 합에서 한 번이라도 적중하면 합이 끝난 뒤 같은 대상에게 추가 일방타격 1회(스킬마다 한 번) — 위력은 마지막 굴림 칸으로 다시 굴림 · 추가 타격은 이 아이템 · 「승리시」를 다시 일으키지 않음(무기 기본 효과는 붙음) · 부위가 파괴됐으면 최저 생존 부위 · 판돈을 올리다는 비용 0인 동안만"),
        new("item.common.077", "77", "불사의 부적", RunItemTier.Tier5, "", "런당 1회, 사망하면 1스테이지 1층부터 다시 시작 — 아이템 · 증강 · 스킬(보유 카드 · 강화 · 몸에 새기다 성장)은 유지 · 골드 0 · 맵 새로 생성 · 체력 · 부위 상태 전부 회복 · 부적은 사라진다 · 직업 아이템은 「안 가진 것만」 그대로(보스를 다시 잡으면 새 직업 아이템)"),
        new("item.common.079", "79", "두 마음", RunItemTier.Tier5, "", "얻는 순간 감정을 하나 더 고른다 — 이후 열광 레벨업마다 두 감정에서 각각 하나씩 증강을 고른다(열광 3까지 3 → 6개)"),
        new("item.common.098", "98", "열광의 칼", RunItemTier.Tier5, "", "열광 레벨마다 모든 굴림 위력 +1(최대 +3)"),
        new("item.common.163", "163", "진귀한 것만", RunItemTier.Tier5, "", "이후 얻는 모든 아이템(엘리트 · 보스 · 상점 매대 · 아이템 효과 포함)을 4티어 · 5티어 · 직업에서만 뽑는다 — 확률 4티어 40 · 직업 40 · 5티어 20%. 그 풀을 다 가지면 그때는 일반 확률표(무작위)"),
        new("item.common.172", "172", "한 점 찌르기", RunItemTier.Tier5, "", "굴림이 1개인 스킬이 적중하면 같은 대상에게 추가 일방타격 1회 — 턴당 1회 · 추가 타격 규칙은 168과 같음. 천명 낙일(모든 스킬 1굴림)에게 가장 크다 — 턴당 1회로 다른 캐릭터(빌야르 단칼 · 틈을 파고들다 · 명예로운 전투 / 히후미 몸에 새기다 1단계)와의 차이를 줄임"),
        new("item.common.173", "173", "급소 간파", RunItemTier.Tier5, "", "적의 체력 내성을 한 단계씩 올린다 — 저항 → 중립 · 중립 → 약점 · 약점은 그대로(흐트러짐 내성은 그대로). 3스테이지 잡몹(중립 2 · 저항 1) → 약점 2 · 중립 1. 창이 열리면 원래대로 전부 ×2"),
        new("item.common.169", "169", "결투 게이트 해제", RunItemTier.Tier5, "", "결투의 효과가 평타 상대로도 발동한다(3.3 결투 대 결투 게이트 해제) — 적이 결투를 적게 내는 전투에서도 히후미 반격 · 만개 / 빌야르 출혈 · 광기 / 천명 표식 · 처형이 살아난다"),
    };
}
