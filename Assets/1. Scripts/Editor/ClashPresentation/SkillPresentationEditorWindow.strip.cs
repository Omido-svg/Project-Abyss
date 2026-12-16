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
        float zoom=1,pan;
        int moving=-1, frameOffset;
        bool resizing;
        int firstRow;
        static int Lane(PresentationEventData e)=>e.EventType==PresentationEventType.Camera?0:1+(int)e.EventType;
        static string TrackLabel(PresentationEventType t)=>t switch{
            PresentationEventType.Camera=>"카메라", PresentationEventType.CameraShake=>"임펄스",
            PresentationEventType.TimeScale=>"시간 배율",PresentationEventType.HitStop=>"정지",
            PresentationEventType.Lighting=>"조명",PresentationEventType.Letterbox=>"레터박스",
            PresentationEventType.Overlay=>"UI",PresentationEventType.ScreenEffect=>"화면 효과",
            PresentationEventType.PostProcessing=>"후처리",PresentationEventType.CameraNoise=>"노이즈",
            PresentationEventType.Reaction=>"상대 반응",PresentationEventType.Weapon=>"장비",
            PresentationEventType.Movement=>"이동",PresentationEventType.Sfx=>"오디오",
            PresentationEventType.FacialExpression=>"표정",PresentationEventType.ShaderEffect=>"셰이더",_=>t.ToString()};
        void DrawStrip()
        {
            if(Roll==null){
                GUILayout.Label("공통 후속 스킬을 선택하거나 굴림을 추가하세요.");
                return;
            }
            var rows=Roll.Events.Where(e=>e!=null).Select(Lane).Prepend(0).Distinct().ToArray();
            firstRow=Mathf.Clamp(firstRow,0,Math.Max(0,rows.Length-5));
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar)){
                if(rows.Length>5){
                    if(GUILayout.Button("▲",EditorStyles.toolbarButton,GUILayout.Width(22)))firstRow=Math.Max(0,firstRow-1);
                    if(GUILayout.Button("▼",EditorStyles.toolbarButton,GUILayout.Width(22)))firstRow=Math.Min(rows.Length-5,firstRow+1);
                }
                if(GUILayout.Button("+ 이벤트",EditorStyles.toolbarDropDown,GUILayout.Width(86))){
                    var menu=new GenericMenu();
                    foreach(var type in new[]{PresentationEventType.Camera,PresentationEventType.Vfx,PresentationEventType.Sfx,PresentationEventType.CameraShake,PresentationEventType.HitStop,PresentationEventType.Weapon,PresentationEventType.Reaction,PresentationEventType.Movement,PresentationEventType.ShaderEffect,PresentationEventType.FacialExpression,PresentationEventType.Lighting,PresentationEventType.Overlay,PresentationEventType.Letterbox,PresentationEventType.ScreenEffect,PresentationEventType.TimeScale,PresentationEventType.CameraNoise,PresentationEventType.PostProcessing}){
                        menu.AddItem(new GUIContent(TrackLabel(type)),false,()=>{Insert(new PresentationEventData{EventType=type,TargetSide=type==PresentationEventType.Reaction?PresentationActorSide.Target:PresentationActorSide.Attacker,DisplayName=TrackLabel(type),DurationFrames=(int)type>=14?Mathf.Max(1,Mathf.RoundToInt(Fps*.5f)):0,Strength=type==PresentationEventType.Letterbox?.1f:type==PresentationEventType.TimeScale?.5f:1f,Tint=type==PresentationEventType.Letterbox?Color.black:Color.white,LocalOffset=type==PresentationEventType.Lighting?new Vector3(0,1,-1):Vector3.zero},currentFrame);firstRow=Mathf.Max(0,Roll.Events.Select(Lane).Distinct().Count()-5);});
                    }
                    menu.ShowAsContext();
                }
                if(GUILayout.Button("카메라 복귀",EditorStyles.toolbarButton,GUILayout.Width(86)))Insert(new PresentationEventData{EventType=PresentationEventType.Camera,CameraMode=PresentationCameraMode.CinemachineRig,CinemachineCameraKey=BattleCinemachineRigController.ReturnOverviewKey,DisplayName="전장 복귀"},currentFrame);
                if(GUILayout.Button("Hit  "+Roll.HitFrame,EditorStyles.toolbarButton,GUILayout.Width(68)))Seek(Roll.HitFrame);
                snapToFrame=GUILayout.Toggle(snapToFrame,"스냅",EditorStyles.toolbarButton,GUILayout.Width(42));
                GUILayout.FlexibleSpace();
                zoom=GUILayout.HorizontalSlider(zoom,1,10,GUILayout.Width(80));
                if(GUILayout.Button("전체",EditorStyles.toolbarButton,GUILayout.Width(40))){zoom=1;pan=0;}
            }
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar)){
                if(GUILayout.Button("공격  "+Roll.ResolveClip(selectedSkill.DefaultClip)?.name,EditorStyles.toolbarButton)){
                    selectedEventIndex=-1;detailScroll=Vector2.zero;
                }
                if(GUILayout.Button("상대  "+Roll.DefaultReaction,EditorStyles.toolbarButton)){
                    selectedEventIndex=-1;detailScroll=Vector2.zero;Seek(Roll.HitFrame);
                }
                if(GUILayout.Button("속성 키",EditorStyles.toolbarButton,GUILayout.Width(68))){
                    selectedEventIndex=Roll.Events.FindLastIndex(e=>e.Shot!=null&&e.ResolveFrame(Roll,Fps)<=currentFrame);
                    panel=2;detailScroll=Vector2.zero;
                }
            }
            Rect box=GUILayoutUtility.GetRect(10,185,GUILayout.ExpandWidth(true));
            PanTimeline(box,true,rows.Length);
            GUI.BeginGroup(box);
            var evt=Event.current;
            var mouse=evt.mousePosition;
            float width=Mathf.Max(1,box.width-82);
            int length=Mathf.Max(1,Roll.EndFrame-Roll.StartFrame);
            float step=width*zoom/length;
            // IMGUI supplies a placeholder width on Layout and Used. Never clamp the stored pan to it.
            if(evt.type==EventType.Repaint && box.width>82)
                pan=Mathf.Clamp(pan,-width*.35f,width*(zoom-1+.35f));
            float At(int f)=>76+(f-Roll.StartFrame)*step-pan;
            int frame=Mathf.Clamp(Roll.StartFrame+Mathf.RoundToInt((mouse.x-76+pan)/step),Roll.StartFrame,Roll.EndFrame);
            bool over=new Rect(76,0,width+6,box.height).Contains(mouse);
            if(over && evt.type==EventType.ScrollWheel){
                zoom=Mathf.Clamp(zoom*Mathf.Pow(1.12f,-evt.delta.y),1,10);
                pan=(frame-Roll.StartFrame)*width*zoom/length-mouse.x+76;evt.Use();Repaint();
            }

            if(over&&(evt.type==EventType.DragUpdated||evt.type==EventType.DragPerform)&&DragAndDrop.GetGenericData("AbyssShot")==this){
                DragAndDrop.visualMode=DragAndDropVisualMode.Copy;
                if(evt.type==EventType.DragPerform){DragAndDrop.AcceptDrag();Drop(frame);}
                evt.Use();
            }
            var labels=rows.Skip(firstRow).Take(5).Select(id=>TrackLabel(id==0?PresentationEventType.Camera:(PresentationEventType)(id-1))).ToArray();
            var colors=new[]{Teal,new Color(.65f,.54f,.94f),new Color(.49f,.72f,.95f),Gold,new Color(.83f,.49f,.55f)};
            EditorGUI.DrawRect(new Rect(0,0,box.width,185),new Color(.095f,.103f,.124f));
            for(int f=Roll.StartFrame;f<=Roll.EndFrame;f+=Mathf.Max(1,Mathf.CeilToInt(38/step/5)*5)){
                float x=At(f);
                EditorGUI.DrawRect(new Rect(x,17,1,168),new Color(1,1,1,.08f));
                GUI.Label(new Rect(x+2,0,46,18),f.ToString(),EditorStyles.miniLabel);
            }
            foreach(int hit in Roll.HitMarkers.Select(h=>h.Frame).Append(Roll.HitFrame).Distinct()){
                EditorGUI.DrawRect(new Rect(At(hit),15,2,170),new Color(1,.46f,.23f,.65f));
                GUI.Label(new Rect(At(hit)+2,17,65,17),"H "+hit,EditorStyles.miniLabel);
            }
            for(int i=0;i<Roll.Events.Count;i++){
                var ev=Roll.Events[i];if(ev==null)continue;int lane=Array.IndexOf(rows,Lane(ev))-firstRow;if(lane<0||lane>=5)continue;
                int span=ev.DurationFrames;
                if(Lane(ev)==0&&span==0)span=Roll.Events.Where(e=>Lane(e)==0&&e.ResolveFrame(Roll,Fps)>ev.ResolveFrame(Roll,Fps)).Select(e=>e.ResolveFrame(Roll,Fps)).DefaultIfEmpty(Roll.EndFrame).Min()-ev.ResolveFrame(Roll,Fps);
                var clip=new Rect(At(ev.ResolveFrame(Roll,Fps)),37+lane*29,Mathf.Max(9,span*step-2),24);
                var tint=colors[lane];
                EditorGUI.DrawRect(clip,ev.Muted?Color.gray:Color.Lerp(Color.black,tint,i==selectedEventIndex?.65f:.36f));
                EditorGUI.DrawRect(new Rect(clip.x,clip.y,clip.width,i==selectedEventIndex?4:2),i==selectedEventIndex?Color.white:tint);
                GUI.Label(clip,new GUIContent(" "+ev.DisplayName,ev.DisplayName+"  "+ev.ResolveFrame(Roll,Fps)+"f"),EditorStyles.whiteMiniLabel);
                if(ev.Shot!=null){
                    var curves=Curves(ev.Shot);
                    for(int ch=0;ch<curves.Length;ch++){
                        if(curves[ch]==null)continue;
                        foreach(var key in curves[ch].keys){
                            var dot=new Rect(clip.x+key.time*clip.width-2,clip.yMax-6,5,6);
                            EditorGUI.DrawRect(dot,Gold);
                            if(evt.type==EventType.MouseDown && evt.button==0 && dot.Contains(mouse) && over){
                                selectedEventIndex=i;panel=2;channel=ch;detailScroll=Vector2.zero;
                                Seek(ev.ResolveFrame(Roll,Fps)+Mathf.RoundToInt(key.time*ev.DurationFrames));evt.Use();
                            }
                        }
                    }
                }
                if(over&&clip.Contains(mouse)&&evt.type==EventType.MouseDown&&evt.button==0){
                    selectedEventIndex=moving=i;selectedHitMarkerIndex=-1;detailScroll=Vector2.zero;
                    resizing=mouse.x>clip.xMax-5;frameOffset=frame-ev.ResolveFrame(Roll,Fps);
                    Undo.IncrementCurrentGroup();Undo.RegisterCompleteObjectUndo(selectedSkill,"Move cinematic clip");
                    Seek(ev.ResolveFrame(Roll,Fps));evt.Use();
                }
            }
            EditorGUI.DrawRect(new Rect(At(currentFrame),0,2,185),Color.white);
            EditorGUI.DrawRect(new Rect(0,0,75,185),new Color(.14f,.15f,.17f));
            GUI.Label(new Rect(5,11,70,22),"Hit  잠금",EditorStyles.miniBoldLabel);
            for(int l=0;l<labels.Length;l++){
                int lane=rows[firstRow+l];
                var items=Roll.Events.Where(e=>Lane(e)==lane).ToArray();
                if(items.Length>0 && GUI.Button(new Rect(60,37+l*29,15,24),new GUIContent("−","이 트랙의 연출 이벤트 삭제"),EditorStyles.miniButton)){
                    if(EditorUtility.DisplayDialog("트랙 삭제",labels[l]+" 이벤트 "+items.Length+"개를 삭제할까요?","삭제","취소")){
                        Undo.RecordObject(selectedSkill,"Delete event track");Roll.Events.RemoveAll(x=>Lane(x)==lane);
                        selectedEventIndex=-1;MarkSkillDirty();Seek(currentFrame);GUIUtility.ExitGUI();
                    }
                }
                if(GUI.Button(new Rect(1,37+l*29,59,24),labels[l]+(items.Length>0&&items.All(e=>e.Muted)?" ×":""),EditorStyles.miniButton)){
                    Undo.RecordObject(selectedSkill,"Mute track");
                    bool mute=items.Any(e=>!e.Muted);
                    foreach(var item in items)item.Muted=mute;
                    MarkSkillDirty();Seek(currentFrame);
                }
            }
            if(over&&evt.button==0&&(evt.type==EventType.MouseDown||evt.type==EventType.MouseDrag)){
                if(moving>=0&&Cut!=null){
                    int f=resizing?frame:frame-frameOffset;
                    if(snapToFrame&&!evt.alt)f=Roll.Events.Where(e=>e!=Cut).Select(e=>e.ResolveFrame(Roll,Fps)).Concat(Roll.HitMarkers.Select(h=>h.Frame)).Append(Roll.HitFrame).OrderBy(x=>Mathf.Abs(x-f)).FirstOrDefault(x=>Mathf.Abs(x-f)*step<6) is int best && best>0?best:f;
                    if(resizing)Cut.DurationFrames=Mathf.Max(1,f-Cut.ResolveFrame(Roll,Fps));
                    else { Cut.Sync=PresentationEventData.Timing.Frame;Cut.TriggerFrame=Mathf.Clamp(f,Roll.StartFrame,Mathf.Max(Roll.StartFrame,Roll.EndFrame-Cut.DurationFrames)); }
                    MarkSkillDirty();Seek(resizing?frame:Cut.ResolveFrame(Roll,Fps));
                }else Seek(frame);
                evt.Use();
            }
            if(evt.rawType==EventType.MouseUp)moving=-1;
            GUI.EndGroup();
        }

        void Shortcuts()
        {
            var e=Event.current;
            if(e.type!=EventType.KeyDown||EditorGUIUtility.editingTextField)return;
            bool ctrl=e.control||e.command;
            if(ctrl&&e.keyCode==KeyCode.Z){if(e.shift)Undo.PerformRedo();else Undo.PerformUndo();}
            else if(ctrl&&e.keyCode==KeyCode.Y)Undo.PerformRedo();
            else if(e.keyCode==KeyCode.F1)help=!help;
            else if(!ctrl && e.keyCode==KeyCode.G)guides=!guides;
            else if(!ctrl && (int)e.keyCode>=(int)KeyCode.Alpha1 && (int)e.keyCode<=(int)KeyCode.Alpha5){panel=(int)e.keyCode-(int)KeyCode.Alpha1;detailScroll=Vector2.zero;}
            else if(ctrl&&e.keyCode==KeyCode.S)SaveCurrentAssets(true);
            else if(e.keyCode==KeyCode.Space)Play(e.shift);
            else if(Roll==null)return;
            else if(ctrl&&e.keyCode==KeyCode.C)clipboard=Cut?.Clone();
            else if(ctrl&&e.keyCode==KeyCode.V)Insert(clipboard,currentFrame);
            else if(ctrl&&e.keyCode==KeyCode.D&&Cut!=null)Insert(Cut,Cut.ResolveFrame(Roll,Fps)+Mathf.Max(1,Cut.DurationFrames));
            else if(e.keyCode==KeyCode.Delete&&Cut!=null)RemoveCut();
            else if(e.keyCode==KeyCode.K&&Cut?.Shot!=null)KeyShot(e.shift);
            else if(e.keyCode==KeyCode.H)Seek(Roll.HitFrame);
            else if(e.keyCode==KeyCode.Home||e.keyCode==KeyCode.Escape)Seek(Roll.StartFrame);
            else if(e.keyCode==KeyCode.End)Seek(Roll.EndFrame);
            else if(e.keyCode==KeyCode.LeftArrow||e.keyCode==KeyCode.RightArrow)Seek(currentFrame+(e.keyCode==KeyCode.LeftArrow?-1:1)*(e.shift?5:1));
            else if(e.keyCode==KeyCode.F){zoom=1;pan=0;}
            else if(e.keyCode==KeyCode.LeftBracket||e.keyCode==KeyCode.RightBracket){
                int sign=e.keyCode==KeyCode.LeftBracket?-1:1;
                var next=Roll.Events.Where(x=>Lane(x)==0&&(x.ResolveFrame(Roll,Fps)-currentFrame)*sign>0).OrderBy(x=>sign*x.ResolveFrame(Roll,Fps)).FirstOrDefault();
                if(next!=null){selectedEventIndex=Roll.Events.IndexOf(next);Seek(next.ResolveFrame(Roll,Fps));}
            }else return;
            e.Use();Repaint();
        }
        void RemoveCut(){
            Undo.RecordObject(selectedSkill,"Remove event");
            Roll.Events.RemoveAt(selectedEventIndex);selectedEventIndex=-1;MarkSkillDirty();Seek(currentFrame);
        }
    }
}
