using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    // 只在月轮圣殿挂载。饰件跟随动画骨骼，所有几何都在怪物局部空间绘制，不参与物理和选中判定。
    [DefaultExecutionOrder(920)]
    public sealed class VaultRegalia : MonoBehaviour
    {
        static readonly Color Gold = new Color(1f,.55f,.115f);
        static readonly Color Steel = new Color(.085f,.16f,.34f);
        static readonly Color Rune = new Color(.1f,.8f,1f,.25f);
        static readonly int Charge = Shader.PropertyToID("_Charge");
        readonly List<Vector3> points = new List<Vector3>(1800);
        readonly List<Color> colors = new List<Color>(1800);
        readonly List<int> indices = new List<int>(1800);
        MonsterEntityView owner;
        Transform head, shield, spear;
        Material trim, skin;
        Mesh mesh;
        MeshRenderer display;
        float start, end, strike = -10, hit = -10;
        Vector3 contact;
        bool heavy;
        public float Power { get; private set; }

        public void Bind(MonsterEntityView monster, Transform model, Material body, Shader shader, List<Renderer> renderers)
        {
            owner = monster;
            foreach (var bone in model.GetComponentsInChildren<Transform>())
            {
                if (bone.name == "Head") head = bone;
                if (bone.name == "Shield") shield = bone;
                if (bone.name == "Spear") spear = bone;
            }
            skin = body;
            var texture = body.mainTexture;
            skin.shader = shader;
            skin.mainTexture = texture;
            skin.SetFloat("_Style",owner.IsBoss ? 1 : 2);
            skin.SetFloat("_ZWrite",1);
            skin.renderQueue = 2000;

            trim = new Material(shader) { renderQueue = 2000 };
            trim.SetFloat("_Style",3);
            trim.SetFloat("_ZWrite",1);
            var go = new GameObject("Moonforged");
            go.transform.SetParent(transform,false);
            mesh = new Mesh { name="Moonforged" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            display = go.AddComponent<MeshRenderer>();
            display.sharedMaterial = trim;
            renderers.Add(display);
        }

        public void Windup(ActiveTelegraphState telegraph)
        {
            start = telegraph.StartAt;
            end = telegraph.TriggerAt;
        }

        public void CancelWindup() => end = 0;

        public void Strike() => strike = Time.unscaledTime;

        public void Impact(Vector3 attacker, bool strong)
        {
            hit = Time.unscaledTime;
            heavy = strong;
            var side = Vector3.ProjectOnPlane(transform.InverseTransformPoint(attacker),Vector3.up).normalized;
            contact = Vector3.up*(owner.IsBoss ? 2.3f : .9f) + side*(owner.IsBoss ? 1.12f : .67f);
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            int i = points.Count;
            points.Add(a); points.Add(b); points.Add(c);
            colors.Add(color); colors.Add(color); colors.Add(color);
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
        }

        // 四棱晶体保留硬边法线，远看仍有清晰的高光分面。
        void Gem(Vector3 p, Vector3 axis, float width, Color color)
        {
            var n = axis.normalized;
            var u = Vector3.Cross(n,Mathf.Abs(n.z)>.9f ? Vector3.right : Vector3.forward).normalized*width;
            var v = Vector3.Cross(n,u);
            var low = p-axis*.32f;
            var high = p+axis*.68f;
            for (int i=0; i<4; i++)
            {
                Face(p+u,p+v,high,color);
                Face(p+v,p+u,low,color);
                var tmp=u; u=v; v=-tmp;
            }
        }

        static Vector3 Radial(float t) => new Vector3(Mathf.Sin(t),Mathf.Cos(t),0);
        void Arc(Vector3 p, float radius, float width, float from, float to, Color color)
        {
            var prev = Radial(from);
            for (int i=1; i<=36; i++)
            {
                var next = Radial(Mathf.Lerp(from,to,i/36f));
                var a=p+prev*radius; var b=p+next*radius;
                var c=a-prev*width; var d=b-next*width;
                Face(a,b,c,color); Face(c,b,d,color);
                Face(c,b,a,color); Face(d,b,c,color);
                prev=next;
            }
        }

        void Crown(Vector3 h, float t)
        {
            var center = h + new Vector3(0,.32f,-.96f);
            float life = owner.MaxHp > 0 ? owner.Hp / owner.MaxHp : 1;
            int phase = life <= .35f ? 3 : life <= .70f ? 2 : 1;
            float radius = 1.77f + .24f*Power;
            // 晚进视野也能依据权威血条读出阶段，外环碎片数量对应危险区域数量。
            if (phase > 1)
            {
                var hue = phase == 2 ? new Color(1,.46f,.1f) : new Color(1,.09f,.22f);
                for (int i=0;i<phase;i++)
                {
                    var dir = Radial(t*.68f+i*2*Mathf.PI/phase);
                    Gem(center+dir*(radius+.49f),dir*.87f,.18f,hue);
                }
            }
            Arc(center,radius,.094f,.35f,5.93f,Gold);
            Arc(center,radius-.16f,.036f,.58f,5.70f,Rune);
            for (int i=-3; i<=3; i++)
            {
                var d = Radial(i*.48f);
                var p = center+d*radius;
                float size = i==0 ? 1.16f : i%2==0 ? .76f : .45f;
                Gem(p,d*size,.17f,Gold);
                Gem(p+Vector3.forward*.16f,d*size*.76f,.105f,Rune);
            }
            for (int side=-1; side<=1; side+=2)
            {
                var wing = new Vector3(side*.82f,1.27f,-.4f);
                var basePos=h+new Vector3(side*1.12f,.05f,.14f);
                Gem(basePos,wing,.33f,Steel);
                Gem(basePos+Vector3.forward*.18f,wing*.94f,.23f,Gold);
                Gem(basePos+Vector3.forward*.36f,wing*.78f,.15f,Rune);
            }
            // 蓄力从两侧向顶点汇聚，沿用预警的实际起止时间。
            if (Power>0)
            {
                for (int i=0; i<8; i++)
                {
                    var d=Radial(t*3+i*Mathf.PI*.25f);
                    Gem(center+d*(radius+1.3f*(1-Power)),d*.46f,.115f,Rune);
                }
            }
            if (shield)
            {
                var pos=transform.InverseTransformPoint(shield.position)+Vector3.forward*.29f;
                Arc(pos,.76f,.08f,0,2*Mathf.PI,Gold);
                Gem(pos,Vector3.up*1.18f,.34f,Gold);
                Gem(pos+Vector3.forward*.21f,Vector3.up*.89f,.24f,Rune);
            }
            if (spear && (Power>0 || t-strike<.34f))
            {
                var p=transform.InverseTransformPoint(spear.position);
                for(int i=0;i<6;i++)
                {
                    var d=Radial(t*7+i*Mathf.PI/3);
                    Gem(p+d*.56f,d*.37f,.085f,Rune);
                }
            }
        }

        void Familiar(Vector3 h, float t)
        {
            for(int side=-1; side<=1; side+=2)
            {
                var fin=new Vector3(side*.56f,.68f+.14f*Mathf.Sin(t*4),-.37f);
                var basePos=h+new Vector3(side*.62f,.21f,-.07f);
                Gem(basePos,fin,.22f,Gold);
                Gem(basePos+fin*.28f,fin,.17f,Rune);
                Gem(basePos+new Vector3(side*.09f,-.22f,0),fin*.63f,.14f,Steel);
            }
            Gem(h+new Vector3(0,.91f+.08f*Mathf.Sin(t*3),0),Vector3.up*.5f,.145f,Rune);
        }

        float burstAt = -10f;
        Vector3 burstCenter;
        float burstRadius;

        // 爆发特效只由施法推送触发。锁定地面坐标，避免怪物后续位移拖走火柱。
        public void Erupt(Vector3 center, float radius)
        {
            burstCenter = center;
            burstRadius = radius;
            burstAt = Time.unscaledTime;
        }

        void Sunburst(float t)
        {
            var phase = (t-burstAt)/.46f;
            if (phase<=0 || phase>=1) return;
            var lift = Mathf.Sin(phase*Mathf.PI);
            var center = transform.InverseTransformPoint(burstCenter);
            for(int i=0; i<12; i++)
            {
                var angle = i*Mathf.PI/6;
                var d = transform.InverseTransformDirection(new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)));
                var foot = center + d*burstRadius*(.47f+.36f*phase);
                var axis = (Vector3.up*(i%2==0 ? 2.1f : 1.2f)+d*.53f)*lift;
                Gem(foot+axis*.32f,axis,.19f*lift,Gold);
                Gem(foot+axis*.51f,axis,.109f*lift,Rune);
            }
        }

        void Fragments(float age)
        {
            float phase=age/(heavy ? .36f : .24f);
            if (phase>=1) return;
            int count=heavy ? 12 : 7;
            for (int i=0;i<count;i++)
            {
                float angle=i*2.4f;
                var dir=new Vector3(Mathf.Cos(angle),.35f+Mathf.Sin(i*17)*.63f,Mathf.Sin(angle));
                var pos=contact+dir*(.27f+phase*(heavy ? 2.1f : 1.34f))-Vector3.up*(phase*phase*.64f);
                Gem(pos,dir*(.65f*(1-phase)),.085f*(1-phase),i%2==0 ? Gold : Rune);
            }
        }

        void LateUpdate()
        {
            if (!display) return;
            display.enabled = !owner.IsDead && head;
            if (!display.enabled)
            {
                Power = 0;
                skin.SetFloat(Charge,0);
                end = 0;
                return;
            }
            float t=Time.unscaledTime;
            Power=t<end ? Mathf.InverseLerp(start,end,t) : 0;
            skin.SetFloat(Charge,Power);
            trim.SetFloat(Charge,Mathf.Max(Power,1-Mathf.Clamp01((t-burstAt)/.5f)));
            points.Clear(); colors.Clear(); indices.Clear();
            var h=transform.InverseTransformPoint(head.position);
            if (owner.IsBoss) Crown(h,t);
            else Familiar(h,t);
            Fragments(t-hit);
            Sunburst(t);
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (trim) Destroy(trim);
            // skin 由 MonsterEntityView 统一释放。
        }
    }
}
