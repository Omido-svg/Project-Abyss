using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Animations;
using System.Linq;
using System.Collections.Generic;
using MagicaCloth2;
using U=UnityEngine.Object;
public static class EliteDanceSetup {
 const string D="Assets/EnemyDanceLab/";
 static AnimationClip Clip(Transform t,string key,string motion){
  var raw=AssetDatabase.LoadAllAssetsAtPath(D+"Runs/"+key+"_"+motion+".fbx").OfType<AnimationClip>().First(c=>!c.name.StartsWith("__preview__"));
  var clip=new AnimationClip{name=motion,frameRate=raw.frameRate};
  var binds=new List<EditorCurveBinding>();var curves=new List<AnimationCurve>();
  foreach(var src in AnimationUtility.GetCurveBindings(raw)){
   if(src.path.Split('/').Any(n=>n.StartsWith("SEC_")||n.StartsWith("CTRL_")))continue;
   var dst=src;dst.path=src.path==""?"Armature":"Armature/"+src.path;
   if(!t.Find(dst.path))throw new System.Exception(key+" missing "+dst.path);
   var curve=AnimationUtility.GetEditorCurve(raw,src);var keys=curve.keys;
   if(keys.Length>2&&keys.All(x=>Mathf.Abs(x.value-keys[0].value)<.000001f))curve=AnimationCurve.Constant(0,raw.length,keys[0].value);
   binds.Add(dst);curves.Add(curve);
  }
  AnimationUtility.SetEditorCurves(clip,binds.ToArray(),curves.ToArray());
  var st=AnimationUtility.GetAnimationClipSettings(clip);st.loopTime=true;AnimationUtility.SetAnimationClipSettings(clip,st);
  var path=D+key+"_"+(motion=="Dance"?"Dancing":"Run")+".anim";
  var old=AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
  if(old){EditorUtility.CopySerialized(clip,old);EditorUtility.SetDirty(old);return old;}
  AssetDatabase.CreateAsset(clip,path);return clip;
 }
 static Transform Make(int i){
  var key="E"+i;
  var go=U.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(D+"Models/"+key+".fbx"));
  var root=go.transform;
  go.name=i==13?"13  광신도":"14  심문관";
  var ctl=AssetDatabase.LoadAssetAtPath<AnimatorController>(D+key+".controller");
  if(!ctl)throw new System.Exception("Missing controller "+key);
  var anim=go.GetComponent<Animator>();if(!anim)anim=go.AddComponent<Animator>();anim.runtimeAnimatorController=ctl;anim.applyRootMotion=false;anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
  foreach(var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
   skin.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(D+key+"_Body.mat");skin.updateWhenOffscreen=true;skin.enabled=true;
  }
  var ts=go.GetComponentsInChildren<Transform>(true);
  var cols=new List<ColliderComponent>();
  foreach(var side in new[]{"Left","Right"}){
   foreach(var part in new[]{"UpLeg","Leg"}){
    var bone=ts.Single(b=>b.name=="mixamorig:"+side+part);
    var delta=bone.Find("mixamorig:"+side+(part=="Leg"?"Foot":"Leg")).localPosition;
    var ct=new GameObject("Fit_"+side+part).transform;ct.SetParent(bone,false);ct.localPosition=delta*.5f;ct.localRotation=Quaternion.FromToRotation(Vector3.up,delta);
    var col=ct.gameObject.AddComponent<MagicaCapsuleCollider>();col.direction=MagicaCapsuleCollider.Direction.Y;col.radiusSeparation=true;
    float top=part=="Leg"?(i==13?.065f:.064f):(i==13?.072f:.074f);
    float end=part=="Leg"?(i==13?.040f:.043f):(i==13?.068f:.070f);
    col.alignedOnCenter=true;ct.localPosition+=delta.normalized*((end-top)*.5f);
    const float padding=.002f;top+=padding;end+=padding;
    col.SetSize(end,top,delta.magnitude+top+end);cols.Add(col);
   }
   var kneeBone=ts.Single(b=>b.name=="mixamorig:"+side+"Leg");
   var kt=new GameObject("Knee_"+side).transform;kt.SetParent(kneeBone,false);kt.localPosition=Vector3.zero;
   var kcol=kt.gameObject.AddComponent<MagicaSphereCollider>();kcol.SetSize(i==13?.066f:.064f);cols.Add(kcol);
  }
  foreach(var part in i==13?new[]{"L","R","FrontStrip"}:new[]{"Arc"}){
   var obj=new GameObject("MC2_Skirt_"+part);obj.transform.SetParent(root,false);
   var d=obj.AddComponent<MagicaCloth>().SerializeData;
   d.clothType=ClothProcess.ClothType.BoneCloth;
   var roots=ts.Where(t=>t.name.StartsWith("SEC_Skirt_")&&t.name.EndsWith("_01")).OrderBy(t=>t.name).ToArray();
   if(roots.Length!=13)throw new System.Exception("Expected 13 skirt chains");
   if(part=="Arc")d.rootBones=roots.Where(t=>t.name.Contains("_L_")).Concat(roots.Where(t=>t.name.Contains("_Back_"))).Concat(roots.Where(t=>t.name.Contains("_R_")).Reverse()).ToList();
   else d.rootBones=roots.Where(t=>t.name.StartsWith("SEC_Skirt_"+part+"_")).ToList();
   if(d.rootBones.Count==0)throw new System.Exception("No roots "+part);
   d.connectionMode=d.rootBones.Count==1?RenderSetupData.BoneConnectionMode.Line:RenderSetupData.BoneConnectionMode.SequentialNonLoopMesh;

   d.gravity=1.7f;d.damping=new CurveSerializeData(.18f);d.radius=new CurveSerializeData(i==13?.0075f:.006f,.35f,1f);d.animationPoseRatio=.78f;
   {d.inertiaConstraint.worldInertia=.72f;d.inertiaConstraint.localInertia=.80f;}
   d.angleRestorationConstraint.useAngleRestoration=true;d.angleRestorationConstraint.stiffness=new CurveSerializeData(.46f,1f,.30f);
   d.angleLimitConstraint.useAngleLimit=true;d.angleLimitConstraint.limitAngle=new CurveSerializeData(58f,.22f,1f);
   var c=d.colliderCollisionConstraint;c.mode=ColliderCollisionConstraint.Mode.Edge;c.friction=.06f;
   foreach(var col in cols)c.colliderList.Add(col);
  }
  return root;
 }
 public static string Resync(){
  var v=U.FindFirstObjectByType<EnemyDanceViewer>();
  if(!v||Application.isPlaying||v.actors.Length!=14||v.gameObject.scene.path!=D+"EnemyDanceLab.unity"||v.gameObject.scene.isDirty)throw new System.Exception("Check DanceLab before sync");
  var pair=new[]{Make(13),Make(14)};
  for(int i=0;i<2;i++){
   var a=v.actors[12+i];var t=pair[i];t.SetParent(a.parent,false);t.SetPositionAndRotation(a.position,a.rotation);t.localScale=a.localScale;t.SetSiblingIndex(a.GetSiblingIndex());t.gameObject.SetActive(a.gameObject.activeSelf);
   v.actors[12+i]=t;U.DestroyImmediate(a.gameObject);
  }
  EditorUtility.SetDirty(v);EditorSceneManager.MarkSceneDirty(v.gameObject.scene);
  return "Saved "+EditorSceneManager.SaveScene(v.gameObject.scene);
 }
 public static string Append(){
  var v=U.FindFirstObjectByType<EnemyDanceViewer>();
  if(Application.isPlaying||!v||v.gameObject.scene.path!=D+"EnemyDanceLab.unity"||v.actors.Length!=12)throw new System.Exception("Expected EnemyDanceLab with 12 actors");
  var list=v.actors.ToList();
  list.Add(Make(13));list.Add(Make(14));
  for(int j=0;j<list.Count;j++)list[j].position=Vector3.right*((list.Count-1)*.5f-j)*2.48f;
  v.actors=list.ToArray();v.index=12;
  EditorUtility.SetDirty(v);EditorSceneManager.MarkSceneDirty(v.gameObject.scene);AssetDatabase.SaveAssets();
  if(!EditorSceneManager.SaveScene(v.gameObject.scene))throw new System.Exception("Save failed");
  return "14 actors saved";
 }
}


