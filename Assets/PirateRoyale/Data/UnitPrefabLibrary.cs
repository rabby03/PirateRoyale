using UnityEngine;

namespace PirateRoyale.Data
{
    /// <summary>References from scene BattleController to editor-built prefabs (one per unit) and FX prefabs.
    /// Ship visuals are edited in the scene instead: see the "ShipTemplates" group in Main.unity.</summary>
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
