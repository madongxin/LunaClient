using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Luna.Gallery;
using E = Luna.Gallery.MoonGallery.Entry;
using Object = UnityEngine.Object;

// 本地制作工具。按资源目录限定修改范围，保持正式构建场景与展示场景分离。
public static partial class GalleryTools
{
    public const string Folder="Assets/LunaGallery";
    public const string Scene=Folder+"/MoonGallery.unity";
    const string Hero="Assets/ModularRPGHeroesPBR";
    const string Forest="Assets/RPG Tiny Fantasy Forest PBR";
    const string Magic="Assets/Hovl Studio/Magic effects pack";
    const string Dragon="Assets/FreeDragons";
    const string Duo="Assets/RPG Monster DUO PBR Polyart";
    const string Swarm="Assets/Monster Minion Survivor PBR Polyart";
    const string Guard="Assets/Mini Legion Footman PBR HP Polyart";
    const string Lich="Assets/Mini Legion Lich PBR HP Polyart";
    static readonly string[] roots={Hero,Forest,Magic,Dragon,Duo,Swarm,Guard,Lich,"Assets/TinyBirdDuo","Assets/RPG Tiny Hero Duo","Assets/WizardPolyArt","Assets/SciFiWarriorPBRHPPolyart"};
    static T Read<T>(string path) where T:Object
    {
        var asset=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!asset) throw new Exception("Missing "+path);
        return asset;
    }
    static string Find(string dir,string file) =>
        Directory.GetFiles(dir,file,SearchOption.AllDirectories).Select(x=>x.Replace('\\','/')).First(s=>Path.GetFileName(s)==file);
    static GameObject Prefab(string dir,string name) => Read<GameObject>(Find(dir,name+".prefab"));
    static AnimationClip Clip(string dir,string name)
    {
        string p=Find(dir,name+".fbx");
        return AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>().First(c=>!c.name.StartsWith("__preview__"));
    }
    public static void Repair()
    {
        if(!Application.isBatchMode) throw new InvalidOperationException();
        if(!GraphicsSettings.currentRenderPipeline) throw new Exception("No URP pipeline");
        int changed=0;
        foreach(string dir in roots)
        foreach(var p in Directory.GetFiles(dir,"*.mat",SearchOption.AllDirectories))
        {
            var m=Read<Material>(p.Replace('\\','/'));
            var name=m.shader.name;
            if (name=="PolyArtMaskTint")
            {
                m.shader=Read<Shader>(Folder+"/WizardTint.shader");
                EditorUtility.SetDirty(m);
                changed++;
                continue;
            }
            if(name.StartsWith("Universal Render Pipeline/") || name.StartsWith("Skybox/") || name.Contains("Shader Graph") || name.Contains("Shader Graphs") || m.shader.name.StartsWith("ShaderGraphs/")) continue;
            if(m.GetTag("RenderPipeline",false,"")=="UniversalPipeline") continue;
            var fx=dir==Magic && !p.EndsWith("Floor3.mat");
            var tex=m.HasProperty("_MainTex")?m.GetTexture("_MainTex"):null;
            var color=m.HasProperty("_Color")?m.GetColor("_Color"):Color.white;
            var smooth=m.HasProperty("_Glossiness")?m.GetFloat("_Glossiness"):.35f;
            var src=m.HasProperty("_SrcBlend")?m.GetFloat("_SrcBlend"):5;
            var dst=m.HasProperty("_DstBlend")?m.GetFloat("_DstBlend"):1;
            var scale=tex?m.GetTextureScale("_MainTex"):Vector2.one;
            var offset=tex?m.GetTextureOffset("_MainTex"):Vector2.zero;
            var sh=Shader.Find(fx?"Universal Render Pipeline/Particles/Unlit":"Universal Render Pipeline/Lit");
            if(!sh) throw new Exception("Missing URP shader");
            Debug.Log("[Gallery] convert "+p+" "+name+" -> "+sh.name);
            m.shader=sh;
            m.shaderKeywords=Array.Empty<string>();
            m.SetTexture("_BaseMap",tex);
            m.SetTextureScale("_BaseMap",scale);
            m.SetTextureOffset("_BaseMap",offset);
            m.SetColor("_BaseColor",color);
            if(fx)
            {
                m.SetFloat("_Surface",1);
                m.SetFloat("_Blend",dst==1?2:0);
                m.SetFloat("_SrcBlend",src);
                m.SetFloat("_DstBlend",dst);
                m.SetFloat("_ZWrite",0);
                m.SetFloat("_Cull",0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType","Transparent");
                m.renderQueue=3000;
            }
            else
            {
                m.SetFloat("_Smoothness",smooth);
                if(m.GetTexture("_BumpMap")) m.EnableKeyword("_NORMALMAP");
                if(m.GetTexture("_MetallicGlossMap")) m.EnableKeyword("_METALLICSPECGLOSSMAP");
                if(m.GetTexture("_OcclusionMap")) m.EnableKeyword("_OCCLUSIONMAP");
                if(m.GetTexture("_EmissionMap")) m.EnableKeyword("_EMISSION");
                m.renderQueue=2000;
            }
            EditorUtility.SetDirty(m);
            changed++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Gallery] URP changed="+changed);
        Luna.Editor.Unity6ProjectCheck.Check();
        CheckArt();
    }
    public static void CheckArt()
    {
        int count=0,errors=0,mats=0;
        foreach(var dir in roots)
        {
            foreach(var path in Directory.GetFiles(dir,"*.mat",SearchOption.AllDirectories))
            {
                var m=Read<Material>(path.Replace('\\','/'));
                mats++;
                if(!m.shader || !m.shader.isSupported || ShaderUtil.ShaderHasError(m.shader) || m.shader.name.Contains("InternalError"))
                { Debug.LogError("[Gallery] invalid shader "+path+" "+m.shader.name); errors++; }
            }
            foreach(var path in Directory.GetFiles(dir,"*.prefab",SearchOption.AllDirectories))
            {
                var obj=Read<GameObject>(path.Replace('\\','/'));
                count++;
                foreach (var t in obj.GetComponentsInChildren<Transform>(true))
                {
                    if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0 ||
                        t.TryGetComponent<MeshFilter>(out var mf) && !mf.sharedMesh ||
                        t.TryGetComponent<SkinnedMeshRenderer>(out var sk) && !sk.sharedMesh ||
                        t.TryGetComponent<Renderer>(out var r) && !(r is ParticleSystemRenderer) && r.sharedMaterials.Any(m=>!m))
                    {Debug.LogError("[Gallery] invalid component "+path+" "+t.name);errors++;}
                }
            }
        }
        Debug.Log($"[Gallery] prefabs={count} mats={mats} errors={errors}");
        if(errors!=0)throw new Exception("CheckArt failed");
    }
}

