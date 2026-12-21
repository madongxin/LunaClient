using UnityEngine;
using static UnityEngine.Mathf;

namespace Luna.Gallery
{
    internal sealed partial class GalleryLightArt
    {
        public void ClearLive()
        {
            Cancel();
            mesh.Clear();
        }

        bool worldSpace;
        Vector3 stageOrigin => worldSpace ? pivot.position : Vector3.zero;
        public void UseWorldAxes() => worldSpace=true;

        // 实战和图鉴共用出手、箭矢、剑光与法阵。实战只在施法时绘制，不附带图鉴的常驻背景。
        public void DrawLive(float elapsed)
        {
            if(move==0) return;
            Draw(elapsed);
        }
    }
}
