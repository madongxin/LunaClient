using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Luna.Editor
{
    // Run with -lunaFieldSource pointing at an exported field-data directory.
    public static class FieldBake
    {
        public static void Sample()
        {
            var args = Environment.GetCommandLineArgs();
            var dir = args[Array.IndexOf(args,"-lunaFieldSource")+1];
            EditorSceneManager.OpenScene("Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity");
            Physics.SyncTransforms();
            var tiles = Terrain.activeTerrains;
            var cache = tiles.Select(t=>(t,p:t.transform.position,s:t.terrainData.size)).ToArray();
            Terrain tile=null;
            Vector3 origin=default,size=default;
            var hits=new Collider[12];
            (float y,float slope,bool solid) Sample(int x,int z)
            {
                var pt=new Vector3(x,0,z);
                if(!tile || x<origin.x || x>=origin.x+size.x || z<origin.z || z>=origin.z+size.z)
                    (tile,origin,size)=cache.FirstOrDefault(c=>x>=c.p.x && x<c.p.x+c.s.x && z>=c.p.z && z<c.p.z+c.s.z);
                if(!tile) return (-1000,90,true);
                pt.y=tile.SampleHeight(pt)+origin.y;
                float slope=tile.terrainData.GetSteepness((x-origin.x)/size.x,(z-origin.z)/size.z);
                int count=Physics.OverlapCapsuleNonAlloc(pt+Vector3.up*.65f,pt+Vector3.up*1.55f,.59f,hits,~0,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++) if(!(hits[i] is TerrainCollider))return(pt.y,slope,true);
                return (pt.y,slope,false);
            }
            using(var w=new StreamWriter(Path.Combine(dir,"points.tsv")))
            foreach(var l in File.ReadLines(Path.Combine(dir,"sample.tsv")))
            {
                var a=l.Split('\t');
                var s=Sample(int.Parse(a[1]),int.Parse(a[2]));
                w.WriteLine(FormattableString.Invariant($"{l}\t{s.y:F3}\t{s.slope:F1}\t{s.solid}"));
            }
            using(var w=new BinaryWriter(File.Create(Path.Combine(dir,"nav.raw"))))
            for(int z=-2000;z<=2000;z+=2)
                for(int x=-2000;x<=2000;x+=2)
                {
                    var s=Sample(x,z);
                    w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s.y*10),-32767,32767));
                    w.Write((byte)(s.solid?255:Mathf.CeilToInt(s.slope)));
                }
            Debug.Log("[Field] sampling complete");
        }
    }
}
