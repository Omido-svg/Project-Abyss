using UnityEngine;
using UnityEditor;
using System.Linq;
using MagicaCloth2;
public static class DanceCheck {
 static Transform[] bones; static Quaternion[] last;
 public static string Check(){
 var v=Object.FindFirstObjectByType<EnemyDanceViewer>();
 var teams=v.actors.SelectMany(o=>o.GetComponentsInChildren<MagicaCloth>(true)).ToArray();
 var now=teams.SelectMany(t=>t.SerializeData.rootBones.SelectMany(r=>r.GetComponentsInChildren<Transform>(true))).ToArray();
 var delta=last==null?"-":string.Join(",",teams.Select(t=>t.SerializeData.rootBones.SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).Max(b=>Quaternion.Angle(b.localRotation,last[System.Array.IndexOf(bones,b)])).ToString("F2")));
 bones=now;last=now.Select(t=>t.localRotation).ToArray();
 return "valid "+teams.Count(t=>t.IsValid())+"/"+teams.Length+" playing "+teams.Count(t=>t.IsValid()&&t.Process.IsRunning())+" delta "+delta+" clips "+string.Join(",",v.actors.Select(t=>t.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).normalizedTime.ToString("F3")));
 }
 public static string Capture(){
 var c=Camera.main;var rt=RenderTexture.GetTemporary(960,540,24);var prev=RenderTexture.active;var target=c.targetTexture;
 var tex=new Texture2D(960,540,TextureFormat.RGB24,false);
 try{c.targetTexture=rt;c.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,960,540),0,0);tex.Apply();System.IO.File.WriteAllBytes("Library/EnemyDanceQA.png",tex.EncodeToPNG());}
 finally{RenderTexture.active=prev;c.targetTexture=target;Object.DestroyImmediate(tex);RenderTexture.ReleaseTemporary(rt);}
 return "image";
 }
}
