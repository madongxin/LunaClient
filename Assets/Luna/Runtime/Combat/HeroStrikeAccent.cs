using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    // 本地主角的短时动作叠加层。只改脊柱骨骼和特效，不写角色根节点、碰撞体或动画播放速度。
    [DefaultExecutionOrder(850)]
    public sealed class HeroStrikeAccent : MonoBehaviour
    {
        static readonly int Pulse = Shader.PropertyToID("_Pulse");
        readonly List<Vector3> vertices = new List<Vector3>(384);
        readonly List<Color> colors = new List<Color>(384);
        readonly List<Vector2> uv = new List<Vector2>(384);
        readonly List<int> indices = new List<int>(1152);
        Transform spine;
        Quaternion original, applied, direction;
        bool bent, active, spin, slash, bow;
        float elapsed, windup, release, sign;
        Mesh mesh;
        Material material;
        MeshRenderer ribbon;

        void Awake()
        {
            foreach (var tr in GetComponentsInChildren<Transform>(true))
                if (tr.name == "spine_02") { spine = tr; break; }
            var shader = Resources.Load<Shader>("HeroEdge");
            if (!shader || !shader.isSupported) return;
            var go = new GameObject("LunaHeroEdge");
            go.transform.SetParent(transform,false);
            mesh = new Mesh { name = "HeroEdge" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(shader);
            ribbon = go.AddComponent<MeshRenderer>();
            ribbon.sharedMaterial = material;
            ribbon.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ribbon.receiveShadows = false;
            ribbon.enabled = false;
        }

        public void Play(uint skill, bool quick, bool archer, int combo, float yaw)
        {
            ResetPose();
            if (!ribbon) return;
            bow = archer;
            spin = !bow && (skill == 103 || skill == 105);
            slash = !bow && skill == 101;
            sign = quick && (combo & 1) == 0 ? -1 : 1;
            windup = bow ? (skill == 306 ? .42f : skill == 304 ? .20f : skill == 305 ? .14f : .12f) : quick ? .08f : slash ? .14f : skill == 102 ? .10f : .16f;
            release = spin ? .54f : quick ? .17f : slash ? .28f : .32f;
            direction = float.IsNaN(yaw) ? transform.rotation : Quaternion.Euler(0,yaw,0);
            PrepareShape(skill, quick, bow);
            elapsed=0;
            active=true;
        }

        uint shapeSkill;
        bool shapeQuick, shapeBow, hasShape;

        // 几何只依赖技能与武器，不依赖目标、朝向或连击方向。预生成时不激活动作和渲染器。
        internal void PrepareShape(uint skill, bool quick, bool archer)
        {
            if (!mesh || (hasShape && skill == shapeSkill && quick == shapeQuick && archer == shapeBow))
                return;
            bool bow = archer;
            bool slash = !bow && skill == 101;
            bool spin = !bow && (skill == 103 || skill == 105);
            vertices.Clear(); colors.Clear(); uv.Clear(); indices.Clear();
            var tint = bow ? new Color(.24f,1,.73f) :
                skill == 102 || quick ? new Color(.13f,.74f,1) :
                skill == 105 ? new Color(.68f,.38f,1) :
                skill == 106 ? new Color(.95f,.18f,.51f) : new Color(1,.5f,.075f);
            // 两条错位刃线共用一个网格。施法时改为竖直符环，中心留空，避免盖住目标。
            if (slash || spin)
            {
                Band(spin ? 3.05f : quick ? 1.95f : 2.55f, .51f, spin ? 214 : 147, 0, tint);
                tint.a=.62f;
                Band(spin ? 2.75f : quick ? 1.82f : 2.31f,.19f,spin ? 142 : 93,26,tint);
            }
            else
            {
                for (int i=0; i<3; i++) Band(bow ? .48f : .82f,.15f,107,i*120,tint);
                tint.a=.74f;
                Band(bow ? .59f : 1,.08f,275,46,tint);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);
            shapeSkill = skill;
            shapeQuick = quick;
            shapeBow = archer;
            hasShape = true;
        }

        void Band(float radius,float width,float degrees,float offset,Color tint)
        {
            const int count=40;
            for (int i=0;i<=count;i++)
            {
                float u=(float)i/count;
                float angle=(offset+degrees*u)*Mathf.Deg2Rad;
                var d=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                int j=vertices.Count;
                vertices.Add(d*(radius-width*Mathf.Sin(Mathf.PI*u)));
                vertices.Add(d*radius);
                colors.Add(tint); colors.Add(tint);
                uv.Add(new Vector2(u,0)); uv.Add(new Vector2(u,1));
                if (i==0) continue;
                indices.Add(j-2); indices.Add(j-1); indices.Add(j);
                indices.Add(j); indices.Add(j-1); indices.Add(j+1);
            }
        }

        void ResetPose()
        {
            if (bent && spine && spine.localRotation == applied) spine.localRotation=original;
            bent=false;
        }

        void Update() { if (bent) ResetPose(); }

        public void Cancel()
        {
            ResetPose();
            active=false;
            if (ribbon) ribbon.enabled=false;
        }

        void LateUpdate()
        {
            if (!active) return;
            elapsed+=Time.deltaTime;
            if (elapsed>=windup+release) { Cancel(); return; }
            float load=Mathf.SmoothStep(0,1,elapsed/windup);
            float t=Mathf.Clamp01((elapsed-windup)/release);
            float follow=Mathf.Sin(Mathf.PI*t);
            float snap=1-Mathf.Pow(1-t,3);
            float lean=load*(1-snap);
            if (spine && !bow)
            {
                original=spine.localRotation;
                var twist=(slash ? 15f : spin ? 10f : 5f)*sign*(follow-lean);
                var pitch=(slash ? 8f : 5f)*(follow-lean);
                spine.rotation=direction*Quaternion.Euler(pitch,twist,0)*Quaternion.Inverse(direction)*spine.rotation;
                applied=spine.localRotation;
                bent=true;
            }
            var tr=ribbon.transform;
            bool blade=slash || spin;
            float alpha=blade ? Mathf.SmoothStep(0,1,(load-.56f)*2.3f) : load;
            alpha*=1-Mathf.SmoothStep(0,1,(t-.28f)/.72f);
            ribbon.enabled=alpha>.01f;
            if (!ribbon.enabled) return;
            material.SetFloat(Pulse,alpha);
            var offset=blade ? new Vector3(0,1.16f+.23f*follow,.17f) :
                new Vector3(.18f,1.32f,1.14f+.8f*snap);
            tr.position=transform.position+direction*offset;
            tr.rotation=blade ?
                direction*Quaternion.Euler(0,0,sign*(spin ? 8f : 19f))*Quaternion.Euler(0,
                    (spin ? -210+380*t : -138+134*snap)*sign-(sign<0?147:0),0) :
                direction*Quaternion.Euler(90,0,0)*Quaternion.Euler(0,load*38+snap*106,0);
            float scale=blade ? .91f+.12f*snap : .32f+.61f*load+.39f*snap;
            var root=transform.lossyScale;
            tr.localScale=new Vector3(scale/Mathf.Max(.01f,root.x),scale/Mathf.Max(.01f,root.y),scale/Mathf.Max(.01f,root.z));
        }

        void OnDisable() => Cancel();

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (material) Destroy(material);
            if (ribbon) Destroy(ribbon.gameObject);
        }
    }
}
