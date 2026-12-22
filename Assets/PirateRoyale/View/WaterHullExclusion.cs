using UnityEngine;

namespace PirateRoyale.View
{
    [RequireComponent(typeof(Collider))]
    public sealed class WaterHullExclusion : MonoBehaviour
    {
        public WaterSurfaceController water;
        private Collider _volume;
        private void OnEnable()
        {
            _volume = GetComponent<Collider>();
            if (water == null) water = FindFirstObjectByType<WaterSurfaceController>();
            if (water != null) water.RegisterExclusion(this);
        }
        private void OnDisable() { if (water != null) water.UnregisterExclusion(this); }
        public bool Contains(Vector3 worldPosition)
        {
            if (_volume == null) _volume = GetComponent<Collider>();
            if (_volume == null) return false;
            Vector3 closest = _volume.ClosestPoint(worldPosition);
            return (closest - worldPosition).sqrMagnitude < 0.000001f;
        }
    }
}
