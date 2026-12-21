using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Concurrent;
using UnityEngine;
using UnityEditor;

namespace Abyss.AnimationBridge
{
    [Serializable] public class BridgeManifest
    {
        public string bridge = "AbyssBlenderUnity";
        public int version = 1;
        public string exportId, clipName, rigType, avatarAsset, sourceRig, skeletonHash;
        public bool loop;
        public float fps;
        public string[] bones;
    }
    [Serializable] public class BridgeReceipt
    {
        public string exportId, asset, message;
        public bool success, humanoid, avatarValid;
        public string[] clips;
        public int transformCurves;
    }

    [InitializeOnLoad]
    public static class BridgeWatcher
    {
        static FileSystemWatcher watcher;
        static readonly ConcurrentQueue<string> queue = new ConcurrentQueue<string>();
        static readonly Dictionary<string,double> pending = new Dictionary<string,double>();
        static BridgeWatcher()
        {
            watcher = new FileSystemWatcher(Application.dataPath, "*.abyss-bridge.json");
            watcher.IncludeSubdirectories = true;
            watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName;
            watcher.Changed += (_, e) => queue.Enqueue(e.FullPath);
            watcher.Created += (_, e) => queue.Enqueue(e.FullPath);
            watcher.Renamed += (_, e) => queue.Enqueue(e.FullPath);
            watcher.EnableRaisingEvents = true;
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
            EditorApplication.quitting += Dispose;
            foreach (var file in Directory.GetFiles(Application.dataPath,"*.abyss-bridge.json",SearchOption.AllDirectories)) queue.Enqueue(file);
        }
        static void Dispose() { if(watcher != null) { watcher.Dispose(); watcher=null; } }
        static void Update()
        {
            string path;
            while(queue.TryDequeue(out path)) pending[path]=EditorApplication.timeSinceStartup+.75;
            if(EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlaying) return;
            foreach(var file in pending.Keys.ToArray())
            {
                if(pending[file]>EditorApplication.timeSinceStartup) continue;
                pending.Remove(file);
                try
                {
                    var fbx=file.Substring(0,file.Length-".abyss-bridge.json".Length)+".fbx";
                    if(!File.Exists(fbx)) continue;
                    var full=Path.GetFullPath(fbx).Replace('\\','/');
                    var assets=Path.GetFullPath(Application.dataPath).Replace('\\','/');
                    if(!full.StartsWith(assets+"/",StringComparison.OrdinalIgnoreCase)) continue;
                    AssetDatabase.ImportAsset("Assets"+full.Substring(assets.Length),ImportAssetOptions.ForceUpdate);
                }
                catch(Exception e) { Debug.LogError("[Abyss Bridge] "+e.Message); }
            }
        }
    }

    public class BridgeImporter : AssetPostprocessor
    {
        public static string ManifestPath(string asset) => Path.ChangeExtension(asset,null)+".abyss-bridge.json";
        public static string ReceiptPath(string asset) => Path.ChangeExtension(asset,null)+".abyss-receipt.json";
        public static BridgeManifest Read(string asset)
        {
            var path=ManifestPath(asset);
            if(!File.Exists(path)) return null;
            var data=JsonUtility.FromJson<BridgeManifest>(File.ReadAllText(path));
            return data!=null && data.bridge=="AbyssBlenderUnity" && data.version==1 ? data : null;
        }
        void OnPreprocessModel()
        {
            var data=Read(assetPath);if(data==null) return;
            var importer=(ModelImporter)assetImporter;
            importer.importAnimation=true;
            importer.importCameras=false;importer.importLights=false;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.animationCompression=ModelImporterAnimationCompression.Off;
            importer.optimizeGameObjects=false;importer.optimizeBones=false;
            importer.preserveHierarchy=true;
            importer.animationType=data.rigType=="HUMANOID" ? ModelImporterAnimationType.Human : ModelImporterAnimationType.Generic;
            importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            if(data.rigType=="HUMANOID" && !string.IsNullOrEmpty(data.avatarAsset))
            {
                var avatar=AssetDatabase.LoadAllAssetsAtPath(data.avatarAsset).OfType<Avatar>().FirstOrDefault(a=>a.isHuman && a.isValid);
                if(avatar==null) throw new InvalidOperationException("Avatar가 유효하지 않습니다: "+data.avatarAsset);
                importer.sourceAvatar=avatar;importer.avatarSetup=ModelImporterAvatarSetup.CopyFromOther;
            }
            else importer.sourceAvatar=null;
        }
        void OnPreprocessAnimation()
        {
            var data=Read(assetPath);if(data==null) return;
            var importer=(ModelImporter)assetImporter;
            var clips=importer.defaultClipAnimations;
            if(clips.Length>0)
            {
                clips[0].name=data.clipName;clips[0].loopTime=data.loop;
                var mask=new AvatarMask();
                for(int i=0;i<(int)AvatarMaskBodyPart.LastBodyPart;i++) mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i,true);
                var paths=importer.transformPaths;
                mask.transformCount=paths.Length;
                for(int i=0;i<paths.Length;i++) { mask.SetTransformPath(i,paths[i]);mask.SetTransformActive(i,true); }
                clips[0].maskType=ClipAnimationMaskType.CreateFromThisModel;
                clips[0].ConfigureClipFromMask(mask);
                UnityEngine.Object.DestroyImmediate(mask);
                importer.clipAnimations=new[]{clips[0]};
            }
        }
        static void OnPostprocessAllAssets(string[] imported,string[] deleted,string[] moved,string[] movedFrom)
        {
            foreach(var path in imported)
            {
                if(!path.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase)) continue;
                var data=Read(path);if(data==null) continue;
                var assets=AssetDatabase.LoadAllAssetsAtPath(path);
                var clips=assets.OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__")).ToArray();
                var avatar=assets.OfType<Avatar>().FirstOrDefault();
                var human=data.rigType=="HUMANOID";
                var success=clips.Length>0 && (!human || (avatar!=null && avatar.isValid && avatar.isHuman));
                var receipt=new BridgeReceipt { exportId=data.exportId, asset=path,success=success,humanoid=human,
                    avatarValid=avatar!=null && avatar.isValid,clips=clips.Select(c=>c.name).ToArray(),
                    transformCurves=clips.Sum(c=>AnimationUtility.GetCurveBindings(c).Count(b=>b.type==typeof(Transform))),
                    message=success ? "Unity 클립 임포트 완료" : "클립 또는 Humanoid Avatar 매핑을 확인하세요" };
                File.WriteAllText(ReceiptPath(path),JsonUtility.ToJson(receipt,true));
                Debug.Log("[Abyss Bridge] "+receipt.message+" : "+path);
            }
        }
    }
}


