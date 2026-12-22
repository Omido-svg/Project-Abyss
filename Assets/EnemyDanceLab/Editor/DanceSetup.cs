using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using MagicaCloth2;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using U=UnityEngine.Object;
public static class DanceSetup {
 const string D="Assets/EnemyDanceLab/";
 static Transform Child(string n,Transform parent,Vector3 pos){
  var t=new GameObject(n).transform;t.SetParent(parent,false);t.localPosition=pos;return t;
 }
 static T Save<T>(T a,string path) where T:U {
  T old=AssetDatabase.LoadAssetAtPath<T>(path);
  if(!old){AssetDatabase.CreateAsset(a,path);return a;}
  EditorUtility.CopySerialized(a,old);EditorUtility.SetDirty(old);return old;
 }
 public static Material Toon(string key){
  var mat=new Material(Shader.Find("ProjectAbyss/Toon/Character High"));
  string name=D+"Models/"+key;
  var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(name+"_Base.png");
  if(!tex)throw new System.Exception("Base "+key);
  mat.SetTexture("_BaseMap",tex);mat.SetFloat("_PA_UseDiffuseRampTex",0);
  var normal=name+"_Normal.png";
  if(AssetImporter.GetAtPath(normal) is TextureImporter t){
   if(t.textureType!=TextureImporterType.NormalMap){t.textureType=TextureImporterType.NormalMap;t.SaveAndReimport();}
   mat.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(normal));mat.SetFloat("_UseNormalMap",1);
  }
  return Save(mat,D+key+".mat");
 }
 static void Extra(SkinnedMeshRenderer s,string key){
  var mesh=U.Instantiate(s.sharedMesh);var bones=s.bones.ToList();var bind=mesh.bindposes.ToList();
  int hi=bones.FindIndex(b=>b.name.EndsWith(":Hips"));var hip=bones[hi];
  var center=bind[hi].inverse.MultiplyPoint3x4(Vector3.zero);
  var vs=mesh.vertices;var bw=mesh.boneWeights;var original=bones.Count;
  int count=0;
  for(int j=0;j<8;j++){
   float theta=j*Mathf.PI/4;Vector3 dir=new Vector3(Mathf.Sin(theta),0,Mathf.Cos(theta));
   var parent=hip;
   for(int k=0;k<4;k++){
    var pos=center+dir*(.105f+.009f*k)+Vector3.up*(.043f-.042f*k);
    var local=bind[bones.IndexOf(parent)].MultiplyPoint3x4(pos);
    var bone=Child("LabHem_"+j+"_"+k,parent,local);
    bind.Add(Matrix4x4.Translate(-local)*bind[bones.IndexOf(parent)]);bones.Add(bone);parent=bone;
   }
  }
  for(int i=0;i<bw.Length;i++){
   var w=bw[i];string n=bones[w.boneIndex0].name;
   if(!(n.Contains("Hips")||n.Contains("UpLeg")||n.EndsWith("Spine")))continue;
   var d=vs[i]-center;float r=new Vector2(d.x,d.z).magnitude;
   if(d.y<-.12f||d.y>.037f||r<.068f)continue;
   float f=.36f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.035f,-.045f,d.y))*Mathf.InverseLerp(-.12f,-.07f,d.y)*Mathf.InverseLerp(.068f,.11f,r);
   if(f<.002f)continue;
   float sector=Mathf.Repeat(Mathf.Atan2(d.x,d.z)*4/Mathf.PI,8);int j=Mathf.FloorToInt(sector);
   int k=Mathf.Clamp(Mathf.RoundToInt((.043f-d.y)/.042f),1,3);
   float factor=(1-f)/(w.weight0+w.weight1);
   w.weight0*=factor;w.weight1*=factor;w.boneIndex2=original+4*j+k;w.boneIndex3=original+4*((j+1)%8)+k;
   w.weight2=f*(1-(sector-j));w.weight3=f*(sector-j);bw[i]=w;count++;
  }
  if(count==0)throw new System.Exception("No hem points "+key);
  mesh.bindposes=bind.ToArray();mesh.boneWeights=bw;s.bones=bones.ToArray();s.sharedMesh=Save(mesh,D+key+"_TestHem.asset");
  Debug.Log(key+" test hem "+count);
 }
 static void Cloth(Transform top,Transform[] ts,SkinnedMeshRenderer body){
  var groups=ts.Where(t=>Secondary(t.name)&&!Secondary(t.parent.name)).GroupBy(t=>t.name.Contains("Sleeve")?"Sleeve"+t.name.Last():t.name.Contains("Flag")?"Flag":t.name.Contains("Cape")?"Cape":t.name.Contains("Coat")?"Coat":"Hem");
  var cols=new Dictionary<string,ColliderComponent>();
  var vs=body.sharedMesh.vertices;var ws=body.sharedMesh.boneWeights;var bp=body.sharedMesh.bindposes;var bones=body.bones;
  foreach(var group in groups){
   var obj=Child("MC2_"+group.Key,top,Vector3.zero);var mc=obj.gameObject.AddComponent<MagicaCloth>();var d=mc.SerializeData;
   d.clothType=ClothProcess.ClothType.BoneCloth;
   d.rootBones=group.ToList();
   if(group.Count()>1){
    var mid=group.Aggregate(Vector3.zero,(a,t)=>a+t.position)/group.Count();
    if(group.Key=="Hem")d.rootBones=group.OrderBy(t=>Mathf.Atan2(t.position.x-mid.x,t.position.z-mid.z)).ToList();
    d.connectionMode=group.Key=="Hem"?RenderSetupData.BoneConnectionMode.SequentialLoopMesh:RenderSetupData.BoneConnectionMode.AutomaticMesh;
   }
   d.gravity=1.6f;d.damping=new CurveSerializeData(.17f);d.radius=new CurveSerializeData(.004f);d.animationPoseRatio=.9f;
   d.angleRestorationConstraint.useAngleRestoration=true;d.angleRestorationConstraint.stiffness=new CurveSerializeData(.69f,1,.54f);
   d.angleLimitConstraint.useAngleLimit=true;d.angleLimitConstraint.limitAngle=new CurveSerializeData(26,.25f,1);
   if(group.First().name.StartsWith("LabHem")){
    d.angleRestorationConstraint.stiffness=new CurveSerializeData(.91f);
    d.angleLimitConstraint.limitAngle=new CurveSerializeData(12);
    d.blendWeight=.45f;d.gravity=.9f;
   }
   if(group.Key=="Flag")continue;
   var list=d.colliderCollisionConstraint;list.mode=ColliderCollisionConstraint.Mode.Edge;
   string[] parts=group.Key.StartsWith("Sleeve")?new[]{"LeftArm","RightArm","LeftForeArm","RightForeArm"}:group.Key=="Cape"?new[]{"Spine1","Spine2","LeftArm","RightArm","Hips"}:new[]{"LeftUpLeg","RightUpLeg","LeftLeg","RightLeg","Hips","Spine"};
   foreach(string part in parts){
    int idx=System.Array.FindIndex(bones,b=>b.name=="mixamorig:"+part);if(idx<0)continue;
    if(!cols.ContainsKey(part)){
     var b=bones[idx];var end=b.Cast<Transform>().FirstOrDefault(t=>t.name.StartsWith("mixamorig:")&&(!part.StartsWith("Spine")&&!part.Equals("Hips")||t.name.Contains("Spine")||t.name.Contains("Neck")));
     if(!end)continue;
     Vector3 delta=end.localPosition;var len=delta.magnitude;
     if(len<.01f)continue;
     var rad=new List<float>[] {new List<float>(),new List<float>()};
     for(int z=0;z<vs.Length;z++)if(ws[z].boneIndex0==idx){
      var v=bp[idx].MultiplyPoint3x4(vs[z]);float t=Vector3.Dot(delta,v)/(len*len);
      if(t>-.1f&&t<1.1f)rad[t>.5f?1:0].Add((v-delta*t).magnitude);
     }
     float Radius(int h){var r=rad[h];r.Sort();return Mathf.Clamp(r.Count<4?.049f:r[(int)(.92f*(r.Count-1))]+.001f,.023f,.104f);}
     var ct=Child("Fit_"+part,b,delta*.5f);ct.localRotation=Quaternion.FromToRotation(Vector3.up,delta);
     var col=ct.gameObject.AddComponent<MagicaCapsuleCollider>();col.direction=MagicaCapsuleCollider.Direction.Y;col.radiusSeparation=true;
     col.SetSize(Radius(1),Radius(0),len+Radius(0)+Radius(1));cols.Add(part,col);
    }
    if(group.First().name.StartsWith("LabHem")){list.mode=ColliderCollisionConstraint.Mode.Point;if(!part.Contains("UpLeg"))continue;((MagicaCapsuleCollider)cols[part]).SetSize(.043f,.054f,.31f);}
    list.colliderList.Add(cols[part]);
   }
  }
 }
 static bool Secondary(string n)=>n.StartsWith("SEC_")||n.StartsWith("Coat_")||n.StartsWith("LabHem_");
 public static string Build(){
  if(SceneManager.GetActiveScene().isDirty||EditorApplication.isPlaying)throw new System.Exception("Unsafe scene change");
  var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
  var camera=new GameObject("Orbit").AddComponent<Camera>();camera.tag="MainCamera";camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.1f,.13f,.18f);camera.fieldOfView=40;camera.nearClipPlane=.01f;camera.transform.position=new Vector3(0,1.8f,32);camera.transform.rotation=Quaternion.Euler(3,180,0);
  var view=camera.gameObject.AddComponent<EnemyDanceViewer>();view.actors=new Transform[12];
  RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=Color.gray;
  var light=new GameObject("Key").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.18f;light.shadows=LightShadows.Soft;light.transform.rotation=Quaternion.Euler(42,148,0);
  var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);ground.name="Studio";ground.transform.position=Vector3.down*.055f;ground.transform.localScale=new Vector3(42,.1f,10);
  ground.GetComponent<Renderer>().sharedMaterial=Save(new Material(Shader.Find("Universal Render Pipeline/Lit")){color=new Color(.21f,.25f,.3f)},D+"Floor.mat");
  string[] names="돌격병 강타병 난타병 검투병 압박병 파쇄병 회복병 지휘관 중장병 반격병 구속병 침식병".Split(' ');
  for(int i=1;i<=12;i++){
   string key="E"+i.ToString("00");var path=D+"Models/"+key+".fbx";
   var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
   var go=U.Instantiate(model);go.name=i.ToString("00")+"  "+names[i-1];view.actors[i-1]=go.transform;
   var clip=U.Instantiate(AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().First(x=>!x.name.StartsWith("__preview__")));
   clip.name="Dancing_Test";
   var binds=AnimationUtility.GetCurveBindings(clip).Where(b=>!b.path.Split('/').Any(Secondary)).ToArray();
   var compact=new AnimationClip{name="Dancing_Test",frameRate=clip.frameRate};
   var keys=binds.Select(b=>{
    var curve=AnimationUtility.GetEditorCurve(clip,b);
    var all=curve.keys;
    if(all.Length>2&&all.All(x=>Mathf.Abs(x.value-all[0].value)<.000001f))return AnimationCurve.Constant(0,clip.length,all[0].value);
    return curve;
   }).ToArray();
   AnimationUtility.SetEditorCurves(compact,binds,keys);
   clip=compact;
   var st=AnimationUtility.GetAnimationClipSettings(clip);st.loopTime=true;AnimationUtility.SetAnimationClipSettings(clip,st);
   clip=Save(clip,D+key+"_Dancing.anim");
   var ctl=AssetDatabase.LoadAssetAtPath<AnimatorController>(D+key+".controller");
   if(!ctl){ctl=AnimatorController.CreateAnimatorControllerAtPath(D+key+".controller");ctl.AddMotion(clip);}
   var a=go.GetComponent<Animator>();if(!a)a=go.AddComponent<Animator>();a.runtimeAnimatorController=ctl;a.applyRootMotion=false;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
   var skins=go.GetComponentsInChildren<SkinnedMeshRenderer>();
   foreach(var s in skins){s.sharedMaterials=s.sharedMaterials.Select(x=>Toon(x.name)).ToArray();s.updateWhenOffscreen=true;}
   var body=skins.First(x=>x.name=="Low");
   if(new[]{2,9,10,11}.Contains(i))Extra(body,key);
   var ts=go.GetComponentsInChildren<Transform>();
   if(i==8){
    var flag=ts.First(t=>t.name=="RIG_Flag");var hand=ts.First(t=>t.name=="mixamorig:RightHand");
    flag.position+=hand.position-(ts.First(t=>t.name=="ROOT_Flag").position+Vector3.up*.58f);flag.SetParent(hand,true);
   }
   Cloth(go.transform,ts,body);go.transform.position=Vector3.right*(6.5f-i)*2.48f;
  }
  AssetDatabase.SaveAssets();
  if(!EditorSceneManager.SaveScene(scene,D+"EnemyDanceLab.unity"))throw new System.Exception("save failed");
  DanceUpgrade.Apply(); EliteDanceSetup.Append();
  return "Saved "+view.actors.Length+" actors / "+U.FindObjectsByType<MagicaCloth>(FindObjectsSortMode.None).Length+" teams";
 }
}

