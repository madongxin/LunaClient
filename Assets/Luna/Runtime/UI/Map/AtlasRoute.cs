using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace Luna.UI
{
    public sealed class AtlasRoute : MaskableGraphic
    {
        public readonly List<Vector2> points=new List<Vector2>();
        protected override void OnPopulateMesh(VertexHelper mesh){
            mesh.Clear();
            if(points.Count<2)return;
            void Quad(Vector2 a,Vector2 b,float w,Color32 tint){
                int n=mesh.currentVertCount;
                var d=(b-a).normalized;
                var v=new Vector2(-d.y,d.x)*w;
                a-=d*w*.45f;b+=d*w*.45f;
                mesh.AddVert(a+v,tint,Vector2.zero);mesh.AddVert(b+v,tint,Vector2.zero);
                mesh.AddVert(b-v,tint,Vector2.zero);mesh.AddVert(a-v,tint,Vector2.zero);
                mesh.AddTriangle(n,n+1,n+2);mesh.AddTriangle(n,n+2,n+3);
            }
            for(int k=0;k<2;k++){
                float w=k==0?4f:2.2f;
                Color32 color=k==0?new Color32(47,32,9,242):new Color32(255,209,72,255);
                var prev=points[0];
                for(int i=1;i<points.Count;i++){
                    if(i!=points.Count-1 && (points[i]-prev).sqrMagnitude<15)continue;
                    Quad(prev,points[i],w,color);prev=points[i];
                }
            }
            float next=40;
            for(int i=1;i<points.Count;i++){
                var d=points[i]-points[i-1];var l=d.magnitude;
                if(l<.01f)continue;
                var dir=d/l;var left=new Vector2(-dir.y,dir.x);
                while(next<l){
                    var p=points[i-1]+dir*next;
                    Quad(p-left*5-dir*4,p+dir*2,1.9f,Color.white);
                    Quad(p+left*5-dir*4,p+dir*2,1.9f,Color.white);
                    next+=46;
                }
                next-=l;
            }
        }
    }
}
