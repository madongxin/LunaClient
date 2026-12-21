using UnityEngine;

namespace Luna.Gallery
{
    public sealed class SixHeroes : ScriptableObject
    {
        public GameObject[] models, missiles;
        public AnimationClip[] idle, run, hit, death, motions, roll;
        public Shader cloth, glow, fabric;
        public GalleryRecording[] sounds;

        // 图鉴按男女排列，线上保留女弓手 2 号。此转换只作用于资源索引。
        public static int VisualIndex(uint id) => id == 2 ? 3 : id == 3 ? 2 : (int)id;
    }
}

