#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using ProjectAbyss.Presentation.Clash;

namespace ProjectAbyss.Editor.ClashPresentation
{
    /// <summary>
    /// Phase 12: Project Abyss 전용 Skill Presentation Editor.
    /// - Left: Skill Library (캐릭터 필터, SkillId 연결, 생성/복제, Roll 목록, 검증 배지)
    /// - Center Top: Live Preview Viewport (강제 합 결과 미리보기 14종, 마우스 오빗, 배속/스텝)
    /// - Center Bottom: Timeline형 트랙 편집기 (Playhead 스크럽, Start/Slow/Hit/End 드래그, HitMarker, Event 트랙)
    /// - Right: Context Inspector & PresentationValidator
    /// </summary>
    public sealed partial class SkillPresentationEditorWindow : EditorWindow
    {
        private enum DragTargetKind { None, Playhead, StartMarker, SlowMarker, HitMarker, EndMarker, EventTrigger }

        private enum SkillCategoryKind
        {
            Normal = 0,       // 평타
            Duel = 1,         // 결투
            Preparation = 2,  // 도사림 (굴림 없음)
            Prestige = 3,     // 위세
            Other = 4         // 반격 / 무기 공용 등
        }

        private SkillPresentationRegistrySO registry;
        private SkillPresentationSO selectedSkill;
        private SkillPresentationSO opponentSkill;
        private int selectedRollIndex;
        private int selectedEventIndex = -1;
        private int selectedHitMarkerIndex = -1;

        private GameObject attackerPrefab;
        private GameObject defenderPrefab;
        private CharacterReactionProfileSO attackerReactions;
        private CharacterReactionProfileSO defenderReactions;

        private ForcedClashPreviewPreset previewPreset = ForcedClashPreviewPreset.AllyLoseThenWin_TwoRolls;
        private SkillPresentationPreviewRunner previewRunner;

        private string searchFilter = "";
        private string characterFilter = "All";
        private string categoryFilter = "전체";
        private int currentFrame;
        private float pixelsPerFrame = 8f;
        private bool snapToFrame = true;
        private Vector2 libraryScroll;
        private Vector2 timelineScroll;
        private Vector2 inspectorScroll;
        private List<PresentationValidationIssue> validationIssues = new();

        private DragTargetKind activeDrag = DragTargetKind.None;
        private int dragEventIndex = -1;
        private bool isOrbitingViewport;
        private bool isPanningViewport;
        private int panControl;
        private float trackPanRemainder;
        private bool isDraggingStartPos;
        private bool previewStagingOneSided = true;
        private YujinWeaponType previewFollowUpWeapon = YujinWeaponType.Baeku;
        private bool showPositionGizmos = true;
        private bool syncCameraOnScrub = true;

        // Resizable Pane Splitters (좌/우 패널 폭 + 뷰포트 높이 자유 조절)
        private float leftPaneWidth = 250f;
        private float rightPaneWidth = 340f;
        private float viewportHeight = 400f;
        private bool isResizingLeftPane;
        private bool isResizingRightPane;
        private bool isResizingViewportHeight;

        private bool autoSaveEnabled = true;
        private new bool hasUnsavedChanges;
        private double lastDirtyTime;
        private string lastSavedTimeLabel = "";
        private const double AutoSaveDelaySeconds = 0.6d;

        // Cached baked root-motion horizontal span measurement for Inspector diagnostic
        private AnimationClip cachedRootSpanClip;
        private float cachedRootSpanMeters;

        private static readonly string[] PreviewPresetLabels =
        {
            "아군 승리 (1굴림)",
            "적군 승리 (1굴림)",
            "동률 (양측 합 패배)",
            "아군 1패 → 2승 (2굴림)",
            "적군 1패 → 2승 (2굴림)",
            "3연속 합 교환",
            "동일 굴림 2회 재실행",
            "서로 다른 굴림 Index (0 vs 2)",
            "합 후 잔여 일방공격 2회",
            "BLUE/비피해 승리 (Hit 자동 피격)",
            "흐트러짐 발생",
            "부위파괴 발생",
            "중단/취소 (Interrupt)",
            "최종 타격 처치(사망)"
        };

        [MenuItem("Tools/Project Abyss/Skill Presentation Editor")]
        public static void OpenWindow()
        {
            OpenMode(true);
        }

        static void OpenMode(bool presentation)
        {
            var win = GetWindow<SkillPresentationEditorWindow>();
            win.SetEditorMode(presentation);
            win.needPose = true;
            win.minSize = new Vector2(1180f, 680f);
            win.Show();
            win.Focus();
            win.Repaint();
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            previewRunner = new SkillPresentationPreviewRunner();
            AutoLoadDefaults();
            EditorApplication.update += OnEditorUpdate;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawShotPath;
            if (autoSaveEnabled && hasUnsavedChanges)
                SaveCurrentAssets(showToast: false);
            EditorApplication.update -= OnEditorUpdate;
            Undo.undoRedoPerformed -= OnUndoRedo;
            previewRunner?.Dispose();
            previewRunner = null;
        }

        private void OnUndoRedo()
        {
            registry?.InvalidateLookup();
            needPose=true;
            if(selectedSkill && EditorUtility.IsDirty(selectedSkill)) MarkSkillDirty();
            RunValidation();
            Repaint();
        }

        private void OnEditorUpdate()
        {
            if (previewRunner != null && previewRunner.IsPlaying)
            {
                previewRunner.TickEditorUpdate();
                currentFrame = previewRunner.LastObservedFrame;
                if(loop && !classic && !previewRunner.IsPlaying) Play();
                Repaint();
            }

            if (autoSaveEnabled && hasUnsavedChanges && activeDrag == DragTargetKind.None &&
                EditorApplication.timeSinceStartup - lastDirtyTime >= AutoSaveDelaySeconds)
            {
                SaveCurrentAssets(showToast: false);
                Repaint();
            }
        }

        private void MarkSkillDirty()
        {
            if (selectedSkill != null)
                EditorUtility.SetDirty(selectedSkill);
            hasUnsavedChanges = true;
            lastDirtyTime = EditorApplication.timeSinceStartup;
        }

        private void SaveCurrentAssets(bool showToast)
        {
            if (selectedSkill != null) EditorUtility.SetDirty(selectedSkill);
            if (selectedSkill) AssetDatabase.SaveAssetIfDirty(selectedSkill);
            if (registry && EditorUtility.IsDirty(registry)) AssetDatabase.SaveAssetIfDirty(registry);
            hasUnsavedChanges = false;
            lastSavedTimeLabel = DateTime.Now.ToString("HH:mm:ss");
            if (showToast)
                ShowNotification(new GUIContent($"저장 완료 ({lastSavedTimeLabel})"));
        }

        private void AutoLoadDefaults()
        {
            if (registry == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:SkillPresentationRegistrySO");
                if (guids.Length > 0)
                    registry = AssetDatabase.LoadAssetAtPath<SkillPresentationRegistrySO>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }

            if (selectedSkill == null && registry != null && registry.SkillPresentations.Count > 0)
            {
                var sorted = BuildSortedFilteredSkills(ignoreFilters: true);
                selectedSkill = sorted.Count > 0 ? sorted[0] : registry.SkillPresentations[0];
                RunValidation();
            }

            if (attackerPrefab == null)
                attackerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectAbyss/Rendering/CombatVisuals/Bilyar_CombatVisual.prefab");
            if (defenderPrefab == null)
                defenderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectAbyss/Rendering/CombatVisuals/Hifumi_CombatVisual.prefab");

            if (registry != null)
            {
                if (attackerReactions == null) attackerReactions = registry.FindReactionProfileByKey("olaf");
                if (defenderReactions == null) defenderReactions = registry.FindReactionProfileByKey("hifumi");
            }
        }

        private void DrawOriginal()
        {
            Event e = Event.current;
            if (e != null && e.type == EventType.KeyDown)
            {
                if (e.control && e.keyCode == KeyCode.S)
                {
                    SaveCurrentAssets(showToast: true);
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Space && !EditorGUIUtility.editingTextField && selectedSkill != null)
                {
                    if (previewRunner != null && previewRunner.IsPlaying)
                    {
                        previewRunner.StopPlayback();
                    }
                    else if (previewRunner != null)
                    {
                        previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                        previewRunner.StartOneSidedRollsPreview(selectedSkill, registry?.GlobalConfig, previewFollowUpWeapon);
                    }
                    Repaint();
                    e.Use();
                }
            }

            DrawTopToolbar();

            EditorGUILayout.BeginHorizontal();
            DrawLeftLibraryPane(leftPaneWidth);
            DrawVerticalSplitter(ref isResizingLeftPane, ref leftPaneWidth, 175f, 420f, invertDelta: false);
            DrawCenterWorkspace();
            DrawVerticalSplitter(ref isResizingRightPane, ref rightPaneWidth, 260f, 540f, invertDelta: true);
            DrawRightInspectorPane(rightPaneWidth);
            EditorGUILayout.EndHorizontal();
        }

        private void DrawTopToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            registry = (SkillPresentationRegistrySO)EditorGUILayout.ObjectField(registry, typeof(SkillPresentationRegistrySO), false, GUILayout.Width(210f));

            if (GUILayout.Button("Validate", EditorStyles.toolbarButton, GUILayout.Width(65f)))
                RunValidation();

            GUI.backgroundColor = hasUnsavedChanges ? new Color(1f, 0.72f, 0.30f) : Color.white;
            if (GUILayout.Button("Save (Ctrl+S)", EditorStyles.toolbarButton, GUILayout.Width(92f)))
                SaveCurrentAssets(showToast: true);
            GUI.backgroundColor = Color.white;

            autoSaveEnabled = GUILayout.Toggle(autoSaveEnabled, new GUIContent("Auto Save", "수정 후 0.6초 뒤 자동으로 에셋을 디스크에 저장합니다."), EditorStyles.toolbarButton, GUILayout.Width(74f));

            // Clear save state badge
            if (hasUnsavedChanges)
            {
                GUI.color = new Color(1f, 0.78f, 0.32f);
                GUILayout.Label(autoSaveEnabled ? "● 저장 대기 중..." : "● 미저장 변경 있음", EditorStyles.toolbarButton);
            }
            else
            {
                GUI.color = new Color(0.55f, 1f, 0.65f);
                GUILayout.Label(string.IsNullOrEmpty(lastSavedTimeLabel) ? "✓ 저장됨" : $"✓ 저장됨 ({lastSavedTimeLabel})", EditorStyles.toolbarButton);
            }
            GUI.color = Color.white;

            GUILayout.FlexibleSpace();
            int errCount = 0, warnCount = 0;
            for (int i = 0; i < validationIssues.Count; i++)
            {
                if (validationIssues[i].Severity == ValidationSeverity.Error) errCount++;
                else if (validationIssues[i].Severity == ValidationSeverity.Warning) warnCount++;
            }

            GUI.color = errCount > 0 ? new Color(1f, 0.45f, 0.45f) : (warnCount > 0 ? new Color(1f, 0.85f, 0.35f) : new Color(0.55f, 1f, 0.6f));
            GUILayout.Label($"Errors: {errCount} | Warnings: {warnCount}", EditorStyles.toolbarButton);
            GUI.color = Color.white;
            EditorGUILayout.EndHorizontal();
        }

        private void DrawLeftLibraryPane(float width)
        {
            EditorGUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(width), GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField("스킬 라이브러리", EditorStyles.boldLabel);
            DrawAssignmentShelf();

            EditorGUILayout.BeginHorizontal();
            searchFilter = EditorGUILayout.TextField(searchFilter);
            if (GUILayout.Button("X", GUILayout.Width(22f))) searchFilter = "";
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            string[] filters = { "All", "Bilyar", "Myeongseong", "Hifumi" };
            for (int i = 0; i < filters.Length; i++)
            {
                bool active = characterFilter == filters[i];
                GUI.backgroundColor = active ? new Color(0.35f, 0.65f, 1f) : Color.white;
                if (GUILayout.Button(filters[i], EditorStyles.miniButton))
                    characterFilter = filters[i];
            }
            GUI.backgroundColor = Color.white;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            string[] catFilters = { "전체", "평타", "결투", "도사림", "위세" };
            for (int i = 0; i < catFilters.Length; i++)
            {
                bool active = categoryFilter == catFilters[i];
                GUI.backgroundColor = active ? GetCategoryBadgeColor(i == 0 ? SkillCategoryKind.Other : (SkillCategoryKind)(i - 1)) : Color.white;
                if (GUILayout.Button(catFilters[i], EditorStyles.miniButton))
                    categoryFilter = catFilters[i];
            }
            GUI.backgroundColor = Color.white;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ New Asset", EditorStyles.miniButton))
                CreateNewSkillPresentationAsset();
            if (GUILayout.Button("Duplicate", EditorStyles.miniButton) && selectedSkill != null)
                DuplicateSelectedSkill();
            EditorGUILayout.EndHorizontal();

            libraryScroll = EditorGUILayout.BeginScrollView(libraryScroll, GUILayout.ExpandHeight(true));
            if (registry != null && registry.SkillPresentations != null)
            {
                var sortedSkills = BuildSortedFilteredSkills(ignoreFilters: false);
                SkillCategoryKind? lastCategory = null;

                // 각 카테고리별 개수 사전 계산
                int[] catCounts = new int[5];
                for (int i = 0; i < sortedSkills.Count; i++)
                    catCounts[(int)ResolveSkillCategory(sortedSkills[i])]++;

                for (int i = 0; i < sortedSkills.Count; i++)
                {
                    var sp = sortedSkills[i];
                    SkillCategoryKind cat = ResolveSkillCategory(sp);

                    if (!lastCategory.HasValue || lastCategory.Value != cat)
                    {
                        lastCategory = cat;
                        if (i > 0) EditorGUILayout.Space(4f);
                        Rect hdrRect = EditorGUILayout.GetControlRect(false, 18f);
                        Color hc = GetCategoryBadgeColor(cat);
                        EditorGUI.DrawRect(hdrRect, new Color(hc.r * 0.35f, hc.g * 0.35f, hc.b * 0.35f, 0.92f));
                        EditorGUI.DrawRect(new Rect(hdrRect.x, hdrRect.y, 3f, hdrRect.height), hc);
                        var hdrStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                        {
                            normal = { textColor = Color.white },
                            padding = new RectOffset(8, 4, 1, 1)
                        };
                        string hdrSuffix = (cat == SkillCategoryKind.Preparation || cat == SkillCategoryKind.Prestige) ? " (굴림 없음)" : "";
                        GUI.Label(hdrRect, $"{GetCategoryLabel(cat)}{hdrSuffix}  ({catCounts[(int)cat]})", hdrStyle);
                    }

                    bool isSel = sp == selectedSkill;
                    Color catTint = GetCategoryBadgeColor(cat);
                    GUI.backgroundColor = isSel
                        ? new Color(0.28f, 0.56f, 0.92f)
                        : Color.Lerp(Color.white, catTint, 0.22f);

                    string baseName = string.IsNullOrEmpty(sp.DisplayName) ? sp.name : sp.DisplayName;
                    string tag = GetSkillInlineTag(sp, cat);
                    string charPrefix = characterFilter == "All" ? $"{GetCharacterShortTag(sp.CharacterKey)} " : "";
                    string rollBadge = FormatSkillRollBadge(sp, cat);
                    string label = string.IsNullOrEmpty(rollBadge)
                        ? $"{tag} {charPrefix}{baseName}"
                        : $"{tag} {charPrefix}{baseName}  {rollBadge}";

                    if (GUILayout.Button(label, EditorStyles.miniButtonLeft))
                    {
                        selectedSkill = sp;
                        selectedRollIndex = 0;
                        selectedEventIndex = -1;
                        selectedHitMarkerIndex = -1;
                        SyncPrefabsForCharacter(sp.CharacterKey);
                        previewRunner?.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                        previewRunner?.ApplyStagingPreviewPose(selectedSkill, GetSelectedSegment(), registry?.GlobalConfig, previewStagingOneSided);
                        RunValidation();
                    }
                }
                GUI.backgroundColor = Color.white;
            }
            EditorGUILayout.EndScrollView();

            if (selectedSkill != null)
            {
                bool isNoRollSkill = IsNoRollSkill(selectedSkill);
                SkillCategoryKind selCatLeft = ResolveSkillCategory(selectedSkill);
                EditorGUILayout.Space(4f);
                if (selectedSkill.HasWeaponFollowUp)
                {
                    EditorGUILayout.LabelField("무기별 공용 연출", EditorStyles.boldLabel);
                    previewFollowUpWeapon = (YujinWeaponType)EditorGUILayout.EnumPopup("미리보기 무기", previewFollowUpWeapon);
                    var shared = selectedSkill.ResolveWeaponFollowUp(previewFollowUpWeapon);
                    if (shared)
                    {
                        string lead = selectedSkill.HasLeadInClips
                            ? string.Join(" → ", selectedSkill.LeadInClips.FindAll(c => c != null && c.Clip).ConvertAll(c => c.Clip.name)) + " → "
                            : "";
                        EditorGUILayout.HelpBox(lead + shared.DisplayName + " · " + shared.RollSegments.Count + "구간\nSpace로 전체 재생. 공용 연출을 수정하면 연결된 모든 스킬에 반영됩니다.", MessageType.Info);
                        if (GUILayout.Button("공용 타임라인 열기"))
                        {
                            selectedSkill = shared;
                            selectedRollIndex = currentFrame = 0;
                            selectedEventIndex = selectedHitMarkerIndex = -1;
                            RunValidation();
                            GUIUtility.ExitGUI();
                        }
                    }
                }
                else if (isNoRollSkill)
                {
                    string catName = GetCategoryLabel(selCatLeft);
                    EditorGUILayout.LabelField($"{catName} 연출 구간 (굴림 없음)", EditorStyles.boldLabel);
                    var seg = GetSelectedSegment();
                    string rangeText = seg != null
                        ? (selCatLeft == SkillCategoryKind.Prestige && !seg.IsNonDamageRoll
                            ? $"단일 연출 재생 ({seg.StartFrame}~{seg.EndFrame}f, 타격 H={seg.HitFrame}f)\n위세는 합 굴림이 없으며, 타격 시점(H)과 VFX/SFX/카메라 이벤트를 타임라인에서 편집합니다."
                            : $"단일 연출 재생 ({seg.StartFrame}~{seg.EndFrame}f)\n{catName}은(는) 굴림·합이 없으며, 연출 구간(S~E)과 VFX/SFX/카메라 이벤트를 타임라인에서 편집합니다.")
                        : $"{catName}은(는) 굴림이 없습니다.";
                    EditorGUILayout.HelpBox(rangeText, MessageType.Info);
                }
                else
                {
                    EditorGUILayout.LabelField($"Roll Segments ({selectedSkill.RollSegments.Count})", EditorStyles.boldLabel);
                    for (int i = 0; i < selectedSkill.RollSegments.Count; i++)
                    {
                        var seg = selectedSkill.RollSegments[i];
                        bool isSel = i == selectedRollIndex;
                        GUI.backgroundColor = isSel ? new Color(0.95f, 0.72f, 0.25f) : Color.white;
                        if (GUILayout.Button($"Roll {seg.RollIndex}: {seg.Label} ({seg.StartFrame}-{seg.EndFrame}f)", EditorStyles.miniButton))
                        {
                            selectedRollIndex = i;
                            selectedEventIndex = -1;
                            selectedHitMarkerIndex = -1;
                            currentFrame = seg.StartFrame;
                            ScrubCurrentFrame();
                        }
                    }
                    GUI.backgroundColor = Color.white;

                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("+ Roll", EditorStyles.miniButton)) AddRollSegment();
                    if (GUILayout.Button("- Roll", EditorStyles.miniButton)) RemoveSelectedRollSegment();
                    if (GUILayout.Button("Dup", EditorStyles.miniButton)) DuplicateRollSegment();
                    if (GUILayout.Button("Auto Peaks", EditorStyles.miniButton)) AutoDetectRollPeaks();
                    EditorGUILayout.EndHorizontal();
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawCenterWorkspace()
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            float maxVpH = Mathf.Max(220f, position.height - 190f);
            viewportHeight = Mathf.Clamp(viewportHeight, 190f, maxVpH);
            DrawPreviewViewport();
            DrawHorizontalSplitter(ref isResizingViewportHeight, ref viewportHeight, 190f, maxVpH);
            DrawTimelineEditor();
            EditorGUILayout.EndVertical();
        }

        private void DrawVerticalSplitter(ref bool dragging, ref float size, float minSize, float maxSize, bool invertDelta)
        {
            Rect r = GUILayoutUtility.GetRect(5f, 5f, GUILayout.Width(5f), GUILayout.ExpandHeight(true));
            EditorGUIUtility.AddCursorRect(r, MouseCursor.ResizeHorizontal);
            EditorGUI.DrawRect(new Rect(r.x + 2f, r.y, 1f, r.height), dragging ? new Color(0.35f, 0.75f, 1f) : new Color(0.10f, 0.10f, 0.12f));

            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                dragging = true;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && dragging)
            {
                float delta = invertDelta ? -e.delta.x : e.delta.x;
                size = Mathf.Clamp(size + delta, minSize, maxSize);
                Repaint();
                e.Use();
            }
            else if ((e.type == EventType.MouseUp || e.rawType == EventType.MouseUp) && dragging)
            {
                dragging = false;
                e.Use();
            }
        }

        private void DrawHorizontalSplitter(ref bool dragging, ref float size, float minSize, float maxSize)
        {
            Rect r = GUILayoutUtility.GetRect(5f, 6f, GUILayout.Height(6f), GUILayout.ExpandWidth(true));
            EditorGUIUtility.AddCursorRect(r, MouseCursor.ResizeVertical);
            EditorGUI.DrawRect(new Rect(r.x, r.y + 2f, r.width, 2f), dragging ? new Color(0.35f, 0.75f, 1f) : new Color(0.24f, 0.24f, 0.28f));

            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                dragging = true;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && dragging)
            {
                size = Mathf.Clamp(size + e.delta.y, minSize, maxSize);
                Repaint();
                e.Use();
            }
            else if ((e.type == EventType.MouseUp || e.rawType == EventType.MouseUp) && dragging)
            {
                dragging = false;
                e.Use();
            }
        }

        private void DrawPreviewViewport()
        {
            EditorGUILayout.BeginVertical(GUI.skin.box, GUILayout.Height(viewportHeight));

            // Row 1: Prefabs & Forced Outcome Preset
            EditorGUILayout.BeginHorizontal();
            var prevAttPrefab = attackerPrefab;
            var prevDefPrefab = defenderPrefab;
            attackerPrefab = (GameObject)EditorGUILayout.ObjectField(new GUIContent("아군 프리팹", "미리보기 공격자(좌측) 캐릭터 프리팹"), attackerPrefab, typeof(GameObject), false);
            defenderPrefab = (GameObject)EditorGUILayout.ObjectField(new GUIContent("적군 프리팹", "미리보기 상대방(우측) 캐릭터 프리팹"), defenderPrefab, typeof(GameObject), false);
            if (attackerPrefab != prevAttPrefab && attackerPrefab != null)
                attackerReactions = ResolveReactionProfileForPrefab(attackerPrefab) ?? attackerReactions;
            if (defenderPrefab != prevDefPrefab && defenderPrefab != null)
                defenderReactions = ResolveReactionProfileForPrefab(defenderPrefab) ?? defenderReactions;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            previewPreset = (ForcedClashPreviewPreset)EditorGUILayout.Popup(
                new GUIContent("테스트 합 결과", "실제 전투 없이 아군 승리/패배/동률/잔여 일방공격 등 강제 합 결과를 지정해 미리보기합니다."),
                (int)previewPreset,
                PreviewPresetLabels);
            opponentSkill = (SkillPresentationSO)EditorGUILayout.ObjectField(
                new GUIContent("상대 테스트 스킬", "미리보기에서 상대방이 사용할 스킬입니다. 비워두면 현재 선택된 스킬로 테스트합니다."),
                opponentSkill,
                typeof(SkillPresentationSO),
                false);
            EditorGUILayout.EndHorizontal();

            // Row 2: Transport Controls
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("▶ 일방공격 (Space)", "현재 스킬에 지정한 예비동작 + Roll Segment 순서대로 일방공격을 재생합니다."), GUILayout.Width(130f)))
            {
                previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                previewRunner.StartOneSidedRollsPreview(selectedSkill, registry?.GlobalConfig, previewFollowUpWeapon);
            }
            if (GUILayout.Button("▶ 합 미리보기", GUILayout.Width(96f)))
            {
                previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                previewRunner.StartForcedClashPreview(selectedSkill, opponentSkill, previewPreset, registry?.GlobalConfig, previewFollowUpWeapon);
            }
            if (selectedSkill != null && selectedSkill.HasWeaponFollowUp)
            {
                GUILayout.Label("후속 무기:", GUILayout.Width(58f));
                previewFollowUpWeapon = (YujinWeaponType)EditorGUILayout.EnumPopup(previewFollowUpWeapon, GUILayout.Width(78f));
            }
            if (GUILayout.Button(previewRunner.IsPaused ? "Resume" : "Pause", GUILayout.Width(65f)))
                previewRunner.SetPaused(!previewRunner.IsPaused);
            if (GUILayout.Button("■ Stop", GUILayout.Width(60f)))
                previewRunner.StopPlayback();
            if (GUILayout.Button("< -1f", GUILayout.Width(48f))) { currentFrame = Mathf.Max(0, currentFrame - 1); ScrubCurrentFrame(); }
            if (GUILayout.Button("+1f >", GUILayout.Width(48f))) { currentFrame++; ScrubCurrentFrame(); }

            GUILayout.Label("Speed", GUILayout.Width(42f));
            previewRunner.PlaybackSpeed = EditorGUILayout.Slider(previewRunner.PlaybackSpeed, 0.1f, 3f, GUILayout.Width(95f));

            bool nextOneSided = GUILayout.Toggle(
                previewStagingOneSided,
                new GUIContent(previewStagingOneSided ? "위치: 일방공격" : "위치: 합 기준", "뷰포트 시작 위치 핸들이 일방공격 거리(Space)와 합 거리 중 어느 기준을 편집할지 전환합니다."),
                EditorStyles.miniButton,
                GUILayout.Width(92f));
            if (nextOneSided != previewStagingOneSided)
            {
                previewStagingOneSided = nextOneSided;
                if (!previewRunner.IsPlaying && selectedSkill != null)
                {
                    previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                    previewRunner.ApplyStagingPreviewPose(selectedSkill, GetSelectedSegment(), registry?.GlobalConfig, previewStagingOneSided);
                }
            }

            showPositionGizmos = GUILayout.Toggle(
                showPositionGizmos,
                new GUIContent("위치 핸들", "뷰포트 바닥에 원래 자리 / 전투 진입 경로 / 드래그 가능한 아군 시작 위치 핸들을 표시합니다."),
                EditorStyles.miniButton,
                GUILayout.Width(64f));

            if (GUILayout.Button(new GUIContent("오프셋 0", "선택된 굴림의 아군 시작 위치 오프셋을 (0,0,0)으로 초기화합니다."), EditorStyles.miniButton, GUILayout.Width(56f)) && selectedSkill != null)
            {
                var curSeg = GetSelectedSegment();
                if (curSeg != null)
                {
                    Undo.RecordObject(selectedSkill, "Reset Attacker Offset");
                    curSeg.AttackerOffset = Vector3.zero;
                    MarkSkillDirty();
                    previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                    previewRunner.ApplyStagingPreviewPose(selectedSkill, curSeg, registry?.GlobalConfig, previewStagingOneSided);
                    Repaint();
                }
            }

            if (GUILayout.Button(new GUIContent("Reset View", "뷰포트 카메라 회전·이동·줌·FOV·기울기를 기본값으로 초기화합니다."), GUILayout.Width(74f)))
            {
                previewRunner.ClearStaticShotPreview();
                previewRunner.ClearScrubCameraPose();
                previewRunner.OrbitYaw = 18f;
                previewRunner.OrbitPitch = 12f;
                previewRunner.OrbitDistance = 6.2f;
                previewRunner.OrbitFov = 40f;
                previewRunner.OrbitDutch = 0f;
                previewRunner.CameraTargetOffset = new Vector3(0f, 1.05f, 0f);
                Repaint();
            }
            GUILayout.FlexibleSpace();
            GUILayout.Label(previewRunner.StatusSummary, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();

            // Row 3: Cinemachine Camera Directing Bar (FOV, Dutch, Scrub Sync, 1-Click Cut Capture / Overwrite)
            EditorGUILayout.BeginHorizontal();
            bool prevSync = syncCameraOnScrub;
            GUI.backgroundColor = syncCameraOnScrub ? new Color(0.40f, 0.78f, 1f) : Color.white;
            syncCameraOnScrub = GUILayout.Toggle(
                syncCameraOnScrub,
                new GUIContent("카메라 연동 스크럽", "켜면 타임라인을 드래그할 때 해당 프레임의 카메라 컷과 블렌드 전환이 뷰포트에 즉시 반영됩니다."),
                EditorStyles.miniButton,
                GUILayout.Width(112f));
            GUI.backgroundColor = Color.white;
            if (syncCameraOnScrub != prevSync)
            {
                if (syncCameraOnScrub) ScrubCurrentFrame();
                else previewRunner.ClearScrubCameraPose();
                Repaint();
            }

            GUILayout.Label("FOV", GUILayout.Width(28f));
            float nextFov = EditorGUILayout.Slider(previewRunner.OrbitFov, 10f, 110f, GUILayout.Width(105f));
            if (!Mathf.Approximately(nextFov, previewRunner.OrbitFov))
            {
                previewRunner.ClearStaticShotPreview();
                previewRunner.ClearScrubCameraPose();
                previewRunner.OrbitFov = nextFov;
                Repaint();
            }

            GUILayout.Label("Dutch", GUILayout.Width(38f));
            float nextDutch = EditorGUILayout.Slider(previewRunner.OrbitDutch, -45f, 45f, GUILayout.Width(95f));
            if (!Mathf.Approximately(nextDutch, previewRunner.OrbitDutch))
            {
                previewRunner.ClearStaticShotPreview();
                previewRunner.ClearScrubCameraPose();
                previewRunner.OrbitDutch = nextDutch;
                Repaint();
            }

            GUILayout.Space(4f);
            GUI.backgroundColor = new Color(0.45f, 0.95f, 0.62f);
            if (GUILayout.Button(new GUIContent("+ 현재 뷰 새 컷 저장", "지금 뷰포트에서 보고 있는 카메라 위치·각도·FOV·Dutch를 CinemachineCamera로 Rig 프리팹에 추가하고 현재 프레임에 컷 이벤트를 꽂습니다."), EditorStyles.miniButton, GUILayout.Width(128f)) && selectedSkill != null)
            {
                CaptureViewportAsNewCameraCut();
            }
            GUI.backgroundColor = Color.white;

            var selSegForCam = GetSelectedSegment();
            PresentationEventData selCamEv = (selSegForCam != null && selectedEventIndex >= 0 && selectedEventIndex < selSegForCam.Events.Count)
                ? selSegForCam.Events[selectedEventIndex]
                : null;
            bool canOverwriteCut = selCamEv != null &&
                                   selCamEv.EventType == PresentationEventType.Camera &&
                                   selCamEv.CameraMode == PresentationCameraMode.CinemachineRig &&
                                   !string.IsNullOrWhiteSpace(selCamEv.CinemachineCameraKey) &&
                                   !string.Equals(selCamEv.CinemachineCameraKey, BattleCinemachineRigController.ReturnOverviewKey, StringComparison.OrdinalIgnoreCase) &&
                                   selectedSkill?.CameraRigPrefab != null;
            GUI.enabled = canOverwriteCut;
            if (GUILayout.Button(new GUIContent("현재 뷰로 선택 컷 덮어쓰기", "현재 뷰포트 카메라 구도(위치·각도·FOV·Dutch)로 선택된 CinemachineCamera 컷을 덮어씁니다."), EditorStyles.miniButton, GUILayout.Width(148f)))
            {
                OverwriteSelectedCameraCutWithViewport(selCamEv);
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            // Render Viewport Rect
            Rect viewRect = GUILayoutUtility.GetRect(100f, 120f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type == EventType.Repaint && viewRect.width > 10f && viewRect.height > 10f)
            {
                previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                previewRunner.RenderPreview((int)viewRect.width, (int)viewRect.height);
                if (previewRunner.PreviewTexture != null)
                    GUI.DrawTexture(viewRect, previewRunner.PreviewTexture, ScaleMode.ScaleToFit, false);
            }
            Rect imageRect = previewRunner.GetDrawnTextureRect(viewRect);
            if (Event.current.type == EventType.Repaint && showPositionGizmos && selectedSkill != null && imageRect.width > 10f && imageRect.height > 10f)
                DrawViewportPositionOverlay(imageRect);
            HandleViewportInput(viewRect, imageRect);

            EditorGUILayout.EndVertical();
        }

        private void DrawViewportPositionOverlay(Rect imageRect)
        {
            if (previewRunner == null || previewRunner.PreviewCamera == null)
                return;

            Vector3 attOrigin = previewRunner.AttackerOriginWorld;
            Vector3 defOrigin = previewRunner.DefenderOriginWorld;
            RollSegmentData overlaySeg = GetSelectedSegment();
            bool isOriginChargeScrub = !previewRunner.IsPlaying && overlaySeg != null && overlaySeg.EnableChargeMovement;
            Vector3 attPos = isOriginChargeScrub ? previewRunner.StagedAttackerWorldPos : previewRunner.CurrentAttackerWorldPos;
            Vector3 defPos = isOriginChargeScrub ? previewRunner.StagedDefenderWorldPos : previewRunner.CurrentDefenderWorldPos;

            bool hasAttOrigin = previewRunner.TryWorldToGui(imageRect, attOrigin, out Vector2 attOriginGui);
            bool hasDefOrigin = previewRunner.TryWorldToGui(imageRect, defOrigin, out Vector2 defOriginGui);
            bool hasAttPos = previewRunner.TryWorldToGui(imageRect, attPos, out Vector2 attPosGui);
            bool hasDefPos = previewRunner.TryWorldToGui(imageRect, defPos, out Vector2 defPosGui);

            GUI.BeginClip(imageRect);
            Vector2 offset = new Vector2(-imageRect.x, -imageRect.y);
            attOriginGui += offset;
            defOriginGui += offset;
            attPosGui += offset;
            defPosGui += offset;

            Handles.BeginGUI();

            // 1. Original spawn markers (아군 원래 자리 / 적군 원래 자리)
            if (hasAttOrigin)
            {
                Handles.color = new Color(0.28f, 0.62f, 1f, 0.85f);
                Handles.DrawSolidDisc(attOriginGui, Vector3.forward, 5.5f);
                Handles.DrawWireDisc(attOriginGui, Vector3.forward, 9.5f);
                DrawViewportTag(new Vector2(attOriginGui.x, attOriginGui.y + 12f), "아군 원래 자리", new Color(0.18f, 0.36f, 0.62f, 0.85f));
            }

            if (hasDefOrigin)
            {
                Handles.color = new Color(1f, 0.36f, 0.36f, 0.85f);
                Handles.DrawSolidDisc(defOriginGui, Vector3.forward, 5.5f);
                Handles.DrawWireDisc(defOriginGui, Vector3.forward, 9.5f);
                DrawViewportTag(new Vector2(defOriginGui.x, defOriginGui.y + 12f), "적군 원래 자리", new Color(0.60f, 0.20f, 0.20f, 0.85f));
            }

            // 2. Approach path line (아군 원래 자리 -> 아군 시작 위치)
            float approachDist = Vector3.Distance(new Vector3(attOrigin.x, 0f, attOrigin.z), new Vector3(attPos.x, 0f, attPos.z));
            if (hasAttOrigin && hasAttPos && approachDist > 0.08f)
            {
                Handles.color = new Color(0.20f, 0.90f, 1f, 0.90f);
                Handles.DrawAAPolyLine(2.5f, new Vector3(attOriginGui.x, attOriginGui.y, 0f), new Vector3(attPosGui.x, attPosGui.y, 0f));
                Vector2 mid = (attOriginGui + attPosGui) * 0.5f;
                string moveLabel = isOriginChargeScrub ? $"클립 돌진 {approachDist:F2}m" : $"전투 이동 {approachDist:F2}m";
                DrawViewportTag(new Vector2(mid.x, mid.y - 14f), moveLabel, new Color(0.08f, 0.42f, 0.52f, 0.88f));
            }

            // 3. Attack/Clash spacing line (아군 시작 위치 <-> 적군 위치)
            float spacingDist = Vector3.Distance(new Vector3(attPos.x, 0f, attPos.z), new Vector3(defPos.x, 0f, defPos.z));
            if (hasAttPos && hasDefPos)
            {
                Handles.color = new Color(1f, 0.82f, 0.25f, 0.85f);
                Handles.DrawAAPolyLine(2f, new Vector3(attPosGui.x, attPosGui.y, 0f), new Vector3(defPosGui.x, defPosGui.y, 0f));
                Vector2 mid = (attPosGui + defPosGui) * 0.5f;
                DrawViewportTag(new Vector2(mid.x, mid.y + 10f), $"거리 {spacingDist:F2}m", new Color(0.45f, 0.35f, 0.08f, 0.88f));
            }

            // 4. Draggable Attacker Start-Position Handle (when not playing)
            if (hasAttPos && !previewRunner.IsPlaying)
            {
                bool inPlaceOnly = selectedSkill != null && selectedSkill.IsRangedSkill;
                Vector2 localMouse = Event.current.mousePosition;
                bool hovered = Vector2.Distance(localMouse, attPosGui) <= 18f;
                Color handleCol = (isDraggingStartPos || hovered)
                    ? new Color(1f, 0.92f, 0.20f, 0.98f)
                    : (inPlaceOnly ? new Color(0.35f, 0.80f, 1f, 0.95f) : new Color(0.20f, 1f, 0.58f, 0.95f));

                Handles.color = handleCol;
                Handles.DrawSolidDisc(attPosGui, Vector3.forward, isDraggingStartPos ? 10f : 8f);
                Handles.color = Color.white;
                Handles.DrawWireDisc(attPosGui, Vector3.forward, isDraggingStartPos ? 14f : 12f);
                Handles.DrawAAPolyLine(2f, new Vector3(attPosGui.x - 14f, attPosGui.y, 0f), new Vector3(attPosGui.x + 14f, attPosGui.y, 0f));
                Handles.DrawAAPolyLine(2f, new Vector3(attPosGui.x, attPosGui.y - 14f, 0f), new Vector3(attPosGui.x, attPosGui.y + 14f, 0f));

                string handleLabel = isDraggingStartPos
                    ? $"시작 위치 이동 중 (거리 {spacingDist:F2}m)"
                    : (inPlaceOnly ? "◆ 제자리 재생 (이동 없음)" : "◆ 아군 시작 위치 (드래그)");
                DrawViewportTag(new Vector2(attPosGui.x, attPosGui.y - 24f), handleLabel,
                    isDraggingStartPos ? new Color(0.65f, 0.45f, 0.05f, 0.95f)
                    : (inPlaceOnly ? new Color(0.10f, 0.36f, 0.56f, 0.92f) : new Color(0.08f, 0.45f, 0.25f, 0.92f)));
            }

            Handles.EndGUI();

            // 5. Top-left Live Phase / Camera Scrub Badge
            if (previewRunner.IsPlaying && !string.IsNullOrEmpty(previewRunner.CurrentPhaseLabel))
            {
                Color badgeBg = (previewRunner.CurrentPhaseLabel.Contains("이동") || previewRunner.CurrentPhaseLabel.Contains("진입"))
                    ? new Color(0.08f, 0.50f, 0.65f, 0.92f)
                    : (previewRunner.CurrentPhaseLabel.Contains("후퇴")
                        ? new Color(0.15f, 0.55f, 0.30f, 0.92f)
                        : (previewRunner.CurrentPhaseLabel.Contains("HIT")
                            ? new Color(0.78f, 0.18f, 0.18f, 0.95f)
                            : new Color(0.58f, 0.42f, 0.10f, 0.92f)));
                Rect badgeRect = new Rect(10f, 8f, 220f, 22f);
                EditorGUI.DrawRect(badgeRect, badgeBg);
                var st = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
                GUI.Label(badgeRect, previewRunner.CurrentPhaseLabel, st);
            }
            else if (!string.IsNullOrEmpty(previewRunner.ActiveScrubCameraLabel))
            {
                Rect badgeRect = new Rect(10f, 8f, 260f, 22f);
                EditorGUI.DrawRect(badgeRect, new Color(0.68f, 0.38f, 0.08f, 0.90f));
                var st = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
                GUI.Label(badgeRect, $"[카메라 연동] {previewRunner.ActiveScrubCameraLabel}", st);
            }

            // 6. Subtle bottom-left control hint
            Rect hintRect = new Rect(8f, imageRect.height - 20f, Mathf.Min(imageRect.width - 16f, 520f), 18f);
            EditorGUI.DrawRect(hintRect, new Color(0f, 0f, 0f, 0.48f));
            var hintStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.88f, 0.90f, 0.94f) }, padding = new RectOffset(6, 4, 1, 1) };
            GUI.Label(hintRect, "초록 핸들 드래그: 아군 시작 위치 지정 | 좌/우드래그: 회전 | Shift+우클릭/휠드래그: 이동 | 휠: 줌", hintStyle);

            GUI.EndClip();
        }

        private static void DrawViewportTag(Vector2 center, string text, Color bgColor)
        {
            var style = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            Vector2 sz = style.CalcSize(new GUIContent(text));
            Rect r = new Rect(center.x - (sz.x + 10f) * 0.5f, center.y - (sz.y + 4f) * 0.5f, sz.x + 10f, sz.y + 4f);
            EditorGUI.DrawRect(r, bgColor);
            GUI.Label(r, text, style);
        }

        private void HandleViewportInput(Rect viewRect, Rect imageRect)
        {
            Event e = Event.current;
            if (!viewRect.Contains(e.mousePosition) && !isOrbitingViewport && !isPanningViewport && !isDraggingStartPos)
                return;

            if (e.type == EventType.MouseDown && viewRect.Contains(e.mousePosition))
            {
                // 1. Check draggable Attacker Start-Position handle first on Left-Click
                RollSegmentData inputSeg = GetSelectedSegment();
                Vector3 handleWorld = (inputSeg != null && inputSeg.EnableChargeMovement)
                    ? previewRunner.StagedAttackerWorldPos
                    : previewRunner.CurrentAttackerWorldPos;
                if (e.button == 0 && !e.shift && !e.alt && showPositionGizmos && selectedSkill != null &&
                    !previewRunner.IsPlaying &&
                    previewRunner.TryWorldToGui(imageRect, handleWorld, out Vector2 handleGui) &&
                    Vector2.Distance(e.mousePosition, handleGui) <= 18f)
                {
                    isDraggingStartPos = true;
                    isOrbitingViewport = false;
                    isPanningViewport = false;
                    Undo.RecordObject(selectedSkill, "Drag Attacker Start Position");
                    e.Use();
                    return;
                }

                // 2. Shift + 우클릭 또는 휠클릭 드래그 = 화면 이동(Pan)
                if ((e.button == 1 && e.shift) || e.button == 2)
                {
                    isPanningViewport = true;
                    isOrbitingViewport = false;
                    isDraggingStartPos = false;
                    e.Use();
                }
                else if (e.button == 0 || e.button == 1)
                {
                    isOrbitingViewport = true;
                    isPanningViewport = false;
                    isDraggingStartPos = false;
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseDrag && isDraggingStartPos)
            {
                if (selectedSkill != null && previewRunner.TryGuiToFloorWorld(imageRect, e.mousePosition, out Vector3 hitPos))
                {
                    ApplyDraggedStartPosition(hitPos, e.shift);
                    Repaint();
                }
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && isPanningViewport)
            {
                previewRunner.ClearStaticShotPreview();
                previewRunner.ClearScrubCameraPose();
                Quaternion camRot = Quaternion.Euler(previewRunner.OrbitPitch, previewRunner.OrbitYaw, 0f);
                Vector3 right = camRot * Vector3.right;
                Vector3 up = camRot * Vector3.up;
                float panScale = Mathf.Max(0.0012f, previewRunner.OrbitDistance * 0.0018f);
                previewRunner.CameraTargetOffset += (-right * e.delta.x + up * e.delta.y) * panScale;
                Repaint();
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && isOrbitingViewport)
            {
                previewRunner.ClearStaticShotPreview();
                previewRunner.ClearScrubCameraPose();
                previewRunner.OrbitYaw += e.delta.x * 0.5f;
                previewRunner.OrbitPitch = Mathf.Clamp(previewRunner.OrbitPitch + e.delta.y * 0.35f, -75f, 85f);
                Repaint();
                e.Use();
            }
            else if ((e.type == EventType.MouseUp || e.rawType == EventType.MouseUp) &&
                     (isOrbitingViewport || isPanningViewport || isDraggingStartPos))
            {
                bool wasDraggingPos = isDraggingStartPos;
                isOrbitingViewport = false;
                isPanningViewport = false;
                isDraggingStartPos = false;
                if (wasDraggingPos)
                    RunValidation();
                e.Use();
            }
            else if (e.type == EventType.ScrollWheel && viewRect.Contains(e.mousePosition))
            {
                previewRunner.ClearStaticShotPreview();
                previewRunner.ClearScrubCameraPose();
                float step = Mathf.Max(0.05f, previewRunner.OrbitDistance * 0.12f);
                previewRunner.OrbitDistance = Mathf.Clamp(previewRunner.OrbitDistance + e.delta.y * step, 0.15f, 60f);
                Repaint();
                e.Use();
            }
            else if (e.type == EventType.MouseMove && showPositionGizmos && !previewRunner.IsPlaying && viewRect.Contains(e.mousePosition))
            {
                // Repaint on hover near handle for crisp yellow highlight feedback
                RollSegmentData hoverSeg = GetSelectedSegment();
                Vector3 hoverHandleWorld = (hoverSeg != null && hoverSeg.EnableChargeMovement)
                    ? previewRunner.StagedAttackerWorldPos
                    : previewRunner.CurrentAttackerWorldPos;
                if (previewRunner.TryWorldToGui(imageRect, hoverHandleWorld, out Vector2 handleGui) &&
                    Vector2.Distance(e.mousePosition, handleGui) <= 26f)
                {
                    Repaint();
                }
            }
        }

        private void ApplyDraggedStartPosition(Vector3 floorHitWorld, bool freeLateralOffset)
        {
            RollSegmentData seg = GetSelectedSegment();
            if (selectedSkill == null || seg == null || previewRunner == null)
                return;

            Vector3 p1 = previewRunner.AttackerOriginWorld;
            Vector3 p2 = previewRunner.DefenderOriginWorld;
            Vector3 dir = p2 - p1;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.right;
            dir.Normalize();
            Vector3 lateralAxis = Vector3.Cross(Vector3.up, dir); // qForward * Vector3.right
            Vector3 mid = (p1 + p2) * 0.5f;

            // Clamp within sensible preview stage bounds
            Vector3 relFromMid = floorHitWorld - mid;
            float fwdFromMid = Mathf.Clamp(Vector3.Dot(relFromMid, dir), -5.5f, 4.5f);
            float lateral = Mathf.Clamp(Vector3.Dot(relFromMid, lateralAxis), -3.0f, 3.0f);
            if (!freeLateralOffset && Mathf.Abs(lateral) < 0.18f)
                lateral = 0f;
            lateral = Mathf.Round(lateral * 100f) / 100f;

            Undo.RecordObject(selectedSkill, "Visual Set Attacker Start Position");

            if (selectedSkill.IsRangedSkill ||
                selectedSkill.PositionAnchor == PresentationPositionAnchor.AttackerOrigin ||
                selectedSkill.PositionAnchor == PresentationPositionAnchor.CurrentPosition)
            {
                // 제자리/원거리 계열: 아군 원래 자리 기준 오프셋으로 직접 이동
                Vector3 fromOrigin = floorHitWorld - p1;
                float offZ = Mathf.Round(Mathf.Clamp(Vector3.Dot(fromOrigin, dir), -3.5f, 6.0f) * 100f) / 100f;
                seg.AttackerOffset = new Vector3(lateral, seg.AttackerOffset.y, offZ);
            }
            else if (previewStagingOneSided || selectedSkill.PositionAnchor == PresentationPositionAnchor.TargetRelative)
            {
                // 일방공격 / 적 기준: 적군(p2)으로부터의 공격 거리를 직접 조절
                float newDist = Mathf.Clamp(Vector3.Dot(p2 - floorHitWorld, dir), 0.4f, 7.5f);
                newDist = Mathf.Round(newDist * 100f) / 100f;
                selectedSkill.DefaultAttackDistance = newDist;
                if (seg.ClashDistanceOverride > 0.01f)
                    seg.ClashDistanceOverride = newDist;
                seg.AttackerOffset = new Vector3(lateral, seg.AttackerOffset.y, 0f);
            }
            else
            {
                // 합 기준 (ClashMidpoint): 중앙(mid)에서 아군 위치까지 거리의 2배 = 합 거리
                float halfDist = Mathf.Clamp(-fwdFromMid, 0.25f, 4.0f);
                float newDist = Mathf.Round(halfDist * 2f * 100f) / 100f;
                selectedSkill.DefaultClashDistance = newDist;
                if (seg.ClashDistanceOverride > 0.01f)
                    seg.ClashDistanceOverride = newDist;
                seg.AttackerOffset = new Vector3(lateral, seg.AttackerOffset.y, 0f);
            }

            MarkSkillDirty();
            ScrubCurrentFrame();
        }

        private void DrawTimelineEditor()
        {
            EditorGUILayout.BeginVertical(GUI.skin.box, GUILayout.ExpandHeight(true));

            RollSegmentData seg = GetSelectedSegment();
            if (selectedSkill == null || seg == null)
            {
                EditorGUILayout.HelpBox("좌측 Skill Library에서 스킬과 Roll Segment를 선택하세요.", MessageType.Info);
                EditorGUILayout.EndVertical();
                return;
            }

            float fps = seg.ResolveSampleRate(selectedSkill.DefaultClip);
            int totalFrames = Mathf.Max(seg.EndFrame + 10, seg.ResolveTotalClipFrames(selectedSkill.DefaultClip));
            SkillCategoryKind tlCat = ResolveSkillCategory(selectedSkill);
            bool isNoRollSkill = IsNoRollSkill(selectedSkill);
            bool hasSlowPoint = seg.HasSlowMarker;
            bool hasHitPoint = seg.HasHitMarker;

            // Timeline Header Bar
            EditorGUILayout.BeginHorizontal();
            string optTag = (!hasSlowPoint && !hasHitPoint) ? " · S~E"
                : (!hasSlowPoint ? " · Slow 없음"
                : (!hasHitPoint ? " · Hit 없음" : ""));
            string timelineTitle = isNoRollSkill
                ? $"Timeline — [{GetCategoryLabel(tlCat)}] {selectedSkill.DisplayName}{optTag} | Frame {currentFrame} ({currentFrame / fps:F2}s @ {fps:F0}fps)"
                : $"Timeline — Roll {seg.RollIndex} ({seg.Label}{optTag}) | Frame {currentFrame} ({currentFrame / fps:F2}s @ {fps:F0}fps)";
            EditorGUILayout.LabelField(timelineTitle, EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            snapToFrame = GUILayout.Toggle(snapToFrame, "Snap", EditorStyles.miniButton, GUILayout.Width(42f));
            GUILayout.Label("Zoom", GUILayout.Width(34f));
            pixelsPerFrame = GUILayout.HorizontalSlider(pixelsPerFrame, 2.5f, 20f, GUILayout.Width(80f));

            // Slow (SL) 추가/제거 버튼
            GUI.backgroundColor = hasSlowPoint ? new Color(1f, 0.78f, 0.35f) : new Color(0.65f, 0.85f, 0.65f);
            if (GUILayout.Button(hasSlowPoint ? "- Slow" : "+ Slow", EditorStyles.miniButton, GUILayout.Width(54f)))
            {
                Undo.RecordObject(selectedSkill, hasSlowPoint ? "Delete Slow Marker" : "Add Slow Marker");
                seg.HasSlowMarker = !hasSlowPoint;
                if (seg.HasSlowMarker)
                {
                    int maxBound = seg.HasHitMarker ? Mathf.Max(seg.StartFrame, seg.HitFrame) : seg.EndFrame;
                    seg.SlowFrame = Mathf.Clamp(currentFrame, seg.StartFrame, maxBound);
                }
                MarkSkillDirty();
                RunValidation();
            }

            // Hit (H) 추가/제거 버튼
            GUI.backgroundColor = hasHitPoint ? new Color(1f, 0.55f, 0.55f) : new Color(0.65f, 0.85f, 0.65f);
            if (GUILayout.Button(hasHitPoint ? "- Hit" : "+ Hit", EditorStyles.miniButton, GUILayout.Width(48f)))
            {
                Undo.RecordObject(selectedSkill, hasHitPoint ? "Delete Hit Marker" : "Add Hit Marker");
                seg.HasHitMarker = !hasHitPoint;
                if (seg.HasHitMarker)
                {
                    int minBound = seg.HasSlowMarker ? seg.SlowFrame : seg.StartFrame;
                    seg.HitFrame = Mathf.Clamp(currentFrame, minBound, seg.EndFrame);
                }
                else
                {
                    seg.HitMarkers?.Clear();
                    selectedHitMarkerIndex = -1;
                }
                MarkSkillDirty();
                RunValidation();
            }
            GUI.backgroundColor = Color.white;

            if (hasHitPoint && GUILayout.Button("+ HitMarker", EditorStyles.miniButton, GUILayout.Width(76f)))
            {
                Undo.RecordObject(selectedSkill, "Add Hit Marker");
                seg.HitMarkers.Add(new PresentationHitMarkerData { MarkerId = $"hit_{seg.HitMarkers.Count}", Frame = Mathf.Clamp(currentFrame, seg.StartFrame, seg.EndFrame), AppliesCombatDamage = seg.HitMarkers.Count == 0 });
                selectedHitMarkerIndex = seg.HitMarkers.Count - 1;
                ShowPage(5);
                selectedEventIndex = -1;
                MarkSkillDirty();
                RunValidation();
            }
            if (GUILayout.Button("+ Event", EditorStyles.miniButton, GUILayout.Width(58f)))
            {
                Undo.RecordObject(selectedSkill, "Add Presentation Event");
                seg.Events.Add(new PresentationEventData { DisplayName = $"Event_{seg.Events.Count}", TriggerFrame = Mathf.Clamp(currentFrame, seg.StartFrame, seg.EndFrame), EventType = PresentationEventType.Vfx });
                selectedEventIndex = seg.Events.Count - 1;
                ShowPage(6);
                selectedHitMarkerIndex = -1;
                MarkSkillDirty();
                RunValidation();
            }
            EditorGUILayout.EndHorizontal();

            // Track Canvas
            const float labelColWidth = 125f;
            float contentWidth = Mathf.Max(600f, totalFrames * pixelsPerFrame + 40f);
            float trackHeight = 24f;
            int eventRows = Mathf.Max(1, seg.Events.Count);
            int baseTrackCount = hasHitPoint ? 3 : 2;
            float totalHeight = 26f + trackHeight * (baseTrackCount + eventRows) + 20f;

            // Middle-mouse drag pan & Ctrl+Wheel zoom across the entire Timeline viewport
            Rect scrollOuterRect = EditorGUILayout.BeginVertical(GUILayout.ExpandHeight(true));
            HandleTimelinePanAndZoom(scrollOuterRect);
            contentWidth=Mathf.Max(contentWidth,scrollOuterRect.width*1.35f-labelColWidth);

            timelineScroll = EditorGUILayout.BeginScrollView(timelineScroll, true, true);
            Rect canvasRect = GUILayoutUtility.GetRect(labelColWidth + contentWidth, totalHeight);
            Rect trackArea = new Rect(canvasRect.x + labelColWidth, canvasRect.y, contentWidth, totalHeight);

            // Background
            EditorGUI.DrawRect(canvasRect, new Color(0.15f, 0.15f, 0.17f));
            EditorGUI.DrawRect(new Rect(canvasRect.x, canvasRect.y, labelColWidth, totalHeight), new Color(0.19f, 0.19f, 0.22f));

            // Frame Ruler
            Rect rulerRect = new Rect(trackArea.x, canvasRect.y, trackArea.width, 24f);
            EditorGUI.DrawRect(rulerRect, new Color(0.22f, 0.22f, 0.25f));
            int step = pixelsPerFrame < 5f ? 10 : 5;
            for (int f = 0; f <= totalFrames; f += step)
            {
                float x = rulerRect.x + f * pixelsPerFrame;
                EditorGUI.DrawRect(new Rect(x, rulerRect.y + 14f, 1f, 10f), new Color(0.6f, 0.6f, 0.6f, 0.5f));
                EditorGUI.DrawRect(new Rect(x, rulerRect.yMax, 1f, totalHeight - 24f), new Color(1f, 1f, 1f, 0.05f));
                GUI.Label(new Rect(x + 2f, rulerRect.y + 2f, 36f, 16f), f.ToString(), EditorStyles.miniLabel);
            }

            float y = rulerRect.yMax + 2f;

            // Track 1: Animation Clip Track
            DrawTrackRowLabel(canvasRect.x, y, labelColWidth, trackHeight, "Animation Clip");
            AnimationClip clip = seg.ResolveClip(selectedSkill.DefaultClip);
            int clipFrames = seg.ResolveTotalClipFrames(selectedSkill.DefaultClip);
            Rect clipRect = new Rect(trackArea.x, y + 2f, clipFrames * pixelsPerFrame, trackHeight - 4f);
            EditorGUI.DrawRect(clipRect, new Color(0.24f, 0.42f, 0.64f, 0.85f));
            GUI.Label(new Rect(clipRect.x + 6f, clipRect.y + 2f, clipRect.width - 8f, clipRect.height), clip != null ? clip.name : "(Missing Clip)", EditorStyles.whiteMiniLabel);
            y += trackHeight;

            // Track 2: Segment Zones — Start~End 필수, Slow(SL)와 Hit(H)는 선택 사항으로 자유롭게 추가/삭제 가능
            string segRowLabel = isNoRollSkill ? "연출 구간" : "Roll Segment";
            DrawTrackRowLabel(canvasRect.x, y, labelColWidth, trackHeight, segRowLabel);
            {
                float sx = trackArea.x + seg.StartFrame * pixelsPerFrame;
                float slx = trackArea.x + seg.SlowFrame * pixelsPerFrame;
                float hx = trackArea.x + seg.HitFrame * pixelsPerFrame;
                float ex = trackArea.x + seg.EndFrame * pixelsPerFrame;

                if (hasSlowPoint && hasHitPoint)
                {
                    EditorGUI.DrawRect(new Rect(sx, y + 3f, Mathf.Max(2f, slx - sx), trackHeight - 6f), new Color(0.25f, 0.65f, 0.85f, 0.85f));
                    EditorGUI.DrawRect(new Rect(slx, y + 3f, Mathf.Max(2f, hx - slx), trackHeight - 6f), new Color(0.95f, 0.72f, 0.18f, 0.90f));
                    EditorGUI.DrawRect(new Rect(hx, y + 3f, Mathf.Max(2f, ex - hx), trackHeight - 6f), new Color(0.85f, 0.28f, 0.28f, 0.85f));
                }
                else if (hasSlowPoint && !hasHitPoint)
                {
                    EditorGUI.DrawRect(new Rect(sx, y + 3f, Mathf.Max(2f, slx - sx), trackHeight - 6f), new Color(0.25f, 0.65f, 0.85f, 0.85f));
                    EditorGUI.DrawRect(new Rect(slx, y + 3f, Mathf.Max(2f, ex - slx), trackHeight - 6f), new Color(0.26f, 0.74f, 0.52f, 0.85f));
                }
                else if (!hasSlowPoint && hasHitPoint)
                {
                    Color preHitCol = tlCat == SkillCategoryKind.Prestige
                        ? new Color(0.88f, 0.68f, 0.22f, 0.85f)
                        : new Color(0.25f, 0.65f, 0.85f, 0.85f);
                    EditorGUI.DrawRect(new Rect(sx, y + 3f, Mathf.Max(2f, hx - sx), trackHeight - 6f), preHitCol);
                    EditorGUI.DrawRect(new Rect(hx, y + 3f, Mathf.Max(2f, ex - hx), trackHeight - 6f), new Color(0.85f, 0.28f, 0.28f, 0.85f));
                }
                else
                {
                    Color soloCol = tlCat == SkillCategoryKind.Prestige
                        ? new Color(0.88f, 0.68f, 0.22f, 0.85f)
                        : new Color(0.22f, 0.72f, 0.48f, 0.85f);
                    EditorGUI.DrawRect(new Rect(sx, y + 3f, Mathf.Max(2f, ex - sx), trackHeight - 6f), soloCol);
                }

                DrawMarkerHandle(sx, y, trackHeight, "S", Color.cyan, DragTargetKind.StartMarker);
                if (hasSlowPoint)
                    DrawMarkerHandle(slx, y, trackHeight, "SL", Color.yellow, DragTargetKind.SlowMarker);
                if (hasHitPoint)
                    DrawMarkerHandle(hx, y, trackHeight, "H", new Color(1f, 0.35f, 0.35f), DragTargetKind.HitMarker);
                DrawMarkerHandle(ex, y, trackHeight, "E", Color.white, DragTargetKind.EndMarker);
                y += trackHeight;
            }

            // Track 3: Hit Markers Track (타격 포인트가 있는 구간에만 표시)
            if (hasHitPoint)
            {
                DrawTrackRowLabel(canvasRect.x, y, labelColWidth, trackHeight, $"Hit Markers ({seg.HitMarkers.Count})");
                for (int m = 0; m < seg.HitMarkers.Count; m++)
                {
                    var hm = seg.HitMarkers[m];
                    float mx = trackArea.x + hm.Frame * pixelsPerFrame;
                    Rect mr = new Rect(mx - 6f, y + 4f, 12f, trackHeight - 8f);
                    EditorGUI.DrawRect(mr, hm.AppliesCombatDamage ? new Color(1f, 0.25f, 0.25f) : new Color(1f, 0.65f, 0.2f));
                    if (m == selectedHitMarkerIndex)
                        EditorGUI.DrawRect(new Rect(mr.x - 1f, mr.y - 1f, mr.width + 2f, 2f), Color.white);
                    if (Event.current.type == EventType.MouseDown && Event.current.button==0 && mr.Contains(Event.current.mousePosition))
                    {
                        selectedHitMarkerIndex = m;
                ShowPage(5);
                        selectedEventIndex = -1;
                        Event.current.Use();
                    }
                }
                y += trackHeight;
            }

            // Tracks 4..N: Presentation Events
            for (int e = 0; e < seg.Events.Count; e++)
            {
                var ev = seg.Events[e];
                DrawTrackRowLabel(canvasRect.x, y, labelColWidth, trackHeight, $"{ev.EventType}: {ev.DisplayName}");
                float evX = trackArea.x + ev.TriggerFrame * pixelsPerFrame;
                float evW = ev.IsContinuous ? Mathf.Max(14f, ev.DurationFrames * pixelsPerFrame) : 14f;
                Rect evRect = new Rect(evX, y + 3f, evW, trackHeight - 6f);
                Color evColor = GetEventColor(ev.EventType);
                EditorGUI.DrawRect(evRect, evColor);
                if (e == selectedEventIndex)
                    EditorGUI.DrawRect(new Rect(evRect.x, evRect.y, evRect.width, 2f), Color.white);

                if (Event.current.type == EventType.MouseDown && Event.current.button==0 && evRect.Contains(Event.current.mousePosition))
                {
                    selectedEventIndex = e;
                ShowPage(6);
                    selectedHitMarkerIndex = -1;
                    activeDrag = DragTargetKind.EventTrigger;
                    dragEventIndex = e;
                    Event.current.Use();
                }
                y += trackHeight;
            }

            // Playhead vertical line
            float playheadX = trackArea.x + currentFrame * pixelsPerFrame;
            EditorGUI.DrawRect(new Rect(playheadX - 1f, canvasRect.y, 2f, totalHeight), new Color(1f, 0.92f, 0.2f, 0.95f));

            // Handle ruler scrub + marker dragging
            HandleTimelineMouse(rulerRect, trackArea, seg, totalFrames);

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndVertical();
        }

        void SetEditorMode(bool presentation)
        {
            classic=presentation;
            titleContent=new GUIContent(presentation?"Skill Presentation Editor":"Skill Cinematic Editor");
            needPose=true;
            if(panControl!=0 && GUIUtility.hotControl==panControl)GUIUtility.hotControl=0;
            panControl=0;
        }

        void PanTimeline(Rect area, bool strip, int rows=0)
        {
            var e=Event.current;
            int id=GUIUtility.GetControlID(0x534B504E,FocusType.Passive,area);
            if(e.type==EventType.MouseDown && e.button==2 && area.Contains(e.mousePosition) && GUIUtility.hotControl==0){
                panControl=GUIUtility.hotControl=id;
                trackPanRemainder=0;
                e.Use();
            }
            if(panControl!=id || GUIUtility.hotControl!=id)return;
            EditorGUIUtility.AddCursorRect(area,MouseCursor.Pan,id);
            if(e.rawType==EventType.MouseUp || e.type==EventType.Ignore || (e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape)){
                GUIUtility.hotControl=panControl=0;
                if(e.type!=EventType.Ignore)e.Use();
            }else if(e.type==EventType.MouseDrag){
                if(strip){
                    pan-=e.delta.x;
                    trackPanRemainder-=e.delta.y;
                    int offset=(int)(trackPanRemainder/29);
                    firstRow=Mathf.Clamp(firstRow+offset,0,Mathf.Max(0,rows-5));
                    trackPanRemainder-=offset*29;
                }else{
                    timelineScroll=Vector2.Max(Vector2.zero,timelineScroll-e.delta);
                }
                Repaint();e.Use();
            }
        }

        private void HandleTimelinePanAndZoom(Rect viewportRect)
        {
            PanTimeline(viewportRect,false);
            Event e=Event.current;
            if (e.type == EventType.ScrollWheel && e.control && viewportRect.Contains(e.mousePosition))























            {
                pixelsPerFrame = Mathf.Clamp(pixelsPerFrame - e.delta.y * 0.6f, 2.5f, 20f);
                Repaint();
                e.Use();
            }
        }

        private void DrawTrackRowLabel(float x, float y, float width, float height, string label)
        {
            EditorGUI.DrawRect(new Rect(x, y + height - 1f, width, 1f), new Color(0f, 0f, 0f, 0.35f));
            GUI.Label(new Rect(x + 6f, y + 3f, width - 10f, height - 4f), label, EditorStyles.miniLabel);
        }

        private void DrawMarkerHandle(float x, float y, float h, string tag, Color color, DragTargetKind kind)
        {
            Rect r = new Rect(x - 9f, y + 1f, 18f, h - 2f);
            EditorGUI.DrawRect(r, color);
            var st = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.black }, fontStyle = FontStyle.Bold };
            GUI.Label(r, tag, st);
            if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
            {
                activeDrag = kind;
                Event.current.Use();
            }
        }

        private void HandleTimelineMouse(Rect rulerRect, Rect trackArea, RollSegmentData seg, int totalFrames)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button==0 && rulerRect.Contains(e.mousePosition))
            {
                activeDrag = DragTargetKind.Playhead;
                UpdateDragFrame(e.mousePosition.x, trackArea.x, seg, totalFrames);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && activeDrag != DragTargetKind.None)
            {
                UpdateDragFrame(e.mousePosition.x, trackArea.x, seg, totalFrames);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && activeDrag != DragTargetKind.None)
            {
                activeDrag = DragTargetKind.None;
                dragEventIndex = -1;
                RunValidation();
                e.Use();
            }
        }

        private void UpdateDragFrame(float mouseX, float trackOriginX, RollSegmentData seg, int totalFrames)
        {
            float rawFrame = (mouseX - trackOriginX) / Mathf.Max(1f, pixelsPerFrame);
            int frame = Mathf.Clamp(snapToFrame ? Mathf.RoundToInt(rawFrame) : Mathf.FloorToInt(rawFrame), 0, totalFrames);

            if (activeDrag == DragTargetKind.Playhead)
            {
                currentFrame = frame;
                ScrubCurrentFrame();
                Repaint();
                return;
            }

            Undo.RecordObject(selectedSkill, "Drag Timeline Marker");
            switch (activeDrag)
            {
                case DragTargetKind.StartMarker:
                    seg.StartFrame = Mathf.Min(frame, seg.EndFrame - 1);
                    if (seg.HasSlowMarker && seg.SlowFrame < seg.StartFrame) seg.SlowFrame = seg.StartFrame;
                    if (seg.HasHitMarker && seg.HitFrame < (seg.HasSlowMarker ? seg.SlowFrame : seg.StartFrame))
                        seg.HitFrame = seg.HasSlowMarker ? seg.SlowFrame : seg.StartFrame;
                    break;
                case DragTargetKind.SlowMarker:
                    if (seg.HasSlowMarker)
                    {
                        int maxSlow = seg.HasHitMarker ? seg.HitFrame : seg.EndFrame;
                        seg.SlowFrame = Mathf.Clamp(frame, seg.StartFrame, Mathf.Max(seg.StartFrame, maxSlow));
                    }
                    break;
                case DragTargetKind.HitMarker:
                    if (seg.HasHitMarker)
                    {
                        int minHit = seg.HasSlowMarker ? seg.SlowFrame : seg.StartFrame;
                        seg.HitFrame = Mathf.Clamp(frame, minHit, seg.EndFrame);
                        if (seg.HitMarkers != null && seg.HitMarkers.Count > 0)
                            seg.HitMarkers[0].Frame = seg.HitFrame;
                    }
                    break;
                case DragTargetKind.EndMarker:
                    seg.EndFrame = Mathf.Max(frame, seg.StartFrame + 1);
                    if (seg.HasHitMarker && seg.HitFrame > seg.EndFrame) seg.HitFrame = seg.EndFrame;
                    if (seg.HasSlowMarker && seg.SlowFrame > seg.EndFrame) seg.SlowFrame = seg.EndFrame;
                    break;
                case DragTargetKind.EventTrigger:
                    if (dragEventIndex >= 0 && dragEventIndex < seg.Events.Count)
                        seg.Events[dragEventIndex].TriggerFrame = Mathf.Clamp(frame, seg.StartFrame, seg.EndFrame);
                    break;
            }
            currentFrame = frame;
            ScrubCurrentFrame();
            EditorUtility.SetDirty(selectedSkill);
            MarkSkillDirty();
            Repaint();
        }
        int presentationPage;
        static readonly string[] PresentationPages={"기본 정보","예비·후속","카메라","위치·이동","전환","굴림·Hit","이벤트","검증"};
        void ShowPage(int page){
            presentationPage=page;
            inspectorScroll=Vector2.zero;
            Repaint();
        }
        private void DrawRightInspectorPane(float width)
        {
            EditorGUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(width), GUILayout.ExpandHeight(true));
            int page=GUILayout.SelectionGrid(presentationPage,PresentationPages,4,EditorStyles.miniButton,GUILayout.Height(46));
            if(page!=presentationPage)ShowPage(page);
            var divider=EditorGUILayout.GetControlRect(false,2);
            EditorGUI.DrawRect(divider,Teal);
            EditorGUILayout.LabelField(selectedSkill?selectedSkill.DisplayName:"스킬 선택",EditorStyles.boldLabel);
            if(page==2 && GUILayout.Button("샷 · 이동 · 키프레임 편집으로 이동")){
                SetEditorMode(false);panel=0;shelf=1;needPose=true;GUIUtility.ExitGUI();
            }
            if(page==6 && Cut==null)EditorGUILayout.HelpBox("타임라인에서 이벤트를 선택하거나 추가하세요.", MessageType.Info);
            if((page==5||page==6)&&Roll==null)EditorGUILayout.HelpBox("먼저 굴림을 선택하세요.", MessageType.Info);
            inspectorScroll = EditorGUILayout.BeginScrollView(inspectorScroll);

            if (selectedSkill == null)
            {
                EditorGUILayout.HelpBox("스킬 에셋을 선택하거나 새로 생성하세요.", MessageType.Info);
                EditorGUILayout.EndScrollView();
                EditorGUILayout.EndVertical();
                return;
            }

            EditorGUI.BeginChangeCheck();
            Undo.RecordObject(selectedSkill, "Edit Skill Presentation");

            bool positionChanged=false, rootMotionOrChargeChanged=false;
            SkillCategoryKind selCat = ResolveSkillCategory(selectedSkill);
            bool isNoRollInspector = IsNoRollSkill(selectedSkill);
            Rect catBanner = EditorGUILayout.GetControlRect(false, 20f);
            Color catCol = GetCategoryBadgeColor(selCat);
            EditorGUI.DrawRect(catBanner, new Color(catCol.r * 0.35f, catCol.g * 0.35f, catCol.b * 0.35f, 0.92f));
            EditorGUI.DrawRect(new Rect(catBanner.x, catBanner.y, 4f, catBanner.height), catCol);
            var catBannerStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                normal = { textColor = Color.white },
                padding = new RectOffset(10, 4, 2, 1)
            };
            string catInfo = isNoRollInspector
                ? $"분류: {GetSkillInlineTag(selectedSkill, selCat)}  (굴림 없음 — 단일 연출)"
                : $"분류: {GetSkillInlineTag(selectedSkill, selCat)}  ({selectedSkill.RollSegments.Count}굴림)";
            GUI.Label(catBanner, catInfo, catBannerStyle);

            if(page==0){
            selectedSkill.SkillId = EditorGUILayout.TextField("스킬 ID", selectedSkill.SkillId);
            selectedSkill.CharacterKey = EditorGUILayout.TextField("캐릭터 키", selectedSkill.CharacterKey);
            selectedSkill.DisplayName = EditorGUILayout.TextField("표시 이름", selectedSkill.DisplayName);
            selectedSkill.DefaultClip = (AnimationClip)EditorGUILayout.ObjectField("기본 동작", selectedSkill.DefaultClip, typeof(AnimationClip), false);
            selectedSkill.InitialWeaponState = (PresentationWeaponState)EditorGUILayout.EnumPopup("시작 장비", selectedSkill.InitialWeaponState);
            selectedSkill.FinalWeaponState = (PresentationWeaponState)EditorGUILayout.EnumPopup("종료 장비", selectedSkill.FinalWeaponState);
            }

            if(page==1){
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("예비동작 (Multi-Clip Lead-In) & 무기별 후속 공격", EditorStyles.boldLabel);
            selectedSkill.LeadInClips ??= new List<LeadInClipEntry>();
            for (int li = 0; li < selectedSkill.LeadInClips.Count; li++)
            {
                var lc = selectedSkill.LeadInClips[li];
                if (lc == null) continue;
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"예비 클립 #{li + 1}", EditorStyles.boldLabel, GUILayout.Width(90f));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("삭제", EditorStyles.miniButton, GUILayout.Width(42f)))
                {
                    Undo.RecordObject(selectedSkill, "Remove Lead-In Clip");
                    selectedSkill.LeadInClips.RemoveAt(li);
                    MarkSkillDirty();
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    break;
                }
                EditorGUILayout.EndHorizontal();
                lc.Clip = (AnimationClip)EditorGUILayout.ObjectField("Clip", lc.Clip, typeof(AnimationClip), false);
                EditorGUILayout.BeginHorizontal();
                lc.StartFrame = EditorGUILayout.IntField("Start", lc.StartFrame);
                lc.EndFrame = EditorGUILayout.IntField("End (0=끝)", lc.EndFrame);
                EditorGUILayout.EndHorizontal();
                lc.PlaybackSpeed = EditorGUILayout.FloatField("Speed", lc.PlaybackSpeed);
                lc.WeaponState = (PresentationWeaponState)EditorGUILayout.EnumPopup("시작 무기/소품", lc.WeaponState);
                lc.TriggerWeaponEventFrame = EditorGUILayout.IntField("전환 프레임 (-1=끔)", lc.TriggerWeaponEventFrame);
                if (lc.TriggerWeaponEventFrame >= 0)
                    lc.TriggerWeaponEventState = (PresentationWeaponState)EditorGUILayout.EnumPopup("전환 무기/소품", lc.TriggerWeaponEventState);
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("+ 예비동작 클립 추가 (Multi-Clip)", EditorStyles.miniButton))
            {
                Undo.RecordObject(selectedSkill, "Add Lead-In Clip");
                selectedSkill.LeadInClips.Add(new LeadInClipEntry { Clip = selectedSkill.DefaultClip });
                MarkSkillDirty();
            }
            selectedSkill.FollowUpBaekuSkill = (SkillPresentationSO)EditorGUILayout.ObjectField("후속 백우 스킬", selectedSkill.FollowUpBaekuSkill, typeof(SkillPresentationSO), false);
            selectedSkill.FollowUpJeokseolSkill = (SkillPresentationSO)EditorGUILayout.ObjectField("후속 적설 스킬", selectedSkill.FollowUpJeokseolSkill, typeof(SkillPresentationSO), false);
            selectedSkill.FollowUpNakilSkill = (SkillPresentationSO)EditorGUILayout.ObjectField("후속 낙일 스킬", selectedSkill.FollowUpNakilSkill, typeof(SkillPresentationSO), false);
            }

            if(page==2){
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Cinemachine 3 Camera Rig", EditorStyles.boldLabel);
            selectedSkill.CameraRigPrefab = (SkillCutsceneCameraRig)EditorGUILayout.ObjectField(
                new GUIContent("Camera Rig Prefab", "스킬 전용 Cinemachine 3 Camera Rig 프리팹. 내부의 모든 CinemachineCamera 기능(Follow/LookAt/Dolly/Noise/Dutch/Animator 등)을 그대로 사용합니다."),
                selectedSkill.CameraRigPrefab,
                typeof(SkillCutsceneCameraRig),
                false);
            selectedSkill.CameraRigAnchor = (PresentationCameraRigAnchor)EditorGUILayout.EnumPopup(
                new GUIContent("Rig 위치 기준 (월드 축)", "에디터·인게임 모두 순수 월드 좌표계(회전 0,0,0 / -X:아군, +X:적군, -Z:카메라쪽)로 통일됩니다. 위치 기준점만 선택하세요."),
                selectedSkill.CameraRigAnchor);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("+ 새 Cinemachine Rig 생성", "현재 스킬 전용 Cinemachine 3 CameraRig 프리팹을 자동 생성해 연결하고 Prefab 편집 모드로 엽니다."), EditorStyles.miniButton))
                CreateAndAssignCinemachineRigForSelectedSkill();
            GUI.enabled = selectedSkill.CameraRigPrefab != null;
            if (GUILayout.Button(new GUIContent("Rig 프리팹 열기", "Scene View에서 CinemachineCamera 위치·각도·컴포넌트를 직접 편집합니다."), EditorStyles.miniButton))
                AssetDatabase.OpenAsset(selectedSkill.CameraRigPrefab);
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
            }

            if(page==3){
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("전투 시작 위치 / 거리 (Positioning)", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            selectedSkill.IsRangedSkill = EditorGUILayout.Toggle(
                new GUIContent("제자리에서만 재생 (이동 없음)", "평타·결투·도사림·위세 구분 없이 켜면 전투 이동/후퇴를 생략하고 아군 원래 자리에서 그대로 재생합니다(원거리·버프·자가 모션용)."),
                selectedSkill.IsRangedSkill);
            if (selectedSkill.IsRangedSkill)
            {
                EditorGUILayout.HelpBox("제자리 재생 ON — 아군 원래 자리에서 바로 재생되며, 전투 이동/후퇴를 생략합니다.", MessageType.Info);
            }
            else
            {
                selectedSkill.PositionAnchor = (PresentationPositionAnchor)EditorGUILayout.EnumPopup(
                    new GUIContent("위치 기준점 (Anchor)", "ClashMidpoint: 양측 중앙 / TargetRelative: 적 앞 / AttackerOrigin: 아군 제자리 / CurrentPosition: 이동 없음"),
                    selectedSkill.PositionAnchor);
                selectedSkill.DefaultClashDistance = EditorGUILayout.FloatField(
                    new GUIContent("합 거리 (Clash Dist)", "합 시 아군과 적군 사이 거리(m)"),
                    selectedSkill.DefaultClashDistance);
                selectedSkill.DefaultAttackDistance = EditorGUILayout.FloatField(
                    new GUIContent("일방공격 거리 (Attack Dist)", "일방 공격 시 공격자와 대상 사이 거리(m)"),
                    selectedSkill.DefaultAttackDistance);
            }

            if (GUILayout.Button(new GUIContent("✨ 버프형 원클릭 (제자리 재생 + 모든 구간 타격 없음)", "이 스킬을 [제자리에서만 재생]으로 켜고, 모든 구간의 Hit 포인트(타격/적 피격 반응)를 제거합니다."), EditorStyles.miniButton))
            {
                Undo.RecordObject(selectedSkill, "Set Buff In-Place Skill");
                selectedSkill.IsRangedSkill = true;
                if (selectedSkill.RollSegments != null)
                {
                    for (int r = 0; r < selectedSkill.RollSegments.Count; r++)
                    {
                        var rs = selectedSkill.RollSegments[r];
                        if (rs == null) continue;
                        rs.HasSlowMarker = false;
                        rs.HasHitMarker = false;
                        rs.EnableChargeMovement = false;
                        rs.HitMarkers?.Clear();
                    }
                }
                MarkSkillDirty();
            }
            positionChanged = EditorGUI.EndChangeCheck();

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("루트 모션 / 돌진 이동 (Root Motion & Charge)", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            bool skillRootMotionOn = selectedSkill.DefaultRootMotionPolicy != PresentationRootMotionPolicy.ExternalMovementOnly;
            bool nextSkillRootMotionOn = EditorGUILayout.Toggle(
                new GUIContent("스킬 루트 모션 사용 (Root Motion)", "스킬 전체에 애니메이션 루트 모션을 켤지 끌지 결정합니다. 끄면 외부 위치/돌진 제어만 사용합니다."),
                skillRootMotionOn);
            if (nextSkillRootMotionOn != skillRootMotionOn)
            {
                selectedSkill.DefaultRootMotionPolicy = nextSkillRootMotionOn
                    ? PresentationRootMotionPolicy.UseAnimationRootMotion
                    : PresentationRootMotionPolicy.ExternalMovementOnly;
            }
            if (selectedSkill.DefaultRootMotionPolicy != PresentationRootMotionPolicy.ExternalMovementOnly)
            {
                selectedSkill.DefaultRootMotionPolicy = (PresentationRootMotionPolicy)EditorGUILayout.EnumPopup(
                    new GUIContent("루트 모션 방식", "UseAnimationRootMotion: 클립의 루트/골반 수평 이동을 월드 위치에 반영 / HybridCurveOffset: 루트 모션 + 커브 보정"),
                    selectedSkill.DefaultRootMotionPolicy);
            }

            RollSegmentData diagSeg = GetSelectedSegment();
            AnimationClip diagClip = diagSeg != null ? diagSeg.ResolveClip(selectedSkill.DefaultClip) : selectedSkill.DefaultClip;
            float bakedSpan = MeasureClipBakedRootSpan(diagClip);
            if (diagClip != null)
            {
                if (bakedSpan > 0.15f)
                {
                    EditorGUILayout.HelpBox(
                        $"클립 '{diagClip.name}'에 베이크된 수평 루트 이동량 감지: 약 {bakedSpan:F2}m (루트 모션 ON 시 월드 위치에 직접 반영됩니다).",
                        MessageType.Info);
                }
                else
                {
                    MessageType mt = selectedSkill.DefaultRootMotionPolicy != PresentationRootMotionPolicy.ExternalMovementOnly
                        ? MessageType.Warning
                        : MessageType.None;
                    EditorGUILayout.HelpBox(
                        $"클립 '{diagClip.name}'은 제자리(In-Place, 루트 이동 {bakedSpan:F2}m)입니다. 클립 내 달리기 구간으로 원래 자리 → 아군 시작 위치까지 돌진하려면 아래 [클립 구간으로 원래 자리 → 시작 위치 돌진]을 켜세요.",
                        mt);
                }
            }
            rootMotionOrChargeChanged = EditorGUI.EndChangeCheck();
            }

            if(page==4){
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("전환 블렌딩 (Transition Blending)", EditorStyles.boldLabel);
            ClashPresentationConfigSO globalCfg = registry?.GlobalConfig;
            float curApproachBlend = selectedSkill.ResolveApproachToFirstRollBlend(globalCfg, GetSelectedSegment());
            float curRetreatBlend = selectedSkill.ResolveLastRollToRetreatBlend(globalCfg);

            string appTag = selectedSkill.ApproachToFirstRollBlend >= 0f ? "전투 이동 → 첫 굴림 (스킬)" : "전투 이동 → 첫 굴림 (전역)";
            float nextApproachBlend = EditorGUILayout.Slider(
                new GUIContent(appTag, "전투 이동(달리기)에서 첫 번째 굴림 모션으로 전환되는 블렌딩 시간(초)입니다."),
                curApproachBlend, 0f, 0.6f);
            if (!Mathf.Approximately(nextApproachBlend, curApproachBlend))
            {
                selectedSkill.ApproachToFirstRollBlend = Mathf.Round(nextApproachBlend * 1000f) / 1000f;
            }

            string retTag = selectedSkill.LastRollToRetreatBlend >= 0f ? "마지막 굴림 → 후퇴 (스킬)" : "마지막 굴림 → 후퇴 (전역)";
            float nextRetreatBlend = EditorGUILayout.Slider(
                new GUIContent(retTag, "마지막 굴림 종료 후 전투 후퇴(백점프) 모션으로 전환되는 블렌딩 시간(초)입니다."),
                curRetreatBlend, 0f, 0.6f);
            if (!Mathf.Approximately(nextRetreatBlend, curRetreatBlend))
            {
                selectedSkill.LastRollToRetreatBlend = Mathf.Round(nextRetreatBlend * 1000f) / 1000f;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("전역값 사용", "이 스킬의 개별 블렌딩을 해제하고 전역 설정을 따릅니다."), EditorStyles.miniButton))
            {
                selectedSkill.ApproachToFirstRollBlend = -1f;
                selectedSkill.LastRollToRetreatBlend = -1f;
            }
            if (globalCfg != null && GUILayout.Button(new GUIContent("전역 기본값에 저장", "현재 슬라이더 값을 전역 설정(ClashPresentationConfig)에 반영하여 모든 스킬의 기본값으로 사용합니다."), EditorStyles.miniButton))
            {
                Undo.RecordObject(globalCfg, "Update Global Approach/Retreat Blend");
                globalCfg.ApproachToFirstRollBlend = Mathf.Round(curApproachBlend * 1000f) / 1000f;
                globalCfg.LastRollToRetreatBlend = Mathf.Round(curRetreatBlend * 1000f) / 1000f;
                EditorUtility.SetDirty(globalCfg);
                AssetDatabase.SaveAssets();
                ShowNotification(new GUIContent($"전역 블렌딩 저장 완료 ({globalCfg.ApproachToFirstRollBlend:F2}s / {globalCfg.LastRollToRetreatBlend:F2}s)"));
            }
            EditorGUILayout.EndHorizontal();
            }

            RollSegmentData seg = GetSelectedSegment();
            if (seg != null)
            {
            if(page==3){
                EditorGUI.BeginChangeCheck();
                seg.PositionAnchor = selectedSkill.PositionAnchor;
                seg.ClashDistanceOverride = EditorGUILayout.FloatField(
                    new GUIContent("이 굴림 거리 덮어쓰기", "0보다 크면 이 굴림에서만 합 거리를 따로 적용합니다."),
                    seg.ClashDistanceOverride);
                seg.AttackerOffset = EditorGUILayout.Vector3Field(
                    new GUIContent($"아군 오프셋 (Roll {seg.RollIndex + 1})", "이 굴림의 아군 추가 위치 보정 (X:좌우, Y:상하, Z:앞뒤). 모든 굴림에 적용하려면 아래 버튼을 누르세요."),
                    seg.AttackerOffset);
                seg.TargetOffset = EditorGUILayout.Vector3Field(
                    new GUIContent($"적군 오프셋 (Roll {seg.RollIndex + 1})", "이 굴림의 상대 캐릭터 추가 위치 보정 (X:좌우, Y:상하, Z:앞뒤)"),
                    seg.TargetOffset);
                if (selectedSkill.RollSegments.Count > 1 &&
                    GUILayout.Button("이 굴림 오프셋을 모든 굴림에 복사", EditorStyles.miniButton))
                {
                    Undo.RecordObject(selectedSkill, "Copy Roll Offsets To All Rolls");
                    for (int r = 0; r < selectedSkill.RollSegments.Count; r++)
                    {
                        selectedSkill.RollSegments[r].AttackerOffset = seg.AttackerOffset;
                        selectedSkill.RollSegments[r].TargetOffset = seg.TargetOffset;
                    }
                    MarkSkillDirty();
                    positionChanged = true;
                }
                if (EditorGUI.EndChangeCheck())
                    positionChanged = true;

                // 이 굴림의 루트 모션 덮어쓰기 및 돌진 이동 (Charge Lunge)
                EditorGUI.BeginChangeCheck();
                seg.OverrideRootMotionPolicy = EditorGUILayout.Toggle(
                    new GUIContent($"Roll {seg.RollIndex + 1} 루트 모션 개별 설정", "켜면 스킬 전체 설정 대신 이 굴림만의 루트 모션 정책을 사용합니다."),
                    seg.OverrideRootMotionPolicy);
                if (seg.OverrideRootMotionPolicy)
                {
                    seg.RootMotionPolicy = (PresentationRootMotionPolicy)EditorGUILayout.EnumPopup(
                        new GUIContent("이 굴림 루트 모션 정책"),
                        seg.RootMotionPolicy);
                }

                if (!selectedSkill.IsRangedSkill)
                {
                    seg.EnableChargeMovement = EditorGUILayout.Toggle(
                        new GUIContent($"Roll {seg.RollIndex + 1} 클립 돌진 진입 (원래 자리 → 시작 위치)", "켜면 별도 전투 이동 모션을 생략하고, 지정한 클립 프레임 구간 동안 [아군 원래 자리 → 아군 시작 위치]로 직접 달려가 부딪힙니다."),
                        seg.EnableChargeMovement);
                    if (seg.EnableChargeMovement)
                    {
                        EditorGUI.indentLevel++;
                        seg.ChargeStartFrame = EditorGUILayout.IntField(
                            new GUIContent("돌진 시작 프레임 (0=Start)", "원래 자리에서 출발하는 프레임 (0이면 StartFrame 사용)."),
                            seg.ChargeStartFrame);
                        seg.ChargeEndFrame = EditorGUILayout.IntField(
                            new GUIContent("돌진 도착 프레임 (0=Hit)", "아군 시작 위치에 정확히 도착·충돌하는 프레임 (0이면 HitFrame 사용)."),
                            seg.ChargeEndFrame);
                        seg.ChargeCurve = EditorGUILayout.CurveField(
                            new GUIContent("돌진 커브 (0=원래자리, 1=시작위치)", "0=아군 원래 자리, 1=아군 시작 위치"),
                            seg.ChargeCurve ?? AnimationCurve.EaseInOut(0f, 0f, 1f, 1f));
                        EditorGUI.indentLevel--;
                    }
                }
                if (EditorGUI.EndChangeCheck())
                    rootMotionOrChargeChanged = true;

                if (positionChanged || rootMotionOrChargeChanged)
                {
                    previewRunner?.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                    ScrubCurrentFrame();
                }
            }

            if(page==5){
                EditorGUILayout.Space(8f);
                EditorGUILayout.LabelField(
                    isNoRollInspector ? $"{GetCategoryLabel(selCat)} 연출 구간 (굴림 없음)" : $"Roll Segment [{seg.RollIndex}]",
                    EditorStyles.boldLabel);

                if (!isNoRollInspector)
                {
                    seg.RollIndex = EditorGUILayout.IntField("Roll Index", seg.RollIndex);
                    seg.Label = EditorGUILayout.TextField("Label", seg.Label);
                }

                seg.Clip = (AnimationClip)EditorGUILayout.ObjectField("Clip Override", seg.Clip, typeof(AnimationClip), false);
                seg.StartFrame = EditorGUILayout.IntField("Start Frame (S)", seg.StartFrame);

                // Roll Slow (SL) — 선택 사항: Delete Slow / + Add Slow 로 자유롭게 제거/추가
                EditorGUILayout.BeginHorizontal();
                if (seg.HasSlowMarker)
                {
                    seg.SlowFrame = EditorGUILayout.IntField("Roll Slow (SL)", seg.SlowFrame);
                    GUI.backgroundColor = new Color(1f, 0.58f, 0.52f);
                    if (GUILayout.Button("Delete Slow", EditorStyles.miniButton, GUILayout.Width(82f)))
                    {
                        seg.HasSlowMarker = false;
                    }
                    GUI.backgroundColor = Color.white;
                }
                else
                {
                    EditorGUILayout.LabelField("Roll Slow (SL)", "없음 (제거됨)");
                    GUI.backgroundColor = new Color(0.65f, 0.90f, 0.65f);
                    if (GUILayout.Button("+ Add Slow", EditorStyles.miniButton, GUILayout.Width(82f)))
                    {
                        seg.HasSlowMarker = true;
                        int maxBound = seg.HasHitMarker ? Mathf.Max(seg.StartFrame, seg.HitFrame) : seg.EndFrame;
                        seg.SlowFrame = Mathf.Clamp(currentFrame, seg.StartFrame, maxBound);
                    }
                    GUI.backgroundColor = Color.white;
                }
                EditorGUILayout.EndHorizontal();

                // Hit (H) — 선택 사항: Delete Hit / + Add Hit 로 자유롭게 제거/추가
                EditorGUILayout.BeginHorizontal();
                if (seg.HasHitMarker)
                {
                    int prevHitFrame = seg.HitFrame;
                    seg.HitFrame = EditorGUILayout.IntField("Hit Frame (H)", seg.HitFrame);
                    if (seg.HitFrame != prevHitFrame && seg.HitMarkers != null && seg.HitMarkers.Count > 0)
                        seg.HitMarkers[0].Frame = seg.HitFrame;
                    GUI.backgroundColor = new Color(1f, 0.58f, 0.52f);
                    if (GUILayout.Button("Delete Hit", EditorStyles.miniButton, GUILayout.Width(82f)))
                    {
                        seg.HasHitMarker = false;
                        seg.HitMarkers?.Clear();
                        selectedHitMarkerIndex = -1;
                    }
                    GUI.backgroundColor = Color.white;
                }
                else
                {
                    EditorGUILayout.LabelField("Hit Frame (H)", "없음 (제거됨)");
                    GUI.backgroundColor = new Color(0.65f, 0.90f, 0.65f);
                    if (GUILayout.Button("+ Add Hit", EditorStyles.miniButton, GUILayout.Width(82f)))
                    {
                        seg.HasHitMarker = true;
                        int minBound = seg.HasSlowMarker ? seg.SlowFrame : seg.StartFrame;
                        seg.HitFrame = Mathf.Clamp(currentFrame, minBound, seg.EndFrame);
                    }
                    GUI.backgroundColor = Color.white;
                }
                EditorGUILayout.EndHorizontal();

                seg.EndFrame = EditorGUILayout.IntField("End Frame (E)", seg.EndFrame);
                if (!seg.HasSlowMarker)
                    seg.SlowFrame = Mathf.Clamp(seg.StartFrame, seg.StartFrame, Mathf.Max(seg.StartFrame, seg.EndFrame));
                if (!seg.HasHitMarker)
                    seg.HitFrame = Mathf.Clamp(seg.HitFrame, seg.StartFrame, Mathf.Max(seg.StartFrame, seg.EndFrame));

                seg.BasePlaybackSpeed = EditorGUILayout.FloatField(isNoRollInspector ? "Playback Speed" : "Base Speed", seg.BasePlaybackSpeed);
                if (seg.HasSlowMarker)
                    seg.SlowMotionSpeed = EditorGUILayout.Slider("Slow Speed", seg.SlowMotionSpeed, 0.01f, 0.6f);
                if (isNoRollInspector)
                    seg.OneSidedPlaybackSpeed = seg.BasePlaybackSpeed;
                else
                    seg.OneSidedPlaybackSpeed = EditorGUILayout.FloatField("One-Sided Speed", seg.OneSidedPlaybackSpeed);
                seg.BlendInSeconds = EditorGUILayout.FloatField("Blend In (s)", seg.BlendInSeconds);
                seg.WeaponState = (PresentationWeaponState)EditorGUILayout.EnumPopup("Weapon State", seg.WeaponState);
                if (seg.HasHitMarker)
                {
                    seg.DefaultReaction = (PresentationReactionType)EditorGUILayout.EnumPopup("Default Reaction", seg.DefaultReaction);
                    seg.DefaultImpactSocket = (PresentationSocketType)EditorGUILayout.EnumPopup("Default Socket", seg.DefaultImpactSocket);
                }

                if (seg.HasHitMarker && selectedHitMarkerIndex >= 0 && selectedHitMarkerIndex < seg.HitMarkers.Count)
                {
                    var hm = seg.HitMarkers[selectedHitMarkerIndex];
                    EditorGUILayout.Space(6f);
                    EditorGUILayout.LabelField($"Selected HitMarker [{selectedHitMarkerIndex}]", EditorStyles.boldLabel);
                    hm.MarkerId = EditorGUILayout.TextField("Marker ID", hm.MarkerId);
                    int prevHmFrame = hm.Frame;
                    hm.Frame = EditorGUILayout.IntField("Frame", hm.Frame);
                    if (selectedHitMarkerIndex == 0 && hm.Frame != prevHmFrame)
                        seg.HitFrame = Mathf.Clamp(hm.Frame, seg.SlowFrame, seg.EndFrame);
                    hm.AppliesCombatDamage = EditorGUILayout.Toggle("Applies Damage", hm.AppliesCombatDamage);
                    hm.ImpactSocket = (PresentationSocketType)EditorGUILayout.EnumPopup("Socket", hm.ImpactSocket);
                    hm.ReactionType = (PresentationReactionType)EditorGUILayout.EnumPopup("Reaction", hm.ReactionType);
                    hm.HitStopDuration = EditorGUILayout.FloatField("HitStop (s)", hm.HitStopDuration);
                    hm.TriggerCameraShake = EditorGUILayout.Toggle("Camera Shake", hm.TriggerCameraShake);
                    hm.CameraShakeForce = EditorGUILayout.FloatField("Shake Force", hm.CameraShakeForce);
                    hm.ImpactVfxDefinition = (BattleVfxDefinition)EditorGUILayout.ObjectField("VFX Def", hm.ImpactVfxDefinition, typeof(BattleVfxDefinition), false);
                    hm.ImpactVfxPrefab = (GameObject)EditorGUILayout.ObjectField("VFX Prefab", hm.ImpactVfxPrefab, typeof(GameObject), false);
                    hm.ImpactSfx = (AudioClip)EditorGUILayout.ObjectField("Impact SFX", hm.ImpactSfx, typeof(AudioClip), false);
                    if (GUILayout.Button("Delete HitMarker", EditorStyles.miniButton))
                    {
                        seg.HitMarkers.RemoveAt(selectedHitMarkerIndex);
                        selectedHitMarkerIndex = -1;
                    }
                }
            }

                if (page==6 && selectedEventIndex >= 0 && selectedEventIndex < seg.Events.Count)
                {
                    var ev = seg.Events[selectedEventIndex];
                    EditorGUILayout.Space(6f);
                    EditorGUILayout.LabelField($"Selected Event [{selectedEventIndex}]", EditorStyles.boldLabel);
                    ev.DisplayName = EditorGUILayout.TextField("이름", ev.DisplayName);
                    ev.EventType = (PresentationEventType)EditorGUILayout.EnumPopup("종류", ev.EventType);
                    ev.TriggerFrame = EditorGUILayout.IntField("시작 프레임", ev.TriggerFrame);
                    ev.DurationFrames = EditorGUILayout.IntField("길이 (프레임)", ev.DurationFrames);
                    ev.Condition = (PresentationEventCondition)EditorGUILayout.EnumPopup("Condition", ev.Condition);
                    ev.TargetSide = (PresentationActorSide)EditorGUILayout.EnumPopup("Target Side", ev.TargetSide);
                    ev.Socket = (PresentationSocketType)EditorGUILayout.EnumPopup("Socket", ev.Socket);
                    ev.CancelOnClashLose = EditorGUILayout.Toggle("Cancel On Lose", ev.CancelOnClashLose);
                    ev.StopOnSegmentEnd = EditorGUILayout.Toggle("Stop On End", ev.StopOnSegmentEnd);

                    if (ev.EventType == PresentationEventType.Vfx)
                    {
                        ev.VfxDefinition = (BattleVfxDefinition)EditorGUILayout.ObjectField("VFX Def", ev.VfxDefinition, typeof(BattleVfxDefinition), false);
                        ev.VfxPrefab = (GameObject)EditorGUILayout.ObjectField("VFX Prefab", ev.VfxPrefab, typeof(GameObject), false);
                        ev.VfxScale = EditorGUILayout.FloatField("Scale", ev.VfxScale);
                        ev.AttachToSocket = EditorGUILayout.Toggle("Attach To Socket", ev.AttachToSocket);
                        ev.LocalOffset = EditorGUILayout.Vector3Field("Local Offset", ev.LocalOffset);
                        ev.LocalEulerOffset = EditorGUILayout.Vector3Field("Local Rotation", ev.LocalEulerOffset);
                    }
                    else if (ev.EventType == PresentationEventType.Sfx)
                    {
                        ev.AudioClip = (AudioClip)EditorGUILayout.ObjectField("AudioClip", ev.AudioClip, typeof(AudioClip), false);
                        ev.Volume = EditorGUILayout.Slider("Volume", ev.Volume, 0f, 1f);
                        ev.ScalePitchWithSlowMo = EditorGUILayout.Toggle("SlowMo Pitch", ev.ScalePitchWithSlowMo);
                    }
                    else if (ev.EventType == PresentationEventType.Camera)
                    {
                        ev.CameraMode = (PresentationCameraMode)EditorGUILayout.EnumPopup(
                            new GUIContent("Camera Mode", "CinemachineRig: 스킬 전용 Cinemachine 3 Rig 프리팹의 카메라를 전체 기능과 함께 사용 / Preset: 간단한 고정 프리셋"),
                            ev.CameraMode);

                        if (ev.CameraMode == PresentationCameraMode.CinemachineRig)
                        {
                            DrawCinemachineCameraEventInspector(ev);
                        }
                        else
                        {
                            ev.CameraPreset = (PresentationCameraPreset)EditorGUILayout.EnumPopup("Preset", ev.CameraPreset);
                            ev.CameraDistance = EditorGUILayout.FloatField("Distance", ev.CameraDistance);
                            ev.CameraFovDelta = EditorGUILayout.FloatField(new GUIContent("FOV Delta", "기본 FOV(40)에 더할 증감값 (음수 = 줌인, 양수 = 광각)"), ev.CameraFovDelta);
                        }
                    }
                    else if (ev.EventType == PresentationEventType.CameraShake)
                    {
                        ev.CameraShakeForce = EditorGUILayout.FloatField("Shake Force", ev.CameraShakeForce);
                    }
                    else if (ev.EventType == PresentationEventType.Weapon)
                    {
                        ev.WeaponState = (PresentationWeaponState)EditorGUILayout.EnumPopup("Weapon State", ev.WeaponState);
                    }
                    else if (ev.EventType == PresentationEventType.Movement)
                    {
                        ev.MoveDeltaLocal = EditorGUILayout.Vector3Field(new GUIContent("로컬 이동량 (X:좌우, Y:상하, Z:전진)", "공격자 기준 로컬 좌표 이동량(m). Z > 0이면 상대 방향으로 전진합니다."), ev.MoveDeltaLocal);
                        ev.MoveCurve = EditorGUILayout.CurveField("이동 커브", ev.MoveCurve ?? AnimationCurve.EaseInOut(0f, 0f, 1f, 1f));
                    }
                    else if (ev.EventType == PresentationEventType.Rotation)
                    {
                        ev.FacingMode = (PresentationFacingMode)EditorGUILayout.EnumPopup("Facing Mode", ev.FacingMode);
                    }
                    else if (ev.EventType == PresentationEventType.HitStop)
                    {
                        ev.HitStopDuration = EditorGUILayout.FloatField("HitStop (s)", ev.HitStopDuration);
                        ev.HitStopScope = (PresentationHitStopScope)EditorGUILayout.EnumPopup("Scope", ev.HitStopScope);
                    }
                    else if (ev.EventType == PresentationEventType.FacialExpression)
                    {
                        ev.BlendShapeName = EditorGUILayout.TextField("BlendShape", ev.BlendShapeName);
                        ev.BlendShapeWeight = EditorGUILayout.Slider("Weight", ev.BlendShapeWeight, 0f, 100f);
                    }
                    else if (ev.EventType == PresentationEventType.ShaderEffect)
                    {
                        ev.ShaderPropertyName = EditorGUILayout.TextField("Shader Prop", ev.ShaderPropertyName);
                        ev.UseShaderColor = EditorGUILayout.Toggle("Use Color", ev.UseShaderColor);
                        if (ev.UseShaderColor) ev.ShaderColorValue = EditorGUILayout.ColorField("Color", ev.ShaderColorValue);
                        else ev.ShaderFloatValue = EditorGUILayout.FloatField("Float Val", ev.ShaderFloatValue);
                    }

                    if (GUILayout.Button("Delete Event", EditorStyles.miniButton))
                    {
                        seg.Events.RemoveAt(selectedEventIndex);
                        selectedEventIndex = -1;
                    }
                }
            }

            if (EditorGUI.EndChangeCheck())
            {
                EditorUtility.SetDirty(selectedSkill);
            MarkSkillDirty();
                RunValidation();
            }

            // Validation Results Panel
            if(page==7){
            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField($"Validation ({validationIssues.Count})", EditorStyles.boldLabel);
            if (validationIssues.Count == 0)
            {
                EditorGUILayout.HelpBox("모든 정합성 검사를 통과했습니다.", MessageType.Info);
            }
            else
            {
                for (int i = 0; i < validationIssues.Count; i++)
                {
                    var iss = validationIssues[i];
                    MessageType mt = iss.Severity == ValidationSeverity.Error
                        ? MessageType.Error
                        : (iss.Severity == ValidationSeverity.Warning ? MessageType.Warning : MessageType.Info);
                    EditorGUILayout.HelpBox($"[{iss.Code}] {iss.Message}", mt);
                }
            }
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private float MeasureClipBakedRootSpan(AnimationClip clip)
        {
            if (clip == null)
                return 0f;
            if (cachedRootSpanClip == clip)
                return cachedRootSpanMeters;

            cachedRootSpanClip = clip;
            cachedRootSpanMeters = 0f;

            var bindings = AnimationUtility.GetCurveBindings(clip);
            float maxSpan = 0f;
            for (int i = 0; i < bindings.Length; i++)
            {
                var b = bindings[i];
                if (b.propertyName != "m_LocalPosition.x" && b.propertyName != "m_LocalPosition.z")
                    continue;

                bool isRootCandidate = string.IsNullOrEmpty(b.path) ||
                                       b.path.EndsWith("CTRL_Root", StringComparison.OrdinalIgnoreCase) ||
                                       b.path.EndsWith("Hips", StringComparison.OrdinalIgnoreCase) ||
                                       b.path.IndexOf("mixamorig:Hips", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isRootCandidate)
                    continue;

                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, b);
                if (curve == null || curve.length < 2)
                    continue;

                float minV = float.MaxValue;
                float maxV = float.MinValue;
                Keyframe[] keys = curve.keys;
                for (int k = 0; k < keys.Length; k++)
                {
                    if (keys[k].value < minV) minV = keys[k].value;
                    if (keys[k].value > maxV) maxV = keys[k].value;
                }
                float span = maxV - minV;
                if (span > maxSpan)
                    maxSpan = span;
            }

            cachedRootSpanMeters = maxSpan;
            return cachedRootSpanMeters;
        }

        private RollSegmentData GetSelectedSegment()
        {
            if (selectedSkill == null || selectedSkill.RollSegments == null || selectedSkill.RollSegments.Count == 0)
                return null;
            selectedRollIndex = Mathf.Clamp(selectedRollIndex, 0, selectedSkill.RollSegments.Count - 1);
            return selectedSkill.RollSegments[selectedRollIndex];
        }

        private void ScrubCurrentFrame()
        {
            var seg = GetSelectedSegment();
            if (previewRunner != null && selectedSkill != null && seg != null)
            {
                previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                previewRunner.ScrubSegmentFrame(selectedSkill, seg, currentFrame, registry?.GlobalConfig, previewStagingOneSided);
                if (syncCameraOnScrub)
                {
                    float fps = seg.ResolveSampleRate(selectedSkill.DefaultClip);
                    previewRunner.EvaluateCameraTrackAtFrame(selectedSkill, seg, currentFrame, fps);
                }
                else
                {
                    previewRunner.ClearScrubCameraPose();
                }
            }
        }

        private void CaptureViewportAsNewCameraCut()
        {
            var seg = GetSelectedSegment();
            if (selectedSkill == null || seg == null || previewRunner == null)
                return;

            previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);

            // 1. CameraRigPrefab이 없으면 자동 생성 (Prefab 창으로 이동하지 않고 현재 작업 유지)
            if (selectedSkill.CameraRigPrefab == null)
            {
                string dir = "Assets/2. Data/ClashPresentation/CameraRigs";
                if (!AssetDatabase.IsValidFolder("Assets/2. Data/ClashPresentation"))
                    AssetDatabase.CreateFolder("Assets/2. Data", "ClashPresentation");
                if (!AssetDatabase.IsValidFolder(dir))
                    AssetDatabase.CreateFolder("Assets/2. Data/ClashPresentation", "CameraRigs");

                string safeName = string.IsNullOrWhiteSpace(selectedSkill.name) ? "Skill" : selectedSkill.name;
                string newPath = AssetDatabase.GenerateUniqueAssetPath($"{dir}/{safeName}_CameraRig.prefab");
                var newRoot = new GameObject($"{safeName}_CameraRig");
                newRoot.AddComponent<SkillCutsceneCameraRig>();
                var camsGo = new GameObject("Cameras");
                camsGo.transform.SetParent(newRoot.transform, false);
                var saved = PrefabUtility.SaveAsPrefabAsset(newRoot, newPath);
                UnityEngine.Object.DestroyImmediate(newRoot);

                Undo.RecordObject(selectedSkill, "Auto-Create CameraRig Prefab");
                selectedSkill.CameraRigPrefab = saved.GetComponent<SkillCutsceneCameraRig>();
            }

            string rigPath = AssetDatabase.GetAssetPath(selectedSkill.CameraRigPrefab);
            if (string.IsNullOrEmpty(rigPath)) return;

            // 2. 현재 뷰포트 카메라의 순수 월드 축 기준 로컬 위치·회전·FOV·Dutch 추출
            previewRunner.GetCurrentViewportCameraPose(out Vector3 worldPos, out Quaternion worldRotNoRoll, out float fov, out float dutch);
            Vector3 anchorWorld = previewRunner.ComputeRigAnchorWorldPosition(selectedSkill.CameraRigAnchor);
            Vector3 localPos = worldPos - anchorWorld;

            int clampedFrame = Mathf.Clamp(currentFrame, seg.StartFrame, seg.EndFrame);
            string camName;

            var rigRoot = PrefabUtility.LoadPrefabContents(rigPath);
            try
            {
                Transform camsParent = rigRoot.transform.Find("Cameras") ?? rigRoot.transform;
                int existingCount = rigRoot.GetComponentsInChildren<CinemachineCamera>(true).Length;
                camName = $"CM_Cut{existingCount + 1}_f{clampedFrame}";
                int suffix = 1;
                while (Array.Exists(rigRoot.GetComponentsInChildren<CinemachineCamera>(true), c => c != null && c.name == camName))
                    camName = $"CM_Cut{existingCount + 1}_f{clampedFrame}_{suffix++}";

                var bindGo = new GameObject($"{camName}_Binding");
                bindGo.transform.SetParent(camsParent, false);
                bindGo.AddComponent<SkillCutsceneCameraBindingRoot>();

                var cmGo = new GameObject(camName);
                cmGo.transform.SetParent(bindGo.transform, false);
                cmGo.transform.localPosition = localPos;
                cmGo.transform.localRotation = worldRotNoRoll;

                var cm = cmGo.AddComponent<CinemachineCamera>();
                cm.Priority = -10;
                var lens = cm.Lens;
                lens.FieldOfView = fov;
                lens.Dutch = dutch;
                lens.NearClipPlane = 0.02f;
                lens.FarClipPlane = 200f;
                cm.Lens = lens;

                PrefabUtility.SaveAsPrefabAsset(rigRoot, rigPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(rigRoot);
            }

            // 3. 현재 프레임에 Camera 이벤트 자동 추가 및 선택
            Undo.RecordObject(selectedSkill, "Capture Viewport As New Camera Cut");
            seg.Events.Add(new PresentationEventData
            {
                DisplayName = camName,
                EventType = PresentationEventType.Camera,
                TriggerFrame = clampedFrame,
                Condition = PresentationEventCondition.Always,
                CameraMode = PresentationCameraMode.CinemachineRig,
                CinemachineCameraKey = camName,
                CameraBlendStyle = PresentationCameraBlendStyle.EaseInOut,
                CameraBlendDuration = 0.2f,
                CameraFollowTarget = PresentationCameraTargetBinding.None,
                CameraLookAtTarget = PresentationCameraTargetBinding.None,
                CameraFovDelta = 0f
            });
            selectedEventIndex = seg.Events.Count - 1;
                ShowPage(6);
            selectedHitMarkerIndex = -1;

            AssetDatabase.SaveAssets();
            MarkSkillDirty();
            RunValidation();
            if (syncCameraOnScrub)
                previewRunner.EvaluateCameraTrackAtFrame(selectedSkill, seg, clampedFrame, seg.ResolveSampleRate(selectedSkill.DefaultClip));
            ShowNotification(new GUIContent($"새 컷 저장 완료: {camName} (f{clampedFrame}, FOV {fov:F0}, Dutch {dutch:F0}°)"));
            Repaint();
        }

        private void OverwriteSelectedCameraCutWithViewport(PresentationEventData camEv)
        {
            if (selectedSkill?.CameraRigPrefab == null || camEv == null || previewRunner == null)
                return;

            string rigPath = AssetDatabase.GetAssetPath(selectedSkill.CameraRigPrefab);
            if (string.IsNullOrEmpty(rigPath)) return;

            previewRunner.GetCurrentViewportCameraPose(out Vector3 worldPos, out Quaternion worldRotNoRoll, out float fov, out float dutch);
            Vector3 anchorWorld = previewRunner.ComputeRigAnchorWorldPosition(selectedSkill.CameraRigAnchor);
            Vector3 localPos = worldPos - anchorWorld;

            bool updated = false;
            var rigRoot = PrefabUtility.LoadPrefabContents(rigPath);
            try
            {
                foreach (var cm in rigRoot.GetComponentsInChildren<CinemachineCamera>(true))
                {
                    if (cm != null && string.Equals(cm.name, camEv.CinemachineCameraKey, StringComparison.OrdinalIgnoreCase))
                    {
                        Transform parentT = cm.transform.parent != null ? cm.transform.parent : rigRoot.transform;
                        cm.transform.localPosition = parentT.InverseTransformPoint(rigRoot.transform.TransformPoint(localPos));
                        cm.transform.localRotation = Quaternion.Inverse(parentT.rotation) * (rigRoot.transform.rotation * worldRotNoRoll);

                        var lens = cm.Lens;
                        lens.FieldOfView = fov;
                        lens.Dutch = dutch;
                        cm.Lens = lens;

                        updated = true;
                        break;
                    }
                }
                if (updated)
                    PrefabUtility.SaveAsPrefabAsset(rigRoot, rigPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(rigRoot);
            }

            if (updated)
            {
                AssetDatabase.SaveAssets();
                var seg = GetSelectedSegment();
                if (syncCameraOnScrub && seg != null)
                    previewRunner.EvaluateCameraTrackAtFrame(selectedSkill, seg, currentFrame, seg.ResolveSampleRate(selectedSkill.DefaultClip));
                ShowNotification(new GUIContent($"컷 덮어쓰기 완료: {camEv.CinemachineCameraKey} (FOV {fov:F0}, Dutch {dutch:F0}°)"));
                Repaint();
            }
        }

        private void RunValidation()
        {
            validationIssues = PresentationValidator.ValidateSkillPresentation(selectedSkill, attackerPrefab);
        }

        private bool MatchesFilter(SkillPresentationSO sp)
        {
            if (characterFilter != "All")
            {
                string k = (sp.CharacterKey ?? "").ToLowerInvariant();
                if (characterFilter == "Bilyar" && !(k.Contains("olaf") || k.Contains("bilyar"))) return false;
                if (characterFilter == "Myeongseong" && !(k.Contains("yujin") || k.Contains("ms") || k.Contains("myeong"))) return false;
                if (characterFilter == "Hifumi" && !k.Contains("hifumi")) return false;
            }
            if (categoryFilter != "전체")
            {
                SkillCategoryKind cat = ResolveSkillCategory(sp);
                if (categoryFilter == "평타" && cat != SkillCategoryKind.Normal) return false;
                if (categoryFilter == "결투" && cat != SkillCategoryKind.Duel) return false;
                if (categoryFilter == "도사림" && cat != SkillCategoryKind.Preparation) return false;
                if (categoryFilter == "위세" && cat != SkillCategoryKind.Prestige) return false;
            }
            if (!string.IsNullOrWhiteSpace(searchFilter))
            {
                string q = searchFilter.Trim().ToLowerInvariant();
                string catLabel = GetCategoryLabel(ResolveSkillCategory(sp)).ToLowerInvariant();
                string hay = $"{catLabel} {sp.name} {sp.DisplayName} {sp.SkillId}".ToLowerInvariant();
                if (!hay.Contains(q)) return false;
            }
            return true;
        }

        private List<SkillPresentationSO> BuildSortedFilteredSkills(bool ignoreFilters)
        {
            var list = new List<SkillPresentationSO>();
            if (registry == null || registry.SkillPresentations == null)
                return list;

            var listSource=showUnassigned && !ignoreFilters?registry.UnassignedPresentations:registry.SkillPresentations;
            for (int i = 0; i < listSource.Count; i++)
            {
                var sp = listSource[i];
                if (sp == null) continue;
                if (!ignoreFilters && !MatchesFilter(sp)) continue;
                list.Add(sp);
            }

            list.Sort((a, b) =>
            {
                int catCmp = ((int)ResolveSkillCategory(a)).CompareTo((int)ResolveSkillCategory(b));
                if (catCmp != 0) return catCmp;

                int charCmp = GetCharacterSortOrder(a.CharacterKey).CompareTo(GetCharacterSortOrder(b.CharacterKey));
                if (charCmp != 0) return charCmp;

                return string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase);
            });

            return list;
        }

        private static SkillCategoryKind ResolveSkillCategory(SkillPresentationSO sp)
        {
            if (sp == null) return SkillCategoryKind.Other;
            string id = (sp.SkillId ?? "").ToLowerInvariant();
            string assetName = (sp.name ?? "").ToLowerInvariant();

            if (id.Contains(".normal.") || id.EndsWith(".normal_red"))
                return SkillCategoryKind.Normal;
            if (id.Contains(".duel.") || id.EndsWith(".duel_red"))
                return SkillCategoryKind.Duel;
            if (id.Contains(".preparation."))
                return SkillCategoryKind.Preparation;
            if (id.Contains(".prestige."))
                return SkillCategoryKind.Prestige;

            // Asset naming fallback (e.g., Bilyar_N01, Bilyar_D01, Bilyar_P01, Bilyar_R01, Hifumi_DA_...)
            if (assetName.Contains("_n0") || assetName.Contains("_n1") || assetName.Contains("_n2"))
                return SkillCategoryKind.Normal;
            if (assetName.Contains("_d0") || assetName.Contains("_d1") || assetName.Contains("_d2") ||
                assetName.Contains("_da_") || assetName.Contains("_db_") || assetName.Contains("_dc_") ||
                assetName.Contains("_de_") || assetName.Contains("_dg_") || assetName.Contains("_dh_") ||
                assetName.Contains("_di_") || assetName.Contains("_dj_") || assetName.Contains("_dk_") ||
                assetName.Contains("_dl_") || assetName.Contains("_dm_"))
                return SkillCategoryKind.Duel;
            if (assetName.Contains("_p0") || assetName.Contains("_p1") || assetName.Contains("_p_"))
                return SkillCategoryKind.Preparation;
            if (assetName.Contains("_r0") || assetName.Contains("_r1"))
                return SkillCategoryKind.Prestige;

            return SkillCategoryKind.Other;
        }

        private static bool IsNoRollSkill(SkillPresentationSO sp)
        {
            SkillCategoryKind cat = ResolveSkillCategory(sp);
            return cat == SkillCategoryKind.Preparation || cat == SkillCategoryKind.Prestige;
        }

        private static string GetCategoryLabel(SkillCategoryKind cat)
        {
            return cat switch
            {
                SkillCategoryKind.Normal => "평타",
                SkillCategoryKind.Duel => "결투",
                SkillCategoryKind.Preparation => "도사림",
                SkillCategoryKind.Prestige => "위세",
                _ => "BLUE 공용 / 반복 / 처형"
            };
        }

        private static string GetSkillInlineTag(SkillPresentationSO sp, SkillCategoryKind cat)
        {
            if (cat != SkillCategoryKind.Other)
                return sp != null && sp.HasLeadInClips ? $"[{GetCategoryLabel(cat)}·예비]" : $"[{GetCategoryLabel(cat)}]";

            string id = (sp?.SkillId ?? "").ToLowerInvariant();
            if (id.EndsWith(".blue")) return "[BLUE]";
            if (id.EndsWith(".repeat")) return "[반복]";
            if (id.Contains(".execution.")) return "[처형]";
            if (id.Contains(".counter.")) return "[반격]";
            if (id.Contains(".weapon.")) return "[무기]";
            return "[특수]";
        }

        private static Color GetCategoryBadgeColor(SkillCategoryKind cat)
        {
            return cat switch
            {
                SkillCategoryKind.Normal => new Color(0.32f, 0.68f, 0.92f),
                SkillCategoryKind.Duel => new Color(0.92f, 0.42f, 0.32f),
                SkillCategoryKind.Preparation => new Color(0.30f, 0.78f, 0.52f),
                SkillCategoryKind.Prestige => new Color(0.94f, 0.74f, 0.24f),
                _ => new Color(0.68f, 0.56f, 0.88f)
            };
        }

        private static string FormatSkillRollBadge(SkillPresentationSO sp, SkillCategoryKind cat)
        {
            if (sp == null) return "";
            if (sp.HasWeaponFollowUp)
                return sp.HasLeadInClips ? "[예비→3종]" : "[무기별]";
            // 도사림과 위세는 굴림이 없으므로 굴림 수 배지를 표시하지 않습니다.
            if (cat == SkillCategoryKind.Preparation || cat == SkillCategoryKind.Prestige)
                return "";

            int count = sp.RollSegments != null ? sp.RollSegments.Count : 0;
            if (count <= 0)
                return "";

            return $"[{count}R]";
        }

        private static int GetCharacterSortOrder(string charKey)
        {
            string k = (charKey ?? "").ToLowerInvariant();
            if (k.Contains("olaf") || k.Contains("bilyar")) return 0;
            if (k.Contains("yujin") || k.Contains("ms") || k.Contains("myeong")) return 1;
            if (k.Contains("hifumi")) return 2;
            return 3;
        }

        private static string GetCharacterShortTag(string charKey)
        {
            string k = (charKey ?? "").ToLowerInvariant();
            if (k.Contains("olaf") || k.Contains("bilyar")) return "(빌)";
            if (k.Contains("yujin") || k.Contains("ms") || k.Contains("myeong")) return "(명)";
            if (k.Contains("hifumi")) return "(히)";
            return "";
        }

        private CharacterReactionProfileSO ResolveReactionProfileForPrefab(GameObject prefab)
        {
            if (prefab == null || registry == null) return null;
            string n = prefab.name.ToLowerInvariant();
            if (n.Contains("bilyar") || n.Contains("olaf")) return registry.FindReactionProfileByKey("olaf");
            if (n.Contains("myeong") || n.Contains("yujin") || n.Contains("ms_")) return registry.FindReactionProfileByKey("yujin");
            if (n.Contains("hifumi") || n.Contains("hfm")) return registry.FindReactionProfileByKey("hifumi");
            return null;
        }

        private void SyncPrefabsForCharacter(string charKey)
        {
            if (string.IsNullOrWhiteSpace(charKey)) return;
            string k = charKey.ToLowerInvariant();
            if (k.Contains("olaf") || k.Contains("bilyar"))
            {
                attackerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectAbyss/Rendering/CombatVisuals/Bilyar_CombatVisual.prefab");
                attackerReactions = registry?.FindReactionProfileByKey("olaf");
            }
            else if (k.Contains("yujin") || k.Contains("myeong"))
            {
                attackerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectAbyss/Rendering/CombatVisuals/Myeongseong_CombatVisual.prefab");
                attackerReactions = registry?.FindReactionProfileByKey("yujin");
            }
            else if (k.Contains("hifumi"))
            {
                attackerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectAbyss/Rendering/CombatVisuals/Hifumi_CombatVisual.prefab");
                attackerReactions = registry?.FindReactionProfileByKey("hifumi");
            }
        }

        private void CreateNewSkillPresentationAsset()
        {
            string dir = "Assets/2. Data/ClashPresentation/Skills";
            if (!AssetDatabase.IsValidFolder(dir))
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Application.dataPath, "2. Data/ClashPresentation/Skills"));
                AssetDatabase.Refresh();
            }

            string path = AssetDatabase.GenerateUniqueAssetPath($"{dir}/NewSkillPresentation.asset");
            var asset = CreateInstance<SkillPresentationSO>();
            asset.DisplayName = "New Skill";
            asset.RollSegments.Add(new RollSegmentData { RollIndex = 0, Label = "Roll 1", StartFrame = 0, SlowFrame = 15, HitFrame = 25, EndFrame = 45 });
            AssetDatabase.CreateAsset(asset, path);
            if (registry != null)
            {
                Undo.RecordObject(registry, "Register New SkillPresentation");
                registry.SkillPresentations.Add(asset);
                registry.InvalidateLookup();
                EditorUtility.SetDirty(registry);
            }
            AssetDatabase.SaveAssets();
            selectedSkill = asset;
            selectedRollIndex = 0;
            RunValidation();
        }

        private void DuplicateSelectedSkill()
        {
            if (selectedSkill == null) return;
            string srcPath = AssetDatabase.GetAssetPath(selectedSkill);
            string dstPath = AssetDatabase.GenerateUniqueAssetPath(srcPath);
            if (AssetDatabase.CopyAsset(srcPath, dstPath))
            {
                var dup = AssetDatabase.LoadAssetAtPath<SkillPresentationSO>(dstPath);
                if (dup != null)
                {
                    dup.SkillId = selectedSkill.SkillId + "_copy_" + AssetDatabase.AssetPathToGUID(dstPath).Substring(0,8);
                    dup.DisplayName = selectedSkill.DisplayName + " (복제)";
                    EditorUtility.SetDirty(dup);
                }
                if (dup != null && registry != null && !dstPath.Contains("/Editor/"))
                {
                    Undo.RecordObject(registry, "Register Duplicated SkillPresentation");
                    if(registry.UnassignedPresentations.Contains(selectedSkill))registry.UnassignedPresentations.Add(dup);
                    else registry.SkillPresentations.Add(dup);
                    registry.InvalidateLookup();
                    EditorUtility.SetDirty(registry);
                }
                AssetDatabase.SaveAssets();
                selectedSkill = dup;
                RunValidation();
            }
        }

        private void AddRollSegment()
        {
            if (selectedSkill == null) return;
            Undo.RecordObject(selectedSkill, "Add Roll Segment");
            int nextIdx = selectedSkill.RollSegments.Count;
            int prevEnd = nextIdx > 0 ? selectedSkill.RollSegments[nextIdx - 1].EndFrame : 0;
            selectedSkill.RollSegments.Add(new RollSegmentData
            {
                RollIndex = nextIdx,
                Label = $"Roll {nextIdx + 1}",
                StartFrame = prevEnd,
                SlowFrame = prevEnd + 12,
                HitFrame = prevEnd + 20,
                EndFrame = prevEnd + 35
            });
            selectedRollIndex = selectedSkill.RollSegments.Count - 1;
            EditorUtility.SetDirty(selectedSkill);
            MarkSkillDirty();
            RunValidation();
        }

        private void RemoveSelectedRollSegment()
        {
            if (selectedSkill == null || selectedSkill.RollSegments == null || selectedSkill.RollSegments.Count <= 1)
                return;
            Undo.RecordObject(selectedSkill, "Remove Roll Segment");
            selectedRollIndex = Mathf.Clamp(selectedRollIndex, 0, selectedSkill.RollSegments.Count - 1);
            selectedSkill.RollSegments.RemoveAt(selectedRollIndex);
            for (int i = 0; i < selectedSkill.RollSegments.Count; i++)
                selectedSkill.RollSegments[i].RollIndex = i;
            selectedRollIndex = Mathf.Clamp(selectedRollIndex, 0, selectedSkill.RollSegments.Count - 1);
            selectedEventIndex = -1;
            selectedHitMarkerIndex = -1;
            EditorUtility.SetDirty(selectedSkill);
            MarkSkillDirty();
            RunValidation();
        }

        private void DuplicateRollSegment()
        {
            var seg = GetSelectedSegment();
            if (selectedSkill == null || seg == null) return;
            Undo.RecordObject(selectedSkill, "Duplicate Roll Segment");
            var clone = seg.Clone();
            clone.RollIndex = selectedSkill.RollSegments.Count;
            clone.Label = $"Roll {clone.RollIndex + 1}";
            selectedSkill.RollSegments.Add(clone);
            selectedRollIndex = selectedSkill.RollSegments.Count - 1;
            EditorUtility.SetDirty(selectedSkill);
            MarkSkillDirty();
            RunValidation();
        }

        private void AutoDetectRollPeaks()
        {
            if (selectedSkill == null || selectedSkill.DefaultClip == null || selectedSkill.RollSegments.Count == 0)
                return;

            Undo.RecordObject(selectedSkill, "Auto-Detect Roll Peaks From Curves");
            int count = selectedSkill.RollSegments.Count;
            bool nonDamage = count == 1 && selectedSkill.RollSegments[0].IsNonDamageRoll;
            var detected = AnimationClipImpactAnalyzer.AnalyzeClip(selectedSkill.DefaultClip, count, nonDamage);
            for (int i = 0; i < count && i < detected.Count; i++)
            {
                var seg = selectedSkill.RollSegments[i];
                var d = detected[i];
                seg.RollIndex = i;
                seg.StartFrame = d.StartFrame;
                seg.SlowFrame = d.SlowFrame;
                seg.HitFrame = d.HitFrame;
                seg.EndFrame = d.EndFrame;
                if (seg.HitMarkers != null && seg.HitMarkers.Count > 0 && !seg.IsNonDamageRoll)
                    seg.HitMarkers[0].Frame = d.HitFrame;
            }
            EditorUtility.SetDirty(selectedSkill);
            MarkSkillDirty();
            RunValidation();
            ShowNotification(new GUIContent($"Detected {detected.Count} strike peaks from animation curves"));
        }

        private void DrawCinemachineCameraEventInspector(PresentationEventData ev)
        {
            var rigPrefab = selectedSkill?.CameraRigPrefab;
            if (rigPrefab == null)
            {
                EditorGUILayout.HelpBox("상단 'Cinemachine 3 Camera Rig'에서 Camera Rig Prefab을 연결하거나 [+ 새 Cinemachine Rig 생성]을 눌러주세요.", MessageType.Warning);
                ev.CinemachineCameraKey = EditorGUILayout.TextField("Camera Key", ev.CinemachineCameraKey);
            }
            else
            {
                var keys = new List<string>();
                var labels = new List<string>();
                var cams = rigPrefab.GetComponentsInChildren<CinemachineCamera>(true);
                for (int i = 0; i < cams.Length; i++)
                {
                    if (cams[i] == null) continue;
                    keys.Add(cams[i].name);
                    labels.Add($"{cams[i].name} (FOV {cams[i].Lens.FieldOfView:F0}, Dutch {cams[i].Lens.Dutch:F0}°)");
                }
                keys.Add(BattleCinemachineRigController.ReturnOverviewKey);
                labels.Add("↩ 원래 카메라 복귀 (__ReturnOverview__)");

                int curIdx = keys.FindIndex(k => string.Equals(k, ev.CinemachineCameraKey, StringComparison.OrdinalIgnoreCase));
                if (curIdx < 0)
                {
                    keys.Insert(0, ev.CinemachineCameraKey ?? "");
                    labels.Insert(0, string.IsNullOrEmpty(ev.CinemachineCameraKey) ? "(카메라 선택...)" : $"(미발견) {ev.CinemachineCameraKey}");
                    curIdx = 0;
                }

                int nextIdx = EditorGUILayout.Popup("Cinemachine Camera", curIdx, labels.ToArray());
                if (nextIdx >= 0 && nextIdx < keys.Count)
                    ev.CinemachineCameraKey = keys[nextIdx];
            }

            ev.CameraBlendStyle = (PresentationCameraBlendStyle)EditorGUILayout.EnumPopup("Blend Style", ev.CameraBlendStyle);
            if (ev.CameraBlendStyle != PresentationCameraBlendStyle.Cut)
                ev.CameraBlendDuration = EditorGUILayout.Slider("Blend Duration (s)", ev.CameraBlendDuration, 0f, 1.5f);
            if (ev.CameraBlendStyle == PresentationCameraBlendStyle.Custom)
                ev.CameraBlendCustomCurve = EditorGUILayout.CurveField("Blend Curve", ev.CameraBlendCustomCurve ?? AnimationCurve.EaseInOut(0f, 0f, 1f, 1f));

            ev.CameraFollowTarget = (PresentationCameraTargetBinding)EditorGUILayout.EnumPopup(
                new GUIContent("Follow Target", "KeepRigDefault면 프리팹 카메라에 설정된 Follow를 유지합니다."),
                ev.CameraFollowTarget);
            if (ev.CameraFollowTarget == PresentationCameraTargetBinding.AttackerSocket ||
                ev.CameraFollowTarget == PresentationCameraTargetBinding.DefenderSocket)
                ev.CameraFollowSocket = (PresentationSocketType)EditorGUILayout.EnumPopup("  Follow Socket", ev.CameraFollowSocket);

            ev.CameraLookAtTarget = (PresentationCameraTargetBinding)EditorGUILayout.EnumPopup(
                new GUIContent("LookAt Target", "KeepRigDefault면 프리팹 카메라에 설정된 LookAt을 유지합니다."),
                ev.CameraLookAtTarget);
            if (ev.CameraLookAtTarget == PresentationCameraTargetBinding.AttackerSocket ||
                ev.CameraLookAtTarget == PresentationCameraTargetBinding.DefenderSocket)
                ev.CameraLookAtSocket = (PresentationSocketType)EditorGUILayout.EnumPopup("  LookAt Socket", ev.CameraLookAtSocket);

            ev.CameraFovDelta = EditorGUILayout.FloatField(new GUIContent("FOV Delta", "Rig 카메라의 기본 Lens FOV에 추가할 증감값(0 = 원본 유지)"), ev.CameraFovDelta);
            ev.CameraReturnToOverviewOnEnd = EditorGUILayout.Toggle(new GUIContent("종료 시 복귀", "지속 프레임(DurationFrames > 0) 종료 시 자동으로 원래 카메라로 복귀"), ev.CameraReturnToOverviewOnEnd);

            EditorGUILayout.BeginHorizontal();
            if (rigPrefab != null && GUILayout.Button("이 카메라 샷 미리보기", EditorStyles.miniButton))
            {
                previewRunner.EnsureStage(attackerPrefab, defenderPrefab, attackerReactions, defenderReactions);
                previewRunner.ApplyStagingPreviewPose(selectedSkill, GetSelectedSegment(), registry?.GlobalConfig, previewStagingOneSided);
                previewRunner.PreviewStaticCinemachineShot(selectedSkill, ev);
                Repaint();
            }
            if (previewRunner != null && previewRunner.IsStaticShotPreviewActive && GUILayout.Button("자유 뷰 복귀", EditorStyles.miniButton))
            {
                previewRunner.ClearStaticShotPreview();
                Repaint();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void CreateAndAssignCinemachineRigForSelectedSkill()
        {
            if (selectedSkill == null) return;
            string dir = "Assets/2. Data/ClashPresentation/CameraRigs";
            if (!AssetDatabase.IsValidFolder("Assets/2. Data/ClashPresentation"))
                AssetDatabase.CreateFolder("Assets/2. Data", "ClashPresentation");
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder("Assets/2. Data/ClashPresentation", "CameraRigs");

            string safeName = string.IsNullOrWhiteSpace(selectedSkill.name) ? "Skill" : selectedSkill.name;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{dir}/{safeName}_CameraRig.prefab");

            var root = new GameObject($"{safeName}_CameraRig");
            root.AddComponent<SkillCutsceneCameraRig>();
            var camsHolder = new GameObject("Cameras");
            camsHolder.transform.SetParent(root.transform, false);

            // 순수 월드 좌표계 기준: -X = 아군, +X = 적군, -Z = 카메라(시청자) 쪽, +Y = 위쪽
            CreateSampleCmCamera(camsHolder.transform, "CM_AttackerCloseUp", new Vector3(-1.4f, 0.85f, -2.5f), 34f, -4f);
            CreateSampleCmCamera(camsHolder.transform, "CM_ClashSide", new Vector3(0.2f, 1.35f, -3.1f), 32f, 3f);
            CreateSampleCmCamera(camsHolder.transform, "CM_HighDiagonal", new Vector3(-1.5f, 2.45f, -2.6f), 36f, -3f);
            CreateSampleCmCamera(camsHolder.transform, "CM_ImpactFinish", new Vector3(1.6f, 1.05f, -2.3f), 28f, 6f);

            var savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);

            if (savedPrefab != null)
            {
                var rigComp = savedPrefab.GetComponent<SkillCutsceneCameraRig>();
                Undo.RecordObject(selectedSkill, "Assign New Cinemachine Camera Rig");
                selectedSkill.CameraRigPrefab = rigComp;
                MarkSkillDirty();
                AssetDatabase.SaveAssets();
                AssetDatabase.OpenAsset(savedPrefab);
                ShowNotification(new GUIContent($"Cinemachine Rig 생성 완료: {savedPrefab.name}"));
            }
        }

        private static void CreateSampleCmCamera(Transform parent, string name, Vector3 localPos, float fov, float dutch)
        {
            var bindGo = new GameObject($"{name}_Binding");
            bindGo.transform.SetParent(parent, false);
            bindGo.AddComponent<SkillCutsceneCameraBindingRoot>();

            var cmGo = new GameObject(name);
            cmGo.transform.SetParent(bindGo.transform, false);
            cmGo.transform.localPosition = localPos;
            cmGo.transform.LookAt(new Vector3(0f, 1.05f, 0f));

            var cm = cmGo.AddComponent<CinemachineCamera>();
            cm.Priority = -10;
            var lens = cm.Lens;
            lens.FieldOfView = fov;
            lens.Dutch = dutch;
            lens.NearClipPlane = 0.05f;
            lens.FarClipPlane = 80f;
            cm.Lens = lens;

            var rotComposer = cmGo.AddComponent<CinemachineRotationComposer>();
            rotComposer.Damping = new Vector2(0.15f, 0.15f);
        }

        private static Color GetEventColor(PresentationEventType type)
        {
            return type switch
            {
                PresentationEventType.Vfx => new Color(0.75f, 0.35f, 0.95f),
                PresentationEventType.Sfx => new Color(0.25f, 0.78f, 0.55f),
                PresentationEventType.Camera or PresentationEventType.CameraShake => new Color(0.95f, 0.55f, 0.25f),
                PresentationEventType.Weapon => new Color(0.88f, 0.82f, 0.30f),
                PresentationEventType.HitStop => new Color(0.95f, 0.25f, 0.35f),
                PresentationEventType.ShaderEffect or PresentationEventType.FacialExpression => new Color(0.35f, 0.72f, 0.95f),
                _ => new Color(0.55f, 0.55f, 0.60f)
            };
        }
    }
}
#endif
