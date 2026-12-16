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
        static AnimationCurve[] Curves(CinematicShot s)=>new[]{s.X,s.Y,s.Z,s.Pitch,s.Yaw,s.Bank,s.Lens,s.Arc,s.Radius,s.Shake,s.Rate,s.AimX,s.AimY,s.AimZ,s.Progress,s.Weight,s.Focus,s.ShiftX,s.ShiftY,s.Smooth};
        static readonly string[] Channels={"좌우 X","높이 Y","깊이 Z","Pitch","Yaw","Roll","FOV","회전 궤도","거리","흔들림","주파수","주시 X","주시 Y","주시 Z","이동 진행도","후처리 강도","초점 거리","렌즈 이동 X","렌즈 이동 Y","추적 지연"};
        int channel;
        float KeyTime=>Mathf.Clamp01((currentFrame-Cut.ResolveFrame(Roll,Fps))/(float)Mathf.Max(1,Cut.DurationFrames));

        void DrawDetails()
        {
            float old=EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth=108;
            try{
                using(var sc=new EditorGUILayout.ScrollViewScope(detailScroll)){
                    detailScroll=sc.scrollPosition;
                    if(!selectedSkill)return;
                    if(Roll==null){
                        GUILayout.Label("무기별 후속 연출",EditorStyles.boldLabel);
                        foreach(var next in new[]{selectedSkill.FollowUpBaekuSkill,selectedSkill.FollowUpJeokseolSkill,selectedSkill.FollowUpNakilSkill})
                            if(next&&GUILayout.Button(next.DisplayName)){Pick(next);GUIUtility.ExitGUI();}
                        previewFollowUpWeapon=(YujinWeaponType)EditorGUILayout.EnumPopup("시험 무기",previewFollowUpWeapon);
                        return;
                    }
                    if(Roll.Events.Count>0){
                        int next=EditorGUILayout.Popup(selectedEventIndex+1,new[]{"굴림 정보 · 이벤트 선택"}.Concat(Roll.Events.Select(e=>$"{e.ResolveFrame(Roll,Fps),3}f   {e.EventType}   {e.DisplayName}")).ToArray())-1;
                        if(next!=selectedEventIndex){selectedEventIndex=next;if(Cut!=null)Seek(Cut.ResolveFrame(Roll,Fps));}
                    }
                    if(Cut==null){
                        GUILayout.Label(selectedSkill.DisplayName,EditorStyles.boldLabel);
                        EditorGUILayout.HelpBox("왼쪽 샷 프리셋을 카메라 줄에 놓거나 기존 컷을 클릭하세요. H로 타격 위치를 확인합니다.",MessageType.Info);
                        EditorGUI.BeginChangeCheck();
                        var clip=(AnimationClip)EditorGUILayout.ObjectField("공격 동작",Roll.ResolveClip(selectedSkill.DefaultClip),typeof(AnimationClip),false);
                        var reaction=(PresentationReactionType)EditorGUILayout.EnumPopup("상대 기본 반응",Roll.DefaultReaction);
                        if(EditorGUI.EndChangeCheck()){
                            Undo.RecordObject(selectedSkill,"Edit animation lanes");
                            if(clip!=Roll.ResolveClip(selectedSkill.DefaultClip))Roll.Clip=clip;
                            Roll.DefaultReaction=reaction;MarkSkillDirty();Seek(currentFrame);
                        }
                        using(new EditorGUI.DisabledScope(true))EditorGUILayout.ObjectField("반응 동작",defenderReactions?defenderReactions.ResolveReaction(reaction,Roll.CustomReactionKey):null,typeof(AnimationClip),false);
                        EditorGUILayout.HelpBox("공격 동작을 바꿔도 Hit 프레임은 유지됩니다. 상대 동작은 반응 프로필과 실제 합 결과에 따라 달라집니다.",MessageType.Info);
                        foreach(var h in Roll.HitMarkers)if(GUILayout.Button($"{h.MarkerId}    {h.Frame}f"))Seek(h.Frame);
                        if(GUILayout.Button("상세 설정 열기"))SetEditorMode(true);
                        return;
                    }
                    var ev=Cut;
                    var rigBefore=selectedSkill.CameraRigPrefab;
                    var anchorBefore=selectedSkill.CameraRigAnchor;
                    var snapshot=EditorJsonUtility.ToJson(ev);
                    using(new EditorGUILayout.HorizontalScope()){
                        if(GUILayout.Button("복제")){Insert(ev,ev.ResolveFrame(Roll,Fps)+Mathf.Max(1,ev.DurationFrames));GUIUtility.ExitGUI();}
                        if(GUILayout.Button(ev.Muted?"활성화":"비활성화")){Undo.RecordObject(selectedSkill,"Mute");ev.Muted=!ev.Muted;MarkSkillDirty();Seek(currentFrame);}
                        if(GUILayout.Button("삭제")){RemoveCut();GUIUtility.ExitGUI();}
                    }
                    Undo.RecordObject(selectedSkill,"Edit cinematic event");
                    EditorGUI.BeginChangeCheck();
                    ev.DisplayName=EditorGUILayout.TextField("이름",ev.DisplayName);
                    ev.Sync=(PresentationEventData.Timing)EditorGUILayout.EnumPopup("시간 기준",ev.Sync);
                    if(ev.Sync==PresentationEventData.Timing.Frame)ev.TriggerFrame=EditorGUILayout.IntSlider("시작 프레임",ev.TriggerFrame,Roll.StartFrame,Roll.EndFrame);
                    else{
                        if(ev.Sync==PresentationEventData.Timing.FromHit){
                            string[] marks=new[]{"대표 Hit"}.Concat(Roll.HitMarkers.Select(h=>h.MarkerId)).ToArray();
                            int chosen=EditorGUILayout.Popup("기준 마커",Math.Max(0,Array.IndexOf(marks,ev.Marker)),marks);
                            ev.Marker=chosen==0?"":marks[chosen];
                        }
                        ev.OffsetTime=ev.Sync==PresentationEventData.Timing.Normalized?EditorGUILayout.Slider("구간 비율",ev.OffsetTime,0,1):EditorGUILayout.FloatField("시간 (초)",ev.OffsetTime);
                        EditorGUILayout.LabelField("발동 위치",ev.ResolveFrame(Roll,Fps)+"f");
                    }
                    int frames=EditorGUILayout.IntField("길이 (프레임)",ev.DurationFrames);
                    if(frames!=ev.DurationFrames)ev.DurationFrames=Mathf.Max(ev.Shot!=null?1:0,frames);
                    ev.Condition=(PresentationEventCondition)EditorGUILayout.EnumPopup("발동 조건",ev.Condition);
                    using(new EditorGUILayout.HorizontalScope()){
                        if(GUILayout.Button("Hit −0.15초"))BindToHit(ev,-.15f);
                        if(GUILayout.Button("Hit 일치"))BindToHit(ev,0);
                        if(GUILayout.Button("Hit +0.3초"))BindToHit(ev,.3f);
                    }
                    if(ev.Sync!=PresentationEventData.Timing.Frame && EditorJsonUtility.ToJson(ev)!=snapshot)ev.TriggerFrame=ev.ResolveFrame(Roll,Fps);
                    if(ev.EventType==PresentationEventType.Camera)CameraDetails(ev);
                    else EventDetails(ev);
                    EditorGUI.EndChangeCheck();
                    if(rigBefore!=selectedSkill.CameraRigPrefab || anchorBefore!=selectedSkill.CameraRigAnchor || snapshot!=EditorJsonUtility.ToJson(ev)){MarkSkillDirty();needPose=true;Repaint();}
                }
            }finally{EditorGUIUtility.labelWidth=old;}
        }

        void BindToHit(PresentationEventData ev,float offset)
        {
            ev.Sync=PresentationEventData.Timing.FromHit;
            ev.OffsetTime=offset;
            ev.TriggerFrame=ev.ResolveFrame(Roll,Fps);
        }

        void CameraDetails(PresentationEventData e)
        {
            GUILayout.Space(7);
            panel=GUILayout.Toolbar(panel,new[]{"구도","이동","키·커브","전환","리그"});
            GUILayout.Space(6);
            var s=e.Shot;
            if(panel==3){
                e.CameraBlendStyle=(PresentationCameraBlendStyle)EditorGUILayout.EnumPopup("전환 방식",e.CameraBlendStyle);
                if(e.CameraBlendStyle!=PresentationCameraBlendStyle.Cut)e.CameraBlendDuration=EditorGUILayout.Slider("전환 초",e.CameraBlendDuration,0,2);
                if(e.CameraBlendStyle==PresentationCameraBlendStyle.Custom)e.CameraBlendCustomCurve=EditorGUILayout.CurveField("전환 곡선",e.CameraBlendCustomCurve);
                e.CameraReturnToOverviewOnEnd=EditorGUILayout.Toggle("끝에서 복귀",e.CameraReturnToOverviewOnEnd);
                e.CancelOnClashLose=EditorGUILayout.Toggle("패배 시 취소",e.CancelOnClashLose);
            }else if(panel==4){
                selectedSkill.CameraRigPrefab=(SkillCutsceneCameraRig)EditorGUILayout.ObjectField("공유 리그",selectedSkill.CameraRigPrefab,typeof(SkillCutsceneCameraRig),false);
                selectedSkill.CameraRigAnchor=(PresentationCameraRigAnchor)EditorGUILayout.EnumPopup("리그 기준",selectedSkill.CameraRigAnchor);
                if(!selectedSkill.CameraRigPrefab){
                    if(GUILayout.Button("Cinemachine 리그 생성"))CreateAndAssignCinemachineRigForSelectedSkill();
                }else{
                    DrawRigTools(e);
                    foreach(var cam in selectedSkill.CameraRigPrefab.GetComponentsInChildren<CinemachineCamera>(true)){
                        if(GUILayout.Button(cam.name+"  ·  "+cam.Lens.FieldOfView.ToString("0")+"°")){
                            e.Shot=null;e.CinemachineCameraKey=cam.name;e.CameraMode=PresentationCameraMode.CinemachineRig;GUI.changed=true;
                        }
                        GUILayout.Label(string.Join(" / ",cam.GetComponents<Component>().Where(x=>x&&x is not Transform&&x!=cam).Select(x=>x.GetType().Name.Replace("Cinemachine",""))),EditorStyles.wordWrappedMiniLabel);
                    }
                }
            }else if(s==null){
                if(panel==0){
                    e.CameraMode=(PresentationCameraMode)EditorGUILayout.EnumPopup("카메라 방식",e.CameraMode);
                    if(e.CameraMode==PresentationCameraMode.CinemachineRig){
                        GUILayout.Label(e.CinemachineCameraKey,EditorStyles.boldLabel);
                        e.CameraFovDelta=EditorGUILayout.Slider("FOV 보정",e.CameraFovDelta,-30,30);
                        if(GUILayout.Button("리그 카메라 선택"))panel=4;
                    }else{
                        e.CameraPreset=(PresentationCameraPreset)EditorGUILayout.EnumPopup("프리셋",e.CameraPreset);
                        e.CameraDistance=EditorGUILayout.FloatField("거리",e.CameraDistance);
                    }
                }
                if(panel==1){
                    e.CameraFollowTarget=(PresentationCameraTargetBinding)EditorGUILayout.EnumPopup("추적",e.CameraFollowTarget);
                    e.CameraFollowSocket=(PresentationSocketType)EditorGUILayout.EnumPopup("추적 소켓",e.CameraFollowSocket);
                    e.CameraLookAtTarget=(PresentationCameraTargetBinding)EditorGUILayout.EnumPopup("주시",e.CameraLookAtTarget);
                    e.CameraLookAtSocket=(PresentationSocketType)EditorGUILayout.EnumPopup("주시 소켓",e.CameraLookAtSocket);
                }
                EditorGUILayout.HelpBox("현재 프리뷰 구도를 복사해 독립 샷으로 변환하면 이동과 키 편집이 열립니다.",MessageType.Info);
                if(GUILayout.Button("현재 구도를 독립 샷으로 변환")){
                    currentFrame=e.TriggerFrame;ScrubCurrentFrame();
                    previewRunner.RenderPreview(640,360);
                    e.Shot=new CinematicShot{Movement=ShotMovement.Keyframed,AutoAim=false};
                    e.CameraMode=PresentationCameraMode.CinemachineRig;
                    if(e.DurationFrames<=0)e.DurationFrames=Mathf.Max(1,Roll.Events.Where(x=>Lane(x)==0&&x.TriggerFrame>currentFrame).Select(x=>x.TriggerFrame).DefaultIfEmpty(Roll.EndFrame).Min()-currentFrame);
                    ReadPose(e.Shot,previewRunner.PreviewCamera,false);
                    GUI.changed=true;
                }
            }else if(panel==0){
                s.Anchor=(ShotAnchor)EditorGUILayout.EnumPopup("중심",s.Anchor);
                if(s.Anchor==ShotAnchor.Attacker||s.Anchor==ShotAnchor.Defender){
                    s.HumanBone=(HumanBodyBones)EditorGUILayout.EnumPopup(new GUIContent("인체 본","LastBone 선택 시 소켓 사용"),s.HumanBone);
                    if(s.HumanBone==HumanBodyBones.LastBone)s.Socket=(PresentationSocketType)EditorGUILayout.EnumPopup("기준 소켓",s.Socket);
                    if(s.Socket==PresentationSocketType.Custom)s.CustomSocket=EditorGUILayout.TextField("소켓 이름",s.CustomSocket);
                }
                s.Space=(ShotSpace)EditorGUILayout.EnumPopup("좌표계",s.Space);
                if(s.Space==ShotSpace.BattleAxis)s.KeepSide=EditorGUILayout.Toggle("화면 방향 고정",s.KeepSide);
                s.Offset=EditorGUILayout.Vector3Field("카메라 상대 위치",s.Offset);
                s.AutoAim=EditorGUILayout.Toggle("중심 자동 주시",s.AutoAim);
                if(s.AutoAim){
                    s.ScreenBias=EditorGUILayout.Vector2Field("화면 중심 이동 (16:9)",s.ScreenBias);
                    s.IndependentAim=EditorGUILayout.Toggle("별도 주시 대상",s.IndependentAim);
                    if(s.IndependentAim){
                        s.AimAnchor=(ShotAnchor)EditorGUILayout.EnumPopup("주시 대상",s.AimAnchor);
                        s.AimSocket=(PresentationSocketType)EditorGUILayout.EnumPopup("주시 소켓",s.AimSocket);
                        if(s.AimSocket==PresentationSocketType.Custom)s.AimCustom=EditorGUILayout.TextField("소켓 이름",s.AimCustom);
                    }
                    s.AimOffset=EditorGUILayout.Vector3Field("주시점 보정",s.AimOffset);
                }
                s.Euler=EditorGUILayout.Vector3Field("회전 보정  X / Y",s.Euler);
                s.Fov=EditorGUILayout.Slider("화각 FOV",s.Fov,8,115);
                s.Roll=EditorGUILayout.Slider("수평 기울기",s.Roll,-90,90);
                s.Physical=EditorGUILayout.Toggle(new GUIContent("물리 렌즈","렌즈 시프트 커브를 사용합니다. Brain의 Lens Mode Override 설정을 확인하세요."),s.Physical);
                s.Volume=(UnityEngine.Rendering.VolumeProfile)EditorGUILayout.ObjectField("후처리 프로필",s.Volume,typeof(UnityEngine.Rendering.VolumeProfile),false);
                if(s.Volume)EditorGUILayout.HelpBox("키·커브에서 후처리 강도와 초점 거리를 조절합니다. 실제 재생에서 확인하세요.",MessageType.Info);
                if(GUILayout.Button("자유 뷰 → 현재 샷")){ReadPose(s,previewRunner.PreviewCamera,false);syncCameraOnScrub=true;GUI.changed=true;}
                if(GUILayout.Button("두 인물 자동 구도")){s.Anchor=ShotAnchor.Group;s.Offset=new Vector3(0,.35f,-3.5f);s.AutoAim=true;s.Fov=45;GUI.changed=true;}
            }else if(panel==1){
                s.Movement=(ShotMovement)EditorGUILayout.EnumPopup("촬영 방식",s.Movement);
                s.Clock=(ShotClock)EditorGUILayout.EnumPopup("시간 기준",s.Clock);
                if(s.Clock!=ShotClock.Animation)s.Seconds=Mathf.Max(.01f,EditorGUILayout.FloatField("재생 초",s.Seconds));
                if(s.Movement==ShotMovement.Orbit||s.OrbitDegrees!=0)s.OrbitDegrees=EditorGUILayout.Slider("회전각",s.OrbitDegrees,-360,360);
                if(s.Movement==ShotMovement.Dolly||s.Travel!=0)s.Travel=EditorGUILayout.FloatField("거리 변화",s.Travel);
                if(s.Movement==ShotMovement.Spline){
                    s.ControlA=EditorGUILayout.Vector3Field("첫 핸들",s.ControlA);
                    s.ControlB=EditorGUILayout.Vector3Field("둘째 핸들",s.ControlB);
                    s.Destination=EditorGUILayout.Vector3Field("종점",s.Destination);
                }
                s.Progress=EditorGUILayout.CurveField("이동 속도",s.Progress);
                s.LockPosition=EditorGUILayout.Toggle("시작 위치 고정",s.LockPosition);
                s.LockRotation=EditorGUILayout.Toggle("시작 기준축 고정",s.LockRotation);
                s.Prediction=EditorGUILayout.Slider("움직임 예측 (초)",s.Prediction,0,.4f);
                s.DeadRadius=EditorGUILayout.Slider("추적 유예 (m)",s.DeadRadius,0,1);
                s.Damping=EditorGUILayout.Slider("추적 지연 (초)",s.Damping,0,1);
                s.Noise=EditorGUILayout.Slider("흔들림 강도",s.Noise,0,5);
                s.Frequency=EditorGUILayout.FloatField("흔들림 주기 수",s.Frequency);
                s.AvoidObstacles=EditorGUILayout.Toggle("장애물 회피",s.AvoidObstacles);
                if(s.AvoidObstacles){
                    s.Obstacles=EditorGUILayout.MaskField("장애물 레이어",s.Obstacles.value,Enumerable.Range(0,32).Select(i=>LayerMask.LayerToName(i)).ToArray());
                    s.Clearance=EditorGUILayout.Slider("여유 거리",s.Clearance,.01f,.5f);
                }
            }else DrawKeys(s);
            GUILayout.Space(10);
            pathVisible=EditorGUILayout.Toggle("Scene 경로",pathVisible);
            using(new EditorGUILayout.HorizontalScope()){
                if(GUILayout.Button("샷 저장"))Archive(false);
                if(GUILayout.Button("굴림 컷 묶음 저장"))Archive(true);
            }
        }

        void EventDetails(PresentationEventData e)
        {
            using var data=new SerializedObject(selectedSkill);
            var entry=data.FindProperty("RollSegments").GetArrayElementAtIndex(selectedRollIndex).FindPropertyRelative("Events").GetArrayElementAtIndex(selectedEventIndex);
            string fields=e.EventType switch{
                PresentationEventType.Lighting=>"Tint Strength LocalOffset Range Envelope",
                PresentationEventType.Overlay=>"HideHud CanvasNames Tint Graphic Strength Envelope",
                PresentationEventType.ScreenEffect=>"Tint Graphic Strength Envelope",
                PresentationEventType.Letterbox=>"Tint Strength Envelope",
                PresentationEventType.CameraNoise=>"Strength NoiseHz Envelope",
                PresentationEventType.TimeScale=>"Strength Envelope",
                PresentationEventType.PostProcessing=>"EffectProfile Strength Envelope",
                PresentationEventType.Vfx=>"TargetSide Socket CustomSocketName LocalOffset LocalEulerOffset AttachToSocket VfxDefinition VfxPrefab VfxScale",
                PresentationEventType.Sfx=>"TargetSide AudioClip Volume Pitch ScalePitchWithSlowMo",
                PresentationEventType.CameraShake=>"CameraShakeForce",
                PresentationEventType.Weapon=>"TargetSide WeaponState",
                PresentationEventType.Reaction=>"TargetSide ReactionType CustomReactionKey",
                PresentationEventType.Movement=>"TargetSide MoveDeltaLocal MoveCurve",
                PresentationEventType.FacialExpression=>"TargetSide BlendShapeName BlendShapeWeight",
                PresentationEventType.ShaderEffect=>"TargetSide ShaderPropertyName UseShaderColor ShaderFloatValue ShaderColorValue",
                PresentationEventType.HitStop=>"HitStopDuration HitStopScope",
                _=>"TargetSide CustomPayload"
            };
            foreach(string key in (fields+" CancelOnClashLose StopOnSegmentEnd").Split(' '))
                if(entry.FindPropertyRelative(key) is SerializedProperty field)
                    EditorGUILayout.PropertyField(field,new GUIContent(key switch{"HideHud"=>"전투 UI 숨김","CanvasNames"=>"Canvas 이름 (,)", "Strength"=>"강도 / 배율","Tint"=>"색상","Envelope"=>"시간별 강도","Range"=>"범위","NoiseHz"=>"주파수","EffectProfile"=>"볼륨 프로필","Graphic"=>"이미지",_=>field.displayName}),true);
            if(data.ApplyModifiedProperties())MarkSkillDirty();
        }
    }
}
