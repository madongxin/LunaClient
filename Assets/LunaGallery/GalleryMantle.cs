using UnityEngine;

namespace Luna.Gallery
{
    // 披风随肩膀转向，通过两层弧面形成内衬和金边；不更改角色自身的蒙皮。
    internal sealed class GalleryMantle
    {
        const int Columns=21, Rows=13;
        readonly Vector3[] points=new Vector3[Columns*Rows];
        readonly Mesh mesh;
        readonly Transform anchor, pivot;
        readonly Material[] mats;
        public GalleryMantle(Animator rig,Transform body,Shader shader,Color main,Color gold)
        {
            pivot=body;
            anchor=rig.GetBoneTransform(HumanBodyBones.Chest);
            var go=new GameObject("Ceremonial mantle",typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(pivot,false);
            mesh=new Mesh{name="Embroidered silk"};
            mesh.MarkDynamic();
            var cloth=new System.Collections.Generic.List<int>();
            var trim=new System.Collections.Generic.List<int>();
            for(int y=0;y<Rows-1;y++)
            for(int x=0;x<Columns-1;x++)
            {
                int a=y*Columns+x,b=a+Columns;
                var list=(x==0 || x==Columns-2 || y==Rows-2)?trim:cloth;
                list.AddRange(new[]{a,b,a+1,a+1,b,b+1});
            }
            Draw(0);
            mesh.subMeshCount=2;
            mesh.SetTriangles(cloth,0);
            mesh.SetTriangles(trim,1);
            mesh.RecalculateNormals();
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            mats=new[]{new Material(shader),new Material(shader)};
            foreach(var m in mats)
            {
                m.SetFloat("_Cull",0);
                m.SetFloat("_Smoothness",.27f);
                m.SetFloat("_SpecularHighlights",0);
                m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }
            mats[0].SetColor("_BaseColor",main*.66f);
            mats[1].SetColor("_BaseColor",gold*.76f);
            go.GetComponent<MeshRenderer>().sharedMaterials=mats;
        }
        public void Draw(float strike)
        {
            var p=anchor?pivot.InverseTransformPoint(anchor.position):Vector3.up*1.23f;
            p.y=Mathf.Max(p.y+.12f,1.19f);
            p.z-=.13f;
            for(int y=0;y<Rows;y++)
            for(int x=0;x<Columns;x++)
            {
                float t=(float)y/(Rows-1),u=2f*x/(Columns-1)-1;
                float fold=Mathf.Sin(u*14+Time.time*.77f);
                float edge=Mathf.Abs(u);
                var point=p;
                point.x+=u*(.32f+t*(.49f+.18f*strike))+t*t*.069f*Mathf.Sin(Time.time*2+u);
                point.y=Mathf.Lerp(p.y,.18f+.15f*edge+.038f*fold+strike*.31f,t);
                point.z-=.1f+t*(.57f-.22f*edge+fold*.085f+strike*.29f);
                points[y*Columns+x]=point;
            }
            mesh.vertices=points;
            mesh.RecalculateBounds();
            if(mesh.subMeshCount>1) mesh.RecalculateNormals();
        }
        public void Dispose()
        {
            if(mesh) Object.Destroy(mesh);
            foreach(var m in mats) if(m) Object.Destroy(m);
        }
    }
}
