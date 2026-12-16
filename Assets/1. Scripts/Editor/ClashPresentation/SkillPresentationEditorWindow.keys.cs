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
        void ReadPose(CinematicShot shot,Camera camera,bool scene)
        {
            if(!camera)return;
            shot.Basis(previewRunner.AttackerHandle,previewRunner.DefenderHandle,out var center,out var axes);
            var inv=Quaternion.Inverse(axes);
            var pos=camera.transform.position;
            if(scene&&Vector3.Distance(pos,center)>50f){
                status="먼저 Scene 뷰를 프리뷰 무대로 이동하세요.";
                return;
            }
            shot.Offset=inv*(pos-center);
            Vector3 angles=(inv*camera.transform.rotation).eulerAngles;
            shot.Euler=new Vector3(Mathf.DeltaAngle(0,angles.x),Mathf.DeltaAngle(0,angles.y),0);
            shot.AutoAim=false;shot.Roll=Mathf.DeltaAngle(0,angles.z);shot.Fov=camera.fieldOfView;
            shot.Movement=ShotMovement.Keyframed;shot.Travel=shot.OrbitDegrees=0;
        }

        void DrawKeys(CinematicShot s)
        {
            EditorGUILayout.HelpBox("커브의 가로축은 샷 시작 0부터 끝 1까지입니다. 키가 있는 속성은 커브 값을 사용합니다.",MessageType.None);
            channel=EditorGUILayout.Popup("속성",channel,Channels);
            var c=Curves(s)[channel];
            float t=KeyTime;
            GUILayout.Label($"현재 위치   {currentFrame}f    ·    {t:P0}");
            var updated=EditorGUILayout.CurveField(GUIContent.none,c,Teal,new Rect(),GUILayout.Height(98));
            if(updated!=null && updated!=c){c.keys=updated.keys;}
            float value=CinematicShot.Sample(c,t,Defaults(s)[channel]);
            float next=EditorGUILayout.FloatField("키 값",value);
            if(next!=value)SetKey(c,t,next);
            using(new EditorGUILayout.HorizontalScope()){
                if(GUILayout.Button("키 추가")){SetKey(c,t,next);GUI.changed=true;}
                if(GUILayout.Button("키 삭제")){
                    int k=Array.FindIndex(c.keys,key=>Mathf.Abs(key.time-t)<.0005f);
                    if(k>=0)c.RemoveKey(k);
                    GUI.changed=true;
                }
            }
            using(new EditorGUILayout.HorizontalScope()){
                foreach(string mode in new[]{"Linear","Constant","Ease In","Ease Out","Smooth"}){
                    if(GUILayout.Button(mode,EditorStyles.miniButton)){
                        for(int i=0;i<c.length;i++){
                            var tangent=mode=="Linear"?AnimationUtility.TangentMode.Linear:mode=="Constant"?AnimationUtility.TangentMode.Constant:AnimationUtility.TangentMode.ClampedAuto;
                            AnimationUtility.SetKeyLeftTangentMode(c,i,mode=="Ease In"?AnimationUtility.TangentMode.Linear:tangent);
                            AnimationUtility.SetKeyRightTangentMode(c,i,mode=="Ease Out"?AnimationUtility.TangentMode.Linear:tangent);
                        }
                        GUI.changed=true;
                    }
                }
            }
            if(GUILayout.Button("현재 구도 키   K"))KeyShot(false);
            if(GUILayout.Button("Scene 뷰를 프리뷰 무대로 이동")&&SceneView.lastActiveSceneView){
                var cam=previewRunner.PreviewCamera;
                if(cam)SceneView.lastActiveSceneView.LookAt(cam.transform.position+cam.transform.forward*3,cam.transform.rotation,1.5f,false,true);
            }
            if(GUILayout.Button("Scene 뷰 구도 키   Shift K"))KeyShot(true);
        }
        static float[] Defaults(CinematicShot s)=>new[]{s.Offset.x,s.Offset.y,s.Offset.z,s.Euler.x,s.Euler.y,s.Roll,s.Fov,0,s.Offset.magnitude,s.Noise,s.Frequency,s.AimOffset.x,s.AimOffset.y,s.AimOffset.z,0,1,1,0,0,s.Damping};
        static void SetKey(AnimationCurve c,float t,float v){
            int index=Array.FindIndex(c.keys,k=>Mathf.Abs(k.time-t)<.0005f);
            if(index>=0)c.RemoveKey(index);
            int added=c.AddKey(t,v);
            if(added>=0)c.SmoothTangents(added,0);
        }
        void KeyShot(bool scene)
        {
            var s=Cut.Shot;
            Undo.RecordObject(selectedSkill,"Capture camera keys");
            if(scene){
                if(!SceneView.lastActiveSceneView)return;
                var camera=SceneView.lastActiveSceneView.camera;
                s.Basis(previewRunner.AttackerHandle,previewRunner.DefenderHandle,out var center,out _);
                if(Vector3.Distance(camera.transform.position,center)>50){status="Scene 뷰를 프리뷰 무대로 이동하세요.";return;}
                ReadPose(s,camera,true);
            }
            var curves=Curves(s);
            var values=Defaults(s);
            for(int i=0;i<=6;i++){
                float v=scene?values[i]:CinematicShot.Sample(curves[i],KeyTime,values[i]);
                if(i>=3&&i<=5&&curves[i].length>0){
                    float prior=curves[i].Evaluate(KeyTime);
                    v=prior+Mathf.DeltaAngle(prior,v);
                }
                SetKey(curves[i],KeyTime,v);
            }
            MarkSkillDirty();Seek(currentFrame);
        }
        void DrawShotPath(SceneView view)
        {
            if(!pathVisible||classic||previewRunner==null||Cut?.Shot==null)return;
            var s=Cut.Shot;
            s.Basis(previewRunner.AttackerHandle,previewRunner.DefenderHandle,out var center,out var axes);
            var points=new Vector3[41];
            float span=Vector3.Distance(previewRunner.CurrentAttackerWorldPos,previewRunner.CurrentDefenderWorldPos);
            for(int i=0;i<=40;i++)s.Evaluate(center,axes,i/40f,span,out points[i],out _,out _,s.AimCenter(previewRunner.AttackerHandle,previewRunner.DefenderHandle,center));
            using(new Handles.DrawingScope(Teal)){
                Handles.DrawAAPolyLine(3,points);
                Handles.DrawWireDisc(center,Vector3.up,.12f);
                Handles.DrawDottedLine(center,points[Mathf.RoundToInt(KeyTime*40)],4);
            }
        }
    }
}
