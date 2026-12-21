using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 전투 외부 Run Flow를 검증하기 위한 개발자 전용 IMGUI Scene Harness.
/// 랜덤 노드 맵 생성이 목적이 아니라 모든 노드 타입의 진입/처리 계약을 손으로 반복 검증하는 것이 목적이다.
/// </summary>
public sealed class RunFlowTestHarness : MonoBehaviour
{
    private RunFlowTestSession session;
    private Vector2 mainScroll;
    private Vector2 logScroll;
    private Vector2 inventoryScroll;
    private Vector2 selfTestScroll;

    private readonly List<string> selfTestResults = new();
    private string lastAction = "Ready";
    private bool showAugmentShopPage;
    private int maintenancePartIndex;

    private GUIStyle titleStyle;
    private GUIStyle headerStyle;
    private GUIStyle bodyStyle;
    private GUIStyle smallStyle;
    private GUIStyle warningStyle;
    private GUIStyle passStyle;
    private GUIStyle boxStyle;
    private bool stylesReady;

    // R7-11: the live 60-source catalog has no approved item-effect values.
    // Show this next to each card, not only in the global debug summary.
    // Transient test-only items intentionally keep their mock presentation.
    private static string NativeItemPendingLabel(RunItemDefinition source)
    {
        if(source!=null &&
           NativeRunItemCatalog.TryResolve(source,out var graph)&&
           graph.State==NativeRunItemState.CanonicalEffectPending)
            return " [효과 미정 · 전투 보너스 없음]";
        return string.Empty;
    }

    private void Awake()
    {
        session = new RunFlowTestSession();
    }

    private void OnDestroy()
    {
        session?.Dispose();
        session = null;
    }

    private void OnGUI()
    {
        if (session == null)
            return;

        EnsureStyles();

        float width = Mathf.Max(960f, Screen.width - 24f);
        float height = Mathf.Max(640f, Screen.height - 24f);
        Rect area = new Rect(12f, 12f, width, height);

        GUILayout.BeginArea(area, GUIContent.none, boxStyle);
        DrawTopBar();
        GUILayout.Space(8f);

        mainScroll = GUILayout.BeginScrollView(mainScroll);
        switch (session.Phase)
        {
            case RunFlowTestPhase.CharacterSelect:
                DrawCharacterSelection();
                break;
            case RunFlowTestPhase.EmotionSelect:
                DrawEmotionSelection();
                break;
            case RunFlowTestPhase.NodeMap:
                DrawNodeMap();
                break;
            case RunFlowTestPhase.NodeDetail:
                DrawNodeDetail();
                break;
            case RunFlowTestPhase.RunComplete:
                DrawRunComplete();
                break;
        }
        GUILayout.EndScrollView();

        GUILayout.Space(8f);
        DrawLogPanel();
        GUILayout.EndArea();
    }

    private void DrawTopBar()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("PROJECT ABYSS · RUN FLOW INTEGRATION TEST", titleStyle, GUILayout.ExpandWidth(true));
        if (GUILayout.Button("Reset Run", GUILayout.Width(110f), GUILayout.Height(28f)))
        {
            session.ResetAll();
            selfTestResults.Clear();
            lastAction = "Run reset";
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label($"Character: {DisplayOrDash(session.SelectedCharacterKey)}", bodyStyle, GUILayout.Width(190f));
        GUILayout.Label($"Emotion: {(session.SelectedEmotion.HasValue ? RunFlowTestSession.GetEmotionDisplayName(session.SelectedEmotion.Value) : "-")}", bodyStyle, GUILayout.Width(170f));
        GUILayout.Label($"Stage: {session.Progression.Stage}", bodyStyle, GUILayout.Width(100f));
        GUILayout.Label($"Gold: {session.Progression.Gold}", bodyStyle, GUILayout.Width(120f));
        GUILayout.Label($"HP: {session.Avatar.CurrentHp}/{session.Avatar.MaximumHp}", bodyStyle, GUILayout.Width(170f));
        GUILayout.Label($"Items: {session.Progression.Inventory.Owned.Count}", bodyStyle, GUILayout.Width(110f));
        GUILayout.Label($"Mock Skills: {session.MockSkillCount}", bodyStyle, GUILayout.Width(130f));
        GUILayout.EndHorizontal();

        GUILayout.Label($"Last Action: {lastAction}", smallStyle);
    }

    private void DrawCharacterSelection()
    {
        GUILayout.Label("1. 캐릭터 선택", headerStyle);
        GUILayout.Label("테스트 Run Context의 Character Key를 고릅니다. 실제 Character Prefab 로딩은 Phase D/E와 별개입니다.", bodyStyle);
        GUILayout.Space(12f);

        GUILayout.BeginHorizontal();
        DrawLargeSelectButton("OLAF", "빌야르", () => session.SelectCharacter("Olaf"));
        DrawLargeSelectButton("YUJIN", "천명", () => session.SelectCharacter("Yujin"));
        DrawLargeSelectButton("HIFUMI", "히후미", () => session.SelectCharacter("Hifumi"));
        GUILayout.EndHorizontal();
    }

    private void DrawEmotionSelection()
    {
        GUILayout.Label("2. 시작 감정 선택", headerStyle);
        GUILayout.Label("0916의 7감정 중 하나를 Run 시작 감정으로 고릅니다. 전투 중 Tier 증강 선택은 기존 EmotionAugment 시스템이 담당합니다.", bodyStyle);
        GUILayout.Space(10f);

        EmotionType[] emotions = (EmotionType[])Enum.GetValues(typeof(EmotionType));
        for (int i = 0; i < emotions.Length; i += 4)
        {
            GUILayout.BeginHorizontal();
            for (int j = 0; j < 4 && i + j < emotions.Length; j++)
            {
                EmotionType emotion = emotions[i + j];
                if (GUILayout.Button(
                        $"{RunFlowTestSession.GetEmotionDisplayName(emotion)}\n({emotion})",
                        GUILayout.Height(70f),
                        GUILayout.MinWidth(170f)))
                {
                    session.SelectEmotion(emotion);
                    lastAction = $"Emotion = {RunFlowTestSession.GetEmotionDisplayName(emotion)}";
                }
            }
            GUILayout.EndHorizontal();
        }
    }

    private bool showDirectEntry;
    private Vector2 mapScroll;

    private static string MapLabel(RunMapNodeType t) => t switch
    {
        RunMapNodeType.NormalBattle => "전투",
        RunMapNodeType.EliteBattle => "엘리트",
        RunMapNodeType.TurnLimitBattle => "턴제한",
        RunMapNodeType.Mystery => "?",
        RunMapNodeType.GoldShop => "골드상점",
        RunMapNodeType.HealthShop => "제련소",
        RunMapNodeType.BossShop => "보스 전 상점",
        _ => "보스"
    };

    // 11-24 — 생성된 스테이지 맵. 위가 보스. 지금 갈 수 있는 노드만 버튼이 눌린다
    private void DrawGeneratedMap()
    {
        RunMap map = session.Map;
        GUILayout.BeginVertical(GUI.skin.box);
        if (map == null)
        {
            GUILayout.Label("맵 없음", bodyStyle);
            if (GUILayout.Button("맵 생성", GUILayout.Height(32f))) session.GenerateStageMap();
            GUILayout.EndVertical();
            return;
        }
        GUILayout.Label($"Stage {map.Stage} 맵 · 시드 {map.Seed} · 보스 {(map.BossVariant == 0 ? "A" : "B")} · 현재 {(session.MapFloor < 0 ? "출발 전" : (session.MapFloor + 1) + "층")}", headerStyle);
        if (session.AwaitingBossShopChoice)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("골드 상점", GUILayout.Height(40f))) session.ChooseBossShop(true);
            if (GUILayout.Button("제련소", GUILayout.Height(40f))) session.ChooseBossShop(false);
            GUILayout.EndHorizontal();
        }
        var reachable = session.ReachableMapNodes;
        mapScroll = GUILayout.BeginScrollView(mapScroll, GUILayout.Height(Mathf.Min(520f, Screen.height * 0.55f)));
        for (int f = map.Floors.Count - 1; f >= 0; f--)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{f + 1}층", bodyStyle, GUILayout.Width(44f));
            foreach (RunMapNode node in map.Floors[f])
            {
                bool here = session.MapFloor == f && session.MapIndex == node.Index;
                bool can = reachable.Contains(node) && !session.AwaitingBossShopChoice;
                string arrows = node.Next.Count == 0 || f + 1 >= map.Floors.Count ? "" : " ↑" + string.Join(",", node.Next.Select(x => x + 1));
                GUI.enabled = can;
                if (GUILayout.Button((here ? "▶ " : "") + MapLabel(node.Type) + arrows, GUILayout.Height(30f), GUILayout.MinWidth(96f)))
                {
                    session.EnterMapNode(node);
                    lastAction = $"Map {f + 1}층 {MapLabel(node.Type)}";
                }
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
    }

    private void DrawNodeMap()
    {
        GUILayout.Label("3. Stage Map — 생성 맵 위에서 이동 (11-24)", headerStyle);
        DrawGeneratedMap();
        showDirectEntry = GUILayout.Toggle(showDirectEntry, " 디버그: 모든 노드 타입 직접 진입");
        if (!showDirectEntry)
        {
            GUILayout.Space(8f);
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            DrawRunStateDebug();
            DrawInventory();
            GUILayout.EndVertical();
            return;
        }
        GUILayout.Label("3b. Node Integration Map — 모든 타입 직접 진입", headerStyle);
        GUILayout.Label(
            "랜덤 맵 생성 검증이 아니라 노드 처리 계약 검증용입니다. 0916 정본이 우선이며, 구 XLSM 전용 요소는 Legacy/Test로 표시합니다.",
            bodyStyle);

        GUILayout.Space(8f);
        DrawStageControls();
        GUILayout.Space(8f);

        GUILayout.BeginHorizontal();
        GUILayout.BeginVertical(GUILayout.Width(Mathf.Max(560f, Screen.width * 0.61f)));
        DrawNodeGroup("BATTLE", new[]
        {
            RunFlowTestNodeType.NormalBattle,
            RunFlowTestNodeType.EliteBattle,
            RunFlowTestNodeType.TurnLimitBattle,
            RunFlowTestNodeType.BossBattle
        });
        DrawNodeGroup("ECONOMY / RECOVERY", new[]
        {
            RunFlowTestNodeType.GoldNode,
            RunFlowTestNodeType.GoldShop,
            RunFlowTestNodeType.HealthShop
        });
        DrawNodeGroup("CONTENT / ROUTER", new[]
        {
            RunFlowTestNodeType.Encounter,
            RunFlowTestNodeType.MysteryLegacyRouter
        });
        GUILayout.EndVertical();

        GUILayout.Space(10f);
        GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
        DrawRunStateDebug();
        DrawInventory();
        DrawSelfTest();
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
    }

    private void DrawStageControls()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Stage Test Controls", headerStyle);
        GUILayout.BeginHorizontal();
        for (int stage = 1; stage <= 3; stage++)
        {
            int captured = stage;
            string label = session.Progression.Stage == stage ? $"[Stage {stage}]" : $"Stage {stage}";
            if (GUILayout.Button(label, GUILayout.Height(32f)))
            {
                session.SetStage(captured);
                lastAction = $"Stage -> {captured}";
            }
        }
        GUILayout.Label($"n = {session.Economy.GetStageBaseGold(session.Progression.Stage)}", bodyStyle, GUILayout.Width(120f));
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();
    }

    private void DrawNodeGroup(string label, RunFlowTestNodeType[] nodes)
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label(label, headerStyle);
        for (int i = 0; i < nodes.Length; i += 2)
        {
            GUILayout.BeginHorizontal();
            for (int j = 0; j < 2 && i + j < nodes.Length; j++)
            {
                RunFlowTestNodeType node = nodes[i + j];
                if (GUILayout.Button(GetNodeButtonLabel(node), GUILayout.Height(64f), GUILayout.MinWidth(260f)))
                {
                    session.EnterNode(node);
                    lastAction = $"Enter {RunFlowTestSession.GetNodeDisplayName(node)}";
                }
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();
    }

    private void DrawNodeDetail()
    {
        if (!session.ActiveNode.HasValue)
        {
            session.BackToNodeMap();
            return;
        }

        RunFlowTestNodeType node = session.ActiveNode.Value;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("← Node Map", GUILayout.Width(140f), GUILayout.Height(34f)))
        {
            session.BackToNodeMap();
            return;
        }
        GUILayout.Label(RunFlowTestSession.GetNodeDisplayName(node), titleStyle);
        GUILayout.EndHorizontal();

        GUILayout.Space(8f);
        GUILayout.BeginHorizontal();
        GUILayout.BeginVertical(GUILayout.Width(Mathf.Max(600f, Screen.width * 0.63f)));
        DrawNodeCanonicalNote(node);
        GUILayout.Space(8f);

        if (session.PendingSkillOffer.Count > 0)
            DrawSkillRewardOffer();
        else
        switch (node)
        {
            case RunFlowTestNodeType.NormalBattle:
                DrawBattleNode(node, false, false);
                break;
            case RunFlowTestNodeType.EliteBattle:
                DrawBattleNode(node, true, false);
                break;
            case RunFlowTestNodeType.TurnLimitBattle:
                DrawBattleNode(node, false, true);
                break;
            case RunFlowTestNodeType.GoldNode:
                DrawGoldNode();
                break;
            case RunFlowTestNodeType.Encounter:
                DrawEncounterNode();
                break;
            case RunFlowTestNodeType.MysteryLegacyRouter:
                DrawMysteryNode();
                break;
            case RunFlowTestNodeType.GoldShop:
                DrawShopMaintenance();
                DrawGoldShopNode();
                break;
            case RunFlowTestNodeType.HealthShop:
                DrawShopMaintenance();
                DrawSmithyNode();
                break;
            case RunFlowTestNodeType.BossBattle:
                DrawBossNode();
                break;
        }

        GUILayout.EndVertical();
        GUILayout.Space(10f);
        GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
        DrawRunStateDebug();
        DrawInventory();
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
    }

    /// <summary>전투 보상 스킬 3택 1(규칙서 16.3) — 고르면 기본 사본 1장이 보유 풀에 들어간다 · 건너뛸 수 있다.</summary>
    private void DrawSkillRewardOffer()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("전투 보상 — 스킬 3택 1 (평타 · 결투 · 도사림)", headerStyle);
        for (int i = 0; i < session.PendingSkillOffer.Count; i++)
        {
            SkillDefinition skill = session.PendingSkillOffer[i];
            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label(
                $"[{RunFlowTestSession.GetLineName(skill.ActionType)}] {skill.SkillName} — 보유: {session.DescribeCopies(skill)}",
                bodyStyle, GUILayout.ExpandWidth(true));
            int index = i;
            bool pick = GUILayout.Button("Pick", GUILayout.Width(90f));
            GUILayout.EndHorizontal();
            if (pick)
            {
                session.TryPickSkillReward(index, out string pickMessage);
                lastAction = pickMessage;
                break;
            }
        }
        if (GUILayout.Button("건너뛰기", GUILayout.Height(36f)))
        {
            session.SkipSkillReward();
            lastAction = "스킬 보상 건너뜀";
        }
        GUILayout.EndVertical();
    }

    private void DrawBattleNode(RunFlowTestNodeType node, bool elite, bool turnLimit)
    {
        if (turnLimit && session.PendingAugmentOffer.Count > 0)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("턴제한 전투 보상 — 증강 3택 1", headerStyle);
            for (int i = 0; i < session.PendingAugmentOffer.Count; i++)
            {
                RunAugmentDefinition aug = session.PendingAugmentOffer[i];
                GUILayout.BeginHorizontal(GUI.skin.box);
                GUILayout.Label($"[{aug.Tier}] {aug.DisplayName}{(aug.IsOneShot ? " (일회성)" : string.Empty)} — {aug.Description}", bodyStyle, GUILayout.ExpandWidth(true));
                int index = i;
                bool pick = GUILayout.Button("Pick", GUILayout.Width(90f));
                GUILayout.EndHorizontal();
                if (pick)
                {
                    session.TryPickAugment(index, out string pickMessage);
                    lastAction = pickMessage;
                    break;
                }
            }
            GUILayout.EndVertical();
            return;
        }
        int reward = PreviewBattleReward(node);
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Battle Handoff Test", headerStyle);
        GUILayout.Label(
            "이 Scene은 실제 전투 Scene을 로드하지 않습니다. 현재 목적은 '노드 진입 → 전투 결과 반환 → Run State 반영' 계약을 검증하는 것입니다.",
            bodyStyle);
        GUILayout.Label($"현재 보상 Preview: {reward}G (variance {session.RewardVariance:0.0})", bodyStyle);

        DrawVarianceControl();

        if (turnLimit)
        {
            GUILayout.Label(
                "턴 제한 수치 자체는 0916 정본에서 확정값이 없습니다. 구 XLSM의 5턴은 UI 설명용 Legacy 테스트값으로만 취급합니다.",
                warningStyle);
        }

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Simulate Victory", GUILayout.Height(44f)))
        {
            int gained = session.GrantBattleReward(node);
            if (elite)
                session.GrantEliteMockItem();
            if (turnLimit)
                session.PrepareTurnLimitAugmentOffer();   // 증강 3택 1 — 스킬 3택 1 다음에 고른다
            bool skillOffer = session.PrepareSkillRewardOffer();
            if (!skillOffer && !turnLimit)
                session.BackToNodeMap();
            lastAction = $"Victory: +{gained}G" + (elite ? " + Item" : string.Empty) +
                         (skillOffer ? " / 스킬 3택 1 대기" : string.Empty) +
                         (turnLimit ? " / 증강 3택 1 대기" : string.Empty);
        }

        if (turnLimit && GUILayout.Button("Timeout / Retreat", GUILayout.Height(44f)))
        {
            session.Log("턴제한 전투 실패/후퇴: 보상 없음");
            session.BackToNodeMap();
            lastAction = "Turn-limit timeout: no reward";
        }
        else if (!turnLimit && GUILayout.Button("Simulate Defeat (No Reward)", GUILayout.Height(44f)))
        {
            session.Log($"{RunFlowTestSession.GetNodeDisplayName(node)} 패배 처리: 테스트 shell에서는 보상 없이 Node Map 복귀");
            session.BackToNodeMap();
            lastAction = "Defeat: no reward";
        }
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();
    }

    private void DrawGoldNode()
    {
        int preview = session.Economy.CalculateNodeGold(
            session.Progression.Stage,
            RunNodeRewardKind.GoldNode,
            session.RewardVariance);

        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label($"Gold Reward Preview: {preview}G", headerStyle);
        DrawVarianceControl();
        if (GUILayout.Button("Resolve Gold Node", GUILayout.Height(46f)))
        {
            int gained = session.ResolveGoldNode();
            lastAction = $"Gold node +{gained}G";
        }
        GUILayout.EndVertical();
    }

    private void DrawEncounterNode()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Encounter Content Scaffold", headerStyle);
        GUILayout.Label(
            "0916은 스킬 획득 경로에 '조우'를 명시하지만 조우 이벤트의 세부 선택지/보상표는 현재 정본에 없습니다. 따라서 여기서는 값을 발명하지 않고 처리 경로만 테스트합니다.",
            warningStyle);

        if (GUILayout.Button("Resolve: Mock Skill Acquired", GUILayout.Height(42f)))
        {
            session.ResolveEncounterMockSkill();
            lastAction = "Encounter -> mock skill token";
        }
        if (GUILayout.Button("Resolve: No Reward / Event Closed", GUILayout.Height(42f)))
        {
            session.ResolveEncounterNoReward();
            lastAction = "Encounter -> no reward";
        }
        GUILayout.EndVertical();
    }

    private void DrawMysteryNode()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Legacy XLSM Router", headerStyle);
        GUILayout.Label(
            "구 XLSM의 '물음표 → 조우 또는 골드' 구조를 노드 라우팅 테스트용으로만 남겼습니다. 0916 정본의 확정 노드 규칙으로 취급하지 않습니다.",
            warningStyle);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Route → Gold Node", GUILayout.Height(46f)))
        {
            session.RouteMysteryTo(RunFlowTestNodeType.GoldNode);
            lastAction = "Mystery -> Gold";
        }
        if (GUILayout.Button("Route → Encounter", GUILayout.Height(46f)))
        {
            session.RouteMysteryTo(RunFlowTestNodeType.Encounter);
            lastAction = "Mystery -> Encounter";
        }
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();
    }

    private void DrawAugmentShopPage()
    {
        RunAugmentShop shop = session.AugmentShop;
        if (shop == null) return;
        GUILayout.Label("증강 상점 — 6칸 · 상시 증강만 · 균일 랜덤 · 구매하면 그 칸 교체 · 리롤은 6칸 전부 (아이템 상점과 리롤 독립)", bodyStyle);
        GUILayout.Label($"Next Reroll Cost: {shop.GetNextRerollCost(session.Progression)}G / Count {shop.RerollCount}", bodyStyle);
        if (GUILayout.Button("Pay & Reroll (증강 6칸)", GUILayout.Height(36f)))
        {
            shop.TryReroll(session.Progression, out string message);
            lastAction = message;
        }
        GUILayout.Space(8f);
        for (int i = 0; i < shop.Slots.Count; i++)
        {
            RunAugmentDefinition aug = shop.Slots[i];
            if (aug == null) continue;
            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label($"[{aug.Tier}] {aug.DisplayName} — {aug.Description}", bodyStyle, GUILayout.ExpandWidth(true));
            GUILayout.Label($"{shop.GetPrice(aug, session.Progression)}G", bodyStyle, GUILayout.Width(80f));
            int index = i;
            if (GUILayout.Button("Buy", GUILayout.Width(90f)))
            {
                shop.TryBuy(index, session.Progression, out string message);
                lastAction = message;
                session.Log(message);
                GUILayout.EndHorizontal();
                break;
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.Space(6f);
        var owned = session.Progression.Augments.Owned;
        GUILayout.Label($"보유 증강 {owned.Count}개", bodyStyle);
        for (int i = 0; i < owned.Count; i++)
            GUILayout.Label($"  · [{owned[i].Tier}] {owned[i].DisplayName} ({owned[i].Description})", bodyStyle);
    }

    private void DrawGoldShopNode()
    {
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(!showAugmentShopPage, "아이템 상점", GUI.skin.button)) showAugmentShopPage = false;
        if (GUILayout.Toggle(showAugmentShopPage, "증강 상점", GUI.skin.button)) showAugmentShopPage = true;
        GUILayout.EndHorizontal();
        if (showAugmentShopPage)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            DrawAugmentShopPage();
            GUILayout.EndVertical();
            return;
        }
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Gold Shop — transient mock items", headerStyle);
        GUILayout.Label(
            "가격/판매율/5~6칸/리롤 x1.5는 Phase C 런 경제를 그대로 사용합니다. 아이템 효과는 Phase E 전이므로 Mock입니다.",
            bodyStyle);

        GUILayout.BeginHorizontal();
        GUILayout.Label($"Reroll base cost: {session.TestRerollBaseCost}G", bodyStyle, GUILayout.Width(220f));
        if (GUILayout.Button("-25", GUILayout.Width(60f))) session.TestRerollBaseCost = Mathf.Max(0, session.TestRerollBaseCost - 25);
        if (GUILayout.Button("+25", GUILayout.Width(60f))) session.TestRerollBaseCost += 25;
        GUILayout.Label("(TEST INPUT: 정본에 base reroll 비용 없음)", warningStyle);
        GUILayout.EndHorizontal();

        GUILayout.Label($"Next Reroll Cost: {session.GetNextRerollCost()}G / Count {session.GoldShopRerollCount}", bodyStyle);
        if (GUILayout.Button("Pay & Reroll", GUILayout.Height(36f)))
        {
            if (session.TryRerollGoldShop(out string message))
                lastAction = message;
            else
                lastAction = message;
        }

        GUILayout.Space(8f);
        IReadOnlyList<RunItemDefinition> offer = session.CurrentShopOffer;
        for (int i = 0; i < offer.Count; i++)
        {
            RunItemDefinition item = offer[i];
            if (item == null) continue;
            int price = RunEconomyService.GetItemPrice(session.Progression, item, session.ItemEconomy);
            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label($"[{item.Tier}] {item.DisplayName}{NativeItemPendingLabel(item)}", bodyStyle, GUILayout.ExpandWidth(true));
            GUILayout.Label($"{price}G", bodyStyle, GUILayout.Width(80f));
            int index = i;
            if (GUILayout.Button("Buy", GUILayout.Width(90f)))
            {
                session.TryBuyShopItem(index, out string message);
                lastAction = message;
                break;
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();
    }

    // 제련소 교환 UI 상태 — 재료 2장(기본 사본)과 받을 스킬
    private SkillDefinition exchangeFirst;
    private SkillDefinition exchangeSecond;

    /// <summary>
    /// 제련소(규칙서 16.3 · 13c — 구 체력 상점 자리, 코드 이름 HealthShop).
    /// 정비(위 공통 패널) · 무료 사본 1회 · 스킬 강화(합성 · 골드) · 스킬 교환 · 스킬 매대 3칸. 체력 상품 없음.
    /// 아이템 합성은 아이템 160종 구현(2단계) 뒤에 붙인다.
    /// </summary>
    private void DrawSmithyNode()
    {
        CharacterSkillLoadoutRuntime loadout = session.SkillLoadout;
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("제련소", headerStyle);
        if (loadout == null)
        {
            GUILayout.Label("캐릭터 로드아웃을 찾지 못했습니다(Registry prefab 확인).", warningStyle);
            GUILayout.EndVertical();
            return;
        }

        // ── 스킬 매대 3칸 ──
        GUILayout.Label("스킬 매대 — 라인별 1장 · 리롤 없음 · 산 칸은 같은 라인 다른 카드로", bodyStyle);
        for (int i = 0; i < session.SmithyShelf.Count; i++)
        {
            SkillDefinition skill = session.SmithyShelf[i];
            ActionType line = RunSkillRewardService.OfferLines[i];
            GUILayout.BeginHorizontal(GUI.skin.box);
            if (skill == null)
            {
                GUILayout.Label($"[{RunFlowTestSession.GetLineName(line)}] (빈 칸)", smallStyle, GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();
                continue;
            }
            int price = RunItemRunEffects.ApplyCost(RunSkillRewardService.GetShopPrice(line), RunItemRunEffects.OtherGoldCostMultiplier(session.Progression));
            GUILayout.Label($"[{RunFlowTestSession.GetLineName(line)}] {skill.SkillName} — 보유: {session.DescribeCopies(skill)}", bodyStyle, GUILayout.ExpandWidth(true));
            GUILayout.Label($"{price}G", bodyStyle, GUILayout.Width(70f));
            int slot = i;
            bool buy = GUILayout.Button("Buy", GUILayout.Width(80f));
            GUILayout.EndHorizontal();
            if (buy)
            {
                session.TryBuySmithySkill(slot, out string message);
                lastAction = message;
                break;
            }
        }

        // ── 보유 사본: 무료 사본 · 강화 · 교환 재료 ──
        GUILayout.Space(6f);
        GUILayout.Label(
            "보유 사본 — 무료 사본(방문당 1회) · 강화(같은 단계 2장 → 위 단계, 골드) · 교환 재료 고르기(기본 사본만)",
            bodyStyle);
        foreach (ActionType line in RunSkillRewardService.OfferLines)
        {
            int mergeCost = SkillUpgradeService.GetMergeCost(line);
            foreach (SkillDefinition skill in RunSkillRewardService.GetOwnedInLine(loadout, line))
            {
                GUILayout.BeginHorizontal(GUI.skin.box);
                GUILayout.Label($"[{RunFlowTestSession.GetLineName(line)}] {skill.SkillName} — {session.DescribeCopies(skill)}", bodyStyle, GUILayout.ExpandWidth(true));

                GUI.enabled = session.SmithyFreeCopyAvailable;
                bool free = GUILayout.Button("무료 사본", GUILayout.Width(90f));

                int mergeLevel = -1;
                for (int level = 0; level < CharacterSkillLoadoutRuntime.MaxSkillLevel; level++)
                {
                    GUI.enabled = loadout.GetCopyCount(skill, level) >= 2 && session.Progression.Gold >= mergeCost;
                    if (GUILayout.Button($"{(level == 0 ? "기본" : "+")}×2→{(level == 0 ? "+" : "++")} {mergeCost}G", GUILayout.Width(130f)))
                        mergeLevel = level;
                }

                GUI.enabled = loadout.GetCopyCount(skill, 0) > 0;
                bool material = GUILayout.Button("교환 재료", GUILayout.Width(90f));
                GUI.enabled = true;
                GUILayout.EndHorizontal();

                if (free)
                {
                    session.TrySmithyFreeCopy(skill, out string message);
                    lastAction = message;
                    GUILayout.EndVertical();
                    return;
                }
                if (mergeLevel >= 0)
                {
                    session.TrySmithyMerge(skill, mergeLevel, out string message);
                    lastAction = message;
                    GUILayout.EndVertical();
                    return;
                }
                if (material)
                    PickExchangeMaterial(skill);
            }
        }

        DrawExchangePanel(loadout);
        GUILayout.EndVertical();
    }

    /// <summary>교환 재료를 차례로 고른다 — 첫 재료와 라인이 다르면 처음부터 다시.</summary>
    private void PickExchangeMaterial(SkillDefinition skill)
    {
        if (exchangeFirst == null || exchangeSecond != null || exchangeFirst.ActionType != skill.ActionType)
        {
            exchangeFirst = skill;
            exchangeSecond = null;
        }
        else
        {
            exchangeSecond = skill;
        }
    }

    private void DrawExchangePanel(CharacterSkillLoadoutRuntime loadout)
    {
        GUILayout.Space(6f);
        GUILayout.Label("스킬 교환 — 같은 라인 기본 사본 2장 → 그 라인에서 원하는 1장(기본)", headerStyle);
        GUILayout.Label(
            $"재료: {(exchangeFirst != null ? exchangeFirst.SkillName : "—")} + {(exchangeSecond != null ? exchangeSecond.SkillName : "—")}" +
            "   (장착 중인 사본을 쓰면 받은 카드가 그 칸에 들어간다)",
            bodyStyle);

        if (exchangeFirst == null || exchangeSecond == null)
            return;

        if (GUILayout.Button("재료 다시 고르기", GUILayout.Width(140f)))
        {
            exchangeFirst = exchangeSecond = null;
            return;
        }

        GUILayout.Label("받을 스킬:", bodyStyle);
        foreach (SkillDefinition result in loadout.EnumerateCandidates(exchangeFirst.ActionType))
        {
            if (result == null || result.ActionType != exchangeFirst.ActionType || loadout.IsFixedSkill(result))
                continue;

            if (GUILayout.Button($"{result.SkillName} — 보유: {session.DescribeCopies(result)}", GUILayout.Height(28f)))
            {
                session.TrySmithyExchange(exchangeFirst, exchangeSecond, result, out string message);
                lastAction = message;
                exchangeFirst = exchangeSecond = null;
                return;
            }
        }
    }

    /// <summary>
    /// 상점 공통 정비(규칙서 16.3 · 13a) — 들어가면 바로 한 번, 무료: 부위 1곳 상태 회복 + 최대체력 25%.
    /// 이어서 스킬 교체(보유 사본 → 장착 칸). 골드 강화는 없다(강화는 제련소 합성).
    /// </summary>
    private void DrawShopMaintenance()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("정비 — 입장 시 무료 1회", headerStyle);

        if (session.ShopMaintenanceAvailable)
        {
            bool damaged = session.Avatar.HasDamagedPart;
            GUILayout.Label(
                session.ShopMaintenanceBonusPartPending
                    ? "수선공 — 상태를 되돌릴 부위 1곳을 더 고르세요(체력 회복 없음)."
                    : damaged
                    ? "상태를 되돌릴 부위 1곳을 고르세요(약화 · 파괴 해제) + 최대체력 25% 회복."
                    : "약화 · 파괴 부위가 없습니다 — 최대체력 25%만 회복합니다.",
                bodyStyle);

            if (damaged)
            {
                GUILayout.BeginHorizontal();
                for (int i = 0; i < session.Avatar.Parts.Count; i++)
                {
                    RunFlowTestPart part = session.Avatar.Parts[i];
                    GUI.enabled = part.State != RunFlowTestPartState.Normal;
                    bool selected = maintenancePartIndex == i;
                    if (GUILayout.Button($"{(selected ? "▶ " : string.Empty)}{part.Name}: {part.State}", GUILayout.Height(30f)))
                        maintenancePartIndex = i;
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            if (GUILayout.Button("정비 받기 (무료)", GUILayout.Height(38f)))
            {
                session.TryShopMaintenance(damaged ? maintenancePartIndex : -1, out string message);
                lastAction = message;
            }
        }
        else
        {
            GUILayout.Label("이번 방문의 정비를 받았습니다.", smallStyle);
        }

        GUILayout.Space(6f);
        DrawSkillSwap();
        GUILayout.EndVertical();
    }

    // 스킬 교체 UI 상태 — 고른 라인과 바꿀 장착 칸(null = 빈 칸에 새로 끼우기)
    private ActionType swapLine = ActionType.NormalAttack;
    private SkillDefinition swapTarget;
    private bool swapSlotChosen;

    private void DrawSkillSwap()
    {
        GUILayout.Label("스킬 교체 — 보유 사본을 장착 칸에 끼운다", headerStyle);
        CharacterSkillLoadoutRuntime loadout = session.SkillLoadout;
        if (loadout == null)
        {
            GUILayout.Label("캐릭터 로드아웃을 찾지 못했습니다(Registry prefab 확인).", warningStyle);
            return;
        }

        foreach (ActionType line in RunSkillRewardService.OfferLines)
        {
            IReadOnlyList<SkillDefinition> equipped = loadout.GetEquipped(line);
            GUILayout.BeginHorizontal();
            GUILayout.Label(RunFlowTestSession.GetLineName(line), bodyStyle, GUILayout.Width(60f));
            for (int i = 0; i < equipped.Count; i++)
            {
                SkillDefinition skill = equipped[i];
                bool selected = swapSlotChosen && swapLine == line && ReferenceEquals(swapTarget, skill);
                string label = $"{(selected ? "▶ " : string.Empty)}{skill.SkillName}" +
                               RunFlowTestSession.LevelSuffix(loadout.GetEquippedLevel(skill));
                if (GUILayout.Button(label, GUILayout.Height(30f)))
                {
                    swapLine = line;
                    swapTarget = skill;
                    swapSlotChosen = true;
                }
            }
            if (equipped.Count < loadout.GetEquipLimit(line))
            {
                bool selected = swapSlotChosen && swapLine == line && swapTarget == null;
                if (GUILayout.Button(selected ? "▶ (빈 칸)" : "(빈 칸)", GUILayout.Height(30f)))
                {
                    swapLine = line;
                    swapTarget = null;
                    swapSlotChosen = true;
                }
            }
            GUILayout.EndHorizontal();
        }

        if (!swapSlotChosen)
        {
            GUILayout.Label("바꿀 장착 칸을 고르세요.", smallStyle);
            return;
        }

        // 이 라인의 보유 사본 — 다른 칸에 장착 중인 스킬은 뺀다(같은 스킬은 1장만 장착, 13.1)
        string targetKey = swapTarget != null ? SkillIdentityContract.UniqueKey(swapTarget) : null;
        int shown = 0;
        foreach (SkillDefinition skill in RunSkillRewardService.GetOwnedInLine(loadout, swapLine))
        {
            string key = SkillIdentityContract.UniqueKey(skill);
            bool sameAsTarget = key == targetKey;
            if (loadout.IsEquipped(skill) && !sameAsTarget)
                continue;

            for (int level = 0; level <= CharacterSkillLoadoutRuntime.MaxSkillLevel; level++)
            {
                int count = loadout.GetCopyCount(skill, level);
                if (count <= 0 || (sameAsTarget && loadout.GetEquippedLevel(skill) == level))
                    continue;

                shown++;
                GUILayout.BeginHorizontal(GUI.skin.box);
                GUILayout.Label($"{skill.SkillName}{RunFlowTestSession.LevelSuffix(level)}  ×{count}", bodyStyle, GUILayout.ExpandWidth(true));
                int pickLevel = level;
                SkillDefinition pick = skill;
                bool equip = GUILayout.Button("끼우기", GUILayout.Width(90f));
                GUILayout.EndHorizontal();
                if (equip)
                {
                    if (session.TrySwapSkill(swapTarget, pick, pickLevel, out string message))
                        swapSlotChosen = false;
                    lastAction = message;
                    return;
                }
            }
        }

        if (shown == 0)
            GUILayout.Label("끼울 수 있는 보유 사본이 없습니다.", smallStyle);
    }

    private void DrawBossNode()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label($"Boss Node — Stage {session.Progression.Stage}", headerStyle);
        GUILayout.Label(
            "Stage 1·2 보스 클리어: 직업 아이템 3택1 + 스테이지 클리어 전회복. Stage 3 최종 구조는 구 맵 XLSM을 테스트 shell의 흐름 종료 기준으로만 사용합니다.",
            bodyStyle);

        if (session.Progression.Stage < 3)
        {
            if (session.BossOfferPreparedEmpty)
            {
                if (GUILayout.Button("직업 아이템 없음(미구현) → Stage Clear", GUILayout.Height(48f)))
                {
                    session.CompleteBossStageWithoutClassItem(out string message);
                    lastAction = message;
                }
            }
            else if (session.CurrentBossOffer.Count == 0)
            {
                if (GUILayout.Button("Simulate Boss Victory → Build Class Item 3-Choice", GUILayout.Height(48f)))
                {
                    session.PrepareBossClassOffer();
                    session.PrepareSkillRewardOffer();   // 스킬 3택 1 먼저, 그다음 직업 아이템 3택 1
                    lastAction = "Boss victory -> skill offer + class item offer";
                }
            }
            else
            {
                GUILayout.Label("Choose 1 Class Item", headerStyle);
                if (session.BossClassRerollAvailable &&
                    GUILayout.Button("다시 보기 — 3종 새로 뽑기 (보스마다 1회)", GUILayout.Height(30f)))
                {
                    session.TryRerollBossClassOffer(out string rerollMessage);
                    lastAction = rerollMessage;
                }
                for (int i = 0; i < session.CurrentBossOffer.Count; i++)
                {
                    RunItemDefinition item = session.CurrentBossOffer[i];
                    int index = i;
                    if (GUILayout.Button(item.DisplayName+NativeItemPendingLabel(item), GUILayout.Height(42f)))
                    {
                        session.ChooseBossClassItemAndCompleteStage(index, out string message);
                        lastAction = message;
                        break;
                    }
                }
            }
        }
        else
        {
            if (GUILayout.Button("Simulate Final Boss Victory → Finish Test Run", GUILayout.Height(52f)))
            {
                session.CompleteStageThreeRun();
                lastAction = "Run complete";
            }
        }
        GUILayout.EndVertical();
    }

    private void DrawRunStateDebug()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Run Debug State", headerStyle);
        GUILayout.Label($"Gold: {session.Progression.Gold}", bodyStyle);
        GUILayout.Label($"HP: {session.Avatar.CurrentHp}/{session.Avatar.MaximumHp}", bodyStyle);
        GUILayout.Label($"MaxHP Bonus: +{session.Progression.MaximumHpBonus}", bodyStyle);
        GUILayout.Label($"Elite Mock Rewards: {session.MockEliteBonusRewardCount}", bodyStyle);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("+500G"))
        {
            session.Progression.AddGold(500);
            session.Log("DEBUG +500G");
            lastAction = "+500G";
        }
        if (GUILayout.Button("Damage 100"))
        {
            session.Avatar.Damage(100);
            session.Log("DEBUG HP -100");
            lastAction = "HP -100";
        }
        if (GUILayout.Button("Full Heal"))
        {
            session.Avatar.FullHeal();
            session.Log("DEBUG Full Heal");
            lastAction = "Full Heal";
        }
        GUILayout.EndHorizontal();

        GUILayout.Label("Body Parts", smallStyle);
        for (int i = 0; i < session.Avatar.Parts.Count; i++)
        {
            RunFlowTestPart part = session.Avatar.Parts[i];
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{part.Name}: {part.State}", smallStyle, GUILayout.Width(150f));
            int index = i;
            if (GUILayout.Button("Normal", GUILayout.Width(70f))) session.Avatar.SetPartState(index, RunFlowTestPartState.Normal);
            if (GUILayout.Button("Weak", GUILayout.Width(70f))) session.Avatar.SetPartState(index, RunFlowTestPartState.Weakened);
            if (GUILayout.Button("Broken", GUILayout.Width(70f))) session.Avatar.SetPartState(index, RunFlowTestPartState.Broken);
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();
    }

    private void DrawInventory()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Inventory (Mock Content)", headerStyle);
        inventoryScroll = GUILayout.BeginScrollView(inventoryScroll, GUILayout.Height(150f));
        IReadOnlyList<RunItemDefinition> owned = session.Progression.Inventory.Owned;
        if (owned.Count == 0)
        {
            GUILayout.Label("(empty)", smallStyle);
        }
        else
        {
            for (int i = 0; i < owned.Count; i++)
            {
                RunItemDefinition item = owned[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{i + 1}. [{item.Tier}] {item.DisplayName}{NativeItemPendingLabel(item)}", smallStyle, GUILayout.ExpandWidth(true));
                int index = i;
                if (GUILayout.Button($"Sell +{RunEconomyService.GetSellPrice(session.Progression, item, session.ItemEconomy)}G", GUILayout.Width(110f)))
                {
                    session.TrySellOwnedItem(index, out string message);
                    lastAction = message;
                    break;
                }
                GUILayout.EndHorizontal();
            }
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
    }

    private void DrawSelfTest()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Run Shell Self Test", headerStyle);
        if (GUILayout.Button("Run 15 Contract Checks", GUILayout.Height(34f)))
        {
            selfTestResults.Clear();
            selfTestResults.AddRange(session.RunSelfTest());
            int fail = 0;
            for (int i = 0; i < selfTestResults.Count; i++)
            {
                if (selfTestResults[i].StartsWith("FAIL", StringComparison.Ordinal))
                    fail++;
            }
            lastAction = $"Self Test: {selfTestResults.Count - fail} PASS / {fail} FAIL";
            session.Log(lastAction);
        }

        selfTestScroll = GUILayout.BeginScrollView(selfTestScroll, GUILayout.Height(180f));
        for (int i = 0; i < selfTestResults.Count; i++)
        {
            string row = selfTestResults[i];
            GUILayout.Label(row, row.StartsWith("PASS", StringComparison.Ordinal) ? passStyle : warningStyle);
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
    }

    private void DrawRunComplete()
    {
        GUILayout.Label("TEST RUN COMPLETE", titleStyle);
        GUILayout.Label("Stage 3 종료까지 Run shell 흐름을 밟았습니다. 실제 맵 생성/이벤트 콘텐츠/최종 UI는 이 테스트 Scene의 책임이 아닙니다.", bodyStyle);
        GUILayout.Space(12f);
        DrawInventory();
        GUILayout.Space(8f);
        if (GUILayout.Button("Start New Test Run", GUILayout.Height(50f)))
        {
            session.ResetAll();
            selfTestResults.Clear();
            lastAction = "New run";
        }
    }

    private void DrawLogPanel()
    {
        GUILayout.BeginVertical(GUI.skin.box, GUILayout.Height(155f));
        GUILayout.BeginHorizontal();
        GUILayout.Label("Event Log", headerStyle);
        GUILayout.FlexibleSpace();
        GUILayout.Label("Scene-only developer UI", smallStyle);
        GUILayout.EndHorizontal();

        logScroll = GUILayout.BeginScrollView(logScroll, GUILayout.Height(110f));
        IReadOnlyList<string> history = session.History;
        for (int i = history.Count - 1; i >= 0; i--)
            GUILayout.Label(history[i], smallStyle);
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
    }

    private void DrawVarianceControl()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("Reward variance", bodyStyle, GUILayout.Width(150f));
        if (GUILayout.Button("0.9", GUILayout.Width(55f))) session.RewardVariance = 0.9f;
        if (GUILayout.Button("1.0", GUILayout.Width(55f))) session.RewardVariance = 1f;
        if (GUILayout.Button("1.1", GUILayout.Width(55f))) session.RewardVariance = 1.1f;
        GUILayout.Label($"Current {session.RewardVariance:0.0}", bodyStyle);
        GUILayout.EndHorizontal();
    }

    private int PreviewBattleReward(RunFlowTestNodeType node)
    {
        RunNodeRewardKind kind = node switch
        {
            RunFlowTestNodeType.EliteBattle => RunNodeRewardKind.EliteBattle,
            RunFlowTestNodeType.TurnLimitBattle => RunNodeRewardKind.TurnLimitBattle,
            _ => RunNodeRewardKind.NormalBattle
        };
        return session.Economy.CalculateNodeGold(session.Progression.Stage, kind, session.RewardVariance);
    }

    private void DrawNodeCanonicalNote(RunFlowTestNodeType node)
    {
        string text = node switch
        {
            RunFlowTestNodeType.NormalBattle => "0916 CURRENT: 골드 n. 일반전투는 3마리/4마리 조우 구성의 실제 전투 데이터가 Phase E에서 연결됩니다.",
            RunFlowTestNodeType.EliteBattle => "0916 CURRENT: 골드 1.5n×0.9~1.1 + 무작위 아이템 1개.",
            RunFlowTestNodeType.TurnLimitBattle => "0916 CURRENT: 골드 1.5n×0.9~1.1 + 각 노드 보상. 제한 턴 숫자는 현 정본 확정값 아님.",
            RunFlowTestNodeType.GoldNode => "0916 CURRENT: 골드 2.5n×0.9~1.1.",
            RunFlowTestNodeType.Encounter => "CURRENT SCAFFOLD: 조우는 스킬 획득 경로로 존재하지만 세부 이벤트/보상표가 현재 MD에 없음.",
            RunFlowTestNodeType.MysteryLegacyRouter => "LEGACY ONLY: 구 XLSM의 물음표 분기. 현재 정본 규칙으로 하드코딩하지 않음.",
            RunFlowTestNodeType.GoldShop => "16.3: 입장 시 무료 정비 1회 + 스킬 교체 · 매대 5~6칸, 전 티어, 골드 구매, 판매 33%, 리롤마다 비용 x1.5.",
            RunFlowTestNodeType.HealthShop => "16.3 제련소: 입장 시 무료 정비 1회 + 스킬 교체 · 무료 사본 1회 · 스킬 강화(합성 · 골드) · 스킬 교환 · 스킬 매대 3칸(리롤 없음). 체력 상품 없음.",
            RunFlowTestNodeType.Maintenance => "(폐지 11-28) 정비는 상점 입장 시 무료 1회로 옮겼다.",
            RunFlowTestNodeType.BossBattle => "0916 CURRENT: Stage 1·2 보스는 직업 아이템 3택1, 스테이지 클리어 시 HP 전회복. Stage 3 종료 흐름은 구 맵 기획을 테스트 shell에만 사용.",
            _ => string.Empty
        };

        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label("Contract", headerStyle);
        GUILayout.Label(text, node == RunFlowTestNodeType.MysteryLegacyRouter ? warningStyle : bodyStyle);
        GUILayout.EndVertical();
    }

    private string GetNodeButtonLabel(RunFlowTestNodeType node)
    {
        string suffix = node switch
        {
            RunFlowTestNodeType.MysteryLegacyRouter => "\n[LEGACY TEST]",
            RunFlowTestNodeType.Encounter => "\n[SCAFFOLD]",

            _ => string.Empty
        };
        return RunFlowTestSession.GetNodeDisplayName(node) + suffix;
    }

    private void DrawLargeSelectButton(string key, string korean, Action select)
    {
        if (GUILayout.Button($"{korean}\n{key}", GUILayout.Height(100f), GUILayout.MinWidth(240f)))
        {
            select?.Invoke();
            lastAction = $"Character = {key}";
        }
    }

    private static string DisplayOrDash(string value) => string.IsNullOrWhiteSpace(value) ? "-" : value;

    private void EnsureStyles()
    {
        if (stylesReady)
            return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 20,
            fontStyle = FontStyle.Bold,
            wordWrap = true
        };
        headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            wordWrap = true
        };
        bodyStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            wordWrap = true
        };
        smallStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            wordWrap = true
        };
        warningStyle = new GUIStyle(bodyStyle)
        {
            fontStyle = FontStyle.Italic
        };
        passStyle = new GUIStyle(smallStyle)
        {
            fontStyle = FontStyle.Bold
        };
        boxStyle = new GUIStyle(GUI.skin.box)
        {
            padding = new RectOffset(12, 12, 10, 10)
        };
        stylesReady = true;
    }
}
