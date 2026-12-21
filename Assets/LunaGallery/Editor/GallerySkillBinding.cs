using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Luna.Gallery;

public static partial class GalleryTools
{
    static void BindSkills(MoonGallery gallery)
    {
        string[] sets={"SwordShield","Bow","MagicWand"};
        gallery.skillMotions=new AnimationClip[MoonGallery.Heroes*MoonGallery.SkillCount];
        for(int i=0;i<MoonGallery.Heroes;i++)
        for(int k=0;k<MoonGallery.SkillCount;k++)
        {
            var technique=MoonGallery.Book[i/2,k];
            string set=sets[i/2];
            string motion=(i%2==0?technique.firstClip:technique.secondClip)+"_"+set;
            var clip=Clip(Hero+"/Animations/"+set,motion);
            if(!clip || !clip.isHumanMotion || clip.length<=0)throw new Exception("Invalid gallery motion "+motion);
            gallery.skillMotions[i*MoonGallery.SkillCount+k]=clip;
        }
    }
    static void BindTrial(MoonGallery gallery)
    {
        string[] dirs={Duo+"/Animations/Slime",Duo+"/Animations/TurtleShell",Guard+"/Animations",
            Lich+"/Animations/Lich",Dragon+"/Animations/DragonBoar",Dragon+"/Animations/DragonSoulEater"};
        string[] reactions={"GetHit_Slime_Anim","GetHit_TurtleShell_Anim","Footman_GetHit","GetHit","GetHit","Get Hit"};
        string[] falls={"Die_Slime_Anim","Die_TurtleShell_Anim","Footman_Death","Die","Die","Die"};
        gallery.reactions=new AnimationClip[6];gallery.defeats=new AnimationClip[6];
        for(int i=0;i<6;i++)
        {
            gallery.reactions[i]=Clip(dirs[i],reactions[i]);
            gallery.defeats[i]=Clip(dirs[i],falls[i]);
        }
        gallery.recordings=BindAudio();
        gallery.platform=GameObject.Find("Orrery").transform;
        gallery.grove=GameObject.Find("Twilight grove").transform;
    }
    // 增量升级仅保存图鉴，保留舞台布置和当前项目的正式构建列表。
    public static void InstallSkillsAndTest()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException();
        var scene=EditorSceneManager.OpenScene(Scene);
        var g=UnityEngine.Object.FindAnyObjectByType<MoonGallery>();
        BindSkills(g);
        BindTrial(g);
        EditorUtility.SetDirty(g);
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Gallery scene not saved");
        GalleryCheck.Run();
    }
}
