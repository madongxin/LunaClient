using UnityEngine;

namespace Luna.Map
{
    public sealed class LunaSpawnPoint : MonoBehaviour
    {
        public string id = "default";
        public float yaw;
        public bool isDefault = true;

        void OnValidate()
        {
            yaw = transform.eulerAngles.y;
        }
    }
}
