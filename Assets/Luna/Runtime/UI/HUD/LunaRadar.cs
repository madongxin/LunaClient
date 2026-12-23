using Luna.Aoi;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    // 北向固定。战斗目标来自 AOI，个人主线方向独立投影，超出视野时显示在边缘。
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LunaRadar : MaskableGraphic
    {
        const float Range = 60;
        const int Capacity = 64;
        readonly Vector2[] points = new Vector2[Capacity];
        readonly bool[] hostiles = new bool[Capacity];
        int count;
        bool located;
        Vector2 focus;
        public int Players { get; private set; }
        public int Monsters { get; private set; }
        public int TargetMeters { get; private set; }
        public bool TrackingQuest { get; private set; }
        public int QuestMeters { get; private set; }
        Vector2 questOffset, facing;
        float nextMark;
        public void TrackQuest(bool show,Vector2 delta,Vector2 forward)
        {
            if (TrackingQuest==show && (!show || Time.unscaledTime<nextMark)) return;
            nextMark=Time.unscaledTime+.075f;
            TrackingQuest=show;
            QuestMeters=show ? Mathf.CeilToInt(delta.magnitude) : 0;
            questOffset=show ? Vector2.ClampMagnitude(delta/Range,1f) : Vector2.zero;
            facing=forward.normalized;
            SetVerticesDirty();
        }

        public void Refresh(AoiWorld world, bool valid, Vector3 self, ulong targetId)
        {
            count = Players = Monsters = 0;
            located = valid;
            TargetMeters = -1;
            if (valid && world != null)
            {
                foreach (var pair in world.Entities)
                {
                    var e = pair.Value;
                    if (e == null || string.Equals(e.LifeState, "DEAD", System.StringComparison.OrdinalIgnoreCase) ||
                        (e.MaxHp > 0 && e.Hp <= 0) ||
                        (!e.IsMonster && world.LocalPlayerId != 0 && e.PlayerId == world.LocalPlayerId)) continue;
                    var direction = new Vector2(e.X - self.x, e.Z - self.z);
                    bool selected = e.IsMonster && targetId != 0 && pair.Key == targetId;
                    if (selected)
                    {
                        TargetMeters = Mathf.RoundToInt(direction.magnitude);
                        focus = Vector2.ClampMagnitude(direction / Range, 1);
                    }
                    if (direction.sqrMagnitude > Range * Range) continue;
                    if (e.IsMonster) Monsters++; else Players++;
                    if (selected || count == Capacity) continue;
                    points[count] = direction / Range;
                    hostiles[count++] = e.IsMonster;
                }
            }
            SetVerticesDirty();
        }

        static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int k = vh.currentVertCount;
            vh.AddVert(a,color,Vector2.zero); vh.AddVert(b,color,Vector2.zero);
            vh.AddVert(c,color,Vector2.zero); vh.AddVert(d,color,Vector2.zero);
            vh.AddTriangle(k,k+1,k+2); vh.AddTriangle(k,k+2,k+3);
        }

        static void Diamond(VertexHelper vh, Vector2 p, float r, Color32 c) =>
            Quad(vh,p+Vector2.up*r,p+Vector2.right*r,p-Vector2.up*r,p-Vector2.right*r,c);

        static void Ring(VertexHelper vh, Vector2 center, float radius, float width, Color32 color)
        {
            Vector2 a = Vector2.right;
            for (int i=1; i<=64; ++i)
            {
                float angle = -i * Mathf.PI / 32;
                var b = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Quad(vh,center+a*radius,center+b*radius,center+b*(radius-width),center+a*(radius-width),color);
                a = b;
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float r = rectTransform.rect.width * .47f;
            var center = rectTransform.rect.center;
            var grid = new Color32(120,182,230,85);
            Ring(vh,center,r,r,new Color32(17,28,54,255));
            Ring(vh,center,r,2,LunaTheme.GoldSoft);
            Ring(vh,center,r*.92f,1,grid);
            Ring(vh,center,r*.48f,1,grid);
            for (int i=0;i<4;++i)
            {
                var axis = i==0 ? Vector2.up : i==1 ? Vector2.right : i==2 ? Vector2.down : Vector2.left;
                var normal = new Vector2(axis.y,-axis.x)*.5f;
                Quad(vh,center-normal,center+axis*r-normal,center+axis*r+normal,center+normal,grid);
                Diamond(vh,center+axis*r,i==0 ? 5 : 3,LunaTheme.Gold);
            }
            if (!located) return;
            for (int i=0;i<count;++i)
                Diamond(vh,center+points[i]*(r-7),3.7f,hostiles[i] ? LunaTheme.Crimson : LunaTheme.Azure);
            if (TargetMeters >= 0)
            {
                var p = center+focus*(r-8);
                Ring(vh,p,7,2,LunaTheme.Gold);
                Diamond(vh,p,3.5f,LunaTheme.Crimson);
            }
            if (TrackingQuest)
            {
                var gold=LunaTheme.Gold;
                var direction=questOffset.normalized;
                var dest=center+direction*Mathf.Max(14,questOffset.magnitude*(r-9));
                for(float d=16;d<Vector2.Distance(center,dest)-10;d+=7)
                    Diamond(vh,center+direction*d,1.8f,gold);
                Diamond(vh,dest,9,new Color32(41,24,14,255));
                Diamond(vh,dest,7,gold);
                Diamond(vh,dest,3,new Color32(255,251,222,255));
                var side=new Vector2(facing.y,-facing.x);
                Quad(vh,center+facing*13,center+facing*5+side*5,center+facing*6,
                     center+facing*5-side*5,LunaTheme.Emerald);
            }
            Diamond(vh,center,6,LunaTheme.Emerald);
        }
    }
}
