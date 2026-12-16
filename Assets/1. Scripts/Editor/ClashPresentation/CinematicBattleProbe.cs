using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine;
using Unity.Cinemachine;
using ProjectAbyss.Presentation.Clash;
namespace ProjectAbyss.Editor.ClashPresentation
{
    // Play mode only. Both contexts use the coordinator; callbacks only record visual status.
    public static class CinematicBattleProbe
    {
        static SkillPresentationPreviewRunner a,b;
        static Camera main;
        static CinemachineBrain brain;
        static int rendered;
        static int frame,steps,active,different,settled,blending,wait;
        static string trace;
        static Vector3 returned;
        static int returning;
        static string previous;static float age;
        static Vector3 sourceMax,outputMax,blendMax;
        static readonly HashSet<string> seen=new();
        public static string Report{get;private set;}="idle";
        public static void Start(SkillPresentationSO skill,GameObject first,GameObject second,ClashPresentationConfigSO config)
        {
            if(!Application.isPlaying || !skill || !first || !second || a!=null)throw new InvalidOperationException("Play mode, skill and both actors required");
            main=Camera.main;
            if(!main || !(brain=main.GetComponent<CinemachineBrain>()))throw new InvalidOperationException("Main Brain missing");
            trace="";previous=null;returning=0;returned=Vector3.zero;seen.Clear();frame=steps=active=different=settled=blending=wait=0;
            sourceMax=outputMax=blendMax=Vector3.zero;
            Report="running";
            try{
                a=new SkillPresentationPreviewRunner();
                b=new SkillPresentationPreviewRunner();
                b.SetProbeOrigin(Vector3.zero);
                foreach(var runner in new[]{a,b}){
                    runner.EnsureStage(first,second,null,null);
                    runner.StartOneSidedRollsPreview(skill,config);
                }
                b.UseBattleOutput();
                rendered=0;
                RenderPipelineManager.endCameraRendering+=AfterRender;
                EditorApplication.update+=Step;
                EditorApplication.playModeStateChanged+=OnMode;
            }catch{Stop();throw;}
        }
        static void OnMode(PlayModeStateChange s){if(s==PlayModeStateChange.ExitingPlayMode)Stop();}
        static Vector3 Error(Transform x,Transform y,float fov) => new(
            Vector3.Distance(x.position-a.StageOrigin,y.position-b.StageOrigin),
            Quaternion.Angle(x.rotation,y.rotation),Mathf.Abs(fov));
        static void Step(){
            if(!Application.isPlaying||!main){Stop();return;}
            if(frame==Time.frameCount || rendered!=steps)return;
            frame=Time.frameCount;
            try{
                if(++steps>1800 || (!a.IsPlaying && !b.IsPlaying && ++wait>20)){Stop();return;}
                float dt=Mathf.Clamp(Time.unscaledDeltaTime,.001f,.05f);
                a.Advance(dt);b.Advance(dt);
                a.RenderPreview(384,216);
                Report="running "+steps+" "+active;
            }catch(Exception ex){Stop();Report+=ex.ToString();Debug.LogException(ex);}
        }
        static void AfterRender(ScriptableRenderContext context,Camera cam){
            if(cam!=main||a==null||b==null||rendered==steps)return;
            rendered=steps;
            try{
                if(steps>0){
                    var l=a.PlaybackContext?.CinemachineRigController;
                    var r=b.PlaybackContext?.CinemachineRigController;
                    if(l?.HasActiveRigCamera!=r?.HasActiveRigCamera || l?.CurrentShotName!=r?.CurrentShotName || l?.Returning!=r?.Returning)different++;
                    bool native=l?.CurrentShotCamera==null && l?.ActiveRig && l.HasActiveRigCamera && r?.ActiveRig && r.HasActiveRigCamera;
                    if(native){
                        active++;
                        var left=a.PreviewCamera.GetComponent<CinemachineBrain>();
                        var name=brain.ActiveVirtualCamera?.Name;
                        if(name!=left.ActiveVirtualCamera?.Name)different++;
                        seen.Add(name??"unknown");
                        var delta=Error(a.PreviewCamera.transform,main.transform,a.PreviewCamera.fieldOfView-main.fieldOfView);
                        if(brain.IsBlending||left.IsBlending){blending++;blendMax=Vector3.Max(blendMax,delta);}
                        else {settled++;outputMax=Vector3.Max(outputMax,delta);}
                    }
                    if(!native && active>0 && l?.CurrentShotName==null && r?.CurrentShotName==null && b.IsPlaying){
                        returning++;
                        returned=Vector3.Max(returned,Error(a.PreviewCamera.transform,main.transform,a.PreviewCamera.fieldOfView-main.fieldOfView));
                    }
                    if(l?.CurrentShotCamera && r?.CurrentShotCamera && !r.Returning){
                        active++;seen.Add(r.CurrentShotName);
                        var x=l.CurrentShotCamera;var y=r.CurrentShotCamera;
                        sourceMax=Vector3.Max(sourceMax,Error(x.transform,y.transform,x.Lens.FieldOfView-y.Lens.FieldOfView));
                        var error=Error(a.PreviewCamera.transform,main.transform,a.PreviewCamera.fieldOfView-main.fieldOfView);
                        if(error.magnitude>.005f && trace.Length<650)trace+=$" {steps} {r.CurrentShotName} P{Vector3.Distance(x.transform.position,a.PreviewCamera.transform.position):F3} B{Vector3.Distance(y.transform.position,main.transform.position):F3} err{error:F3}";
                        if(l.CurrentShotName!=previous){age=0;previous=l.CurrentShotName;}age+=Time.unscaledDeltaTime;
                        if(age<.3f||brain.IsBlending||a.PreviewCamera.GetComponent<CinemachineBrain>().IsBlending){
                            blending++;blendMax=Vector3.Max(blendMax,error);
                        }else{
                            settled++;outputMax=Vector3.Max(outputMax,error);
                        }
                    }
                }
            }catch(Exception ex){Stop();Report+=ex.ToString();Debug.LogException(ex);}
        }
        public static void Stop(){
            RenderPipelineManager.endCameraRendering-=AfterRender;
            EditorApplication.update-=Step;
            EditorApplication.playModeStateChanged-=OnMode;
            Report=$"rendered={rendered} finished={a!=null&&!a.IsPlaying&&b!=null&&!b.IsPlaying} steps={steps} active={active} mismatch={different} shots={string.Join("/",seen)} input={sourceMax:F4} settled={settled} output={outputMax:F4} blending={blending} transition={blendMax:F4} return={returning}/{returned:F4} final="+brain?.ActiveVirtualCamera?.Name+trace;
            Debug.Log(Report);try{a?.Dispose();}finally{a=null;b?.Dispose();b=null;}
        }
    }
}