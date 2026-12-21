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

        void ScanShots(){
            if(!selectedSkill || Roll==null || !attackerPrefab || !defenderPrefab || Application.isPlaying){
                ShowNotification(new GUIContent("편집 모드에서 스킬과 두 캐릭터를 선택하세요."));return;
            }
            var runner=new SkillPresentationPreviewRunner();
            int n=0,outside=0,blocked=0,uncheckedLayers=0;
            var warnings=new List<string>();
            try{
                runner.EnsureStage(attackerPrefab,defenderPrefab,attackerReactions,defenderReactions);
                foreach(var seg in selectedSkill.RollSegments){
                    var fps=seg.ResolveSampleRate(selectedSkill.DefaultClip);
                    var shots=seg.Events.Where(e=>e!=null&&!e.Muted&&e.EventType==PresentationEventType.Camera).OrderBy(e=>e.ResolveFrame(seg,fps)).ToList();
                    for(int f=seg.StartFrame;f<=seg.EndFrame;f++){
                        if((n%15)==0 && EditorUtility.DisplayCancelableProgressBar("촬영 검사",seg.Label+" "+f+"f",(float)(f-seg.StartFrame)/Math.Max(1,seg.EndFrame-seg.StartFrame)))return;
                        var ev=shots.LastOrDefault(e=>e.ResolveFrame(seg,fps)<=f);
                        if(ev==null || ev.CinemachineCameraKey==BattleCinemachineRigController.ReturnOverviewKey)continue;
                        runner.ScrubSegmentFrame(selectedSkill,seg,f,registry?.GlobalConfig,previewStagingOneSided);
                        runner.EvaluateCameraTrackAtFrame(selectedSkill,seg,f,fps);
                        runner.RenderPreview(256,new[]{144,110,192,455}[aspect]);
                        var cam=runner.PreviewCamera;
                        int mask=ev.Shot?.Obstacles.value??0;
                        bool off=false,hit=false;
                        n++;if(mask==0)uncheckedLayers++;
                        foreach(var actor in new[]{runner.AttackerHandle,runner.DefenderHandle}){
                            if(!actor?.EffectiveTransform)continue;
                            var pos=actor.Sockets?actor.Sockets.ResolveWorldPosition(PresentationSocketType.Chest,null):actor.EffectiveTransform.position+Vector3.up;
                            var v=cam.WorldToViewportPoint(pos);
                            if(v.z<=cam.nearClipPlane||v.x<0||v.x>1||v.y<0||v.y>1)off=true;
                            if(mask!=0 && Physics.Linecast(cam.transform.position,pos,mask,QueryTriggerInteraction.Ignore))hit=true;
                        }
                        if(off)outside++;if(hit)blocked++;
                        if(off||hit)warnings.Add($"{seg.Label} {f}f {ev.DisplayName} {(off?"화면 밖":"")} {(hit?"가림":"")}");
                    }
                }
                status=$"검사 {n}f · 인물 이탈 {outside}f · 가림 {blocked}f · 레이어 미설정 {uncheckedLayers}f";
                Debug.Log(status+"\n"+string.Join("\n",warnings),selectedSkill);
                ShowNotification(new GUIContent(status));
            }finally{EditorUtility.ClearProgressBar();runner.Dispose();}
        }
        void CompareBattle(){
            if(!Application.isPlaying || !selectedSkill || !attackerPrefab || !defenderPrefab){
                ShowNotification(new GUIContent("Battle Play 모드에서 두 캐릭터를 선택하세요."));return;
            }
            if(CinematicBattleProbe.Report.StartsWith("running")){CinematicBattleProbe.Stop();return;}
            previewRunner.StopPlayback();
            CinematicBattleProbe.Start(selectedSkill,attackerPrefab,defenderPrefab,registry?.GlobalConfig);
        }
    }
}
