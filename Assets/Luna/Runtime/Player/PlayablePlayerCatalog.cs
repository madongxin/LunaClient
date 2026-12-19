using UnityEngine;

namespace Luna.Player
{
    [CreateAssetMenu(menuName = "Luna/Playable Player Catalog", fileName = "PlayablePlayerCatalog")]
    public sealed class PlayablePlayerCatalog : ScriptableObject
    {
        public GameObject playerPrefab;
        public GameObject thirdPersonArmature;
        public GameObject thirdPersonFemaleArmature;
        public GameObject thirdPersonFollowCamera;
        public GameObject thirdPersonMainCamera;
    }
}
