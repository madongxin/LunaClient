using UnityEngine;

namespace Luna.Player
{
    // 仅修改当前角色渲染器参数，不实例化或写回导入的共享材质。
    public static class HeroSurface
    {
        static readonly int Gloss = Shader.PropertyToID("_Smoothness");
        static readonly int Metal = Shader.PropertyToID("_Metallic");
        static readonly int Tint = Shader.PropertyToID("_BaseColor");

        public static void Apply(GameObject model)
        {
            if (!model) return;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                if (!renderer.enabled) continue;
                var mat = renderer.sharedMaterial;
                if (!mat || mat.renderQueue > 2500 || renderer.sharedMaterials.Length != 1) continue;
                string label = (renderer.name + " " + mat.name).ToLowerInvariant();
                bool steel = label.StartsWith("ohs") || label.Contains("sword") || label.Contains("blade") ||
                             label.Contains("shield") || label.Contains("armor");
                renderer.GetPropertyBlock(block);
                // 弓箭手使用 SG_Toon，眼睛与口型使用独立 Unlit 图集，保持原样。
                if (mat.shader.name == "Shader Graphs/SG_Toon")
                {
                    block.SetColor("_Color", new Color(.58f,.56f,.57f));
                    block.SetColor("_AmbientColor", new Color(1.18f,1.16f,1.27f));
                    block.SetColor("_RimColor", new Color(1.44f,1.94f,2.48f));
                    block.SetFloat("_RimAmount", .53f);
                }
                if (mat.HasProperty(Gloss)) block.SetFloat(Gloss, steel ? .58f : .24f);
                if (steel && mat.HasProperty(Metal)) block.SetFloat(Metal, .34f);
                if (steel && mat.HasProperty(Tint))
                    block.SetColor(Tint, mat.GetColor(Tint) * new Color(.94f,.97f,1f));
                if (!block.isEmpty) renderer.SetPropertyBlock(block);
            }
        }
    }
}
