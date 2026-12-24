using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Luna.Player
{
    /// <summary>Local dressing for 1002. Does not move the player or change the navigation surface.</summary>
    [DefaultExecutionOrder(980)]
    public sealed class ValleyLandscape : MonoBehaviour
    {
        // Generated from the road/plot mask, in detail cells of the south-east terrain tile.
        public Vector2Int detailOrigin, detailSize;
        public int resolution;
        public byte[] trim;
        Terrain tile;
        static ValleyLandscape active;
        internal static bool IsCleared(Terrain t,float u,float v)
        {
            if(!active || active.tile!=t)return false;
            int x=(int)(u*active.resolution)-active.detailOrigin.x;
            int y=(int)(v*active.resolution)-active.detailOrigin.y;
            var s=active.detailSize;
            return x>=0 && y>=0 && x<s.x && y<s.y && active.trim[y*s.x+x]!=0;
        }
        TerrainData source, data;
        readonly List<int[,]> before = new List<int[,]>();
        readonly RaycastHit[] hits = new RaycastHit[24];
        Light sun;
        FreeOrbitCamera orbit;
        Quaternion original;
        float previousIntensity;
        Color previousColor, previousFog;
        bool adjusting;
        float clearance;

        // The valley prefab plants a few non-terrain trees on the return trail,
        // the third print and the charge axis. Rehouse only those authored props.
        // Keep their meshes, scales and colliders, leaving the source prefab intact.
        readonly List<(Transform tree, Vector3 previous)> verge=new List<(Transform,Vector3)>();
        static readonly (Vector2 from, Vector2 to)[] planting={
            (new Vector2(234,236),new Vector2(230,246)),
            (new Vector2(248.73f,234.13f),new Vector2(240,248)),
            (new Vector2(249.62f,240.64f),new Vector2(242,252)),
            (new Vector2(251.17f,227.95f),new Vector2(240,220)),
            (new Vector2(252.60f,231.88f),new Vector2(235,222)),
            (new Vector2(253.87f,235.97f),new Vector2(247,217)),
            (new Vector2(259.02f,230.69f),new Vector2(253,218)),
            (new Vector2(260.71f,241.42f),new Vector2(270,245)),
            (new Vector2(261.77f,236.12f),new Vector2(272,223)),
            (new Vector2(258.55f,244.82f),new Vector2(264,255)),
            (new Vector2(256.86f,248.90f),new Vector2(253,254)),
            (new Vector2(268.64f,238.20f),new Vector2(277,225)),
            (new Vector2(264.70f,232.40f),new Vector2(282,228))
        };
        void OpenFootpath() {
            var stand=transform.Find("04  Coppices and verges");
            if(!stand)return;
            foreach(Transform t in stand) {
                if(!t.name.Contains("Tree"))continue;
                var at=t.position;
                foreach(var pair in planting) {
                    if((pair.from-new Vector2(at.x,at.z)).sqrMagnitude>.01f)continue;
                    var v=new Vector3(pair.to.x,0,pair.to.y);
                    v.y=at.y+tile.SampleHeight(v)-tile.SampleHeight(at);
                    verge.Add((t,at));
                    t.position=v;
                    break;
                }
            }
#if LUNA_UPGRADE_PROBE
            Debug.Log("[V3] footpath clearings="+verge.Count);
#endif
        }

        bool ValleyMorningPresent;
        void OnEnable()
        {
            tile=Array.Find(Terrain.activeTerrains,t=>t.GetPosition().x==0 && t.GetPosition().z==0 && t.gameObject.scene==gameObject.scene);
            if(!tile)return;
            OpenFootpath();
            source=data=tile.terrainData;
            if(!data || data.detailResolution!=resolution || trim==null || trim.Length!=detailSize.x*detailSize.y)return;
#if UNITY_EDITOR
            // Play mode must never dirty the imported TerrainData.
            data=Instantiate(source);
            tile.terrainData=data;
#endif
            int x=detailOrigin.x,z=detailOrigin.y,w=detailSize.x,h=detailSize.y;
            int layers=data.detailPrototypes.Length;
            for(int k=0;k<layers;k++)
            {
                var layer=data.GetDetailLayer(x,z,w,h,k);
                before.Add((int[,])layer.Clone());
                for(int v=0;v<h;v++)
                    for(int u=0;u<w;u++)
                        if(trim[v*w+u]!=0)layer[v,u]=0;
                data.SetDetailLayer(x,z,k,layer);
            }
            ValleyMorningPresent=UnityEngine.Object.FindFirstObjectByType<Luna.Valley.ValleyMorning>()!=null;
            active=this;
            RenderPipelineManager.beginCameraRendering+=BeforeRender;
            RenderPipelineManager.endCameraRendering+=AfterRender;
        }

        void OnDisable()
        {
            foreach(var item in verge) if(item.tree) item.tree.position=item.previous;
            verge.Clear();
            if(active==this)active=null;
            RenderPipelineManager.beginCameraRendering-=BeforeRender;
            RenderPipelineManager.endCameraRendering-=AfterRender;
            Restore();
#if UNITY_EDITOR
            if(tile && tile.terrainData==data)tile.terrainData=source;
            if(data && data!=source)Destroy(data);
#else
            if(data) for(int k=0;k<before.Count;k++)data.SetDetailLayer(detailOrigin.x,detailOrigin.y,k,before[k]);
#endif
            before.Clear();
        }

        // Only the local follow camera gets afternoon light. Don't leak the settings into camp or a dungeon.
        void BeforeRender(ScriptableRenderContext ctx,Camera cam)
        {
            if(ValleyMorningPresent || adjusting || !orbit || orbit.gameObject!=cam.gameObject || !orbit.Target || !sun)return;
            var p=orbit.Target.position;
            float inside=Mathf.Min(96-Mathf.Abs(p.x-176),80-Mathf.Abs(p.z-256));
            if(inside<=0)return;
            float k=Mathf.SmoothStep(0,1,inside/14);
            adjusting=true;
            original=sun.transform.rotation;
            previousIntensity=sun.intensity;
            previousColor=sun.color;
            previousFog=RenderSettings.fogColor;
            sun.transform.rotation=Quaternion.Slerp(original,Quaternion.LookRotation(new Vector3(.41f,-.82f,-.68f)),k);
            sun.intensity=Mathf.Lerp(previousIntensity,1.76f,k);
            sun.color=Color.Lerp(previousColor,new Color(1,.934f,.826f),k);
            RenderSettings.fogColor=Color.Lerp(previousFog,new Color(.73f,.79f,.9f),k);
        }

        void AfterRender(ScriptableRenderContext ctx,Camera cam)
        {
            if(orbit && cam && cam.gameObject==orbit.gameObject)Restore();
        }

        void Restore()
        {
            if(!adjusting)return;
            if(sun)
            {
                sun.transform.rotation=original;
                sun.intensity=previousIntensity;
                sun.color=previousColor;
            }
            RenderSettings.fogColor=previousFog;
            adjusting=false;
        }

        void LateUpdate()
        {
            var cam=Camera.main;
            if(!cam || !cam.TryGetComponent(out orbit) || !orbit.isActiveAndEnabled || !orbit.Target)return;
            var p=orbit.Target.position;
            if(Mathf.Abs(p.x-176)>100 || Mathf.Abs(p.z-256)>85){clearance=0;return;}
            if(!sun)
            {
                foreach(var l in FindObjectsByType<Light>())
                    if(l.name=="MorningSun" && l.type==LightType.Directional && l.gameObject.scene==gameObject.scene){sun=l;break;}
            }
            var pivot=p+orbit.TargetOffset;
            var v=cam.transform.position-pivot;
            var distance=v.magnitude;
            if(distance<.1f)return;
            int count=Physics.SphereCastNonAlloc(pivot,.24f,v/distance,hits,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float permitted=distance;
            for(int i=0;i<count;i++)
                if(hits[i].transform.IsChildOf(transform))
                    permitted=Mathf.Min(permitted,Mathf.Max(.85f,hits[i].distance-.19f));
            clearance=clearance<=0 ? permitted : Mathf.Min(permitted,clearance+Time.unscaledDeltaTime*15f);
            if(clearance<distance)cam.transform.position=pivot+v*(clearance/distance);
        }
    }
}
