using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Luna.Editor
{
    // Explicit batch entry point. No content is regenerated on normal project load.
    public static class SpringImport
    {
        public const string Folder = "Assets/Luna/Content/SpringMonsters/";
        public static void Prepare()
        {
            foreach (var id in new[]{"Imp","Puglin","UAL1_Standard"})
            {
                var path = Folder + id + ".fbx";
                var src = (ModelImporter)AssetImporter.GetAtPath(path);
                if (src == null) throw new InvalidDataException(path);
                bool library = id == "UAL1_Standard";
                src.animationType = ModelImporterAnimationType.Human;
                src.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                src.bakeAxisConversion = true;
                src.importAnimation = library;
                src.importCameras = false;
                src.importLights = false;
                src.optimizeGameObjects = false;
                src.materialImportMode = ModelImporterMaterialImportMode.None;
                if (library)
                {
                    var clips = src.defaultClipAnimations;
                    if (clips.Length != 43) throw new InvalidDataException("Unexpected Standard version");
                    foreach (var c in clips)
                    {
                        c.loopTime = c.name.EndsWith("_Loop",StringComparison.Ordinal) || c.name.EndsWith("Sword_Idle",StringComparison.Ordinal);
                        c.lockRootHeightY = c.lockRootPositionXZ = c.lockRootRotation = true;
                        c.keepOriginalPositionY = c.keepOriginalPositionXZ = c.keepOriginalOrientation = true;
                    }
                    src.clipAnimations = clips;
                }
                src.SaveAndReimport();
                var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().Single();
                if (!avatar.isHuman || !avatar.isValid) throw new InvalidDataException(id+" invalid Avatar");
                if (!library)
                {
                    foreach (var post in new[]{"_BaseColor_1","_Normal"})
                    {
                        var tex = (TextureImporter)AssetImporter.GetAtPath(Folder+"T_"+id+post+".png");
                        tex.textureType = post=="_Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                        tex.maxTextureSize=1024;
                        tex.mipmapEnabled=true;
                        tex.SaveAndReimport();
                    }
                }
                Debug.Log("[Spring] humanoid OK "+id);
            }
            var scene=EditorSceneManager.OpenScene("Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity",OpenSceneMode.Single);
            Physics.SyncTransforms();
            var terrain=Terrain.activeTerrains;
            if (!scene.isLoaded || terrain.Length!=16) throw new InvalidDataException("1002 terrain incomplete");
            foreach(var center in new[]{new Vector2(364,316),new Vector2(380,316),new Vector2(412,348),new Vector2(436,356)})
            {
                foreach(var dz in new[]{-8,-4,0,4,8})
                {
                    var pos=new Vector3(center.x,0,center.y+dz);
                    var tile=terrain.First(t=>{var d=pos-t.transform.position;var s=t.terrainData.size;
                        return d.x>=0 && d.x<s.x && d.z>=0 && d.z<s.z;});
                    pos.y=tile.SampleHeight(pos)+tile.transform.position.y;
                    var p=pos-tile.transform.position;
                    var size=tile.terrainData.size;
                    var slope=tile.terrainData.GetSteepness(p.x/size.x,p.z/size.z);
                    var blockers=Physics.OverlapCapsule(pos+Vector3.up*.6f,pos+Vector3.up*1.6f,.45f,~0,QueryTriggerInteraction.Ignore)
                        .Where(o=>!(o is TerrainCollider)).Select(o=>o.name);
                    Debug.Log($"[Spring] spot {pos.x:F0},{pos.z:F0} y={pos.y:F2} slope={slope:F1} blockers={string.Join(",",blockers)}");
                }
            }
            Debug.Log("[Spring] Import OK");
        }
    }
}
