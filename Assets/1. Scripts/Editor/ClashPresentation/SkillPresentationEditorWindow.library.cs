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
        int category;
        int presetFamily;
        int draggingPreset=-1;
        CinematicPreset draggingAsset;
        void ReloadShelf()
        {
            presets.Clear();
            foreach(var guid in AssetDatabase.FindAssets("t:CinematicPreset")){
                var preset=AssetDatabase.LoadAssetAtPath<CinematicPreset>(AssetDatabase.GUIDToAssetPath(guid));
                if(preset)presets.Add(preset);
            }
        }

        bool showUnassigned;
        SkillDefinition assignment;
        SkillPresentationSO assigning;
        void DrawAssignmentShelf(){
            if(!registry)return;
            int mode=GUILayout.Toolbar(showUnassigned?1:0,new[]{"전투 · 공용 "+registry.SkillPresentations.Count,"미배정 "+registry.UnassignedPresentations.Count});
            if((mode==1)!=showUnassigned){
                showUnassigned=mode==1;libraryScroll=Vector2.zero;assignment=null;
                searchFilter="";categoryFilter="전체";category=0;characterFilter="All";
            }
            if(!showUnassigned)return;
            if(!selectedSkill || !registry.UnassignedPresentations.Contains(selectedSkill)){
                EditorGUILayout.HelpBox("아래에서 미배정 연출을 선택하세요. 전투에는 사용되지 않습니다.",MessageType.Info);return;
            }
            if(assigning!=selectedSkill){assigning=selectedSkill;assignment=null;}
            GUILayout.Label(selectedSkill.DisplayName,EditorStyles.boldLabel);
            GUILayout.Label("연결할 전투 스킬  ·  SkillDefinition",EditorStyles.miniLabel);
            assignment=(SkillDefinition)EditorGUILayout.ObjectField(assignment,typeof(SkillDefinition),false);
            if(!assignment)return;
            var reason=CheckBinding(registry,selectedSkill,assignment);
            if(reason!=null){EditorGUILayout.HelpBox(reason,MessageType.Warning);return;}
            GUILayout.Label(assignment.SkillId,EditorStyles.wordWrappedMiniLabel);
            if(GUILayout.Button("선택한 스킬에 연결") && EditorUtility.DisplayDialog("연출 배정",
                $"{selectedSkill.DisplayName} → {assignment.SkillName}\\n{selectedSkill.SkillId} → {assignment.SkillId}\\n기존 Hit와 애니메이션을 유지하고 전투 목록으로 이동합니다.","연결","취소")){
                AssignPresentation(registry,selectedSkill,assignment);
                assignment=null;showUnassigned=false;
                RunValidation();GUIUtility.ExitGUI();
            }
        }

        static string CheckBinding(SkillPresentationRegistrySO catalog,SkillPresentationSO clip,SkillDefinition target){
            if(!clip||!target||!catalog||!catalog.UnassignedPresentations.Contains(clip))return "미배정 연출과 스킬을 선택하세요.";
            if(string.IsNullOrWhiteSpace(target.SkillId))return "스킬 ID가 비어 있습니다.";
            if(target.PresentationAsset && target.PresentationAsset is SkillPresentationSO bound && bound!=clip)return "스킬에 이미 전용 연출이 연결되어 있습니다.";
            if(catalog.FindSkillPresentation(target.SkillId,target.SkillName))return "ID 또는 이름에 이미 연결된 연출이 있습니다.";
            if(clip.RollSegments.Count>0 && target.ActionType!=ActionType.Preparation && target.ActionType!=ActionType.Prestige && clip.RollSegments.Count<target.EffectiveRollCount)return "연출 굴림 수가 부족합니다. 먼저 굴림을 추가하세요.";
            return null;
        }

        static void AssignPresentation(SkillPresentationRegistrySO catalog,SkillPresentationSO clip,SkillDefinition target){
            string reason=CheckBinding(catalog,clip,target);
            if(reason!=null)throw new InvalidOperationException(reason);
            Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[]{catalog,clip},"Assign skill presentation");
            clip.SkillId=target.SkillId.Trim();
            catalog.UnassignedPresentations.Remove(clip);
            catalog.SkillPresentations.Add(clip);
            catalog.InvalidateLookup();
            EditorUtility.SetDirty(clip);EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(clip);AssetDatabase.SaveAssetIfDirty(catalog);
        }

        void DrawShelf()
        {
            shelf=GUILayout.Toolbar(shelf,new[]{"스킬","샷 프리셋","보관함"});
            if(shelf==0){
                DrawAssignmentShelf();
                searchFilter=EditorGUILayout.TextField(searchFilter,EditorStyles.toolbarSearchField);
                var categories=new[]{"전체","평타","결투","도사림","위세"};
                category=GUILayout.Toolbar(category,categories);
                categoryFilter=categories[category];
                using(var scroll=new EditorGUILayout.ScrollViewScope(libraryScroll)){
                    libraryScroll=scroll.scrollPosition;
                    string group=null;
                    foreach(var skill in BuildSortedFilteredSkills(false)){
                        if(group!=skill.CharacterKey){
                            group=skill.CharacterKey;
                            GUILayout.Space(7);GUILayout.Label(GetCharacterShortTag(group),EditorStyles.boldLabel);
                        }
                        var row=GUILayoutUtility.GetRect(10,25,GUILayout.ExpandWidth(true));
                        if(skill==selectedSkill)EditorGUI.DrawRect(row,new Color(.12f,.37f,.4f));
                        if(GUI.Button(row,new GUIContent("  "+GetCategoryLabel(ResolveSkillCategory(skill))+"   "+skill.DisplayName,skill.SkillId),EditorStyles.label)){
                            Pick(skill);GUIUtility.ExitGUI();
                        }
                    }
                }
                return;
            }
            presetSearch=EditorGUILayout.TextField(presetSearch,EditorStyles.toolbarSearchField);
            if(shelf==1)presetFamily=GUILayout.Toolbar(presetFamily,new[]{"전체","구도","이동","특수"});
            using(var scroll=new EditorGUILayout.ScrollViewScope(shelfScroll)){
                shelfScroll=scroll.scrollPosition;
                if(shelf==1){
                    for(int i=0;i<CinematicPreset.Names.Length;i++){
                        int family=i<7||i==15?1:i<=12||i==16?2:3;
                        if(presetFamily!=0 && presetFamily!=family)continue;
                        PresetRow(i,null,CinematicPreset.Labels[i],CinematicPreset.Names[i]);
                    }
                }else{
                    if(GUILayout.Button("보관함 새로고침")) ReloadShelf();
                    foreach(var p in presets.ToArray()){
                        if(!p)continue;
                        PresetRow(-1,p,p.name,p.Cuts.Count+"개 컷");
                        using(new EditorGUILayout.HorizontalScope()){
                            if(GUILayout.Button("복제")){var path=AssetDatabase.GetAssetPath(p);AssetDatabase.CopyAsset(path,AssetDatabase.GenerateUniqueAssetPath(path));ReloadShelf();GUIUtility.ExitGUI();}
                            if(GUILayout.Button("삭제")&&EditorUtility.DisplayDialog("보관함",p.name+" 프리셋을 휴지통으로 이동할까?","이동","취소")){
                                AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(p));ReloadShelf();GUIUtility.ExitGUI();
                            }
                        }
                    }
                }
            }
            EditorGUILayout.HelpBox("클릭하면 현재 프레임에 추가됩니다. 원하는 시점으로 드래그해도 됩니다.",MessageType.None);
        }

        void PresetRow(int id,CinematicPreset asset,string title,string sub)
        {
            if((title+sub).IndexOf(presetSearch,StringComparison.OrdinalIgnoreCase)<0)return;
            var row=GUILayoutUtility.GetRect(10,44,GUILayout.ExpandWidth(true));
            var evt=Event.current;
            bool over=row.Contains(evt.mousePosition);
            EditorGUI.DrawRect(row,over?new Color(.13f,.31f,.33f):new Color(.17f,.18f,.2f));
            EditorGUI.DrawRect(new Rect(row.x,row.y,3,42),Teal);
            GUI.Label(new Rect(row.x+10,row.y+2,row.width-12,20),title,EditorStyles.boldLabel);
            GUI.Label(new Rect(row.x+10,row.y+21,row.width-12,19),sub,EditorStyles.miniLabel);
            if(over&&evt.type==EventType.MouseDown&&evt.button==0){
                draggingPreset=id;draggingAsset=asset;evt.Use();
            }
            if(over&&evt.type==EventType.MouseDrag && (draggingPreset>=0||draggingAsset)){
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.SetGenericData("AbyssShot",this);
                DragAndDrop.StartDrag(title);evt.Use();
            }
            if(over&&evt.type==EventType.MouseUp&&evt.button==0&&(draggingPreset>=0||draggingAsset)){
                Drop(currentFrame);evt.Use();GUIUtility.ExitGUI();
            }
            GUILayout.Space(2);
        }

        void Drop(int frame)
        {
            if(Roll==null)return;
            if(draggingAsset){
                int origin=draggingAsset.Cuts.Min(c=>c.TriggerFrame);
                foreach(var cut in draggingAsset.Cuts){
                    int f=frame+cut.TriggerFrame-origin;
                    if(f<=Roll.EndFrame)Insert(cut,f);
                }
            }
            else if(draggingPreset>=0)Insert(CinematicPreset.Create(draggingPreset,frame,Mathf.RoundToInt(Fps*.75f)),frame);
            draggingAsset=null;draggingPreset=-1;
        }

        void Insert(PresentationEventData source,int frame)
        {
            if(Roll==null||source==null)return;
            Undo.RecordObject(selectedSkill,"Insert cinematic event");
            var ev=source.Clone();
            ev.Sync=PresentationEventData.Timing.Frame;
            ev.TriggerFrame=Mathf.Clamp(frame,Roll.StartFrame,Roll.EndFrame);
            ev.EventId=Guid.NewGuid().ToString("N");
            if(ev.Shot!=null)ev.DurationFrames=Mathf.Clamp(ev.DurationFrames,1,Mathf.Max(1,Roll.EndFrame-ev.TriggerFrame));
            Roll.Events.Add(ev);
            selectedEventIndex=Roll.Events.Count-1;
            selectedHitMarkerIndex=-1;panel=0;detailScroll=Vector2.zero;
            MarkSkillDirty();Seek(ev.TriggerFrame);
        }

        void Archive(bool sequence)
        {
            if(Cut==null)return;
            var path=EditorUtility.SaveFilePanelInProject("프리셋 저장",sequence?"Sequence":Cut.DisplayName,"asset","샷 복사본을 보관합니다.");
            if(string.IsNullOrEmpty(path))return;
            var asset=CreateInstance<CinematicPreset>();
            asset.SourceFrames=Roll.EndFrame-Roll.StartFrame;
            foreach(var e in Roll.Events.Where(e=>sequence?e.EventType==PresentationEventType.Camera:e==Cut).OrderBy(e=>e.TriggerFrame))asset.Cuts.Add(e.Clone());
            AssetDatabase.CreateAsset(asset,AssetDatabase.GenerateUniqueAssetPath(path));
            ReloadShelf();shelf=2;
        }

        void ValidateLibrary()
        {
            if(!registry)return;
            int errors=0,warnings=0;
            foreach(var s in registry.SkillPresentations.Concat(registry.UnassignedPresentations).Where(x=>x)){
                foreach(var issue in PresentationValidator.ValidateSkillPresentation(s)){
                    if(issue.Severity==ValidationSeverity.Error)errors++;else warnings++;
                    Debug.Log($"{s.name}  {issue.Code}  {issue.Message}",s);
                }
                foreach(var r in s.RollSegments)
                foreach(var e in r.Events.Where(e=>e.EventType==PresentationEventType.Camera&&!e.Muted)){
                    if(e.Shot==null&&e.CameraMode==PresentationCameraMode.CinemachineRig&&e.CinemachineCameraKey!=BattleCinemachineRigController.ReturnOverviewKey&&(!s.CameraRigPrefab||!s.CameraRigPrefab.GetCamera(e.CinemachineCameraKey))){
                        errors++;Debug.LogWarning($"{s.name}  {e.CinemachineCameraKey} 카메라 확인",s);
                    }
                }
            }
            status=$"전투·공용 {registry.SkillPresentations.Count}개 · 미배정 {registry.UnassignedPresentations.Count}개 검사   오류 {errors}   기타 {warnings}   ·   Console에서 상세 확인";
            ShowNotification(new GUIContent(status));
        }
    }
}
