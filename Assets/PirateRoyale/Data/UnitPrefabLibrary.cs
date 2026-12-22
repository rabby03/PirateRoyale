using UnityEngine;

namespace PirateRoyale.Data
{
    /// <summary>References from scene BattleController to editor-built prefabs (one per unit).</summary>
    [CreateAssetMenu(menuName = "PirateRoyale/Unit Prefab Library", fileName = "UnitPrefabLibrary")]
    public class UnitPrefabLibrary : ScriptableObject
    {
        public string[] keys;
        public GameObject[] prefabs;
        public GameObject projectilePrefab;
        public GameObject wavePrefab;
        public GameObject ringFxPrefab;
    }
}
