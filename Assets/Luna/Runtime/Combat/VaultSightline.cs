using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    // 只处理模型材质。角色射线外保留怪物轮廓，选中圈、伤害数字和碰撞体保持原状。
    [DefaultExecutionOrder(980)]
    public sealed class VaultSightline : MonoBehaviour
    {
        sealed class Body
        {
            public Renderer renderer;
            public Material[] original, veil;
        }

        readonly List<Body> bodies = new List<Body>();
        static readonly int Style = Shader.PropertyToID("_Style");
        static readonly int Charge = Shader.PropertyToID("_Charge");
        static readonly int Hero = Shader.PropertyToID("_HeroWorld");
        static readonly int Fade = Shader.PropertyToID("_Veil");
        static readonly int Tint = Shader.PropertyToID("_BaseColor");
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        static readonly int Map = Shader.PropertyToID("_BaseMap");
        Camera view;
        Luna.Player.FreeOrbitCamera orbit;
        float amount;
        float reach;
        public float Coverage => amount;

        public void Bind(List<Renderer> renderers)
        {
            reach = GetComponent<MonsterEntityView>().IsBoss ? 1.55f : .72f;
            var shader = Resources.Load<Shader>("VaultSightline");
            if (!shader || !shader.isSupported) return;
            foreach (var renderer in renderers)
            {
                if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                var original = renderer.sharedMaterials;
                var copy = (Material[])original.Clone();
                for (int i=0; i<copy.Length; i++)
                {
                    var source = original[i];
                    if (!source || source.renderQueue > 2500) continue;
                    var mat = new Material(shader);
                    if (source.HasProperty(Map))
                    {
                        mat.mainTexture = source.GetTexture(Map);
                        mat.mainTextureScale = source.GetTextureScale("_BaseMap");
                        mat.mainTextureOffset = source.GetTextureOffset("_BaseMap");
                    }
                    else if (source.HasProperty("_MainTex")) mat.mainTexture = source.mainTexture;
                    if (source.shader == shader) mat.SetFloat(Style, source.GetFloat(Style));
                    copy[i] = mat;
                }
                bodies.Add(new Body { renderer=renderer, original=original, veil=copy });
            }
        }

        bool Blocks(Vector3 eye, Vector3 hero)
        {
            // 蒙皮包围盒包含整段动画，先排除位于主角身后、攻击前探也不会遮住主角的模型。
            var forward = Vector3.ProjectOnPlane(hero-eye,Vector3.up).normalized;
            var offset = transform.position-hero;
            if (Vector3.Dot(offset,forward)>reach ||
                Mathf.Abs(Vector3.Dot(offset,Vector3.Cross(Vector3.up,forward)))>reach+1.1f) return false;
            var ray = new Ray(eye,hero-eye);
            float depth = Vector3.Distance(eye,hero);
            foreach (var body in bodies)
            {
                if (!body.renderer || !body.renderer.enabled) continue;
                var bounds = body.renderer.bounds;
                bounds.Expand(1.6f);
                if (bounds.IntersectRay(ray,out float distance) && distance<depth) return true;
            }
            return false;
        }

        void LateUpdate()
        {
            if (!view || !orbit)
            {
                view = Camera.main;
                orbit = view ? view.GetComponent<Luna.Player.FreeOrbitCamera>() : null;
            }
            if (!orbit || !orbit.Target) { Restore(); return; }
            var hero = orbit.Target.position + Vector3.up*1.27f;
            bool blocked = Blocks(view.transform.position,hero);
            if (!blocked && amount==0) return;
            float next = Mathf.MoveTowards(amount,blocked ? 1 : 0,Time.unscaledDeltaTime*(blocked ? 10 : 6));
            if (next==0) { Restore(); return; }
            foreach (var body in bodies)
            {
                if (!body.renderer) continue;
                if (amount==0) body.renderer.sharedMaterials = body.veil;
                for (int i=0; i<body.veil.Length; i++)
                {
                    var mat = body.veil[i];
                    var src = body.original[i];
                    if (!src || mat==src) continue;
                    if (src.shader == mat.shader) mat.SetFloat(Charge,src.GetFloat(Charge));
                    mat.SetVector(Hero,hero);
                    mat.SetFloat(Fade,next);
                    mat.SetColor(Tint,src.HasProperty(Tint) ? src.GetColor(Tint) :
                        src.HasProperty("_Color") ? src.color : Color.white);
                    if (src.HasProperty(Emission)) mat.SetColor(Emission,src.GetColor(Emission));
                }
            }
            amount = next;
        }

        void Restore()
        {
            if (amount==0) return;
            foreach (var body in bodies)
                if (body.renderer) body.renderer.sharedMaterials = body.original;
            amount=0;
        }

        void OnDisable() => Restore();

        void OnDestroy()
        {
            foreach (var body in bodies)
                for (int i=0;i<body.veil.Length;i++)
                    if (body.veil[i]!=body.original[i]) Destroy(body.veil[i]);
        }
    }
}