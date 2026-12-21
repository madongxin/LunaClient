using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Luna.Gallery;
using E = Luna.Gallery.MoonGallery.Entry;
using Object = UnityEngine.Object;

public static partial class GalleryTools
{
    [MenuItem("Luna/离线月庭/打开六角色展示")]
    public static void Open()
    {
        if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(Scene);
    }
    static E Adventurer(string name, string desc, string prefab, string weapon, string alt, string set, string basic, string finisher, string a, string b, string fx, string burst)
    {
        var dir=Hero+"/Animations/"+set;
        return new E{
            title=name, caption=desc, prefab=Prefab(Hero+"/Prefabs/BasicCharacters",prefab),
            weapon=weapon, alt=alt, first=a, second=b, fx1=Prefab(Magic,fx),fx2=Prefab(Magic,burst),
            idle=Clip(dir,"Idle_"+set), action=Clip(dir,basic+"_"+set),special=Clip(dir,finisher+"_"+set),
            height=2.16f
        };
    }
    static E Creature(string name,string kind,string desc,string dir,string prefab,string anim,string idle,string a,string b,string first,string second,string effect,float scale)
    {
        string path=dir+"/Animations"+anim;
        return new E{title=name,kind=kind,caption=desc,prefab=Prefab(dir,prefab),height=scale,first=first,second=second,
            idle=Clip(path,idle),action=Clip(path,a),special=Clip(path,b),fx1=Prefab(Magic,"Sparks yellow"),fx2=Prefab(Magic,effect)};
    }
    static E[] Roster() => new[]{
        Adventurer("曙光剑士","近战  ·  剑盾  ·  男","SwordAndShield05","曙光剑与翼盾","暮光剑与塔盾","SwordShield","NormalAttack01","Combo05","破阵斩","赤焰轮舞","Sparks explode yellow","AoE slash orange"),
        Adventurer("银月剑士","近战  ·  剑盾  ·  女","SwordAndShield03","曙光剑与翼盾","暮光剑与塔盾","SwordShield","NormalAttack02","Combo03","裂空斩","月弧连斩","Sparks white","AoE slash blue"),
        Adventurer("逐风游侠","远程  ·  长弓  ·  男","Bow01","苍翠长弓","白桦猎弓","Bow","Attack01","Attack02","风穿箭","碧空追矢","Sparks green","Sparks explode green"),
        Adventurer("星林游侠","远程  ·  长弓  ·  女","Bow02","苍翠长弓","白桦猎弓","Bow","Attack01","Attack02","穿星箭","霜羽连射","Sparks blue","Sparks explode blue"),
        Adventurer("霜塔法师","元素  ·  法杖  ·  男","MagicWand01","星辉法杖","秘银短杖","MagicWand","Attack01","Attack02","冰晶弹","寒星绽放","Sparks blue","Crystal effect blue"),
        Adventurer("绯星法师","元素  ·  法杖  ·  女","MagicWand02","星辉法杖","秘银短杖","MagicWand","Attack01","Attack02","火花术","绯红晶簇","Sparks red","Crystal effect red"),
        Creature("露珠史莱姆","普通  /  林间湿地","黏液凝结的林地精灵",Duo,"SlimePBR","","IdleNormal_Slime_Anim","Attack01_Slime_Anim","Attack02_Slime_Anim","弹跳","水波冲撞","Sparks explode blue",1.42f),
        Creature("岩甲龟","普通  /  白石河床","厚重甲壳抵挡正面突袭",Duo,"TurtleShellPBR","","IdleBattle_TurtleShell_Anim","Attack01_TurtleShell_Anim","Attack02_TurtleShell_Anim","啃咬","碎岩","Ground AOE explosion",1.4f),
        Creature("荒林卫兵","守卫  /  圣殿外庭","持剑巡逻的古老卫士",Guard,"FootmanPBR","","Footman_Idle","Footman_Attack01","Footman_Attack02","挥砍","横扫","AoE slash orange",2.05f),
        Creature("暮影巫妖","精英  /  月轮圣殿","以霜晶封锁入侵者的退路",Lich,"FreeLichPBR","","Idle","Attack01","Attack02","咒击","寒霜咒","Crystal effect blue",2.05f),
        Creature("赤鬃龙兽","精英  /  荆棘山道","蓄势后以长角冲击前方",Dragon,"RedBoarPBR","/DragonBoar","idle","attack","HornAttack","撕咬","龙角冲击","Sparks explode red",1.65f),
        Creature("噬魂古龙","首领  /  月轮圣殿","张翼蓄力，向前方吐出烈焰",Dragon,"DragonSoulEaterRedPBR","/DragonSoulEater","Idle","Basic Attack","Fireball Shoot","噬咬","焚魂吐息","Sparks explode red",2.05f)
    };
    static Material AssetMat(string title, Color color, bool lit=false)
    {
        var path=Folder+"/"+title+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m=new Material(Shader.Find("Universal Render Pipeline/"+(lit?"Lit":"Unlit")));
            AssetDatabase.CreateAsset(m,path);
        }
        m.SetColor("_BaseColor",color);
        if(lit)
        {
            m.SetFloat("_Smoothness",.1f);
            m.SetFloat("_Metallic",0);
            m.SetFloat("_SpecularHighlights",0);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        }
        EditorUtility.SetDirty(m);
        return m;
    }
    static GameObject Shape(PrimitiveType kind,Transform root,Vector3 pos,Vector3 scale,Material mat)
    {
        var part=GameObject.CreatePrimitive(kind);
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.name=mat.name;
        part.transform.SetParent(root,false);
        part.transform.localPosition=pos;
        part.transform.localScale=scale;
        var r=part.GetComponent<Renderer>();
        r.sharedMaterial=mat;
        r.shadowCastingMode=ShadowCastingMode.Off;
        return part;
    }
    static Light Lamp(string name,Quaternion rotation,Color tint,float power)
    {
        var l=new GameObject(name).AddComponent<Light>();
        l.type=LightType.Directional;
        l.color=tint;
        l.intensity=power;
        l.transform.rotation=rotation;
        return l;
    }
    static void Plant(Transform root,string name,float x,float y,float z,float size,float rotation)
    {
        var o=(GameObject)PrefabUtility.InstantiatePrefab(Prefab(Forest,name));
        o.transform.SetParent(root,false);
        o.transform.rotation=Quaternion.Euler(0,rotation,0);
        var b=o.GetComponentsInChildren<MeshRenderer>().Select(r=>r.bounds).Aggregate((all,p)=>{all.Encapsulate(p);return all;});
        float scale=size/Mathf.Max(b.size.x,b.size.y,b.size.z);
        o.transform.localScale*=scale;
        o.transform.position=new Vector3(x,y,z)-new Vector3(b.center.x-o.transform.position.x,b.min.y-o.transform.position.y,b.center.z-o.transform.position.z)*scale;
        // 仅对舞台实例使用冷色材质副本，原包里的日景树木仍可用于大世界。
        foreach(var renderer in o.GetComponentsInChildren<MeshRenderer>())
        {
            var source=renderer.sharedMaterial;
            string style=name.StartsWith("Tree")?"Pines":name.StartsWith("Rock")?"Cliffs":"Meadow";
            var material=AssetMat(style,style=="Pines"?new Color(.09f,.215f,.36f):style=="Cliffs"?new Color(.15f,.215f,.36f):new Color(.38f,.43f,.65f),true);
            var albedo=source.GetTexture(source.HasProperty("_BaseMap")?"_BaseMap":"_BaseColor");
            if(albedo) material.SetTexture("_BaseMap",albedo);
            renderer.sharedMaterial=material;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        PrefabUtility.RecordPrefabInstancePropertyModifications(o.transform);
    }
    public static void Create()
    {
        if(!Application.isBatchMode) throw new InvalidOperationException();
        var entries=Roster();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var gallery=new GameObject("Moonlit Archive").AddComponent<MoonGallery>();
        gallery.roster=entries;
        BindSkills(gallery);
        gallery.regalia=Read<Shader>(Folder+"/MoonRegalia.shader");
        gallery.radiance=Read<Shader>(Folder+"/AstralLight.shader");
        gallery.fabric=Shader.Find("Universal Render Pipeline/Lit");
        foreach(var shader in new[]{gallery.regalia,gallery.radiance,gallery.fabric})
            if(!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader)) throw new Exception("Gallery shader unsupported "+shader);
        gallery.missiles=new[]{Prefab(Hero+"/Prefabs/Weapons","Arrow01"),Prefab(Hero+"/Prefabs/Weapons","Arrow02"),
            Prefab(Magic,"Sparks blue"),Prefab(Magic,"Sparks red")};
        RenderSettings.ambientMode=AmbientMode.Flat;
        RenderSettings.ambientLight=new Color(.62f,.66f,.78f);
        RenderSettings.ambientIntensity=1;
        RenderSettings.fog=false;
        var key=Lamp("Dawn",Quaternion.Euler(34,-30,0),new Color(1,.88f,.76f),1.8f);
        key.shadows=LightShadows.Soft;
        RenderSettings.sun=key;
        gallery.rim=Lamp("Moon",Quaternion.Euler(25,148,0),new Color(.43f,.7f,1),2.2f);
        var cam=new GameObject("Gallery Camera").AddComponent<Camera>();
        cam.tag="MainCamera";
        gallery.lens=cam;
        cam.nearClipPlane=.05f;
        cam.farClipPlane=50;
        cam.fieldOfView=31;
        cam.transform.position=new Vector3(0,2.08f,-5.85f);
        cam.transform.LookAt(new Vector3(0,1.14f,0));
        var moon=AssetMat("Moonrise",new Color(.75f,.81f,.95f));
        moon.SetTexture("_BaseMap",Read<Texture2D>("Assets/Luna/Resources/LunaMoonrise.png"));
        gallery.sky=Shape(PrimitiveType.Quad,cam.transform,new Vector3(0,0,28),new Vector3(38,16,1),moon).transform;
        var stone=AssetMat("Obsidian",new Color(.044f,.068f,.12f),true);
        var tile=AssetMat("Slate",new Color(.095f,.14f,.23f),true);
        var gold=AssetMat("Brass",new Color(.91f,.64f,.28f));
        var blue=AssetMat("Star",new Color(.43f,.84f,1f));
        gallery.glow=blue;
        var stage=new GameObject("Orrery").transform;
        void Disc(float r,float y,Material m)=>Shape(PrimitiveType.Cylinder,stage,new Vector3(0,y-.12f,0),new Vector3(2*r,.12f,2*r),m);
        Disc(4.2f,-.405f,stone);
        Disc(2.49f,-.28f,tile);
        Disc(2.26f,-.19f,gold);
        Disc(2.22f,-.175f,stone);
        Disc(2.05f,-.08f,stone);
        Disc(1.96f,-.069f,blue);
        Disc(1.947f,-.062f,stone);
        Disc(1.59f,-.046f,gold);
        Disc(1.575f,-.036f,tile);
        Disc(1.33f,-.02f,stone);
        Disc(1.30f,0,tile);
        for(int i=0;i<64;i++)
        {
            var rot=Quaternion.Euler(0,i*360/64f,0);
            bool major=i%8==0;
            var rune=Shape(PrimitiveType.Cube,stage,rot*new Vector3(0,-.051f,1.77f),
                new Vector3(major?.12f:.017f,.008f,major?.12f:i%2==0?.15f:.075f),major?blue:gold);
            rune.transform.rotation=rot*Quaternion.Euler(0,major?45:0,0);
        }
        var garden=new GameObject("Twilight grove").transform;
        for(int s=-1;s<=1;s+=2)
        {
            Plant(garden,"Tree02",s*4.5f,-.48f,3.6f,4.3f,s*60);
            Plant(garden,"Tree02",s*5.67f,-.48f,4.5f,5.8f,s*130);
            Plant(garden,"Rock04",s*3.5f,-.43f,1.6f,1.35f,s*65);
            Plant(garden,"Rock01",s*2.78f,-.47f,.82f,.94f,s*9);
            for(int i=0;i<7;i++)
            {
                float x=s*(2.32f+.28f*i);
                Plant(garden,i%2==0?"Flower01":"Grass01",x,-.43f,-.82f+Mathf.Sin(i)*.72f,.84f,i*42);
            }
        }
        BindTrial(gallery);
        if(!EditorSceneManager.SaveScene(scene,Scene)) throw new Exception("scene save failed");
        AssetDatabase.SaveAssets();
        Debug.Log("[Gallery] created "+entries.Length);
    }
}

