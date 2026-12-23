using System.Collections.Generic;
using System.IO;
using System.Linq;
using Luna.Campaign;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using WorldMap = Luna.Map.MapStaticData;

namespace Luna.Editor.Campaign
{
    // An editor asset keeps placements separate from the art scene and player builds.
    public sealed class WorldAnchors : ScriptableObject
    {
        public const string Asset = "Assets/Luna/Editor/Campaign/World1002.asset";
        public const string Scene = "Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity";
        public List<Anchor> anchors = new List<Anchor>();
        public static WorldAnchors Open() => AssetDatabase.LoadAssetAtPath<WorldAnchors>(Asset);
        public static bool CorrectScene => SceneManager.GetActiveScene().path == Scene;
        public static bool TryGround(float x, float z, out float y)
        {
            y = 0;
            if (!CorrectScene) return false;
            foreach (var t in Terrain.activeTerrains)
            {
                if (t.gameObject.scene.path != Scene || !t.terrainData) continue;
                var origin = t.GetPosition();
                var size = t.terrainData.size;
                if (x < origin.x || x >= origin.x + size.x || z < origin.z || z >= origin.z + size.z) continue;
                y = t.SampleHeight(new Vector3(x, 0, z)) + origin.y;
                return true;
            }
            return false;
        }

        public static bool TryPickGround(Ray ray, out Vector3 point)
        {
            var hit=Physics.RaycastAll(ray,10000f,~0,QueryTriggerInteraction.Ignore)
                .Where(h=>h.collider is TerrainCollider && h.collider.gameObject.scene.path==Scene)
                .OrderBy(h=>h.distance).FirstOrDefault();
            point=hit.point;
            return hit.collider!=null;
        }

        public void Modify(string op, System.Action change)
        {
            Undo.RecordObject(this, op);
            change();
            EditorUtility.SetDirty(this);
            SceneView.RepaintAll();
        }

        public void WriteBake(string file, WorldGrid grid)
        {
            if (!CorrectScene) throw new System.InvalidOperationException("请先打开 1002 地图");
            var errors = new List<string>();
            foreach (var p in anchors)
            {
                string problem = grid.Check(p);
                if (problem != null) errors.Add(p.id + " " + problem);
            }
            if (errors.Count > 0) throw new System.InvalidOperationException(string.Join("\n", errors));
            File.WriteAllText(file, JsonUtility.ToJson(new Bake { anchors = anchors.OrderBy(a => a.id,
                System.StringComparer.Ordinal).ToArray() }, true), new System.Text.UTF8Encoding(false));
        }

        [System.Serializable] sealed class Bake
        {
            public int map_id = 1002;
            public Anchor[] anchors;
        }
    }

    public sealed class WorldGrid
    {
        [System.Serializable] sealed class GridFile
        {
            public float[] bounds_min, bounds_max;
            public int grid_width, grid_height, map_template_id;
            public float nav_sample_step;
            public int[] walkable_rle;
        }

        readonly GridFile grid;
        readonly bool[] cells;
        public WorldGrid()
        {
            var path = Path.Combine(Application.dataPath, "../maps/1002.grid.json");
            grid = JsonUtility.FromJson<GridFile>(File.ReadAllText(path));
            if (grid.map_template_id != 1002 || grid.nav_sample_step != 8 || grid.grid_width != 498 ||
                grid.grid_height != 498) throw new InvalidDataException("请先核对 V0 的 1002 网格");
            cells = WorldMap.DecodeRle(grid.walkable_rle, grid.grid_width * grid.grid_height);
        }

        public bool Walkable(float x, float z, out int col, out int row)
        {
            col = WorldMap.Col(x, grid.bounds_min[0], grid.nav_sample_step);
            row = WorldMap.Row(z, grid.bounds_min[2], grid.nav_sample_step);
            return col >= 0 && row >= 0 && col < grid.grid_width && row < grid.grid_height &&
                   cells[WorldMap.CellIndex(col, row, grid.grid_width)];
        }

        public string Check(Anchor p)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.id)) return "缺少锚点 ID";
            if (!(p.radius > 0 && p.radius <= 100) || !(p.yaw >= 0 && p.yaw < 360)) return "范围或朝向不合法";
            if (!(p.x >= grid.bounds_min[0] && p.x < grid.bounds_max[0] &&
                  p.y >= grid.bounds_min[1] && p.y <= grid.bounds_max[1] &&
                  p.z >= grid.bounds_min[2] && p.z < grid.bounds_max[2])) return "地图越界";
            if (!Walkable(p.x, p.z, out int col, out int row)) return $"不可走格 {col}, {row}";
            if (!WorldAnchors.TryGround(p.x, p.z, out float h)) return "没有 1002 地形";
            if (Mathf.Abs(p.y - h) > .25f) return $"未贴地，高差 {p.y - h:F2} 米";
            return null;
        }
    }
}
