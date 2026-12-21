using UnityEngine;
using static UnityEngine.Mathf;

namespace Luna.Gallery
{
    internal sealed partial class GalleryLightArt
    {
        public void ClearLive()
        {
            Cancel();
            mesh.Clear();
        }

        // 世界空间表现只取施法者和本次目标的位置，不使用图鉴舞台坐标或模拟伤害。
        public void DrawLive(float elapsed, Vector3 point)
        {
            if(move==0 || !cam) return;
            vertices.Clear(); colors.Clear(); uv.Clear(); faces.Clear();
            if(head) material.SetVector("_HeadWorld",head.position);
            var center=pivot.position+up;
            var origin=grip ? Origin : center;
            var aim=point+up;
            var progress=Clamp01(elapsed/skill.windup);
            var dt=elapsed-skill.windup;
            var fade=1-Clamp01((elapsed-skill.LastHit)/Max(.1f,skill.duration-skill.LastHit));
            float sign=alternate ? -1 : 1;
            float size=move==6 ? 1.45f : 1;
            Star(origin,.25f*progress*size,glow,fade);
            if(move==5)
            {
                Seal(center,cam.right,cam.up,progress,elapsed*sign,fade,8+job*2);
                Ring(center,Vector3.right,Vector3.forward,1.18f*progress,.04f,accent,fade);
            }
            else if(job==0 && move!=6)
            {
                float spin=progress*PI+dt*6;
                var x=pivot.forward;
                var y=(pivot.right*sign+up*(move==3?2:.28f)).normalized;
                Ring(center,x,y,1.7f,.13f,glow,fade,move==4?spin:-1.3f,move==4?PI*2:2.6f,true);
                if(move==2) Ring(center,x,(pivot.right*sign-up).normalized,1.8f,.09f,accent,fade,-1.2f,2.4f,true);
            }
            else if(job==2 && move==4)
            {
                Ring(pivot.position+up*.16f,right,front,4*progress,.085f,glow,fade);
                for(int k=0;k<9;k++)
                {
                    var basePoint=pivot.position+Circle(right,front,k*2*PI/9)*progress*2.5f;
                    Trace(basePoint,basePoint+up*(1.5f*progress),.08f,fade);
                }
            }
            else
            {
                var rain=job==0 || (job==1 && move==4) || (job==2 && (move==3 || move==6));
                if(rain) Seal(point+up*.1f,right,front,progress*2.7f,elapsed*sign,fade,10);
                for(int k=0;k<skill.hits;k++)
                {
                    float t=dt-k*skill.interval;
                    if(t<0) continue;
                    var end=aim+(rain?Circle(right,front,k*2.4f)*.76f:Vector3.zero);
                    var start=rain?end+up*7:source;
                    var p=Vector3.Lerp(start,end,Clamp01(t/Max(.04f,skill.flight)));
                    Trace(Vector3.Lerp(start,p,.72f),p,(job==1?.031f:.079f)*size,fade);
                    Star(p,(job==1?.17f:.38f)*size,glow,fade);
                    if(job==2) Ring(p,cam.right,cam.up,.3f*size,.025f,accent,fade);
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(faces,0);
        }
    }
}

