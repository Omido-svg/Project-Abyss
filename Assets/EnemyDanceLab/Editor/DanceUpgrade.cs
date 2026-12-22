using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using System.Linq;
using System.Collections.Generic;
using MagicaCloth2;
using U=UnityEngine.Object;
public static class DanceUpgrade {
 const string D="Assets/EnemyDanceLab/";
 static T Store<T>(T value,string name) where T:U{
  var old=AssetDatabase.LoadAssetAtPath<T>(D+name);
  if(!old){AssetDatabase.CreateAsset(value,D+name);return value;}
  EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);return old;
 }
 static Transform Find(Transform t,string n)=>t.GetComponentsInChildren<Transform>(true).First(x=>x.name==n);
 static void Run(Transform t,int i){
  string id="E"+i.ToString("00");
  var raw=AssetDatabase.LoadAllAssetsAtPath(D+"Runs/"+id+"_Run.fbx").OfType<AnimationClip>().First(c=>!c.name.StartsWith("__preview__"));
  var clip=new AnimationClip{name="Run",frameRate=24};
  var binds=new List<EditorCurveBinding>();var curves=new List<AnimationCurve>();
  foreach(var src in AnimationUtility.GetCurveBindings(raw)){
   if(src.path.Split('/').Any(n=>n.StartsWith("SEC_")||n.StartsWith("Coat_")))continue;
   var dst=src;dst.path=src.path==""?"Armature":"Armature/"+src.path;
   if(!t.Find(dst.path))throw new System.Exception(id+" missing "+dst.path);
   binds.Add(dst);curves.Add(AnimationUtility.GetEditorCurve(raw,src));
  }
  AnimationUtility.SetEditorCurves(clip,binds.ToArray(),curves.ToArray());
  var st=AnimationUtility.GetAnimationClipSettings(clip);st.loopTime=true;AnimationUtility.SetAnimationClipSettings(clip,st);
  clip=Store(clip,id+"_Run.anim");
  var ctl=(AnimatorController)t.GetComponent<Animator>().runtimeAnimatorController;
  var sm=ctl.layers[0].stateMachine;sm.defaultState.name="Dance";
  var run=sm.states.Select(x=>x.state).FirstOrDefault(x=>x.name=="Run");
  if(!run)run=sm.AddState("Run",new Vector3(275,145,0));
  run.motion=clip;
  EditorUtility.SetDirty(sm.defaultState);EditorUtility.SetDirty(run);EditorUtility.SetDirty(sm);EditorUtility.SetDirty(ctl);
 }
 static void Cuff(Transform t){
  var target=Find(t,"WPN_Restraint");
  if(target.Find("구속구")){target.Find("구속구").GetComponent<Renderer>().enabled=true;return;}
  var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(D+"Runs/Cuff.fbx");
  var src=Find(prefab.transform,"구속구");
  var obj=U.Instantiate(src.gameObject,target,false);obj.name="구속구";
  var mat=new Material(Shader.Find("ProjectAbyss/Toon/Character High"));
  mat.SetFloat("_PA_UseDiffuseRampTex",0);mat.SetFloat("_PA_MaterialRole",3);
  mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(D+"Runs/Cuff_Base.png"));
  string normal=D+"Runs/Cuff_Normal.png";var imp=(TextureImporter)AssetImporter.GetAtPath(normal);
  if(imp.textureType!=TextureImporterType.NormalMap){imp.textureType=TextureImporterType.NormalMap;imp.SaveAndReimport();}
  mat.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(normal));mat.SetFloat("_UseNormalMap",1);
  obj.GetComponent<Renderer>().enabled=true;obj.GetComponent<Renderer>().sharedMaterial=Store(mat,"Restraint.mat");
 }
 static void Legs(Transform actor){
  var s=Find(actor,"Low").GetComponent<SkinnedMeshRenderer>();
  if(s.transform.parent.Find("BootLinings"))return;
  var go=new GameObject("BootLinings");go.transform.SetParent(s.transform.parent,false);
  go.transform.localPosition=s.transform.localPosition;go.transform.localRotation=s.transform.localRotation;go.transform.localScale=s.transform.localScale;
  var skin=go.AddComponent<SkinnedMeshRenderer>();var mesh=new Mesh{name="Linen stockings"};
  var vert=new List<Vector3>();var tri=new List<int>();var weights=new List<BoneWeight>();var uv=new List<Vector2>();
  foreach(int sign in new[]{-1,1}){
   string side=sign<0?"Left":"Right";int upper=System.Array.FindIndex(s.bones,b=>b.name=="mixamorig:"+side+"UpLeg"),leg=System.Array.FindIndex(s.bones,b=>b.name=="mixamorig:"+side+"Leg");
   float[] ys={.071f,.095f,.117f,.128f,.14f,.173f,.213f,.256f,.279f,.303f,.325f,.35f,.40f,.47f,.53f,.572f};
   float[] rs={.019f,.024f,.027f,.027f,.026f,.029f,.035f,.033f,.031f,.033f,.034f,.037f,.043f,.047f,.048f,.044f};
   int start=vert.Count;
   for(int j=0;j<ys.Length;j++){
    float y=ys[j],f=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.259f,.347f,y));
    float x=sign*Mathf.Lerp(.095f,.060f,Mathf.InverseLerp(.09f,.56f,y));
    float z=y<.303f?Mathf.Lerp(-.034f,0,Mathf.InverseLerp(.12f,.303f,y)):Mathf.Lerp(0,-.01f,Mathf.InverseLerp(.303f,.56f,y));
    for(int k=0;k<16;k++){
     float a=k*Mathf.PI/8;
     vert.Add(new Vector3(x+rs[j]*Mathf.Cos(a),y,z+rs[j]*1.06f*Mathf.Sin(a)));
     weights.Add(new BoneWeight{boneIndex0=f>.5f?upper:leg,boneIndex1=f>.5f?leg:upper,weight0=Mathf.Max(f,1-f),weight1=Mathf.Min(f,1-f)});
     uv.Add(new Vector2(k/16f,y));
     if(j>0){int m=start+(j-1)*16+k,n=start+(j-1)*16+(k+1)%16;tri.AddRange(new[]{m,m+16,n,n,m+16,n+16});}
    }
   }
   for(int k=1;k<15;k++){int a=start+(ys.Length-1)*16;tri.AddRange(new[]{a,a+k+1,a+k,start,start+k,start+k+1});}
  }
  mesh.SetVertices(vert);mesh.SetUVs(0,uv);mesh.SetTriangles(tri,0);mesh.bindposes=s.sharedMesh.bindposes;mesh.boneWeights=weights.ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();
  skin.bones=s.bones;skin.rootBone=s.rootBone;skin.sharedMesh=Store(mesh,"HealerLegs.asset");skin.updateWhenOffscreen=true;
  var mat=new Material(Shader.Find("ProjectAbyss/Toon/Character High"));mat.SetColor("_BaseColor",new Color(.205f,.172f,.18f));mat.SetFloat("_PA_UseDiffuseRampTex",0);skin.sharedMaterial=Store(mat,"Linen.mat");
 }
 static void Panel(Transform actor,MagicaCloth mc){
  var s=Find(actor,"Low_FrontCloth").GetComponent<SkinnedMeshRenderer>();
  var root=Find(actor,"SEC_FrontCloth_01");if(root.parent.Find("Panel_L_01"))return;
  var mesh=U.Instantiate(s.sharedMesh);var vs=mesh.vertices;var bw=mesh.boneWeights;
  var bones=s.bones.ToList();var bind=mesh.bindposes.ToList();int count=bones.Count;
  var indices=new int[2,count];var roots=new List<Transform>();
  int first=bones.IndexOf(root);
  if(first<0)throw new System.Exception("panel root");
  var origin=bind[first].inverse.MultiplyPoint3x4(Vector3.zero);
  for(int side=0;side<2;side++){
   Vector3 off=Vector3.right*(side==0?-.053f:.053f);
   var copy=U.Instantiate(root,root.parent,false);copy.localPosition+=root.localRotation*bind[first].MultiplyVector(off);
   foreach(var b in copy.GetComponentsInChildren<Transform>()){
    int j=b==copy?first:bones.FindIndex(x=>x.name==b.name);if(j<0)continue;
    b.name=bones[j].name.Replace("SEC_FrontCloth_",side==0?"Panel_L_":"Panel_R_");
    indices[side,j]=bones.Count;bones.Add(b);bind.Add(bind[j]*Matrix4x4.Translate(-off));
   }
   roots.Add(copy);
  }
  for(int i=0;i<vs.Length;i++){
   var w=bw[i];float x=vs[i].x-origin.x;float f=Mathf.SmoothStep(0,1,Mathf.Abs(x)/.061f);int side=x<0?0:1;
   var values=new Dictionary<int,float>();
   void Add(int id,float val){if(val>0)values[id]=values.GetValueOrDefault(id)+val;}
   void Split(int id,float val){if(val<=0)return;int dst=indices[side,id];Add(id,dst==0?val:val*(1-f));if(dst!=0)Add(dst,val*f);}
   Split(w.boneIndex0,w.weight0);Split(w.boneIndex1,w.weight1);Split(w.boneIndex2,w.weight2);Split(w.boneIndex3,w.weight3);
   var best=values.OrderByDescending(a=>a.Value).Take(4).ToList();float sum=best.Sum(a=>a.Value);if(sum<=0)continue;
   while(best.Count<4)best.Add(default);
   bw[i]=new BoneWeight{boneIndex0=best[0].Key,boneIndex1=best[1].Key,boneIndex2=best[2].Key,boneIndex3=best[3].Key,weight0=best[0].Value/sum,weight1=best[1].Value/sum,weight2=best[2].Value/sum,weight3=best[3].Value/sum};
  }
  mesh.bindposes=bind.ToArray();mesh.boneWeights=bw;s.bones=bones.ToArray();s.sharedMesh=Store(mesh,"FrontPanel.asset");
  mc.SerializeData.rootBones=new List<Transform>{roots[0],root,roots[1]};mc.SerializeData.connectionMode=RenderSetupData.BoneConnectionMode.SequentialNonLoopMesh;
 }
 static void Fit(Transform t,int n){
  var mc=Find(t,n==5?"MC2_Coat":"MC2_Hem").GetComponent<MagicaCloth>();var d=mc.SerializeData;
  if(n==6)Panel(t,mc);
  var col=d.colliderCollisionConstraint;col.mode=ColliderCollisionConstraint.Mode.Edge;col.friction=.08f;
  d.radius=new CurveSerializeData(n==7?.014f:n==6?.012f:.008f,.4f,1);
  d.angleLimitConstraint.limitAngle=new CurveSerializeData(n==7?84:n==6?62:54,.6f,1);
  d.angleRestorationConstraint.stiffness=new CurveSerializeData(n==7?.32f:.56f,1,.52f);
  foreach(var side in new[]{"Left","Right"}){
   var knee=Find(t,"mixamorig:"+side+"Leg");var foot=Find(t,"mixamorig:"+side+"Foot");
   void Ball(Transform at,string name,float radius,Vector3 offset){
    var tr=at.Find(name);if(!tr){tr=new GameObject(name).transform;tr.SetParent(at,false);}
    tr.localPosition=offset;var c=tr.GetComponent<MagicaSphereCollider>();if(!c)c=tr.gameObject.AddComponent<MagicaSphereCollider>();
    c.SetSize(radius);if(!col.colliderList.Contains(c))col.colliderList.Add(c);
   }
   Ball(knee,"Knee",n==5?.078f:n==6?.104f:.067f,Vector3.zero);
   if(n==7){
    Find(t,"Fit_"+side+"Leg").GetComponent<MagicaCapsuleCollider>().SetSize(.058f,.065f,foot.localPosition.magnitude+.123f);
    Ball(foot,"Heel",.052f,Vector3.zero);
    Ball(foot,"Shoe",.053f,Find(t,"mixamorig:"+side+"ToeBase").localPosition*.85f);
   }
   var cap=Find(t,"Fit_"+side+"UpLeg").GetComponent<MagicaCapsuleCollider>();
   float l=knee.localPosition.magnitude;
   float a=n==7?.065f:n==6?.105f:.08f,b=n==7?.066f:n==6?.11f:.084f;
   cap.SetSize(a,b,l+a+b);
  }
  EditorUtility.SetDirty(mc);
 }
 public static string Apply(){
  var v=U.FindFirstObjectByType<EnemyDanceViewer>();if(!v||Application.isPlaying||v.gameObject.scene.path!=D+"EnemyDanceLab.unity")throw new System.Exception("Wrong scene");
  for(int i=1;i<=12;i++)Run(v.actors[i-1],i);
  Cuff(v.actors[4]);Legs(v.actors[6]);
  for(int i=5;i<=7;i++)Fit(v.actors[i-1],i);
  foreach(string name in new[]{"MC2_Flag","깃발","RIG_Flag"}){
   var f=v.actors[7].GetComponentsInChildren<Transform>(true).FirstOrDefault(x=>x.name==name);if(f)U.DestroyImmediate(f.gameObject);
  }
  EditorSceneManager.MarkSceneDirty(v.gameObject.scene);
  for(int i=1;i<=12;i++)AssetDatabase.SaveAssetIfDirty(v.actors[i-1].GetComponent<Animator>().runtimeAnimatorController);
  AssetDatabase.SaveAssets();return EditorSceneManager.SaveScene(v.gameObject.scene).ToString();
 }
}
