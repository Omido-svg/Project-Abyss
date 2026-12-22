using UnityEngine;
using MagicaCloth2;
using System.Linq;
public class EnemyDanceViewer : MonoBehaviour {
 public Transform[] actors;
 public int index=0;
 public bool running;
 public void Motion(bool run){
  running=run;
  for(int i=0;i<actors.Length;i++)if(actors[i].gameObject.activeInHierarchy){
   anim[i].Play(run?"Base Layer.Run":"Base Layer.Dance",0,0);
   anim[i].Update(0);
   foreach(var c in cloth[i])if(c.isActiveAndEnabled&&c.IsValid())c.ResetCloth();
  }
 }
 public bool physicsOn=true;
 public bool solo=true;
 public float speed=1;
 Transform[] hips; Transform[] dynamicBones;Quaternion[] rest; Camera cam; Vector3 pivot; float yaw=180,pitch=7,distance=2;
 MagicaCloth[][] cloth; Animator[] anim; GUIStyle label; bool paused;
 public void Choose(int id){
  index=id; solo=id>=0;
  for(int i=0;i<actors.Length;i++)actors[i].gameObject.SetActive(!solo||i==id);
  Motion(running);
  pivot=solo?actors[id].position+Vector3.up*.56f:Vector3.up*.55f+Vector3.right*3.4f;
  yaw=180;pitch=solo?6:3;distance=solo?2.33f:Mathf.Max(12,(actors.Length*1.62f)/Mathf.Min(1.78f,cam.aspect)/Mathf.Tan(cam.fieldOfView*Mathf.Deg2Rad*.5f));
 }
 public void SetPhysics(bool on){
  physicsOn=on;
  foreach(var group in cloth)foreach(var c in group)c.enabled=on;
  if(!on)Restore();
 }
 void Restore(){
  for(int j=0;j<dynamicBones.Length;j++) dynamicBones[j].localRotation=rest[j];
 }
 void Awake(){
  cam=GetComponent<Camera>();cloth=actors.Select(t=>t.GetComponentsInChildren<MagicaCloth>(true)).ToArray();
  anim=actors.Select(t=>t.GetComponentInChildren<Animator>(true)).ToArray();
  hips=actors.Select(t=>t.GetComponentsInChildren<Transform>(true).First(b=>b.name.EndsWith(":Hips"))).ToArray();
  dynamicBones=cloth.SelectMany(g=>g).SelectMany(k=>k.SerializeData.rootBones).SelectMany(b=>b.GetComponentsInChildren<Transform>(true)).Distinct().ToArray();
  rest=dynamicBones.Select(b=>b.localRotation).ToArray();
  Choose(index);SetPhysics(physicsOn);
 }
 void Update(){
  if(Input.GetKeyDown(KeyCode.RightArrow))Choose((index+1)%actors.Length);
  if(Input.GetKeyDown(KeyCode.LeftArrow))Choose(index<=0?actors.Length-1:index-1);
  if(Input.GetKeyDown(KeyCode.A))Choose(-1);
  if(Input.GetKeyDown(KeyCode.R))Motion(!running);
  if(Input.GetKeyDown(KeyCode.P))SetPhysics(!physicsOn);
  if(Input.GetKeyDown(KeyCode.Space))paused=!paused;
  if(Input.GetKeyDown(KeyCode.F))Choose(index);
  foreach(var a in anim)a.speed=paused?0:speed;
  if(Input.GetMouseButton(2)){
   float x=Input.GetAxisRaw("Mouse X"),y=Input.GetAxisRaw("Mouse Y");
   if(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))pivot-=distance*.022f*(transform.right*x+transform.up*y);
   else {yaw+=4*x;pitch=Mathf.Clamp(pitch-4*y,-85,85);}
  }
  distance=Mathf.Clamp(distance*Mathf.Exp(-Input.mouseScrollDelta.y*.13f),.18f,65);
 }
 void LateUpdate(){
  var rot=Quaternion.Euler(pitch,yaw,0);
  if(!physicsOn) Restore();
  Vector3 shift=solo?hips[index].position-actors[index].position:Vector3.zero;
  shift.y=0;
  transform.SetPositionAndRotation(pivot+shift-rot*Vector3.forward*distance,rot);
 }
 void OnGUI(){
  if(label==null){
   label=new GUIStyle(GUI.skin.button){fontSize=15};
   label.font=Font.CreateDynamicFontFromOSFont(new[]{"Malgun Gothic","Arial"},16);
  }
  GUI.matrix=Matrix4x4.Scale(Vector3.one*Mathf.Min(Screen.width/990f,Screen.height/Mathf.Max(570f,75+34*(actors.Length+1)),1.3f));
  GUI.Box(new Rect(12,12,148,45+34*(actors.Length+1)),"");
  GUI.Label(new Rect(23,20,140,24),"ABYSS   /   MC2");
  for(int i=-1;i<actors.Length;i++){
   GUI.backgroundColor=i==index?new Color(.18f,.84f,.78f):new Color(.36f,.42f,.54f);
   if(GUI.Button(new Rect(21,49+34*(i+1),130,31),i<0?"ALL   /   "+actors.Length:actors[i].name,label))Choose(i);
  }
  GUI.backgroundColor=Color.white;
  if(GUI.Button(new Rect(176,16,158,33),physicsOn?"MC2    ON":"MC2    OFF",label))SetPhysics(!physicsOn);
  if(GUI.Button(new Rect(340,16,94,33),paused?"Resume":"Pause",label))paused=!paused;
  if(GUI.Button(new Rect(440,16,90,33),speed+"x",label))speed=speed==1?.5f:speed==.5f?.25f:1;
  if(GUI.Button(new Rect(536,16,90,33),"Reset F",label))Choose(index);
  string info=index<0?actors.Length+" ACTORS":(new[]{1,8,9,10}.Contains(index)?"UNITY TEST BONES":"SOURCE BONES");
  GUI.Box(new Rect(634,16,333,33),info+"    /    "+cloth.SelectMany(g=>g).Count(c=>c.isActiveAndEnabled&&c.IsValid())+" active teams");
  if(GUI.Button(new Rect(176,86,128,32),"Dance",label))Motion(false);
  if(GUI.Button(new Rect(310,86,128,32),"Run",label))Motion(true);
  GUI.Box(new Rect(444,86,158,32),running?"RUN    /   R":"DANCE    /   R");
  GUI.Box(new Rect(176,56,555,24),"MMB  Orbit     Shift + MMB  Pan     Wheel  Zoom     Arrows  Select     P  Physics");
 }
}

