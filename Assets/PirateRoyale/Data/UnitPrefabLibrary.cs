using UnityEngine;

namespace PirateRoyale.Data
{
    /// <summary>References from scene BattleController to editor-built prefabs (one per unit),
    /// plus OPTIONAL user-assigned ship models. Drag any FBX/model prefab into the ship slots
    /// below (Project: select this asset) to replace the middle/flank ship visuals manually —
    /// no code or filename conventions involved. Leave a slot empty for the built-in ship.</summary>
    [CreateAssetMenu(menuName = "PirateRoyale/Unit Prefab Library", fileName = "UnitPrefabLibrary")]
    public class UnitPrefabLibrary : ScriptableObject
    {
        public string[] keys;
        public GameObject[] prefabs;
        public GameObject projectilePrefab;
        public GameObject wavePrefab;
        public GameObject ringFxPrefab;

        [Header("Manual ship models (drag FBX prefabs here — optional)")]
        [Tooltip("Player middle ship (king).model. Empty = built-in ship.")]
        public GameObject playerKingModel;
        [Tooltip("Enemy middle ship (king) model. Empty = built-in ship.")]
        public GameObject enemyKingModel;
        [Tooltip("Player flank ship model. Empty = built-in ship.")]
        public GameObject playerFlankModel;
        [Tooltip("Enemy flank ship model. Empty = built-in ship.")]
        public GameObject enemyFlankModel;
    }
}
