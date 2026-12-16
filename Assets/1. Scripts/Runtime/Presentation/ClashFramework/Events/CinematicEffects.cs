using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using Unity.Cinemachine;
using E = ProjectAbyss.Presentation.Clash.PresentationEventType;
namespace ProjectAbyss.Presentation.Clash
{
    // Each event owns its resources, including on early exit and overlapping segments.
    sealed class CinematicEffects : IPresentationEventHandler
    {
        readonly System.Collections.Generic.Dictionary<PresentationEventRuntimeInstance,System.Collections.Generic.List<Canvas>> claimed=new();
        readonly System.Collections.Generic.HashSet<Canvas> hidden=new();
        void Hide(PresentationEventRuntimeInstance i){
            var names=(i.Data.CanvasNames??"").Split(',');
            var list=claimed[i]=new();
            foreach(var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)){
                if(!c.isRootCanvas || c.renderMode==RenderMode.WorldSpace || c.name.StartsWith("Abyss FX"))continue;
                if(!string.IsNullOrWhiteSpace(i.Data.CanvasNames) && !System.Array.Exists(names,n=>n.Trim()==c.name))continue;
                if(!c.enabled&&!hidden.Contains(c))continue;
                hidden.Add(c);list.Add(c);c.enabled=false;
            }
        }
        void Release(PresentationEventRuntimeInstance i){
            if(!claimed.Remove(i,out var list))return;
            foreach(var c in list){
                bool held=false;
                foreach(var group in claimed.Values)if(group.Contains(c)){held=true;break;}
                if(held)continue;
                if(c)c.enabled=true;
                hidden.Remove(c);
            }
        }
        public E EventType { get; }
        public CinematicEffects(E type) => EventType=type;
        public void Begin(BattlePresentationContext ctx, PresentationEventRuntimeInstance i)
        {
            var d=i.Data;
            var camera=ctx.OverrideCinemachineBrain ? ctx.OverrideCinemachineBrain.GetComponent<Camera>() : ctx.IsPreviewMode ? null : Camera.main;
            if(!camera)return;
            var go=i.Effect=new GameObject("Abyss FX "+EventType){hideFlags=HideFlags.HideAndDontSave};
            go.transform.SetParent(camera.transform,false);
            if(EventType==E.Lighting){
                var light=go.AddComponent<Light>();
                light.type=LightType.Point;
                light.range=Mathf.Max(.1f,d.Range);
                light.color=d.Tint;
                i.Light=light;
            }else if(EventType==E.PostProcessing){
                var volume=i.VolumeLayer=go.AddComponent<Volume>();
                volume.isGlobal=false;
                volume.priority=200;
                volume.sharedProfile=d.EffectProfile;
                var box=go.AddComponent<BoxCollider>();
                box.isTrigger=true;
                box.size=Vector3.one*.05f;
            }else if(EventType==E.Letterbox||EventType==E.ScreenEffect||EventType==E.Overlay){
                if(EventType==E.Overlay && d.HideHud){
                    if(!ctx.IsPreviewMode)Hide(i);
                    if(!d.Graphic)return;
                }
                var canvas=go.AddComponent<Canvas>();
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;
                canvas.planeDistance=camera.nearClipPlane+.04f;
                canvas.sortingOrder=32000;
                i.Images=new Image[EventType==E.Letterbox?2:1];
                for(int j=0;j<i.Images.Length;j++){
                    var img=i.Images[j]=new GameObject("Overlay",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image)).GetComponent<Image>();
                    img.transform.SetParent(go.transform,false);
                    img.raycastTarget=false;
                    img.sprite=d.Graphic;
                    img.preserveAspect=EventType==E.Overlay;
                }
            }
            Update(ctx,i,0,0);
        }
        public void Update(BattlePresentationContext ctx,PresentationEventRuntimeInstance i,float t,float dt)
        {
            if(!i.Effect)return;
            var d=i.Data;
            float k=CinematicShot.Sample(d.Envelope,t,1);
            float value=k*d.Strength;
            if(i.Light){
                var actor=ctx.GetActor(i.SourceIsFirst);
                i.Light.transform.position=(actor?.EffectiveTransform?actor.EffectiveTransform.position:Vector3.zero)+d.LocalOffset;
                i.Light.intensity=Mathf.Max(0,value);
            }
            if(i.VolumeLayer)i.VolumeLayer.weight=Mathf.Clamp01(value);
            if(EventType==E.TimeScale)ctx.Clock.SetCue(i,Mathf.Clamp(Mathf.LerpUnclamped(1,d.Strength,k),.05f,4));
            if(EventType==E.CameraNoise)ctx.CinemachineRigController?.SetNoise(i,value,d.NoiseHz);
            if(i.Images==null)return;
            for(int j=0;j<i.Images.Length;j++){
                var img=i.Images[j];var rect=img.rectTransform;
                float bar=EventType==E.Letterbox?Mathf.Clamp(value,0,.49f):1;
                rect.anchorMin=new Vector2(0,j==0?0:1-bar);
                rect.anchorMax=new Vector2(1,j==0?bar:1);
                rect.offsetMin=rect.offsetMax=Vector2.zero;
                var color=d.Tint;
                if(EventType!=E.Letterbox)color.a*=Mathf.Clamp01(value);
                img.color=color;
            }
        }
        public void End(BattlePresentationContext ctx,PresentationEventRuntimeInstance i,bool cancelled)
        {
            if(EventType==E.TimeScale)ctx.Clock.SetCue(i,null);
            if(EventType==E.CameraNoise)ctx.CinemachineRigController?.SetNoise(i,0,0);
            Release(i);
            if(!i.Effect)return;
            i.Effect.SetActive(false);
            if(Application.isPlaying)Object.Destroy(i.Effect);else Object.DestroyImmediate(i.Effect);
            i.Effect=null;
        }
    }
}