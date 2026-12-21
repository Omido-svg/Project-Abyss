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
        static readonly (string label,Type type)[] Modules={
            ("위치/고정 거리 추적",typeof(CinemachineFollow)),
            ("위치/화면 구도",typeof(CinemachinePositionComposer)),
            ("위치/궤도 추적",typeof(CinemachineOrbitalFollow)),
            ("위치/스플라인 이동",typeof(CinemachineSplineDolly)),
            ("회전/구도와 시선",typeof(CinemachineRotationComposer)),
            ("회전/직접 주시",typeof(CinemachineHardLookAt)),
            ("흔들림/Perlin",typeof(CinemachineBasicMultiChannelPerlin)),
            ("확장/가림 회피",typeof(CinemachineDeoccluder)),
            ("확장/충돌 방지",typeof(CinemachineDecollider)),
            ("확장/그룹 구도",typeof(CinemachineGroupFraming)),
            ("확장/충격 수신",typeof(CinemachineImpulseListener)),
            ("확장/볼륨",typeof(CinemachineVolumeSettings)),
            ("충격/발생기",typeof(CinemachineImpulseSource))
        };
        void DrawRigTools(PresentationEventData ev)
        {
            var rig=selectedSkill.CameraRigPrefab;
            var file=AssetDatabase.GetAssetPath(rig);
            var camera=string.IsNullOrEmpty(ev.CinemachineCameraKey)?null:rig.GetCamera(ev.CinemachineCameraKey);
            EditorGUILayout.HelpBox("모듈은 공유 프리팹에 저장됩니다. 개별 스킬 연출은 먼저 리그를 복제하세요.",MessageType.Info);
            if(GUILayout.Button("이 스킬 전용 리그 복제")){
                string path=AssetDatabase.GenerateUniqueAssetPath(file);
                if(AssetDatabase.CopyAsset(file,path)){
                    selectedSkill.CameraRigPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<SkillCutsceneCameraRig>();
                    MarkSkillDirty();GUIUtility.ExitGUI();
                }
            }
            if(GUILayout.Button("Prefab 모드에서 열기")){
                var stage=UnityEditor.SceneManagement.PrefabStageUtility.OpenPrefab(file);
                if(stage!=null&&camera){
                    var target=stage.prefabContentsRoot.GetComponentsInChildren<CinemachineCamera>(true).FirstOrDefault(x=>x.name==camera.name);
                    if(target)Selection.activeGameObject=target.gameObject;
                }
            }
            if(!camera||ev.Shot!=null)return;
            var active=UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            if(active==null||active.assetPath!=file)return;
            var cam=active.prefabContentsRoot.GetComponentsInChildren<CinemachineCamera>(true).FirstOrDefault(c=>c.name==camera.name);
            if(!cam)return;
            if(GUILayout.Button("타깃 그룹 생성 및 연결")){
                var go=new GameObject("Shot Targets");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,active.scene);
                go.transform.SetParent(active.prefabContentsRoot.transform,false);
                Undo.RegisterCreatedObjectUndo(go,"Camera targets");
                var group=Undo.AddComponent<CinemachineTargetGroup>(go);
                Undo.RecordObject(cam,"Group aim");
                cam.LookAt=group.transform;Selection.activeGameObject=go;
            }
            if(GUILayout.Button("+ Cinemachine 모듈 선택")){
                var menu=new GenericMenu();
                foreach(var item in Modules){
                    var label=new GUIContent(item.label);
                    if(cam.GetComponent(item.type)){menu.AddDisabledItem(label,true);continue;}
                    menu.AddItem(label,false,()=>{
                        foreach(var existing in cam.GetComponents<CinemachineComponentBase>()){
                            if((item.label.StartsWith("위치/")&&existing.Stage==CinemachineCore.Stage.Body)||
                               (item.label.StartsWith("회전/")&&existing.Stage==CinemachineCore.Stage.Aim)||
                               (item.label.StartsWith("흔들림/")&&existing.Stage==CinemachineCore.Stage.Noise)){
                                EditorUtility.DisplayDialog("모듈 중복",existing.GetType().Name+" 모듈을 Inspector에서 먼저 제거하세요.","확인");return;
                            }
                        }
                        Undo.AddComponent(cam.gameObject,item.type);
                        Selection.activeGameObject=cam.gameObject;
                    });
                }
                menu.ShowAsContext();
            }
            if(GUILayout.Button("Inspector에서 선택한 모듈 편집"))Selection.activeGameObject=cam.gameObject;
        }
    }
}
