using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Luna.Editor.Windmill
{
    public sealed partial class WindmillValleyBuilder
    {
        static Material Fibre(string name,Color tint,float weave,bool vertex=false)
        {
            var m=Fabric(Mat("Goods"),"Farm "+name,tint);
            m.SetFloat("_TintVertex",vertex?1:0);
            m.SetFloat("_TextureScale",weave);
            return m;
        }

        static Material Surface(Material source)
        {
            switch(source.name)
            {
                case "Mat_Straw": return Fibre("Straw",new Color(.714f,.46f,.195f),24);
                case "Mat_Thatch":return Fibre("Rope",new Color(.42f,.25f,.092f),12);
                case "Mat_ClothCream":return Fibre("Hemp",new Color(.68f,.49f,.31f),19);
                case "Mat_Wood":return Fibre("Chestnut",new Color(.51f,.32f,.175f),8);
                case "Mat_WoodDark":return Fibre("Oak",new Color(.35f,.20f,.11f),9);
                case "Mat_Metal":return Fibre("Iron",new Color(.31f,.28f,.24f),12);
                case "Vertex_Color":return Fibre("Paint",new Color(.73f,.66f,.6f),12,true);
                default: return source;
            }
        }

        void Hat(GameObject person,Animator actor,bool brim)
        {
            var hair=person.GetComponentsInChildren<SkinnedMeshRenderer>().First(r=>r.name.StartsWith("Hair"));
            var baked=new Mesh();
            hair.BakeMesh(baked);
            var verts=baked.vertices.Select(v=>actor.transform.InverseTransformPoint(hair.transform.TransformPoint(v))).ToArray();
            Object.DestroyImmediate(baked);
            var b=new Bounds(verts[0],Vector3.zero);
            foreach(var v in verts)b.Encapsulate(v);
            var head=actor.GetBoneTransform(HumanBodyBones.Head);
            if(!head)return;
            float radius=Mathf.Clamp(Mathf.Max(b.extents.x,b.extents.z),.18f,.42f);
            var name=brim?"Harvester straw hat":"Well cap";
            var obj=Group(head,name);
            var center=new Vector3(b.center.x,b.max.y-.53f*radius,b.center.z);
            obj.position=actor.transform.TransformPoint(center);
            obj.rotation=actor.transform.rotation;
            obj.localScale=Vector3.one*radius*actor.transform.lossyScale.x/Mathf.Max(.001f,head.lossyScale.x);
            var mesh=Store(brim?"StrawHat":"WellCap",MakeHat(brim));
            obj.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var hat=obj.gameObject.AddComponent<MeshRenderer>();
            hat.sharedMaterials=new[]{
                brim?Fibre("Wheat",new Color(.89f,.625f,.265f),12):Fibre("Felt",new Color(.51f,.31f,.166f),5),
                Fibre("Ribbon",new Color(.32f,.158f,.091f),8)};
            Debug.Log($"[Village] {name} head local={b.center:F3} radius={radius:F3} crown={center:F3}");
        }

        static Mesh MakeHat(bool brim)
        {
            const int segments=18;
            var rings=new[]{new Vector2(0,-.03f),new Vector2(brim?1.62f:1.05f,-.135f),
                new Vector2(brim?1.62f:1.06f,-.075f),new Vector2(1.025f,.02f),new Vector2(.98f,.164f),
                new Vector2(.86f,.46f),new Vector2(.57f,.63f),new Vector2(0,.68f)};
            var verts=new List<Vector3>();
            var faces=new List<int>();
            var trim=new List<int>();
            for(int j=0;j<rings.Length;j++)
            for(int i=0;i<segments;i++)
            {
                float a=2*Mathf.PI*i/segments;
                var r=rings[j];
                int n=verts.Count;
                verts.Add(new Vector3(Mathf.Cos(a)*r.x,r.y+.028f*Mathf.Sin(a*3)*r.x,Mathf.Sin(a)*r.x*1.05f));
                if(j==0)continue;
                int m=j*segments+(i+1)%segments;
                var dst=j==4?trim:faces;
                dst.Add(n-segments);dst.Add(n);dst.Add(m);
                dst.Add(n-segments);dst.Add(m);dst.Add(m-segments);
            }
            var result=new Mesh();
            result.SetVertices(verts);result.subMeshCount=2;
            result.SetTriangles(faces,0);result.SetTriangles(trim,1);
            result.RecalculateBounds();result.RecalculateNormals();return result;
        }

        void Borders()
        {
            // Preserve the open road through the market. Scatter a few broken bands along the verge.
            var verge=Group(wild,"Daisies and verge stones");
            void Band(Vector2 a,Vector2 b,int n)
            {
                for(int i=0;i<n;i++)
                {
                    Vector2 p=Vector2.Lerp(a,b,(i+Rand(.1f,.9f))/n);
                    p+=new Vector2(Rand(-.39f,.39f),Rand(-.48f,.48f));
                    if(PathDistance(p.x,p.y)<1.43f)continue;
                    Place(verge,i%3!=1?"Wildflowers_White":i%7==0?"FlowerClump_Yellow":"GrassClump_A",p.x,p.y,Rand(0,360),Rand(.85f,1.56f),.06f,true);
                }
            }
            Band(new Vector2(132,268),new Vector2(141,266.45f),29);
            Band(new Vector2(134,266),new Vector2(142,265.8f),26);
            Band(new Vector2(136,260),new Vector2(146,257.7f),31);
            Band(new Vector2(144,256.6f),new Vector2(163,254.6f),35);
            Band(new Vector2(209,216),new Vector2(217,211.1f),24);
            Band(new Vector2(214.2f,224),new Vector2(218.8f,217.4f),18);
            Band(new Vector2(212,202),new Vector2(217.7f,207),16);
            Band(new Vector2(151.5f,266.65f),new Vector2(158.1f,264.2f),13);
            for(int i=0;i<115;i++)
            {
                float x=Rand(131,152),z=Rand(256,267.4f);
                float d=PathDistance(x,z);
                if(d<1.3f || d>3.25f)continue;
                Place(verge,"Rock_C",x,z,Rand(0,360),Rand(.049f,.132f),.033f,true);
            }
            Place(wild,"Boulder_A",134.92f,267.7f,33,.61f,-.21f,true);
            Place(wild,"Rock_C",135.74f,268.44f,142,.53f,-.05f,true);
            Place(wild,"Rock_A",133.7f,267.91f,89,.76f,-.13f,true);
            Place(wild,"Bush_A",140.3f,268.72f,26,.75f,-.1f,true);
            Place(wild,"Bush_A",149.41f,257.12f,50,.67f,-.17f,true);
            Place(wild,"FlowerClump_Yellow",150.23f,256.13f,15,1.7f,.06f,true);
        }
    }
}
