using UnityEngine;
using UnityEngine.UI;

namespace Luna.LoginCamp
{
    // 渐变与画布一起缩放，不加载全屏遮罩贴图，也不拦截拖动角色的事件。
    internal sealed class CampWash : MaskableGraphic
    {
        public Color end;
        public bool vertical;
        public float shoulder;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            vh.AddVert(new Vector3(r.xMin,r.yMin), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin,r.yMax), vertical ? end : color, Vector2.up);
            if (shoulder > 0 && !vertical)
            {
                float x = Mathf.Lerp(r.xMin,r.xMax,shoulder);
                var middle = Color.Lerp(color,end,.19f);
                vh.AddVert(new Vector3(x,r.yMax),middle,Vector2.up);
                vh.AddVert(new Vector3(x,r.yMin),middle,Vector2.zero);
                vh.AddTriangle(0,1,2);
                vh.AddTriangle(2,3,0);
                vh.AddVert(new Vector3(r.xMax,r.yMax),end,Vector2.one);
                vh.AddVert(new Vector3(r.xMax,r.yMin),end,Vector2.right);
                vh.AddTriangle(3,2,4);
                vh.AddTriangle(4,5,3);
                return;
            }
            vh.AddVert(new Vector3(r.xMax,r.yMax), end, Vector2.one);
            vh.AddVert(new Vector3(r.xMax,r.yMin), vertical ? color : end, Vector2.right);
            vh.AddTriangle(0,1,2);
            vh.AddTriangle(2,3,0);
        }
    }
}
