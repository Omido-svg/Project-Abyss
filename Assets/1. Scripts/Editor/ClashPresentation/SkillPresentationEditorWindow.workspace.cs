using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Unity.Cinemachine;
using ProjectAbyss.Presentation.Clash;

namespace ProjectAbyss.Editor.ClashPresentation
{
    public sealed partial class SkillPresentationEditorWindow
    {
        int shelf, panel, aspect;
        bool guides, classic, loop, help, pathVisible, needPose = true;
        string presetSearch = "";
        string status = "드래그로 샷 배치   ·   Space 재생   ·   F1 단축키";
        Vector2 shelfScroll, detailScroll;
        readonly List<CinematicPreset> presets = new();
        PresentationEventData clipboard;
        UnityEngine.UIElements.IMGUIContainer workspace;
        static readonly Color Teal = new(.28f,.83f,.76f);
        static readonly Color Gold = new(1f,.71f,.3f);
        RollSegmentData Roll => GetSelectedSegment();
        PresentationEventData Cut => Roll != null && selectedEventIndex >= 0 && selectedEventIndex < Roll.Events.Count ? Roll.Events[selectedEventIndex] : null;
        float Fps => Mathf.Max(1,Roll?.ResolveSampleRate(selectedSkill.DefaultClip) ?? 30);
        [MenuItem("Tools/Project Abyss/Skill Cinematic Editor")]
        public static void OpenCinematic()
        {
            OpenWindow();
            var window = GetWindow<SkillPresentationEditorWindow>();
            window.classic = false;
            window.needPose = true;
        }

        void CreateGUI()
        {
            rootVisualElement.Clear();
            var bar = new UnityEditor.UIElements.Toolbar();
            void Tool(string label, string tip, Action action)
            {
                bar.Add(new UnityEditor.UIElements.ToolbarButton(()=>{action();Repaint();}){text=label,tooltip=tip});
            }
            Tool("시네마틱","샷 편집과 타임라인",()=>{classic=false;needPose=true;});
            Tool("상세 설정  F2","기존 스킬·굴림·마커 설정",()=>{classic=true;ShowPage(0);});
            bar.Add(new UnityEditor.UIElements.ToolbarSpacer());
            Tool("새 스킬","새 프레젠테이션 생성",()=>{CreateNewSkillPresentationAsset();Pick(selectedSkill);});
            Tool("복제","현재 에셋 복사",()=>{DuplicateSelectedSkill();Pick(selectedSkill);});
            Tool("저장   Ctrl S","현재 스킬 저장",()=>SaveCurrentAssets(true));
            Tool("실행 취소","Ctrl Z",Undo.PerformUndo);
            Tool("다시 실행","Ctrl Y",Undo.PerformRedo);
            Tool("전체 검증","모든 스킬의 참조 및 샷 검사",ValidateLibrary);
            Tool("구도 일괄","현재 스킬의 모든 굴림에서 화면 이탈과 가림 검사",ScanShots);
            Tool("Battle 비교","Play 모드 전용 · 테스트 캐릭터로 메인 카메라와 프리뷰 비교, 다시 눌러 중단",CompareBattle);
            Tool("돌진 샘플","원본과 분리된 빌야르 촬영 예제 열기",()=>{
                var example=AssetDatabase.LoadAssetAtPath<SkillPresentationSO>("Assets/2. Data/ClashPresentation/Editor/Samples/ChargeStudy.asset");
                if(!example){ShowNotification(new GUIContent("ChargeStudy 에셋이 없습니다"));return;}
                classic=false;shelf=1;panel=0;Pick(example);
            });
            Tool("단축키   F1","키보드 도움말",()=>help=!help);
            rootVisualElement.Add(bar);
            workspace=new UnityEngine.UIElements.IMGUIContainer(DrawWorkspace);
            workspace.style.flexGrow=1;
            rootVisualElement.Add(workspace);
            ReloadShelf();
            if(selectedSkill && Roll!=null && currentFrame<Roll.StartFrame) SelectRoll(selectedRollIndex);
            SceneView.duringSceneGui -= DrawShotPath;
            SceneView.duringSceneGui += DrawShotPath;
        }

        void Pick(SkillPresentationSO skill)
        {
            if (!skill) return;
            if (selectedSkill!=skill && hasUnsavedChanges && autoSaveEnabled) SaveCurrentAssets(false);
            previewRunner.StopPlayback();
            selectedSkill=skill;
            SyncPrefabsForCharacter(skill.CharacterKey);
            selectedRollIndex=0;
            SelectRoll(0);
            RunValidation();
        }

        void SelectRoll(int index)
        {
            previewRunner.StopPlayback();
            selectedRollIndex=index;
            selectedEventIndex=Roll?.Events.FindIndex(e=>e.EventType==PresentationEventType.Camera)??-1;
            selectedHitMarkerIndex=-1;
            detailScroll=Vector2.zero;
            zoom=1;pan=0;
            Seek(Roll?.StartFrame??0);
        }

        void Seek(int frame)
        {
            if (previewRunner.IsPlaying) previewRunner.StopPlayback();
            currentFrame = Roll==null ? 0 : Mathf.Clamp(frame,Roll.StartFrame,Roll.EndFrame);
            needPose=true;
            Repaint();
        }

        void Play(bool clash=false)
        {
            if (!selectedSkill) return;
            if (previewRunner.IsPlaying && !clash) {previewRunner.SetPaused(!previewRunner.IsPaused);return;}
            previewRunner.EnsureStage(attackerPrefab,defenderPrefab,attackerReactions,defenderReactions);
            if (clash) previewRunner.StartForcedClashPreview(selectedSkill,opponentSkill,previewPreset,registry?.GlobalConfig,previewFollowUpWeapon);
            else previewRunner.StartOneSidedRollsPreview(selectedSkill,registry?.GlobalConfig,previewFollowUpWeapon);
            needPose=false;
        }

        void DrawWorkspace()
        {
            if (previewRunner==null) return;
            var key=Event.current;
            if(key.type==EventType.KeyDown && !EditorGUIUtility.editingTextField){
                if(key.keyCode==KeyCode.F2){classic=!classic;needPose=true;key.Use();GUIUtility.ExitGUI();}
                if(classic && key.keyCode==KeyCode.F1){help=!help;key.Use();}
                if(classic && key.alt && (int)key.keyCode>=(int)KeyCode.Alpha1 && (int)key.keyCode<=(int)KeyCode.Alpha8){
                    ShowPage((int)key.keyCode-(int)KeyCode.Alpha1);key.Use();
                }
            }
            if (classic){
                if(help)EditorGUILayout.HelpBox("F2 시네마틱 편집으로 전환    Alt + 1~8 상세 탭 이동    Ctrl S 저장    Space 재생",MessageType.None);
                DrawOriginal();return;
            }
            if (needPose && !previewRunner.IsPlaying && Event.current.type==EventType.Layout)
            {
                needPose=false;
                ScrubCurrentFrame();
                if (pathVisible) SceneView.RepaintAll();
            }
            Shortcuts();
            if (help) EditorGUILayout.HelpBox("F2 상세 설정    G 구도 검사    1~5 카메라 탭    Space 재생·일시정지    Shift Space 합 테스트    Esc 정지    ← → 1프레임    Shift ← → 5프레임    Home / End 양 끝    H 타격 위치\n[ ] 이전·다음 샷    K 현재 값 키    Shift K 씬 뷰 캡처    Ctrl C / V / D 복사·붙여넣기·복제    Delete 삭제    F 전체 보기    휠 확대    중간 버튼 이동",MessageType.None);
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var next=(SkillPresentationSO)EditorGUILayout.ObjectField(selectedSkill,typeof(SkillPresentationSO),false,GUILayout.Width(225));
                if(next && next!=selectedSkill){Pick(next);GUIUtility.ExitGUI();}
                if(selectedSkill && selectedSkill.RollSegments.Count>0)
                {
                    var names=selectedSkill.RollSegments.Select((r,i)=>$"굴림 {i+1}   {r.StartFrame}–{r.EndFrame}").ToArray();
                    int idx=EditorGUILayout.Popup(selectedRollIndex,names,EditorStyles.toolbarPopup,GUILayout.Width(132));
                    if(idx!=selectedRollIndex){SelectRoll(idx);GUIUtility.ExitGUI();}
                }
                if(GUILayout.Button("+ 굴림",EditorStyles.toolbarButton)){AddRollSegment();SelectRoll(selectedRollIndex);}
                if(Roll!=null && GUILayout.Button("굴림 복제",EditorStyles.toolbarButton))DuplicateRollSegment();
                GUILayout.FlexibleSpace();
                GUILayout.Label("공격",GUILayout.Width(32));
                EditorGUI.BeginChangeCheck();
                attackerPrefab=(GameObject)EditorGUILayout.ObjectField(attackerPrefab,typeof(GameObject),false,GUILayout.Width(148));
                GUILayout.Label("상대",GUILayout.Width(32));
                defenderPrefab=(GameObject)EditorGUILayout.ObjectField(defenderPrefab,typeof(GameObject),false,GUILayout.Width(148));
                if(EditorGUI.EndChangeCheck()){
                    attackerReactions=ResolveReactionProfileForPrefab(attackerPrefab);
                    defenderReactions=ResolveReactionProfileForPrefab(defenderPrefab);
                    Seek(currentFrame);
                }
            }
            float width=position.width;
            leftPaneWidth=Mathf.Clamp(leftPaneWidth,180,width*.29f);
            rightPaneWidth=Mathf.Clamp(rightPaneWidth,300,width*.39f);
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUILayout.VerticalScope(GUILayout.Width(leftPaneWidth))){ RegionTitle("라이브러리","스킬  /  촬영"); DrawShelf(); }
                DrawVerticalSplitter(ref isResizingLeftPane,ref leftPaneWidth,180,width*.29f,false);
                using(new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                {
                    DrawTransport();
                    var view=GUILayoutUtility.GetRect(120,120,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
                    Viewport(view);
                    DrawStrip();
                }
                DrawVerticalSplitter(ref isResizingRightPane,ref rightPaneWidth,300,width*.39f,true);
                using(new EditorGUILayout.VerticalScope(GUILayout.Width(rightPaneWidth))){ RegionTitle(Cut==null?"굴림 정보":Cut.DisplayName,Cut==null?"":Cut.ResolveFrame(Roll,Fps)+"f"); DrawDetails(); }
            }
            GUILayout.Label((hasUnsavedChanges?"● 수정 중   ":"")+status,EditorStyles.toolbar);
        }

        static void RegionTitle(string label,string tag){
            Rect r=EditorGUILayout.GetControlRect(false,26);
            EditorGUI.DrawRect(r,new Color(.105f,.125f,.15f));
            EditorGUI.DrawRect(new Rect(r.x,r.y,3,26),Teal);
            GUI.Label(new Rect(r.x+9,r.y+3,r.width-90,20),label??"",EditorStyles.boldLabel);
            GUI.Label(new Rect(r.xMax-81,r.y+4,77,18),tag,EditorStyles.centeredGreyMiniLabel);
        }
        void DrawTransport()
        {
            using(new EditorGUILayout.HorizontalScope()){
                if(GUILayout.Button("◀",GUILayout.Width(28)))Seek(currentFrame-1);
                if(GUILayout.Button(previewRunner.IsPlaying&&!previewRunner.IsPaused?"일시정지":"재생",GUILayout.Width(68)))Play();
                if(GUILayout.Button("▶",GUILayout.Width(28)))Seek(currentFrame+1);
                if(GUILayout.Button("정지",GUILayout.Width(42)))Seek(Roll?.StartFrame??0);
                loop=GUILayout.Toggle(loop,"반복",EditorStyles.miniButton,GUILayout.Width(44));
                if(GUILayout.Button("합 테스트",GUILayout.Width(72)))Play(true);
                previewRunner.PlaybackSpeed=EditorGUILayout.Slider(previewRunner.PlaybackSpeed,.1f,2f,GUILayout.Width(98));
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{currentFrame}f   /   {Roll?.EndFrame??0}f    {Mathf.Max(0,currentFrame-(Roll?.StartFrame??0))/Fps:0.00}s");
            }
            using(new EditorGUILayout.HorizontalScope()){
                previewPreset=(ForcedClashPreviewPreset)EditorGUILayout.Popup((int)previewPreset,PreviewPresetLabels,GUILayout.MinWidth(85));
                opponentSkill=(SkillPresentationSO)EditorGUILayout.ObjectField(opponentSkill,typeof(SkillPresentationSO),false,GUILayout.Width(118));
                aspect=EditorGUILayout.Popup(aspect,new[]{"16:9","21:9","4:3","9:16"},GUILayout.Width(60));
                bool sync=GUILayout.Toggle(syncCameraOnScrub,"샷 보기",EditorStyles.miniButton,GUILayout.Width(60));
                if(sync!=syncCameraOnScrub){syncCameraOnScrub=sync;Seek(currentFrame);}
                if(GUILayout.Button(previewStagingOneSided?"일방":"합 배치",GUILayout.Width(54))){previewStagingOneSided=!previewStagingOneSided;Seek(currentFrame);}
            }
        }

        void DrawGuides(Rect image)
        {
            var cam=previewRunner.PreviewCamera;
            if(!cam)return;
            var line=new Color(1,1,1,.22f);
            foreach(float t in new[]{.05f,1f/3,2f/3,.95f}){
                EditorGUI.DrawRect(new Rect(image.x+t*image.width,image.y,1,image.height),line);
                EditorGUI.DrawRect(new Rect(image.x,image.y+t*image.height,image.width,1),line);
            }
            string Check(PresentationParticipantHandle actor,string label,Color color){
                if(!actor?.EffectiveTransform)return label+" 없음";
                var point=actor.Sockets?actor.Sockets.ResolveWorldPosition(PresentationSocketType.Chest,null):actor.EffectiveTransform.position+Vector3.up*1.05f;
                var p=cam.WorldToViewportPoint(point);
                if(p.z<=cam.nearClipPlane||p.x<0||p.y<0||p.x>1||p.y>1)return label+" 화면 밖";
                EditorGUI.DrawRect(new Rect(image.x+p.x*image.width-3,image.yMax-p.y*image.height-3,6,6),color);
                int mask=Cut?.Shot?.Obstacles.value??0;
                if(mask!=0 && Physics.Linecast(cam.transform.position,point,mask,QueryTriggerInteraction.Ignore))return label+" 가림 의심";
                return label+((p.x<.05f||p.y<.05f||p.x>.95f||p.y>.95f)?" 가장자리":" 화면 안");
            }
            var info=Check(previewRunner.AttackerHandle,"공격",Teal)+"     "+Check(previewRunner.DefenderHandle,"상대",Gold);
            GUI.Box(new Rect(image.center.x-123,image.yMax-25,246,22),info);
        }

        void Viewport(Rect area)
        {
            EditorGUI.DrawRect(area,new Color(.054f,.06f,.078f));
            float ratio=new[]{16f/9,21f/9,4f/3,9f/16}[aspect];
            float w=Mathf.Min(area.width,area.height*ratio);
            var image=new Rect(0,0,w,w/ratio){center=area.center};
            if(Event.current.type==EventType.Repaint && w>10){
                previewRunner.RenderPreview((int)w,(int)(w/ratio));
                if(previewRunner.PreviewTexture) GUI.DrawTexture(image,previewRunner.PreviewTexture,ScaleMode.ScaleToFit);
            }
            if(!previewRunner.IsPlaying){
                if(!syncCameraOnScrub && showPositionGizmos)DrawViewportPositionOverlay(image);
                if(!new Rect(area.xMax-92,area.y+3,88,20).Contains(Event.current.mousePosition))HandleViewportInput(area,image);
            }
            if(guides && Event.current.type==EventType.Repaint) DrawGuides(image);
            guides=GUI.Toggle(new Rect(area.xMax-92,area.y+3,88,20),guides,new GUIContent("구도 검사 G","삼분할과 안전 영역, 두 인물의 가슴 위치와 장애물 레이어를 확인합니다."),EditorStyles.miniButton);
            GUI.Label(new Rect(area.x+6,area.y+4,area.width-102,22),previewRunner.IsPlaying?previewRunner.CurrentPhaseLabel:previewRunner.ActiveScrubCameraLabel,EditorStyles.whiteBoldLabel);
        }
    }
}
