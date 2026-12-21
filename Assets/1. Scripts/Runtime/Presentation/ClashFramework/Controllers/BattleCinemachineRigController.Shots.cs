using System.Collections.Generic;
using UnityEngine;
using Unity.Cinemachine;

namespace ProjectAbyss.Presentation.Clash
{
    public sealed partial class BattleCinemachineRigController
    {
        readonly List<CinemachineCamera> shotPool = new();
        CinemachineBrain shotBrain;
        CinemachineBlendDefinition originalBlend;
        CinemachineCamera liveCamera, sourceRigCamera;
        CinemachineVolumeSettings volume;
        PresentationEventData liveEvent;
        bool firstActor;
        float elapsed, progress, noiseTime, blendAge, shakeAge, shakeForce;
        Vector3 overviewPosition;
        Quaternion overviewRotation;
        float overviewFov;
        bool returning;
        AnimationCurve returnCurve;
        float returnSeconds;
        PresentationCameraBlendStyle returnStyle;
        public bool Returning=>returning;
        bool BeginReturn(PresentationCameraBlendStyle style,float duration,AnimationCurve curve){
            if(!liveCamera || !shotBrain || duration<=0 || style==PresentationCameraBlendStyle.Cut)return false;
            returning=true;blendAge=0;
            fromPosition=liveCamera.transform.position;fromRotation=liveCamera.transform.rotation;fromFov=liveCamera.Lens.FieldOfView;
            returnStyle=style;returnCurve=curve;returnSeconds=duration;
            liveEvent=null;
            return true;
        }
        Vector3 fromPosition;
        Quaternion fromRotation;
        float fromFov;
        public bool Pulse(float force)
        {
            if(!liveCamera)return false;
            shakeForce=Mathf.Clamp(force+shakeForce*Mathf.Exp(-shakeAge*15),0,2);
            shakeAge=0;
            return true;
        }
        public static float BlendWeight(PresentationCameraBlendStyle style,AnimationCurve custom,float t)
        {
            t=Mathf.Clamp01(t);
            return style switch{
                PresentationCameraBlendStyle.Cut=>1,
                PresentationCameraBlendStyle.Linear=>t,
                PresentationCameraBlendStyle.EaseIn=>t*t,
                PresentationCameraBlendStyle.EaseOut=>1-(1-t)*(1-t),
                PresentationCameraBlendStyle.HardIn=>t*t*t,
                PresentationCameraBlendStyle.HardOut=>1-Mathf.Pow(1-t,3),
                PresentationCameraBlendStyle.Custom when custom!=null && custom.length>0=>Mathf.Clamp01(custom.Evaluate(t)),
                _=>Mathf.SmoothStep(0,1,t)
            };
        }
        readonly Dictionary<PresentationEventRuntimeInstance,Vector2> noises=new();
        internal void SetNoise(PresentationEventRuntimeInstance i,float gain,float hz){
            if(gain==0)noises.Remove(i);else noises[i]=new Vector2(gain,hz);
        }
        Vector3 startCenter, filtered, previousCenter,velocity;
        Quaternion startAxes;

        bool BeginShot(BattlePresentationContext ctx, PresentationEventData ev, bool first, CinemachineCamera source=null)
        {
            var brain = ctx.OverrideCinemachineBrain;
            if (!brain && !ctx.IsPreviewMode && Camera.main) brain = Camera.main.GetComponent<CinemachineBrain>();
            if (!brain && !ctx.IsPreviewMode && activeRig) brain = activeRig.Brain;
            if (!brain) return false;
            if (brain != shotBrain)
            {
                ReleaseShots();
                shotBrain = brain;
                originalBlend = brain.DefaultBlend;
                var view=brain.GetComponent<Camera>();
                overviewPosition=view.transform.position;overviewRotation=view.transform.rotation;overviewFov=view.fieldOfView;
            }
            if (!source && activeRig){activeRig.RestoreOverview();activeRig = null;}
            var next = shotPool.Find(c=>c && c!=liveCamera && !brain.IsLiveChild(c) && !brain.IsLiveInBlend(c));
            if (!next)
            {
                var go = new GameObject("Abyss Shot " + shotPool.Count) {hideFlags=HideFlags.HideAndDontSave};
                go.SetActive(false);
                next = go.AddComponent<CinemachineCamera>();
                next.Priority = -100;
                shotPool.Add(next);
            }
            var output=brain.GetComponent<Camera>();
            fromPosition=liveCamera?liveCamera.transform.position:output.transform.position;
            fromRotation=liveCamera?liveCamera.transform.rotation:output.transform.rotation;
            fromFov=liveCamera?liveCamera.Lens.FieldOfView:output.fieldOfView;
            blendAge=0;
            LowerShot();
            liveCamera = next;
            sourceRigCamera=source;
            if(source){
                source.PreviousStateIsValid=false;
                source.Priority=-100;
                source.OutputChannel=0;
            }
            liveEvent = ev;
            firstActor = first;
            elapsed = progress = 0;
            ev.Shot?.Basis(ctx.GetActor(first),ctx.GetOpponent(first),out startCenter,out startAxes);
            previousCenter=filtered=startCenter;velocity=Vector3.zero;
            // Use one clock for procedural cuts. The Brain still owns native rigs and overview transitions.
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut,0);
            volume=next.GetComponent<CinemachineVolumeSettings>();
            if(ev.Shot?.Volume && !volume)volume=next.gameObject.AddComponent<CinemachineVolumeSettings>();
            if(volume){
                volume.InvalidateCachedProfile();
                volume.Profile=ev.Shot?.Volume;
                volume.enabled=ev.Shot?.Volume!=null;
            }
            next.OutputChannel = ctx.OverrideOutputChannel != 0 ? ctx.OverrideOutputChannel : OutputChannels.Default;
            EvaluateShot(0);
            next.Priority = 500;
            next.gameObject.SetActive(true);
            next.PreviousStateIsValid = false;
            HasActiveRigCamera = true;
            return true;
        }

        public CinemachineCamera CurrentShotCamera => liveCamera;
        public string CurrentShotName => returning?null:sourceRigCamera?sourceRigCamera.name:liveEvent?.DisplayName;
        public bool OwnsShot(PresentationEventData data) => liveEvent == data;

        public void SetShotTime(PresentationEventData data, float t)
        {
            if (data != liveEvent || data.Shot == null || data.Shot.Clock != ShotClock.Animation) return;
            progress = Mathf.Clamp01(t);
            EvaluateShot(0);
        }

        void EvaluateShot(float dt)
        {
            if(returning && liveCamera){
                blendAge+=dt;
                float f=BlendWeight(returnStyle,returnCurve,blendAge/returnSeconds);
                liveCamera.transform.SetPositionAndRotation(Vector3.Lerp(fromPosition,overviewPosition,f),Quaternion.Slerp(fromRotation,overviewRotation,f));
                var backLens=liveCamera.Lens;
                backLens.FieldOfView=Mathf.Lerp(fromFov,overviewFov,f);
                liveCamera.Lens=backLens;
                if(volume)volume.Weight=Mathf.Min(volume.Weight,1-f);
                if(blendAge>=returnSeconds){LowerShot();HasActiveRigCamera=false;}
                return;
            }
            if (!liveCamera || liveEvent==null || boundContext == null) return;
            var shot = liveEvent.Shot;
            Vector3 pos; Quaternion rot; float fov;
            if(sourceRigCamera){
                sourceRigCamera.InternalUpdateCameraState(Vector3.up,dt);
                var state=sourceRigCamera.State;
                pos=state.GetFinalPosition();rot=state.GetFinalOrientation();fov=state.Lens.FieldOfView;
            }else{
            if(shot==null)return;
            var a = boundContext.GetActor(firstActor);
            var b = boundContext.GetOpponent(firstActor);
            shot.Basis(a,b,out var center,out var axes);
            if (shot.Space == ShotSpace.Start || shot.Movement == ShotMovement.Static)
            {
                center = startCenter;
                axes = startAxes;
            }
            if(shot.LockPosition)center=startCenter;
            if(shot.LockRotation)axes=startAxes;
            if(dt>0){
                velocity=Vector3.Lerp(velocity,Vector3.ClampMagnitude((center-previousCenter)/dt,14),1-Mathf.Exp(-dt*14));
                previousCenter=center;
            }
            center+=velocity*shot.Prediction;
            if(shot.DeadRadius>0)center=Vector3.MoveTowards(center,filtered,shot.DeadRadius);
            if (shot.Clock != ShotClock.Animation)
            {
                elapsed += dt > 0 && shot.Clock == ShotClock.Unscaled && Application.isPlaying ? Time.unscaledDeltaTime : dt;
                progress = Mathf.Clamp01(elapsed/Mathf.Max(.01f,shot.Seconds));
            }
            float damping=CinematicShot.Sample(shot.Smooth,progress,shot.Damping);
            filtered = damping <= 0 ? center : Vector3.Lerp(filtered,center,1-Mathf.Exp(-dt/damping));
            float span = a?.EffectiveTransform && b?.EffectiveTransform ?
                Vector3.Distance(a.EffectiveTransform.position,b.EffectiveTransform.position) : 0;
            shot.Evaluate(filtered,axes,progress,span,out pos,out rot,out fov,shot.AimCenter(a,b,filtered));
            }
            blendAge+=dt;
            float w=liveEvent.CameraBlendDuration<=0?1:BlendWeight(liveEvent.CameraBlendStyle,liveEvent.CameraBlendCustomCurve,blendAge/liveEvent.CameraBlendDuration);
            pos=Vector3.Lerp(fromPosition,pos,w);
            rot=Quaternion.Slerp(fromRotation,rot,w);
            fov=Mathf.Lerp(fromFov,fov,w);
            if(shakeForce>0){
                shakeAge+=dt;
                pos+=rot*new Vector3(Mathf.Sin(67*shakeAge),Mathf.Cos(83*shakeAge),0)*(.22f*shakeForce*Mathf.Exp(-shakeAge*12));
                if(shakeAge>.6f)shakeForce=0;
            }
            noiseTime+=dt;
            foreach(var n in noises.Values){
                float phase=noiseTime*n.y;
                rot*=Quaternion.Euler(n.x*(2*Mathf.PerlinNoise(phase,.14f)-1),n.x*(2*Mathf.PerlinNoise(.35f,phase)-1),0);
            }
            liveCamera.transform.SetPositionAndRotation(pos,rot);
            var lens = sourceRigCamera?sourceRigCamera.State.Lens:liveCamera.Lens;
            lens.Dutch=0;
            lens.FieldOfView = fov;
            if(!sourceRigCamera){
            lens.NearClipPlane = .03f;
            lens.ModeOverride=shot.Physical?LensSettings.OverrideModes.Physical:LensSettings.OverrideModes.None;
            lens.PhysicalProperties.LensShift=new Vector2(CinematicShot.Sample(shot.ShiftX,progress),CinematicShot.Sample(shot.ShiftY,progress));
            if(volume && volume.enabled){
                volume.Weight = Mathf.Clamp01(CinematicShot.Sample(shot.Weight,progress,1));
                volume.FocusTracking=shot.Focus.length>0?CinemachineVolumeSettings.FocusTrackingMode.Camera:CinemachineVolumeSettings.FocusTrackingMode.None;
                volume.FocusOffset=Mathf.Max(.01f,CinematicShot.Sample(shot.Focus,progress,1));
            }
            }
            liveCamera.Lens = lens;
        }

        void LowerShot()
        {
            returning=false;
            if (liveCamera) liveCamera.Priority = -100;
            liveCamera = null;
            sourceRigCamera=null;
            liveEvent = null;
            volume = null;
        }

        void ReleaseShots()
        {
            LowerShot();
            if (shotBrain) shotBrain.DefaultBlend = originalBlend;
            foreach (var c in shotPool) if (c) DestroyObjectSafe(c.gameObject);
            noises.Clear();noiseTime=shakeForce=0;shotPool.Clear();
            shotBrain = null;
        }
    }
}