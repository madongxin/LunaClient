using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using Luna.UI;

namespace Luna.Editor {
    public static class AtlasPreview {
        public static void Build(){
            Render();
            Unity6ProjectCheck.Build();
        }
        public static void Render(){
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera=new GameObject("Atlas camera").AddComponent<Camera>();
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
            camera.orthographic=true;camera.orthographicSize=540;
            var rt=RenderTexture.GetTemporary(1920,1080,24,RenderTextureFormat.ARGB32);
            camera.targetTexture=rt;
            var canvas=new GameObject("Preview canvas",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            var root=(RectTransform)canvas.transform;root.sizeDelta=new Vector2(1920,1080);root.position=new Vector3(0,0,100);
            var test = new GameObject("Shuffled atlas",typeof(RectTransform));
            test.AddComponent<FieldMap>().RunShuffledOrderVerification();
            Object.DestroyImmediate(test);
            var map=canvas.gameObject.AddComponent<FieldMap>();map.Preview();
            Canvas.ForceUpdateCanvases();camera.Render();Canvas.ForceUpdateCanvases();camera.Render();
            RenderTexture.active=rt;var image=new Texture2D(1920,1080,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,1920,1080),0,0);image.Apply();
            var args=System.Environment.GetCommandLineArgs();
            var dir=args[System.Array.IndexOf(args,"-lunaFieldSource")+1];
            File.WriteAllBytes(Path.Combine(dir,"Atlas.png"),image.EncodeToPNG());
            // Also capture zoomed-in Zone 02 view showing 甲/乙 badges & normal/elite monster dots!
            map.PreviewZoomed("H02B", 3.6f);
            Canvas.ForceUpdateCanvases();camera.Render();Canvas.ForceUpdateCanvases();camera.Render();
            RenderTexture.active=rt;
            image.ReadPixels(new Rect(0,0,1920,1080),0,0);image.Apply();
            File.WriteAllBytes(Path.Combine(dir,"Atlas_Zoomed_Zone02.png"),image.EncodeToPNG());
            foreach (string id in new[]{"X20","X26"}) {
                map.PreviewZoomed(id, 3.6f);
                Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,1920,1080),0,0);image.Apply();
                File.WriteAllBytes(Path.Combine(dir,"Atlas_"+id+".png"),image.EncodeToPNG());
            }
            Debug.Log("[Atlas] buttons "+canvas.GetComponentsInChildren<Button>().Length);
            camera.targetTexture=null;RenderTexture.active=null;RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image);Object.DestroyImmediate(canvas.gameObject);Object.DestroyImmediate(camera.gameObject);
            FieldPath.Stop();FieldCheck.Validate();
        }
    }
}
