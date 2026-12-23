using UnityEditor;
using UnityEngine;

namespace Luna.Editor
{
    public static class P01BirdBuilder
    {
        const string Destination = "Assets/Luna/Resources/Campaign/Xiaowang.prefab";

        // Keep the original pack unchanged. The wrapper records the unarmed variant.
        [MenuItem("Luna/Campaign/Build Xiaowang")]
        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Destination)) return;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/TinyBirdDuo/Prefab/Character/C06.prefab");
            if (!source) throw new System.InvalidOperationException("Missing TinyBirdDuo C06");
            var root = new GameObject("Xiaowang");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source,root.transform);
                foreach (var child in model.GetComponentsInChildren<Transform>(true))
                    if (child.name.StartsWith("Shovel") || child.name.StartsWith("Armor03"))
                    {
                        child.gameObject.SetActive(false);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(child.gameObject);
                    }
                foreach (var animator in model.GetComponentsInChildren<Animator>(true))
                {
                    animator.applyRootMotion = false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                }
                foreach (var collider in model.GetComponentsInChildren<Collider>(true))
                {
                    collider.enabled = false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
                }
                if (!PrefabUtility.SaveAsPrefabAsset(root,Destination))
                    throw new System.InvalidOperationException("Cannot save Xiaowang");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
