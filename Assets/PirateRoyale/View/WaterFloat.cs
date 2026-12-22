using UnityEngine;

namespace PirateRoyale.View
{
    public sealed class WaterFloat : MonoBehaviour
    {
        public WaterSurfaceController water;
        public Transform[] buoyancyPoints;
        [Range(0f, 1f)] public float positionResponse = 0.8f;
        [Range(0f, 1f)] public float rotationResponse = 0.65f;
        public float waterlineOffset;
        public float wakeRadius = 0.35f;
        public float wakeStrength = 0.8f;
        private Vector3 _lastPosition;
        private float _wakeTimer;

        private void Start() { if (water == null) water = FindFirstObjectByType<WaterSurfaceController>(); _lastPosition = transform.position; }
        private void LateUpdate()
        {
            if (water == null || water.IsExcluded(transform.position)) return;
            Vector3 pos = transform.position;
            Vector3 averagedNormal = Vector3.zero;
            float heightDelta = 0f;
            int samples = 0;
            if (buoyancyPoints != null && buoyancyPoints.Length > 0)
            {
                foreach (Transform point in buoyancyPoints)
                {
                    if (point == null || water.IsExcluded(point.position)) continue;
                    heightDelta += water.GetSurfaceHeight(point.position) - point.position.y;
                    averagedNormal += water.GetSurfaceNormal(point.position);
                    samples++;
                }
            }
            if (samples == 0)
            {
                heightDelta = water.GetSurfaceHeight(pos) - pos.y;
                averagedNormal = water.GetSurfaceNormal(pos);
                samples = 1;
            }
            pos.y = Mathf.Lerp(pos.y, pos.y + heightDelta / samples + waterlineOffset, positionResponse);
            transform.position = pos;
            Vector3 normal = (averagedNormal / samples).normalized;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.FromToRotation(transform.up, normal) * transform.rotation, rotationResponse);
            // Wake only on real horizontal travel (not bobbing), throttled:
            // emitting every frame churns the shared 16-point wake buffer.
            _wakeTimer -= Time.deltaTime;
            Vector3 flatDelta = pos - _lastPosition; flatDelta.y = 0f;
            if (_wakeTimer <= 0f && flatDelta.sqrMagnitude > 0.0004f)
            {
                water.EmitWake(pos, wakeRadius, wakeStrength);
                _wakeTimer = 0.12f;
            }
            _lastPosition = pos;
        }
    }
}
