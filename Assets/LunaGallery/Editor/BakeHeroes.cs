using System;
using System.Linq;
using Luna.Gallery;
using Luna.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class GalleryTools
{
    public static void BuildSix()
    {
        BakeHeroes();
        System.IO.File.WriteAllLines("Library/P0-Dependencies.txt",AssetDatabase.GetDependencies("Assets/Luna/Resources/SixHeroes.asset",true));
        Luna.Editor.Unity6ProjectCheck.Build();
    }

    public static void BakeHeroes()
    {
        const string path = "Assets/Luna/Resources/SixHeroes.asset";
        EditorSceneManager.OpenScene(Scene);
        var g = UnityEngine.Object.FindAnyObjectByType<MoonGallery>();
        var d = AssetDatabase.LoadAssetAtPath<SixHeroes>(path);
        if (!d)
        {
            d = ScriptableObject.CreateInstance<SixHeroes>();
            AssetDatabase.CreateAsset(d,path);
        }
        d.cloth = g.regalia;
        d.glow = g.radiance;
        d.fabric = g.fabric;
        d.models = g.roster.Take(6).Select(e=>e.prefab).ToArray();
        d.idle = g.roster.Take(6).Select(e=>e.idle).ToArray();
        d.motions = g.skillMotions;
        d.missiles = g.missiles.Take(2).ToArray();
        d.sounds = g.recordings;
        string[] sets = {"SwordShield","Bow","MagicWand"};
        AnimationClip[] Bind(string name) => sets.Select(s => Clip(Hero+"/Animations/"+s,name+"_"+s)).ToArray();
        d.run = Bind("Run");
        d.roll = Bind("Roll");
        d.hit = Bind("GetHit");
        d.death = Bind("Die");
        if (d.models.Length!=6 || d.models.Any(m=>!m) || !d.glow || !d.cloth || d.motions.Length!=36 ||
            d.idle.Concat(d.roll).Concat(d.run).Concat(d.hit).Concat(d.death).Concat(d.motions).Any(x=>!x || x.length<=0) ||
            d.sounds.Any(x=>!x.clip) || d.missiles.Length!=2) throw new Exception("Incomplete six hero bindings");
        foreach (var h in HeroCatalog.All)
        {
            var index = SixHeroes.VisualIndex(h.HeroId);
            if (index/2+1!=(int)h.Profession || index%2!=h.Gender || h.SkillSlots.Length!=6 ||
                !Resources.Load<Texture2D>(h.PortraitResourcePath)) throw new Exception("Bad template "+h.HeroId);
            for(int k=0;k<6;k++)
                if(h.SkillSlots[k].DisplayName!=MoonGallery.Book[index/2,k].title)
                    throw new Exception("Wrong slot "+h.HeroId+"/"+k+" "+MoonGallery.Book[index/2,k].title);
        }
        EditorUtility.SetDirty(d);
        AssetDatabase.SaveAssets();
        Debug.Log("[Gallery] six templates, 36 motions, "+d.sounds.Length+" sounds OK");
        Luna.Editor.Unity6ProjectCheck.Check();
    }
}

