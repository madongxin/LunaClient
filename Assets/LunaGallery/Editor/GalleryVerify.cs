using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// 从命令行执行，验证工程设置、正式场景和资源后，再进入离线图鉴实测。
public static class GalleryVerify
{
    public static void All()
    {
        if(!Application.isBatchMode) return;
        try
        {
            var paths=EditorBuildSettings.scenes.Where(x=>x.enabled).Select(x=>x.path).ToArray();
            if (paths.Length!=2 || !paths[0].EndsWith("TerrainDemoScene.unity") || !paths[1].EndsWith("MoonVault.unity")
                || PlayerSettings.bundleVersion!="4.0.6") throw new Exception("Incorrect project settings");
            Luna.Editor.Unity6ProjectCheck.Check();
            GalleryTools.CheckArt();
            GalleryTools.Create();
            GalleryCheck.Run();
        }
        catch(Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }
}
