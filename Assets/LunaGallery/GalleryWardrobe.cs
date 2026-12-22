using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Luna.Gallery
{
    // 只复用材质、武器和骨骼装饰。图鉴的虚拟目标和伤害计算不进入正式战斗。
    public abstract class DressedHero : MonoBehaviour
    {
        public int Selected { get; protected set; }
        public bool Alternate { get; protected set; }
        protected Transform model;
        protected int Job => Selected / 2;
        protected bool Hero => Selected < 6;
        internal GalleryMantle mantle;
        public Shader regalia, radiance;
        // 职业色限定在图鉴的材质实例内，避免修改原包和共享材质。
        internal readonly struct Palette
        {
            public readonly Color dye, trim, hair, light;
            static Color Parse(string hex)
            {
                ColorUtility.TryParseHtmlString("#"+hex,out var c);
                return c;
            }
            public Palette(string cloth,string gold,string head,string energy)
            {
                dye=Parse(cloth); trim=Parse(gold); hair=Parse(head); light=Parse(energy).linear;
            }
        }
        internal static readonly Palette[] styles={
            new Palette("14543F","DEA957","382927","76FFCC"),
            new Palette("12614C","E5B569","E8DDCD","99FFE6"),
            new Palette("345538","CA904F","674534","75FFAC"),
            new Palette("45622B","DEAC62","AD4726","90FFAB"),
            new Palette("08483F","DDB15B","282029","66CFFF"),
            new Palette("07514C","F3BF67","FFF1D9","FFBC55")
        };
        static readonly string[] looks={
            "Face1 Hair1Half Helm2 Cloth7 ShoulderPad3 Belt1 Glove7 Shoe6",
            "Face5 Hair6 Crown3 Cloth5 ShoulderPad4 Belt1 Glove5 Shoe6",
            "Face1 Hair4 Cloth8 Glove3 Shoe5 Belt3 BackPack1",
            "Face5 Hair6 Cloth9 Glove1 Shoe2 Belt3",
            "Face1 Hair1Half Hat2 Cloth4 Glove2 Shoe4 Belt1",
            "Face5 Hair7Half Hat2 Cloth4 Glove2 Shoe4 Belt1"
        };
        static readonly Regex Slot=new Regex(@"^(Face|Hair|Crown|Helm|Hat|Cloth|ShoulderPad|Belt|Glove|Shoe|Back[Pp]ack)\d+(Half)?$");
        static readonly Regex Weapon=new Regex(@"^(Sword|Axe|Hammer|Shield|Bow|Arrow|Wand)\d+(_[LR])?$");
        readonly List<Material> costumes=new List<Material>();
        readonly List<Mesh> fineryMeshes=new List<Mesh>(2);
        internal bool BirchBow=>Job==1 && (Alternate ^ Heroine);
        internal bool Heroine=>Hero && Selected%2==1;
        internal GalleryFinery AddFinery(Animator rig)
        {
            if(!Heroine) return null;
            var palette=styles[Selected];
            var mat=new Material(regalia){name="Moonlight embroidery"};
            mat.SetFloat("_Part",5);
            mat.SetColor("_Thread",palette.trim);
            costumes.Add(mat);
            var detail=new GalleryFinery(Job,mat,palette.dye,palette.trim,palette.hair,palette.light);
            detail.Fit(model,rig,fineryMeshes);
            return detail;
        }
        internal GalleryLightArt art;
        internal void ClearStyle()
        {
            if(mantle!=null) { mantle.Dispose(); mantle=null; }
            if(art!=null) { art.Dispose(); art=null; }
            foreach(var m in costumes) Destroy(m);
            costumes.Clear();
            foreach(var mesh in fineryMeshes) if(mesh) Destroy(mesh);
            fineryMeshes.Clear();
        }
        internal void Dress()
        {
            var parts=new HashSet<string>(looks[Selected].Split(' '));
            var dye=styles[Selected];
            var variations=new Dictionary<(Material,int),Material>();
            foreach(var node in model.GetComponentsInChildren<Transform>(true))
            {
                var id=node.name;
                if(Slot.IsMatch(id)) node.gameObject.SetActive(parts.Contains(id));
                if(!node.TryGetComponent<Renderer>(out var renderer) || !renderer.sharedMaterial) continue;
                int part=id.StartsWith("Face")?0:id.StartsWith("Hair")?1:
                    id.StartsWith("Crown") || Weapon.IsMatch(id)?4:
                    id.StartsWith("Shoulder") || id.StartsWith("Belt") || id.StartsWith("Helm")
                    || (Job==0 && (id.StartsWith("Glove") || id.StartsWith("Shoe")))?3:2;
                var source=renderer.sharedMaterial;
                if(!variations.TryGetValue((source,part),out var m))
                {
                    m=new Material(source){shader=regalia};
                    m.SetFloat("_Part",part);
                    m.SetColor("_MainDye",dye.dye);
                    m.SetColor("_Thread",dye.trim);
                    m.SetColor("_HairDye",dye.hair);
                    if(part==0)
                    {
                        // w 指定 HeadParts 图集中当前脸的横轴原点，Face5 采用横置布局。
                        var iris=dye.light;
                        iris.a=Heroine?-1f:284f;
                        m.SetVector("_Iris",iris);
                    }
                    // 发型共享头部材质，偏移按选中的搭配计算，不能依赖预制体节点顺序。
                    if(part==1)
                        m.SetFloat("_Fringe",Job==1?-.018f:Selected==0?.016f:Job==2?.014f:0f);
                    m.enableInstancing=false;
                    costumes.Add(m);
                    variations.Add((source,part),m);
                }
                renderer.sharedMaterial=m;
            }
        }
        internal void Equip()
        {
            foreach(var t in model.GetComponentsInChildren<Transform>(true))
            {
                var id=t.name;
                if(!Weapon.IsMatch(id))continue;
                bool equipped;
                if(Job==0) equipped=id==(Alternate?"Sword7_R":"Sword3_R") || id==(Alternate?"Shield6":Heroine?"Shield4":"Shield8");
                else if(Job==1) equipped=id==(BirchBow?"Bow1":"Bow2") || id==(BirchBow?"Arrow1":"Arrow2");
                else equipped=id==((Alternate ^ Heroine)?"Wand1_R":"Wand3_R");
                t.gameObject.SetActive(equipped);
            }
            art?.LocateWeapon(model);
        }
    }
}
